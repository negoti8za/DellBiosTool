namespace DellBiosTool.Core;

/// <summary>
/// One region entry from the Intel Flash Descriptor (IFD).
/// </summary>
public record FlashRegionInfo(int Index, string Name, long Base, long Limit, bool IsEnabled)
{
    /// <summary>Size in bytes (0 if disabled).</summary>
    public long Size => IsEnabled ? Limit - Base + 1 : 0;

    public string RangeText => IsEnabled
        ? $"0x{Base:X7}–0x{Limit:X7}"
        : "(disabled)";

    public string SizeText => IsEnabled
        ? Size >= 1024 * 1024 ? $"{Size / (1024.0 * 1024):F2} MB"
                               : $"{Size / 1024.0:F1} KB"
        : "—";
}

/// <summary>
/// Parses the Intel Flash Descriptor (IFD) from a raw SPI flash image.
/// Supports platforms from Sandy Bridge through Alder Lake (Coffee Lake OptiPlex 7060 included).
/// </summary>
public static class IntelFlashDescriptor
{
    // The 4-byte signature at offset 0x10 in the flash image: 0x0FF0A55A (LE = bytes 5A A5 F0 0F)
    private const uint FdSignature = 0x0FF0A55A;
    private const int SignatureOffset = 0x10;
    private const int FlMap0Offset   = 0x14;

    private static readonly string[] RegionNames =
    {
        "Flash Descriptor", "BIOS", "Intel ME", "GbE/LAN",
        "PDR", "Region 5", "Region 6", "Region 7", "Region 8", "Region 9"
    };

    /// <summary>Returns true if the byte array starts with a valid Intel Flash Descriptor.</summary>
    public static bool IsValid(byte[] data)
        => data != null && data.Length >= 0x60
           && BitConverter.ToUInt32(data, SignatureOffset) == FdSignature;

    /// <summary>
    /// Parse all flash regions from the image.
    /// Always returns 5 entries (indices 0-4); additional entries added only if enabled.
    /// </summary>
    public static List<FlashRegionInfo> ParseRegions(byte[] data)
    {
        var regions = new List<FlashRegionInfo>();
        if (!IsValid(data)) return regions;

        // FLMAP0[23:16] = FRBA (Flash Region Base Address, in units of 16 bytes)
        uint flmap0 = BitConverter.ToUInt32(data, FlMap0Offset);
        int frba = (int)((flmap0 >> 16) & 0xFF) * 16;

        // Always parse at least 5 regions (FD, BIOS, ME, GbE, PDR)
        int maxRegions = 5;
        // Optionally check how many non-disabled entries follow index 4
        for (int i = 5; i < 10; i++)
        {
            int off = frba + i * 4;
            if (off + 4 > data.Length) break;
            uint flreg = BitConverter.ToUInt32(data, off);
            long b = (flreg & 0x7FFFL) << 12;
            long l = ((flreg >> 16) & 0x7FFFL) << 12 | 0xFFF;
            if (b <= l) maxRegions = i + 1; // at least one enabled extra region
        }

        for (int i = 0; i < maxRegions; i++)
        {
            int off = frba + i * 4;
            if (off + 4 > data.Length) break;

            uint flreg    = BitConverter.ToUInt32(data, off);
            long baseAddr = (flreg & 0x7FFFL) << 12;
            long limAddr  = ((flreg >> 16) & 0x7FFFL) << 12 | 0xFFF;
            bool enabled  = baseAddr <= limAddr;

            string name = i < RegionNames.Length ? RegionNames[i] : $"Region {i}";
            regions.Add(new FlashRegionInfo(i, name, baseAddr, limAddr, enabled));
        }

        return regions;
    }
}
