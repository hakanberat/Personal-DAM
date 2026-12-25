namespace PersonalDAM.Core.Services;

// Owned by the presentation thread. Tokens also travel to background readers and thumbnails.
public sealed class LatestGalleryRequest : IDisposable
{
    private CancellationTokenSource? _current;
    public CancellationToken Token => _current?.Token ?? new CancellationToken(canceled: true);

    public CancellationToken Replace()
    {
        Cancel();
        _current = new CancellationTokenSource();
        return _current.Token;
    }

    public bool IsCurrent(CancellationToken token) => _current is not null && _current.Token == token && !token.IsCancellationRequested;

    public void Cancel()
    {
        var previous = _current;
        _current = null;
        if (previous is null) return;
        try { previous.Cancel(); }
        finally { previous.Dispose(); }
    }

    public void Dispose() => Cancel();
}
