namespace DellBiosTool.Core;

public static class BiosParser
{
    // Known UEFI Firmware Volume GUIDs
    private static readonly Dictionary<string, string> KnownFvGuids = new(StringComparer.OrdinalIgnoreCase)
    {
        { "7a9354d9-0468-444a-81ce-0bf617d890df", "FV_BB (Pre-EFI Init)" },
        { "fff12b8d-7696-4c8b-a985-2747075b4f50", "FV_MAIN (NVRAM)" },
        { "8c8ce578-8a3d-4f1c-9935-896185c32dd3", "FV_MAIN (EFI)" },
        { "5e0e9358-46b6-4ae2-8218-4ab8b9bbdcec", "FV (DXE)" },
        { "eb522d04-21f0-4b3f-9e1c-5ace01fa8e87", "FV (SEC)" },
        { "04adeead-61ff-4d31-b6ba-64f8bf901f5a", "FV (BDS)" },
    };

    public static List<BiosRegion> Parse(byte[] data)
    {
        var regions = new List<BiosRegion>();

        if (data.Length < 0x20)
        {
            regions.Add(new BiosRegion { Name = "Raw Data", Type = RegionType.Raw, Offset = 0, Size = data.Length });
            return regions;
        }

        // Check for Intel Flash Descriptor (signature at offset 0x10)
        bool hasDescriptor = data.Length >= 0x14 &&
            data[0x10] == 0x5A && data[0x11] == 0xA5 &&
            data[0x12] == 0xF0 && data[0x13] == 0x0F;

        if (hasDescriptor)
        {
            ParseWithFlashDescriptor(data, regions);
        }
        else
        {
            // No flash descriptor - just scan for firmware volumes
            var root = new BiosRegion
            {
                Name = $"BIOS Image ({data.Length / (1024 * 1024)} MB)",
                Type = RegionType.BiosRegion,
                Offset = 0,
                Size = data.Length
            };
            ScanFirmwareVolumes(data, 0, data.Length, root.Children);
            regions.Add(root);
        }

        return regions;
    }

    private static void ParseWithFlashDescriptor(byte[] data, List<BiosRegion> regions)
    {
        // Flash descriptor is at offset 0, 4KB
        regions.Add(new BiosRegion
        {
            Name = "Flash Descriptor",
            Type = RegionType.FlashDescriptor,
            Offset = 0,
            Size = 0x1000,
            Info = "Intel Flash Descriptor region"
        });

        // FLMAP0 is at offset 0x14 in the flash descriptor
        if (data.Length < 0x18) return;
        uint flmap0 = BitConverter.ToUInt32(data, 0x14);
        uint frba = ((flmap0 >> 12) & 0xFF) << 4; // Flash Region Base Address

        // Parse each region entry (each is 4 bytes in the FRBA table)
        TryParseRegion(data, regions, frba + 0x04, 1, "Broadcast BIOS Region", RegionType.BiosRegion);
        TryParseRegion(data, regions, frba + 0x08, 2, "ME Region", RegionType.MeRegion);
        TryParseRegion(data, regions, frba + 0x0C, 3, "GbE Region", RegionType.GbeRegion);
        TryParseRegion(data, regions, frba + 0x10, 4, "PDR Region", RegionType.PdrRegion);

        // If we got no BIOS region from descriptor, try BIOS starting after descriptor
        if (!regions.Any(r => r.Type == RegionType.BiosRegion))
        {
            var bios = new BiosRegion
            {
                Name = "BIOS Region",
                Type = RegionType.BiosRegion,
                Offset = 0x1000,
                Size = data.Length - 0x1000
            };
            ScanFirmwareVolumes(data, 0x1000, data.Length - 0x1000, bios.Children);
            regions.Add(bios);
        }
        else
        {
            // Scan each BIOS region for firmware volumes
            foreach (var region in regions.Where(r => r.Type == RegionType.BiosRegion))
                ScanFirmwareVolumes(data, region.Offset, region.Size, region.Children);
        }
    }

