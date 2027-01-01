namespace PersonalDAM.Core.Services;

public sealed class MusicPlaybackOrder(IEnumerable<long> trackIds)
{
    private readonly long[] _ordered = trackIds.Distinct().ToArray();
    private long[]? _shuffled;
    private int _position = -1;

    private long[] Tracks => _shuffled ?? _ordered;
    public int Count => _ordered.Length;
    public long? Current => _position < 0 ? null : Tracks[_position];

    public bool Select(long id)
    {
        var index = Array.IndexOf(Tracks, id);
        if (index < 0) return false;
        _position = index;
        return true;
    }

    public void SetShuffle(bool enabled)
    {
        if (enabled == (_shuffled is not null)) return;
        var current = Current;
        _shuffled = enabled ? (long[])_ordered.Clone() : null;
        if (_shuffled is not null) Random.Shared.Shuffle(_shuffled);
        _position = -1;
        if (current is not { } id) return;
        Select(id);
        if (_shuffled is null) return;
        (_shuffled[0], _shuffled[_position]) = (_shuffled[_position], _shuffled[0]);
        _position = 0;
    }

    public long? Move(int direction, bool wrap)
    {
        if (Count == 0) return null;
        var next = _position < 0 ? (direction < 0 ? Count - 1 : 0) : _position + direction;
        if (next < 0 || next >= Count)
        {
            if (!wrap) return null;
            next = next < 0 ? Count - 1 : 0;
        }
        _position = next;
        return Tracks[next];
    }
}
