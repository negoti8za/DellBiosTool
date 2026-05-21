using System.IO.Compression;

namespace DellBiosTool.Core;

public static class DellExeExtractor
{
    // Known zlib second-byte magic values
    private static readonly byte[] ZlibSecondBytes = { 0x01, 0x5E, 0x9C, 0xDA };

    public static byte[]? ExtractBios(string exePath, Action<string>? log = null)
    {
        log?.Invoke($"Loading EXE: {Path.GetFileName(exePath)}");
        byte[] data = File.ReadAllBytes(exePath);
        log?.Invoke($"EXE size: {data.Length:N0} bytes ({data.Length / (1024.0 * 1024.0):F2} MB)");

        long overlayStart = FindPeOverlayStart(data, log);
        if (overlayStart < 0)
        {
            log?.Invoke("ERROR: Could not find PE overlay. File may not be a valid PE executable.");
            return null;
        }
        log?.Invoke($"PE overlay starts at 0x{overlayStart:X} ({data.Length - overlayStart:N0} bytes)");

        // Strategy 1: Scan for zlib magic in first 64KB of overlay
        var candidates = FindZlibCandidates(data, overlayStart, log);

        foreach (long offset in candidates)
        {
            log?.Invoke($"Trying zlib decompression at 0x{offset:X}...");
            byte[]? result = TryZlibDecompress(data, offset);
            if (result != null)
            {
                log?.Invoke($"Decompressed {result.Length:N0} bytes ({result.Length / (1024.0 * 1024.0):F2} MB)");
                if (IsValidBios(result, log))
                {
                    log?.Invoke("Valid BIOS image detected.");
                    return result;
                }
                log?.Invoke("Decompressed data does not look like a BIOS image, continuing...");
            }
        }

        // Strategy 2: Try gzip
        candidates = FindGzipCandidates(data, overlayStart);
        foreach (long offset in candidates)
        {
            log?.Invoke($"Trying gzip decompression at 0x{offset:X}...");
            byte[]? result = TryGzipDecompress(data, offset);
            if (result != null && IsValidBios(result, null))
            {
                log?.Invoke($"Valid BIOS via gzip: {result.Length:N0} bytes");
                return result;
            }
        }

        // Strategy 3: Raw overlay might be the BIOS (no compression)
        log?.Invoke("Trying raw overlay as BIOS...");
        byte[] overlay = data[(int)overlayStart..];
        if (IsValidBios(overlay, null))
        {
            log?.Invoke("Raw overlay is a valid BIOS image.");
            return overlay;
        }

        // Strategy 4: Try skipping various header sizes and treating rest as zlib
        foreach (int skip in new[] { 0, 4, 8, 12, 16, 20, 24, 28, 32 })
        {
            long testOffset = overlayStart + skip;
            if (testOffset >= data.Length - 2) continue;
            if (data[testOffset] == 0x78 && ZlibSecondBytes.Contains(data[testOffset + 1]))
            {
                log?.Invoke($"Trying zlib at overlay+{skip} (0x{testOffset:X})...");
                byte[]? result = TryZlibDecompress(data, testOffset);
                if (result != null && IsValidBios(result, null))
                {
                    log?.Invoke($"Valid BIOS found at overlay+{skip}.");
                    return result;
                }
            }
        }

        log?.Invoke("ERROR: Could not extract BIOS image from EXE.");
        return null;
    }

    private static long FindPeOverlayStart(byte[] data, Action<string>? log)
    {
        if (data.Length < 0x40) return -1;
        if (data[0] != 'M' || data[1] != 'Z') return -1;

        int peOffset = BitConverter.ToInt32(data, 0x3C);
        if (peOffset + 4 > data.Length) return -1;
        if (data[peOffset] != 'P' || data[peOffset + 1] != 'E') return -1;

        int numSections = BitConverter.ToUInt16(data, peOffset + 6);
        int optHeaderSize = BitConverter.ToUInt16(data, peOffset + 20);
        int sectionTableOffset = peOffset + 24 + optHeaderSize;

        log?.Invoke($"PE header at 0x{peOffset:X}, {numSections} sections, opt header {optHeaderSize} bytes");

        long maxEnd = 0;
        for (int s = 0; s < numSections; s++)
        {
            int sOff = sectionTableOffset + (s * 40);
            if (sOff + 24 > data.Length) break;
            uint rawOffset = BitConverter.ToUInt32(data, sOff + 20);
            uint rawSize = BitConverter.ToUInt32(data, sOff + 16);
            long end = (long)rawOffset + rawSize;
            if (end > maxEnd) maxEnd = end;
        }

        // Align to 512-byte boundary
        if (maxEnd % 512 != 0)
            maxEnd = ((maxEnd + 511) / 512) * 512;

        return maxEnd < data.Length ? maxEnd : -1;
    }

