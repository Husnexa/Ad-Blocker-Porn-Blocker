namespace AdBlocker.Core;

public sealed record Eaten(string Name, int Times);
public sealed record Choice(string Name, bool Allowed);

/// <summary>What the card shows and can ask for. The window does not need to know where the blocker runs.</summary>
public interface IGhost
{
    /// <summary>False if the part that blocks is not running.</summary>
    bool Reachable => true;
    bool On { get; }
    long EatenToday { get; }
    /// <summary>The last seven days, today at the end.</summary>
    IReadOnlyList<long> Week { get; }
    IReadOnlyList<Eaten> Recent { get; }
    IReadOnlyList<Choice> Choices { get; }
    /// <summary>True while sites for adults are blocked too.</summary>
    bool AdultBlocked { get; }
    void BlockAdult(bool on);
    void Turn(bool on);
    void Allow(string name);
    void Block(string name);
    void Undo(string name);
}

/// <summary>Remembers the last blocked names, in memory only. Nothing about visited pages reaches the disk.</summary>
public sealed class RecentNames(int limit = 500)
{
    private readonly object _lock = new();
    private readonly List<Eaten> _names = [];

    public void Add(string name)
    {
        name = name.ToLowerInvariant();
        lock (_lock)
        {
            var at = _names.FindIndex(n => n.Name == name);
            var times = 1;
            if (at >= 0)
            {
                times += _names[at].Times;
                _names.RemoveAt(at);
            }
            _names.Insert(0, new Eaten(name, times));
            if (_names.Count > limit) _names.RemoveAt(_names.Count - 1);
        }
    }

    public IReadOnlyList<Eaten> All() { lock (_lock) return _names.ToArray(); }
    public void Remove(string name) { lock (_lock) _names.RemoveAll(n => n.Name == name.ToLowerInvariant()); }
}
