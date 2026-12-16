namespace Genie.Core.Rules;

/// <summary>
/// Fixed-depth ring of the most recent lines an engine was asked to evaluate —
/// the buffer behind the per-rule <c>multiline</c> flag (public #22). Pushing is
/// one array store (a reference, no copy); the join is built only when a caller
/// asks for it, so an engine with no multiline rules pays nothing beyond the push.
/// <para>Single-writer: every mutation happens on the engine's own evaluation
/// thread (game loop for triggers, UI thread for substitutes / gags). Cross-thread
/// requests — depth changes, resets — are queued by the owning engine and applied
/// at the top of its next evaluation, never here.</para>
/// </summary>
public sealed class LineRing
{
    public const int MinDepth = 2;
    public const int MaxDepth = 50;
    public const int DefaultDepth = 20;

    private string[] _buf;
    private int _head;    // index of the OLDEST line when full; next write slot otherwise
    private int _count;

    public LineRing(int depth = DefaultDepth)
    {
        _buf = new string[Clamp(depth)];
    }

    public static int Clamp(int depth) => Math.Clamp(depth, MinDepth, MaxDepth);

    /// <summary>Lines currently held (≤ <see cref="Depth"/>).</summary>
    public int Count => _count;

    /// <summary>Capacity. Setting it re-sizes the ring, keeping the newest lines.</summary>
    public int Depth
    {
        get => _buf.Length;
        set
        {
            value = Clamp(value);
            if (value == _buf.Length) return;
            var keep = Math.Min(_count, value);
            var next = new string[value];
            // Copy the newest `keep` lines, oldest first, into the new array.
            for (int i = 0; i < keep; i++)
                next[i] = At(_count - keep + i);
            _buf   = next;
            _count = keep;
            _head  = keep == value ? 0 : keep;
        }
    }

    /// <summary>The i-th line, oldest first (0 ≤ i &lt; Count).</summary>
    public string At(int i)
    {
        if ((uint)i >= (uint)_count) throw new ArgumentOutOfRangeException(nameof(i));
        var start = _count == _buf.Length ? _head : 0;
        return _buf[(start + i) % _buf.Length];
    }

    /// <summary>Append a line; the oldest falls off once the ring is full.</summary>
    public void Push(string line)
    {
        // While filling, _head walks 0..Depth-1 and the oldest line is slot 0.
        // Once full, _head wraps to 0 — exactly the oldest slot — and from then
        // on each push overwrites the oldest and advances the oldest by one.
        _buf[_head] = line;
        _head = (_head + 1) % _buf.Length;
        if (_count < _buf.Length) _count++;
    }

    public void Clear()
    {
        Array.Clear(_buf);
        _head  = 0;
        _count = 0;
    }

    /// <summary>
    /// All held lines joined with <c>'\n'</c>, oldest first. The most recently
    /// pushed line is the tail; <paramref name="tailStart"/> is the index of its
    /// first character, so a caller can test whether a regex match intersects it.
    /// Empty ring → "" and 0.
    /// </summary>
    public string Join(out int tailStart)
    {
        if (_count == 0) { tailStart = 0; return string.Empty; }
        if (_count == 1) { tailStart = 0; return At(0); }
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < _count - 1; i++)
        {
            sb.Append(At(i)).Append('\n');
        }
        tailStart = sb.Length;
        sb.Append(At(_count - 1));
        return sb.ToString();
    }

    /// <summary>
    /// The newest <paramref name="count"/> lines joined with <c>'\n'</c>, oldest
    /// first (fewer if the ring holds fewer). For an engine that evaluates a line
    /// BEFORE pushing it (substitutes) and a consumer that stamps context before
    /// the line is added (highlights): pass <c>Depth - 1</c> so "depth" means the
    /// same thing everywhere — the total lines a pattern sees, current included.
    /// </summary>
    public string JoinNewest(int count)
    {
        count = Math.Min(count, _count);
        if (count <= 0) return string.Empty;
        if (count == 1) return At(_count - 1);
        var sb = new System.Text.StringBuilder();
        for (int i = _count - count; i < _count; i++)
        {
            if (i > _count - count) sb.Append('\n');
            sb.Append(At(i));
        }
        return sb.ToString();
    }

    /// <summary>The newest <paramref name="count"/> lines as a fresh array, oldest
    /// first (fewer if the ring holds fewer); empty array when none.</summary>
    public string[] NewestToArray(int count)
    {
        count = Math.Min(count, _count);
        if (count <= 0) return Array.Empty<string>();
        var arr = new string[count];
        for (int i = 0; i < count; i++) arr[i] = At(_count - count + i);
        return arr;
    }

    /// <summary>Does <paramref name="matchIndex"/>..<paramref name="matchIndex"/>+<paramref name="matchLength"/>
    /// touch the tail line that starts at <paramref name="tailStart"/>? A zero-length
    /// match counts when it sits inside (or at the start of) the tail. This is the
    /// anti-refire rule: a match lying wholly in earlier lines already had its turn
    /// when its own last line arrived.</summary>
    public static bool IntersectsTail(int matchIndex, int matchLength, int tailStart) =>
        matchLength == 0 ? matchIndex >= tailStart : matchIndex + matchLength > tailStart;
}
