using System.Buffers.Binary;
using System.Text;

namespace AdBlocker.Core;

/// <summary>The few parts of a DNS message the blocker needs.</summary>
public static class DnsMessage
{
    public const int HeaderSize = 12;
    public const ushort TypeA = 1;
    private const ushort TypeAaaa = 28, TypeOpt = 41;
    private const uint BlockedSeconds = 60;

    public readonly record struct Question(string Name, ushort Type, int End);

    public static ushort Id(ReadOnlySpan<byte> message) => BinaryPrimitives.ReadUInt16BigEndian(message);
    public static void SetId(Span<byte> message, ushort id) => BinaryPrimitives.WriteUInt16BigEndian(message, id);
    public static bool IsReply(ReadOnlySpan<byte> message) => (message[2] & 0x80) != 0;
    public static bool IsCut(ReadOnlySpan<byte> message) => (message[2] & 0x02) != 0;
    public static int Code(ReadOnlySpan<byte> message) => message[3] & 0x0F;
    public static int Answers(ReadOnlySpan<byte> message) => BinaryPrimitives.ReadUInt16BigEndian(message[6..]);

    /// <summary>Reads the question of an ordinary query, or null if it is anything else.</summary>
    public static Question? ReadQuestion(ReadOnlySpan<byte> message)
    {
        if (message.Length < HeaderSize || BinaryPrimitives.ReadUInt16BigEndian(message[4..]) != 1) return null;
        var name = new StringBuilder(64);
        var at = HeaderSize;
        while (true)
        {
            if (at >= message.Length) return null;
            int length = message[at++];
            if (length == 0) break;
            if (length > 63 || at + length > message.Length) return null;
            if (name.Length > 0) name.Append('.');
            for (var i = 0; i < length; i++) name.Append((char)message[at + i]);
            at += length;
            if (name.Length > 255) return null;
        }
        if (at + 4 > message.Length) return null;
        return new Question(name.ToString(), BinaryPrimitives.ReadUInt16BigEndian(message[at..]), at + 4);
    }

    /// <summary>"There is nothing here": the address 0.0.0.0 or ::, and an empty answer for other types.</summary>
    public static byte[] Blocked(ReadOnlySpan<byte> query, Question question)
    {
        var size = question.Type switch { TypeA => 4, TypeAaaa => 16, _ => 0 };
        var reply = Head(query, question, 0, size == 0 ? 0 : 12 + size);
        if (size == 0) return reply;
        BinaryPrimitives.WriteUInt16BigEndian(reply.AsSpan(6), 1);
        var record = reply.AsSpan(question.End);
        BinaryPrimitives.WriteUInt16BigEndian(record, 0xC00C); // the name in the question
        BinaryPrimitives.WriteUInt16BigEndian(record[2..], question.Type);
        BinaryPrimitives.WriteUInt16BigEndian(record[4..], 1);
        BinaryPrimitives.WriteUInt32BigEndian(record[6..], BlockedSeconds);
        BinaryPrimitives.WriteUInt16BigEndian(record[10..], (ushort)size);
        return reply;
    }

    /// <summary>"The server could not answer", so the program can try again.</summary>
    public static byte[] Failed(ReadOnlySpan<byte> query, Question question) => Head(query, question, 2, 0);

    /// <summary>"The name is there, but it has nothing of this kind."</summary>
    public static byte[] Nothing(ReadOnlySpan<byte> query, Question question) => Head(query, question, 0, 0);

    /// <summary>The same query, but for the ordinary address of the name.</summary>
    public static byte[] ForAddress(ReadOnlySpan<byte> query, Question question)
    {
        var other = query.ToArray();
        BinaryPrimitives.WriteUInt16BigEndian(other.AsSpan(question.End - 4), TypeA);
        return other;
    }

    /// <summary>For a UDP client that takes less than the answer needs: ask again over TCP.</summary>
    public static byte[] Cut(ReadOnlySpan<byte> query, Question question)
    {
        var reply = Head(query, question, 0, 0);
        reply[2] |= 0x02;
        return reply;
    }

    /// <summary>How large a UDP answer the client accepts.</summary>
    public static int UdpLimit(ReadOnlySpan<byte> query)
    {
        var limit = 512;
        Walk(query, (type, at, message) =>
        {
            if (type == TypeOpt) limit = Math.Max(512, (int)BinaryPrimitives.ReadUInt16BigEndian(message.AsSpan(at + 2)));
        });
        return limit;
    }

    /// <summary>Where the lifetimes stand in a reply, and the shortest one. Null if the reply is damaged.</summary>
    public static (int[] Offsets, uint Shortest)? Lifetimes(ReadOnlySpan<byte> reply)
    {
        var offsets = new List<int>();
        var shortest = uint.MaxValue;
        var whole = Walk(reply, (type, at, message) =>
        {
            if (type == TypeOpt) return;
            offsets.Add(at + 4);
            shortest = Math.Min(shortest, BinaryPrimitives.ReadUInt32BigEndian(message.AsSpan(at + 4)));
        });
        return whole && offsets.Count > 0 ? (offsets.ToArray(), shortest) : null;
    }

    private static byte[] Head(ReadOnlySpan<byte> query, Question question, int code, int extra)
    {
        var reply = new byte[question.End + extra];
        query[..question.End].CopyTo(reply);
        reply[2] = (byte)(0x80 | (query[2] & 0x79)); // a reply, same kind of question
        reply[3] = (byte)(0x80 | (query[3] & 0x10) | code);
        reply.AsSpan(6, 6).Clear();
        return reply;
    }

    /// <summary>Calls <paramref name="visit"/> with the type and position (after the name) of each record.</summary>
    private static bool Walk(ReadOnlySpan<byte> source, Action<ushort, int, byte[]> visit)
    {
        if (ReadQuestion(source) is not { } question) return false;
        var message = source.ToArray();
        var records = BinaryPrimitives.ReadUInt16BigEndian(source[6..])
                    + BinaryPrimitives.ReadUInt16BigEndian(source[8..])
                    + BinaryPrimitives.ReadUInt16BigEndian(source[10..]);
        var at = question.End;
        for (var i = 0; i < records; i++)
        {
            while (true)
            {
                if (at >= message.Length) return false;
                int length = message[at];
                if (length == 0) { at++; break; }
                if ((length & 0xC0) == 0xC0) { at += 2; break; }
                at += length + 1;
            }
            if (at + 10 > message.Length) return false;
            var data = BinaryPrimitives.ReadUInt16BigEndian(message.AsSpan(at + 8));
            if (at + 10 + data > message.Length) return false;
            visit(BinaryPrimitives.ReadUInt16BigEndian(message.AsSpan(at)), at, message);
            at += 10 + data;
        }
        return true;
    }
}
