namespace AdBlocker.Core;

/// <summary>
/// A set of domains where an entry also covers everything below it: "ads.com" covers "x.ads.com".
/// Only a 64-bit hash of each name is kept, so a large list stays small in memory.
/// </summary>
public sealed class DomainSet
{
    private const ulong Start = 14695981039346656037;
    private const ulong Prime = 1099511628211;
    private readonly HashSet<ulong> _hashes = new();

    public int Count => _hashes.Count;

    public bool Add(string domain)
    {
        var name = Clean(domain);
        return name is not null && _hashes.Add(Hash(name));
    }

    public bool Remove(string domain)
    {
        var name = Clean(domain);
        return name is not null && _hashes.Remove(Hash(name));
    }

    /// <summary>True if the name itself or one of its parents is in the set.</summary>
    public bool Covers(ReadOnlySpan<char> name) => _hashes.Count > 0 && AnyParent(name, _hashes.Contains);

    internal static bool AnyParent(ReadOnlySpan<char> name, Func<ulong, bool> has)
    {
        name = name.TrimEnd('.');
        var hash = Start;
        // Read from the end, so one pass gives the hash of every parent on the way.
        for (var i = name.Length - 1; i >= 0; i--)
        {
            if (name[i] == '.' && has(hash)) return true;
            hash = Step(hash, name[i]);
        }
        return name.Length > 0 && has(hash);
    }

    public void TrimExcess() => _hashes.TrimExcess();

    /// <summary>Lower case without dots at the ends, or null if it is not a domain with at least two parts.</summary>
    public static string? Clean(string? domain)
    {
        if (domain is null) return null;
        var name = domain.Trim().Trim('.').ToLowerInvariant();
        if (name.Length is 0 or > 253 || !name.Contains('.')) return null;
        foreach (var part in name.Split('.'))
        {
            if (part.Length is 0 or > 63) return null;
            foreach (var c in part)
                if (!char.IsAsciiLetterOrDigit(c) && c != '-' && c != '_') return null;
        }
        // A number at the end means an IP address, not a name.
        return char.IsAsciiDigit(name[^1]) && System.Net.IPAddress.TryParse(name, out _) ? null : name;
    }

    internal static ulong Hash(string name)
    {
        var hash = Start;
        for (var i = name.Length - 1; i >= 0; i--) hash = Step(hash, name[i]);
        return hash;
    }

    private static ulong Step(ulong hash, char c) => (hash ^ char.ToLowerInvariant(c)) * Prime;
}
