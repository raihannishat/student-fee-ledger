using System.Security.Cryptography;

namespace FeeLedger.Api.Domain;

/// <summary>
/// UUID version 7 (RFC 9562): 48-bit Unix time in milliseconds, then random bits.
/// IDs created later sort later, so new rows land at the end of primary-key indexes
/// instead of at random places (less page splitting than v4).
/// .NET 8 has no built-in generator (<c>Guid.CreateVersion7</c> arrived in .NET 9).
/// </summary>
public static class Uuid7
{
    public static Guid NewGuid() => NewGuid(DateTimeOffset.UtcNow);

    public static Guid NewGuid(DateTimeOffset timestamp)
    {
        Span<byte> bytes = stackalloc byte[16];
        RandomNumberGenerator.Fill(bytes[6..]);

        var ms = timestamp.ToUnixTimeMilliseconds();
        bytes[0] = (byte)(ms >> 40);
        bytes[1] = (byte)(ms >> 32);
        bytes[2] = (byte)(ms >> 24);
        bytes[3] = (byte)(ms >> 16);
        bytes[4] = (byte)(ms >> 8);
        bytes[5] = (byte)ms;

        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x70); // version 7
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80); // RFC 9562 variant

        // Big-endian so that Guid.ToString() and PostgreSQL's uuid show the timestamp first.
        return new Guid(bytes, bigEndian: true);
    }

    public static DateTimeOffset GetTimestamp(Guid uuid)
    {
        Span<byte> bytes = stackalloc byte[16];
        uuid.TryWriteBytes(bytes, bigEndian: true, out _);
        long ms = 0;
        for (var i = 0; i < 6; i++) ms = (ms << 8) | bytes[i];
        return DateTimeOffset.FromUnixTimeMilliseconds(ms);
    }
}
