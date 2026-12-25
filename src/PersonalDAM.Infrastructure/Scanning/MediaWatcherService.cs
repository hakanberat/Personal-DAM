using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using PersonalDAM.Core.Interfaces;

namespace PersonalDAM.Infrastructure.Scanning;

public sealed class MediaWatcherService(IMediaCatalog catalog, IMediaScanner scanner, ILogger<MediaWatcherService> logger) : IMediaWatcherService
{
    private static readonly Action<ILogger, long, Exception?> ScanFailed = LoggerMessage.Define<long>(
        LogLevel.Warning, new EventId(1010, "ReconciliationFailed"), "Reconciliation failed for source {SourceId}");
    private readonly object _sync = new();
    private CancellationTokenSource? _session;
    private bool _disposed;
    public event EventHandler? LibraryChanged;

    public Task StartAsync(CancellationToken cancellationToken = default)
    {
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            _session?.Cancel();
            var session = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _session = session;
            _ = Task.Run(() => MonitorAsync(session), CancellationToken.None);
        }
        return Task.CompletedTask;
    }

    public void StopWatching()
    {
        lock (_sync) _session?.Cancel();
    }

    private async Task MonitorAsync(CancellationTokenSource session)
    {
        var watchers = new Dictionary<long, FileSystemWatcher>();
        var dirty = new ConcurrentDictionary<long, DateTimeOffset>();
        var reconciliation = DateTimeOffset.UtcNow;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(3));
        try
        {
            do
            {
                var now = DateTimeOffset.UtcNow;
                var reconcile = now >= reconciliation;
                foreach (var source in await catalog.GetSourcesAsync(session.Token).ConfigureAwait(false))
                {
                    if (!source.IsAutomaticScanEnabled) continue;
                    var exists = Directory.Exists(source.RootPath);
                    if (watchers.TryGetValue(source.Id, out var watcher) && (!exists || watcher.Path != source.RootPath))
                    {
                        watcher.Dispose();
                        watchers.Remove(source.Id);
                    }
                    if (exists && !watchers.ContainsKey(source.Id))
                    {
                        try { watchers.Add(source.Id, CreateWatcher(source.Id, source.RootPath, dirty)); }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { ScanFailed(logger, source.Id, ex); }
                    }
                    if (!reconcile && exists == source.IsAvailable &&
                        (!dirty.TryGetValue(source.Id, out var changed) || now - changed < TimeSpan.FromSeconds(2))) continue;
                    var changedOnDisk = dirty.TryRemove(source.Id, out _);
                    try
                    {
                        var result = await scanner.ScanSourceAsync(source.Id, cancellationToken: session.Token).ConfigureAwait(false);
                        if (!session.IsCancellationRequested && (result.Added + result.Updated > 0 || result.FolderTreeChanged || changedOnDisk || reconcile || exists != source.IsAvailable))
                            LibraryChanged?.Invoke(this, EventArgs.Empty);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException) { ScanFailed(logger, source.Id, ex); }
                }
                if (reconcile) reconciliation = DateTimeOffset.UtcNow.AddMinutes(10);
            } while (await timer.WaitForNextTickAsync(session.Token).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (session.IsCancellationRequested) { }
        catch (Exception ex) { ScanFailed(logger, 0, ex); }
        finally
        {
            foreach (var watcher in watchers.Values) watcher.Dispose();
            lock (_sync)
            {
                if (_session == session) _session = null;
                session.Dispose();
            }
        }
    }

    private static FileSystemWatcher CreateWatcher(long id, string path, ConcurrentDictionary<long, DateTimeOffset> dirty)
    {
        var watcher = new FileSystemWatcher(path)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size
        };
        void Flag() => dirty[id] = DateTimeOffset.UtcNow;
        watcher.Created += (_, _) => Flag();
        watcher.Changed += (_, _) => Flag();
        watcher.Deleted += (_, _) => Flag();
        watcher.Renamed += (_, _) => Flag();
        watcher.Error += (_, _) => Flag();
        try { watcher.EnableRaisingEvents = true; return watcher; }
        catch { watcher.Dispose(); throw; }
    }

    public void Dispose()
    {
        lock (_sync)
        {
            _disposed = true;
            _session?.Cancel();
        }
    }
}
