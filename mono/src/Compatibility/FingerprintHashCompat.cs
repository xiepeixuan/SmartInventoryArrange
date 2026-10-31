using System;
using System.Security.Cryptography;

namespace SmartInventoryArrange.Migration.Compatibility;

// Prepared utility, not integrated into byte-frozen Shared sources yet.
// Preserve exact SHA256 bytes and uppercase/no-separator hexadecimal format.
internal static class FingerprintHashCompat
{
    internal static byte[] Sha256(byte[] bytes)
    {
        if (bytes == null) throw new ArgumentNullException(nameof(bytes));
        using (var hash = SHA256.Create()) return hash.ComputeHash(bytes);
    }

    internal static string UpperHex(byte[] bytes)
    {
        if (bytes == null) throw new ArgumentNullException(nameof(bytes));
        const string alphabet = "0123456789ABCDEF";
        var output = new char[checked(bytes.Length * 2)];
        for (int i = 0; i < bytes.Length; i++)
        {
            output[2 * i] = alphabet[bytes[i] >> 4];
            output[2 * i + 1] = alphabet[bytes[i] & 15];
        }
        return new string(output);
    }
}
