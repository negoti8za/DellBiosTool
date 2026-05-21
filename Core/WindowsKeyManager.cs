using System.Text;

namespace DellBiosTool.Core;

/// <summary>
/// Represents a found OEM Windows product key (MSDM ACPI table) in a BIOS image.
/// </summary>
public class MsdmKeyHit
{
    /// <summary>Absolute offset of the 29-byte key string in the BIOS data.</summary>
    public long KeyOffset { get; set; }

    /// <summary>The current key as read from the BIOS.</summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>True if a full MSDM ACPI header was found before the licensing structure.</summary>
    public bool HasMsdmHeader { get; set; }

    /// <summary>Absolute offset of the MSDM table start (only valid when HasMsdmHeader = true).</summary>
    public long MsdmTableOffset { get; set; }
}

public static class WindowsKeyManager
{
    // MSDM software licensing structure (20 bytes immediately before the key):
    //   Version       (4 bytes) = 1
    //   Reserved      (4 bytes) = 0
    //   Data Type     (4 bytes) = 1
    //   Data Reserved (4 bytes) = 0
    //   Data Length   (4 bytes) = 0x1D (29)
    private static readonly byte[] LicensingStructure =
    {
        0x01, 0x00, 0x00, 0x00,  // Version = 1
        0x00, 0x00, 0x00, 0x00,  // Reserved = 0
        0x01, 0x00, 0x00, 0x00,  // Data Type = 1
        0x00, 0x00, 0x00, 0x00,  // Data Reserved = 0
        0x1D, 0x00, 0x00, 0x00   // Data Length = 29
    };

    private const int KeyLength = 29;            // "XXXXX-XXXXX-XXXXX-XXXXX-XXXXX"
    private const int MsdmHeaderSize = 36;       // Standard ACPI table header
    private const int LicensingStructureSize = 20;
    private const int MsdmTotalSize = MsdmHeaderSize + LicensingStructureSize + KeyLength; // 85

    // Valid Windows product key characters (excludes 0, 1, I, O, S, 5, U, V visually similar chars)
    // Actually Windows uses: 2-9, B, C, D, F, G, H, J, K, M, N, P, Q, R, T, V, W, X, Y, 3, 4, 6, 7, 8
    // Broaden to all uppercase alphanumeric for compatibility
    private static readonly HashSet<byte> ValidKeyChars = new(
        Encoding.ASCII.GetBytes("23456789ABCDEFGHJKLMNPQRSTVWXYZ"));

    /// <summary>
    /// Scan the BIOS data for an embedded OEM Windows product key (MSDM table).
    /// Returns null if none is found.
    /// </summary>
    public static MsdmKeyHit? FindKey(byte[] data)
    {
        if (data == null || data.Length < MsdmHeaderSize + LicensingStructureSize + KeyLength)
            return null;

        int searchEnd = data.Length - LicensingStructureSize - KeyLength;

        // Primary strategy: find the MSDM licensing structure followed by a valid key
        for (int i = 0; i < searchEnd; i++)
        {
            if (!MatchesLicensingStructure(data, i))
                continue;

            long keyStart = i + LicensingStructureSize;
            if (!IsValidKeyBytes(data, (int)keyStart))
                continue;

            string key = Encoding.ASCII.GetString(data, (int)keyStart, KeyLength);

            // Check if a full MSDM ACPI header exists 36 bytes before the licensing structure
            long tableStart = i - MsdmHeaderSize;
            bool hasMsdmHeader = tableStart >= 0 && HasMsdmSignature(data, (int)tableStart);

            return new MsdmKeyHit
            {
                KeyOffset = keyStart,
                Key = key,
                HasMsdmHeader = hasMsdmHeader,
                MsdmTableOffset = hasMsdmHeader ? tableStart : -1
            };
        }

        // Fallback: scan for MSDM signature directly
        for (int i = 0; i <= data.Length - MsdmTotalSize; i++)
        {
            if (!HasMsdmSignature(data, i))
                continue;

            long keyStart = i + MsdmHeaderSize + LicensingStructureSize;
            if (keyStart + KeyLength > data.Length)
                continue;
            if (!IsValidKeyBytes(data, (int)keyStart))
                continue;

            string key = Encoding.ASCII.GetString(data, (int)keyStart, KeyLength);
            return new MsdmKeyHit
            {
                KeyOffset = keyStart,
                Key = key,
                HasMsdmHeader = true,
                MsdmTableOffset = i
            };
        }

        return null;
    }

