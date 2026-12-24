using System.Net;
using System.Text.Json;

namespace AdBlocker.Core;

/// <summary>
/// The whole blocker: lists, the user's choices, the DNS server and the numbers for the card.
/// The switch, the choices and seven daily numbers are saved. Names that were blocked stay in memory.
/// </summary>
public sealed class Blocker : IGhost, IAsyncDisposable
{
    /// <summary>A browser asks two or three times for one advert, so repeats within this time count once.</summary>
    private const long SameAdvertMs = 3000;

    private readonly object _lock = new();
    private readonly string _saveFile;
    private readonly Rules _rules = new();
    private readonly RecentNames _recent = new();
    private readonly Dictionary<string, long> _lastSeen = [];
    private readonly Dictionary<string, bool> _choices = [];
    private DnsServer? _server;
    private const int SaveNumbersMs = 60_000;
    private readonly string _daysFile;
    private readonly Dictionary<DateOnly, long> _days = [];
    private long _numbersSaved = Environment.TickCount64;

    private sealed record Saved(bool On, Dictionary<string, bool> Choices, bool Adult = false);
    private string? _adultFile;
    private volatile bool _adult, _adultBroken;

    public Blocker(string saveFile)
    {
        _saveFile = saveFile;
        _daysFile = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(saveFile))!, Path.GetFileNameWithoutExtension(saveFile) + "-days.json");
        try
        {
            foreach (var (day, eaten) in JsonSerializer.Deserialize<Dictionary<DateOnly, long>>(File.ReadAllText(_daysFile)) ?? [])
                if (eaten > 0) _days[day] = eaten;
        }
        catch (Exception e) when (e is IOException or JsonException) { }
        try
        {
            if (JsonSerializer.Deserialize<Saved>(File.ReadAllText(saveFile)) is not { } saved) return;
            _rules.On = saved.On;
            _adult = saved.Adult;
            foreach (var (name, allowed) in saved.Choices ?? []) Use(name, allowed);
        }
        catch (Exception e) when (e is IOException or JsonException) { }
    }

    public int ListSize => _rules.ListSize;
    public IPEndPoint? Address => _server?.Address;
    public bool HearsV6 => _server?.HearsV6 == true;
    public bool On => _rules.On;
    public IReadOnlyList<Eaten> Recent => _recent.All();
    public IReadOnlyList<Choice> Choices
    {
        get { lock (_lock) return _choices.OrderBy(c => c.Key).Select(c => new Choice(c.Key, c.Value)).ToArray(); }
    }
    public long EatenToday => Week[^1];
    public IReadOnlyList<long> Week
    {
        get
        {
            var today = DateOnly.FromDateTime(DateTime.Now);
            lock (_lock) return Enumerable.Range(-6, 7).Select(d => _days.GetValueOrDefault(today.AddDays(d))).ToArray();
        }
    }

    /// <summary>Only true while the list is really in use.</summary>
    public bool AdultBlocked => _adult && !_adultBroken;

    /// <summary>The packed list of sites for adults. It is only opened while it is used.</summary>
    public void UseAdultFile(string? file)
    {
        _adultFile = file;
        if (_adult) ReadAdult();
    }

    public void BlockAdult(bool on)
    {
        lock (_lock)
        {
            if (on) ReadAdult(); else _rules.UseAdultList(null);
            _adult = on;
        }
        Save();
    }

    /// <summary>A damaged list must not stop the blocking of adverts, and the switch must not say that it works.</summary>
    private void ReadAdult()
    {
        try { _rules.UseAdultList(_adultFile is null ? null : new PackedSet(_adultFile)); _adultBroken = false; }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { _rules.UseAdultList(null); _adultBroken = true; }
    }

    public bool IsBlocked(string name) => _rules.IsBlocked(name);

    public void ReadLists(IEnumerable<string> files)
    {
        var block = new DomainSet();
        var allow = new DomainSet();
        foreach (var file in files)
        {
            using var reader = File.OpenText(file);
            ListReader.Read(reader, block, allow);
        }
        _rules.UseLists(block, allow);
    }

    public void Start(IEnumerable<IPEndPoint> upstreams, int port = 53)
    {
        _server = new DnsServer(_rules, upstreams, port);
        _server.NameBlocked += Count;
        _server.Start();
    }

    public void UseUpstreams(IEnumerable<IPEndPoint> upstreams) => _server?.UseUpstreams(upstreams);

    public void Turn(bool on) { _rules.On = on; Save(); }
    public void Allow(string name) => Choose(name, true);
    public void Block(string name) => Choose(name, false);

    public void Undo(string name)
    {
        lock (_lock)
        {
            _choices.Remove(name);
            _rules.Forget(name);
        }
        Save();
    }

    private void Choose(string name, bool allowed)
    {
        if (!Use(name, allowed)) return;
        if (allowed) _recent.Remove(name);
        Save();
    }

    private bool Use(string name, bool allowed)
    {
        if (DomainSet.Clean(name) is not { } clean) return false;
        lock (_lock)
        {
            _choices[clean] = allowed;
            if (allowed) _rules.Allow(clean); else _rules.Block(clean);
        }
        return true;
    }

    private void Count(string name)
    {
        name = name.ToLowerInvariant();
        var now = Environment.TickCount64;
        lock (_lock)
        {
            var repeat = _lastSeen.TryGetValue(name, out var last) && now - last < SameAdvertMs;
            if (repeat) return;
            if (_lastSeen.Count >= 2000)
                foreach (var old in _lastSeen.Where(s => now - s.Value >= SameAdvertMs).ToArray()) _lastSeen.Remove(old.Key);
            _lastSeen[name] = now;
            var today = DateOnly.FromDateTime(DateTime.Now);
            // The number on the card is about adverts.
            if (!_rules.IsAdult(name)) _days[today] = _days.GetValueOrDefault(today) + 1;
            if (now - _numbersSaved >= SaveNumbersMs) SaveNumbers();
        }
        _recent.Add(name);
    }

    private void SaveNumbers()
    {
        lock (_lock)
        {
            _numbersSaved = Environment.TickCount64;
            var oldest = DateOnly.FromDateTime(DateTime.Now).AddDays(-6);
            foreach (var day in _days.Keys.Where(d => d < oldest).ToArray()) _days.Remove(day);
            if (_days.Count == 0) return;
            // The numbers are not worth stopping the blocker for.
            try { File.WriteAllText(_daysFile + ".new", JsonSerializer.Serialize(_days)); File.Move(_daysFile + ".new", _daysFile, true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    private void Save()
    {
        lock (_lock)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_saveFile))!);
            var fresh = _saveFile + ".new";
            File.WriteAllText(fresh, JsonSerializer.Serialize(new Saved(_rules.On, _choices, _adult)));
            File.Move(fresh, _saveFile, true);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_server is not null) await _server.DisposeAsync();
        SaveNumbers();
    }
}
