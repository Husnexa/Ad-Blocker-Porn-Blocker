namespace AdBlocker.Core;

/// <summary>
/// Reads block lists. Understands hosts files ("0.0.0.0 ads.com"), plain names,
/// and the simple filter rules "||ads.com^" and "@@||good.com^".
/// Rules that depend on a page or a path are skipped: a DNS answer cannot follow them.
/// </summary>
public static class ListReader
{
    public static (int Added, int Skipped) Read(TextReader reader, DomainSet block, DomainSet allow)
    {
        int added = 0, skipped = 0;
        while (reader.ReadLine() is { } raw)
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] is '#' or '!' or '[') continue;

            var target = block;
            string? name;
            if (line.StartsWith("@@||", StringComparison.Ordinal))
            {
                target = allow;
                name = FilterName(line[4..]);
            }
            else if (line.StartsWith("||", StringComparison.Ordinal))
            {
                name = FilterName(line[2..]);
            }
            else
            {
                name = HostsName(line);
            }

            if (name is null) skipped++;
            else if (target.Add(name)) added++;
        }
        block.TrimExcess();
        allow.TrimExcess();
        return (added, skipped);
    }

    private static string? FilterName(string rest) =>
        rest.EndsWith('^') ? DomainSet.Clean(rest[..^1]) : null;

    private static string? HostsName(string line)
    {
        var parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        // A comment starts with its own "#" word. "site.com##.ad" is a rule for a page part, not for the site.
        var comment = Array.FindIndex(parts, p => p[0] == '#');
        if (comment >= 0) parts = parts[..comment];
        return parts.Length switch
        {
            1 => DomainSet.Clean(parts[0]),
            2 when parts[0] is "0.0.0.0" or "127.0.0.1" or "::" or "::1" && parts[1] != "localhost.localdomain"
                => DomainSet.Clean(parts[1]),
            _ => null,
        };
    }
}