    /// <summary>
    /// Patch the Windows key in the BIOS data (in-place).
    /// Updates the ACPI table checksum if a full MSDM header is present.
    /// </summary>
    /// <returns>True on success, false if validation fails.</returns>
    public static bool PatchKey(byte[] data, MsdmKeyHit hit, string newKey)
    {
        if (!IsValidKeyFormat(newKey))
            return false;

        byte[] newKeyBytes = Encoding.ASCII.GetBytes(newKey.ToUpperInvariant());
        if (newKeyBytes.Length != KeyLength)
            return false;

        // Write the new key
        for (int i = 0; i < KeyLength; i++)
            data[hit.KeyOffset + i] = newKeyBytes[i];

        // Update ACPI checksum if we have the full MSDM header
        if (hit.HasMsdmHeader && hit.MsdmTableOffset >= 0)
        {
            uint tableLen = BitConverter.ToUInt32(data, (int)hit.MsdmTableOffset + 4);
            if (tableLen == MsdmTotalSize && hit.MsdmTableOffset + tableLen <= data.Length)
            {
                // Recalculate: set checksum byte to 0 first, then compute
                data[hit.MsdmTableOffset + 9] = 0x00;
                byte sum = 0;
                for (int i = 0; i < MsdmTotalSize; i++)
                    sum += data[hit.MsdmTableOffset + i];
                // Checksum value must make total sum = 0 mod 256
                data[hit.MsdmTableOffset + 9] = (byte)(0x100 - sum);
            }
        }

        return true;
    }

    /// <summary>
    /// Validate that a string is in Windows product key format: XXXXX-XXXXX-XXXXX-XXXXX-XXXXX
    /// </summary>
    public static bool IsValidKeyFormat(string key)
    {
        if (string.IsNullOrEmpty(key)) return false;
        key = key.Trim().ToUpperInvariant();
        if (key.Length != KeyLength) return false;

        // Check 5 groups of 5 chars separated by '-'
        for (int g = 0; g < 5; g++)
        {
            for (int c = 0; c < 5; c++)
            {
                char ch = key[g * 6 + c];
                if (!char.IsLetterOrDigit(ch)) return false;
            }
            if (g < 4 && key[g * 6 + 5] != '-') return false;
        }

        return true;
    }

    // ── Private helpers ────────────────────────────────────────────────

    private static bool MatchesLicensingStructure(byte[] data, int offset)
    {
        if (offset + LicensingStructureSize > data.Length) return false;
        for (int i = 0; i < LicensingStructureSize; i++)
            if (data[offset + i] != LicensingStructure[i]) return false;
        return true;
    }

    private static bool HasMsdmSignature(byte[] data, int offset)
    {
        if (offset + 4 > data.Length) return false;
        return data[offset] == 'M' && data[offset + 1] == 'S' &&
               data[offset + 2] == 'D' && data[offset + 3] == 'M';
    }

    private static bool IsValidKeyBytes(byte[] data, int offset)
    {
        if (offset + KeyLength > data.Length) return false;
        for (int g = 0; g < 5; g++)
        {
            int groupStart = offset + g * 6;
            for (int c = 0; c < 5; c++)
                if (!ValidKeyChars.Contains(data[groupStart + c])) return false;
            if (g < 4 && data[groupStart + 5] != (byte)'-') return false;
        }
        return true;
    }
}