    private static void TryParseRegion(byte[] data, List<BiosRegion> regions, uint tableOffset, int regionIdx, string name, RegionType type)
    {
        if (tableOffset + 4 > data.Length) return;
        uint regReg = BitConverter.ToUInt32(data, (int)tableOffset);
        uint limit = (regReg >> 16) & 0x7FFF;
        uint baseAddr = regReg & 0x7FFF;
        if (limit == 0 && baseAddr == 0) return; // region not present
        if (limit < baseAddr) return;

        long offset = (long)baseAddr << 12;
        long size = ((long)(limit - baseAddr) + 1) << 12;

        // Clamp to file size
        if (offset >= data.Length) return;
        if (offset + size > data.Length) size = data.Length - offset;

        regions.Add(new BiosRegion { Name = name, Type = type, Offset = offset, Size = size });
    }

    private static void ScanFirmwareVolumes(byte[] data, long start, long length, List<BiosRegion> into)
    {
        long end = Math.Min(start + length, data.Length);
        long i = start;

        while (i < end - 4)
        {
            // _FVH signature is at offset 0x28 from FV start
            if (i + 4 <= data.Length &&
                data[i] == 0x5F && data[i + 1] == 0x46 &&
                data[i + 2] == 0x56 && data[i + 3] == 0x48)
            {
                // We found "_FVH" but it's at offset 0x28 from FV start
                long fvStart = i - 0x28;
                if (fvStart < start) { i += 4; continue; }
                if (fvStart + 0x48 > data.Length) { i += 4; continue; }

                long fvLength;
                try
                {
                    fvLength = (long)BitConverter.ToUInt64(data, (int)(fvStart + 0x20));
                }
                catch { i += 4; continue; }

                if (fvLength < 0x48 || fvLength > length + 0x100 || fvStart + fvLength > data.Length)
                { i += 4; continue; }

                // Read FileSystem GUID (at fvStart + 0x10)
                byte[] guidBytes = new byte[16];
                Array.Copy(data, (int)(fvStart + 0x10), guidBytes, 0, 16);
                string guidStr = BytesToGuid(guidBytes);
                KnownFvGuids.TryGetValue(guidStr, out string? knownName);

                bool isNvram = IsNvramGuid(guidStr) || IsNvramByContent(data, fvStart, fvLength);

                var fv = new BiosRegion
                {
                    Name = knownName ?? (isNvram ? "NVRAM Store" : $"Firmware Volume"),
                    Type = isNvram ? RegionType.NvramStore : RegionType.FirmwareVolume,
                    Offset = fvStart,
                    Size = fvLength,
                    Info = $"GUID: {guidStr}"
                };

                into.Add(fv);
                i = fvStart + fvLength; // Advance past this FV
                continue;
            }

            i += 4;
        }

        // If no FVs found, add a raw region placeholder
        if (into.Count == 0 && length > 0)
        {
            into.Add(new BiosRegion
            {
                Name = "Firmware Data",
                Type = RegionType.Raw,
                Offset = start,
                Size = length,
                Info = "No parseable firmware volume headers found"
            });
        }
    }

    private static bool IsNvramGuid(string guid)
    {
        // FFF12B8D-... is common Dell/Phoenix NVRAM volume GUID
        return guid.StartsWith("fff12b8d", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsNvramByContent(byte[] data, long offset, long size)
    {
        // NVRAM volumes often start with "NVRAM" or have specific markers
        long checkEnd = Math.Min(offset + 0x100, offset + size);
        for (long i = offset; i < checkEnd - 4; i++)
        {
            if (data[i] == 0x4E && data[i + 1] == 0x56 &&
                data[i + 2] == 0x52 && data[i + 3] == 0x41 && i + 4 < data.Length && data[i + 4] == 0x4D)
                return true; // "NVRAM"
        }
        return false;
    }

    private static string BytesToGuid(byte[] b)
    {
        // GUID bytes in little-endian mixed format
        if (b.Length < 16) return "unknown";
        return $"{b[3]:x2}{b[2]:x2}{b[1]:x2}{b[0]:x2}-" +
               $"{b[5]:x2}{b[4]:x2}-" +
               $"{b[7]:x2}{b[6]:x2}-" +
               $"{b[8]:x2}{b[9]:x2}-" +
               $"{b[10]:x2}{b[11]:x2}{b[12]:x2}{b[13]:x2}{b[14]:x2}{b[15]:x2}";
    }
}