    private static List<long> FindZlibCandidates(byte[] data, long overlayStart, Action<string>? log)
    {
        var results = new List<long>();
        // Scan the ENTIRE overlay (not just first 64KB) — main PFS stream can be far into the overlay
        long scanEnd = data.Length - 2;
        for (long i = overlayStart; i < scanEnd; i++)
        {
            if (data[i] == 0x78 && ZlibSecondBytes.Contains(data[i + 1]))
                results.Add(i);
        }
        if (results.Count > 0)
            log?.Invoke($"Found {results.Count} zlib candidate(s) in overlay (showing first 5): {string.Join(", ", results.Take(5).Select(x => $"0x{x:X}"))}");
        return results;
    }

    private static List<long> FindGzipCandidates(byte[] data, long overlayStart)
    {
        var results = new List<long>();
        // Scan the full overlay for gzip candidates
        long scanEnd = data.Length - 2;
        for (long i = overlayStart; i < scanEnd; i++)
        {
            if (data[i] == 0x1F && data[i + 1] == 0x8B)
                results.Add(i);
        }
        return results;
    }

    private static byte[]? TryZlibDecompress(byte[] data, long offset)
    {
        try
        {
            using var ms = new MemoryStream(data, (int)offset, (int)(data.Length - offset));
            using var zlib = new ZLibStream(ms, CompressionMode.Decompress);
            using var output = new MemoryStream();
            zlib.CopyTo(output);
            byte[] result = output.ToArray();
            return result.Length > 0 ? result : null;
        }
        catch { return null; }
    }

    private static byte[]? TryGzipDecompress(byte[] data, long offset)
    {
        try
        {
            using var ms = new MemoryStream(data, (int)offset, (int)(data.Length - offset));
            using var gz = new GZipStream(ms, CompressionMode.Decompress);
            using var output = new MemoryStream();
            gz.CopyTo(output);
            byte[] result = output.ToArray();
            return result.Length > 0 ? result : null;
        }
        catch { return null; }
    }

    private static bool IsValidBios(byte[] data, Action<string>? log)
    {
        if (data.Length < 0x100000)
        {
            log?.Invoke($"  Too small ({data.Length} bytes), skipping");
            return false;
        }

        // Check Intel Flash Descriptor signature at offset 0x10
        if (data.Length >= 0x14 &&
            data[0x10] == 0x5A && data[0x11] == 0xA5 &&
            data[0x12] == 0xF0 && data[0x13] == 0x0F)
        {
            log?.Invoke("  Found Intel Flash Descriptor signature");
            return true;
        }

        // Scan first 8MB for _FVH firmware volume signature
        int scanLimit = Math.Min(data.Length, 8 * 1024 * 1024);
        for (int i = 0x28; i < scanLimit - 4; i += 4)
        {
            if (data[i] == 0x5F && data[i + 1] == 0x46 &&
                data[i + 2] == 0x56 && data[i + 3] == 0x48)
            {
                log?.Invoke($"  Found _FVH firmware volume signature at 0x{i:X}");
                return true;
            }
        }

        // Check for $IBIOSI$ Dell header
        byte[] ibiosi = "$IBIOSI$"u8.ToArray();
        for (int i = 0; i < Math.Min(data.Length - 8, 65536); i++)
        {
            bool m = true;
            for (int j = 0; j < ibiosi.Length; j++)
                if (data[i + j] != ibiosi[j]) { m = false; break; }
            if (m)
            {
                log?.Invoke($"  Found $IBIOSI$ signature at 0x{i:X}");
                return true;
            }
        }

        // Check for Dell PFS firmware update container — must be >= 4MB to be the main package
        // (small PFS catalog files are ~1MB and should be skipped)
        if (data.Length >= 8 &&
            data[0] == 0x50 && data[1] == 0x46 && data[2] == 0x53 && data[3] == 0x2E &&
            data[4] == 0x48 && data[5] == 0x44 && data[6] == 0x52 && data[7] == 0x2E)
        {
            if (data.Length >= 4 * 1024 * 1024)
            {
                log?.Invoke($"  Found Dell PFS firmware container (PFS.HDR.) — {data.Length / (1024.0 * 1024.0):F2} MB");
                return true;
            }
            else
            {
                log?.Invoke($"  PFS.HDR. container too small ({data.Length:N0} bytes), skipping");
                return false;
            }
        }

        log?.Invoke($"  No BIOS signatures found (size: {data.Length:N0})");
        return false;
    }
}
