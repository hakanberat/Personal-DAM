using Microsoft.Extensions.Logging;
using PersonalDAM.Core.Entities;
using PersonalDAM.Core.Interfaces;

namespace PersonalDAM.Infrastructure.Scanning;

public sealed class MediaWatcherService(IMediaCatalog catalog, IMediaScanner scanner, ILogger<MediaWatcherService> logger) : IMediaWatcherService
{
    private static readonly Action<ILogger, long, Exception?> ScanFailed = LoggerMessage.Define<long>(
        LogLevel.Warning, new EventId(1010, "ReconciliationFailed"), "Reconciliation failed for source {SourceId}");
    private readonly SemaphoreSlim _lifecycle = new(1, 1);
    private readonly SemaphoreSlim _refresh = new(1, 1);
    private readonly Dictionary<long, WatchedSource> _watchers = [];
    private readonly HashSet<long> _offline = [];
    private CancellationTokenSource? _session;
    private Task? _monitor;
    private bool _disposed;

    public event EventHandler? LibraryChanged;

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        await _lifecycle.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_disposed || (_monitor is { IsCompleted: false } && _session is { IsCancellationRequested: false })) return;
            await StopSessionAsync().ConfigureAwait(false);
            _session = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var token = _session.Token;
            _monitor = Task.Run(() => MonitorAsync(token), CancellationToken.None);
        }
        finally { _lifecycle.Release(); }
    }

    public async Task RefreshAsync()
    {
        await _lifecycle.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_session is { IsCancellationRequested: false } session)
                await RefreshWatchersAsync(session.Token).ConfigureAwait(false);
        }
        finally { _lifecycle.Release(); }
    }

    public async Task StopAsync()
    {
        await _lifecycle.WaitAsync().ConfigureAwait(false);
        try { await StopSessionAsync().ConfigureAwait(false); }
        finally { _lifecycle.Release(); }
    }

    private async Task StopSessionAsync()
    {
        if (_session is null) return;
        try
        {
            await _session.CancelAsync().ConfigureAwait(false);
            if (_monitor is not null) await _monitor.ConfigureAwait(false);
        }
        finally
        {
            _session.Dispose();
            _session = null;
            _monitor = null;
        }
    }

    private async Task MonitorAsync(CancellationToken token)
    {
        var nextReconciliation = DateTimeOffset.UtcNow;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(3));
        try
        {
            do
            {
                try
                {
                    var now = DateTimeOffset.UtcNow;
                    var checks = await RefreshWatchersAsync(token).ConfigureAwait(false);
                    var reconcile = now >= nextReconciliation;
                    foreach (var (source, exists, watcher) in checks)
                    {
                        token.ThrowIfCancellationRequested();
                        if (watcher?.IsRetired == true) continue;
                        var changed = watcher?.TakePendingChange(now) == true;
                        if (!changed && exists == source.IsAvailable && !(exists && reconcile)) continue;
                        try
                        {
                            var result = await scanner.ScanSourceAsync(source.Id, cancellationToken: token).ConfigureAwait(false);
                            var disconnectedDuringScan = exists && !Directory.Exists(source.RootPath);
                            if (disconnectedDuringScan) await RefreshWatchersAsync(token).ConfigureAwait(false);
                            if (!token.IsCancellationRequested && (disconnectedDuringScan || watcher?.IsRetired != true) &&
                                (result.Added + result.Updated > 0 || result.FolderTreeChanged || changed || exists != source.IsAvailable || disconnectedDuringScan))
                                LibraryChanged?.Invoke(this, EventArgs.Empty);
                        }
                        catch (Exception ex) when (ex is not OperationCanceledException)
                        {
                            watcher?.FlagChange();
                            ScanFailed(logger, source.Id, ex);
                        }
                    }
                    if (reconcile) nextReconciliation = now.AddMinutes(10);
                }
                catch (Exception ex) when (ex is not OperationCanceledException) { ScanFailed(logger, 0, ex); }
            } while (await timer.WaitForNextTickAsync(token).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        finally
        {
            await _refresh.WaitAsync(CancellationToken.None).ConfigureAwait(false);
            try
            {
                foreach (var watcher in _watchers.Values) watcher.Dispose();
                _watchers.Clear();
                _offline.Clear();
            }
            finally { _refresh.Release(); }
        }
    }

    private async Task<List<SourceCheck>> RefreshWatchersAsync(CancellationToken token)
    {
        await _refresh.WaitAsync(token).ConfigureAwait(false);
        try
        {
            var sources = await catalog.GetSourcesAsync(token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            var checks = sources.Where(source => source.IsAutomaticScanEnabled)
                .ToDictionary(source => source.Id, source => new SourceCheck(source, Directory.Exists(source.RootPath)));
            _offline.RemoveWhere(id => !checks.ContainsKey(id));
            var recover = new HashSet<long>();
            foreach (var (id, watcher) in _watchers.ToArray())
            {
                if (checks.TryGetValue(id, out var current) && current.Exists &&
                    string.Equals(watcher.Native.Path, current.Source.RootPath, StringComparison.OrdinalIgnoreCase))
                {
                    if (!watcher.HasError) continue;
                    recover.Add(id);
                }
                _watchers.Remove(id);
                watcher.Dispose();
            }

            var result = new List<SourceCheck>(checks.Count);
            foreach (var (id, check) in checks)
            {
                if (!check.Exists) _offline.Add(id);
                if (check.Exists && !_watchers.ContainsKey(id))
                {
                    try
                    {
                        _watchers.Add(id, new WatchedSource(check.Source.RootPath, recover.Contains(id) || _offline.Contains(id)));
                        _offline.Remove(id);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
                    {
                        ScanFailed(logger, id, ex);
                    }
                }
                result.Add(check with { Watcher = _watchers.GetValueOrDefault(id) });
            }
            return result;
        }
        finally { _refresh.Release(); }
    }

    internal async Task<FileSystemWatcher?> GetWatcherAsync(long sourceId)
    {
        await _refresh.WaitAsync().ConfigureAwait(false);
        try { return _watchers.GetValueOrDefault(sourceId)?.Native; }
        finally { _refresh.Release(); }
    }

    public async ValueTask DisposeAsync()
    {
        await _lifecycle.WaitAsync().ConfigureAwait(false);
        try
        {
            _disposed = true;
            await StopSessionAsync().ConfigureAwait(false);
            LibraryChanged = null;
        }
        finally { _lifecycle.Release(); }
    }

    private sealed record SourceCheck(MediaSource Source, bool Exists, WatchedSource? Watcher = null);

    private sealed class WatchedSource : IDisposable
    {
        private long _changedAt;
        private volatile bool _retired;
        private volatile bool _hasError;

        public WatchedSource(string path, bool reconcile)
        {
            Native = new FileSystemWatcher(path)
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size
            };
            Native.Created += OnChange;
            Native.Changed += OnChange;
            Native.Deleted += OnChange;
            Native.Renamed += OnChange;
            Native.Error += OnError;
            if (reconcile) FlagChange();
            try { Native.EnableRaisingEvents = true; }
            catch { Dispose(); throw; }
        }

        public FileSystemWatcher Native { get; }
        public bool IsRetired => _retired;
        public bool HasError => _hasError;

        private void OnChange(object sender, FileSystemEventArgs e) => FlagChange();
        private void OnError(object sender, ErrorEventArgs e) => _hasError = true;
        public void FlagChange() => Interlocked.Exchange(ref _changedAt, DateTimeOffset.UtcNow.UtcTicks);

        public bool TakePendingChange(DateTimeOffset now)
        {
            var changed = Interlocked.Read(ref _changedAt);
            return changed != 0 && now.UtcTicks - changed >= TimeSpan.TicksPerSecond * 2 &&
                Interlocked.CompareExchange(ref _changedAt, 0, changed) == changed;
        }

        public void Dispose()
        {
            _retired = true;
            Native.Created -= OnChange;
            Native.Changed -= OnChange;
            Native.Deleted -= OnChange;
            Native.Renamed -= OnChange;
            Native.Error -= OnError;
            Native.Dispose();
        }
    }
}
