using System.IO.MemoryMappedFiles;

namespace AdBlocker.Core;

/// <summary>
/// A very large set of domains that stays on the disk: sorted 64-bit hashes, eight bytes each.
/// Windows only brings in the few pieces a question touches, so a million names take almost no memory.
/// </summary>
public sealed class PackedSet
{
    private readonly MemoryMappedViewAccessor _view;
    public int Count { get; }

    public PackedSet(string file)
    {
        var length = new FileInfo(file).Length;
        if (length == 0 || length % 8 != 0) throw new InvalidDataException("The packed list is damaged.");
        Count = (int)(length / 8);
        using var map = MemoryMappedFile.CreateFromFile(file, FileMode.Open, null, 0, MemoryMappedFileAccess.Read);
        _view = map.CreateViewAccessor(0, length, MemoryMappedFileAccess.Read);
    }

    /// <summary>True if the name itself or one of its parents is in the set.</summary>
    public bool Covers(ReadOnlySpan<char> name) => DomainSet.AnyParent(name, Has);

    private bool Has(ulong hash)
    {
        int low = 0, high = Count - 1;
        while (low <= high)
        {
            var middle = (low + high) >>> 1;
            var value = _view.ReadUInt64(middle * 8L);
            if (value == hash) return true;
            if (value < hash) low = middle + 1; else high = middle - 1;
        }
        return false;
    }

    /// <summary>Used while building the app, not by the app itself.</summary>
    public static int Write(IEnumerable<string> names, string file)
    {
        var hashes = names.Select(DomainSet.Clean).OfType<string>().Select(DomainSet.Hash).Distinct().Order().ToArray();
        using var writer = new BinaryWriter(File.Create(file));
        foreach (var hash in hashes) writer.Write(hash);
        return hashes.Length;
    }
}
