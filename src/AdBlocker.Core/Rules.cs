namespace AdBlocker.Core;

/// <summary>Decides about a name. What the user chose always wins over the lists.</summary>
public sealed class Rules
{
    private readonly object _lock = new();
    private readonly DomainSet _userBlock = new();
    private readonly DomainSet _userAllow = new();
    private volatile Lists _lists = new(new DomainSet(), new DomainSet());
    private volatile PackedSet? _adult;
    private volatile bool _on = true;

    private sealed record Lists(DomainSet Block, DomainSet Allow);

    public bool On { get => _on; set => _on = value; }
    public int ListSize => _lists.Block.Count;

    /// <summary>Swaps in freshly read lists at once, while questions keep coming in.</summary>
    public void UseLists(DomainSet block, DomainSet allow) => _lists = new Lists(block, allow);

    /// <summary>Sites for adults, or null while they are not blocked.</summary>
    public void UseAdultList(PackedSet? sites) => _adult = sites;
    public bool IsAdult(string name) => _adult?.Covers(name) == true;

    public void Block(string domain) { lock (_lock) { _userAllow.Remove(domain); _userBlock.Add(domain); } }
    public void Allow(string domain) { lock (_lock) { _userBlock.Remove(domain); _userAllow.Add(domain); } }

    /// <summary>Takes back what the user chose for this domain.</summary>
    public void Forget(string domain) { lock (_lock) { _userBlock.Remove(domain); _userAllow.Remove(domain); } }

    public bool IsBlocked(string name)
    {
        if (!_on) return false;
        lock (_lock)
        {
            if (_userAllow.Covers(name)) return false;
            if (_userBlock.Covers(name)) return true;
        }
        var lists = _lists;
        return IsAdult(name) || lists.Block.Covers(name) && !lists.Allow.Covers(name);
    }
}
