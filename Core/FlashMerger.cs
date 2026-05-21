using System.Text;

namespace DellBiosTool.Core;

public class RegionMergeResult
{
    public byte[] Data { get; init; } = Array.Empty<byte>();
    public string Log  { get; init; } = string.Empty;
    public int RegionsCopied { get; init; }
    public int RegionsSkipped { get; init; }
}

/// <summary>
/// Copies selected regions from a source SPI flash image into a copy of a base SPI flash image.
/// Both images must contain valid Intel Flash Descriptors.
/// Regions are located via each image's own IFD — so offsets may differ between images
/// (though they are almost always identical for the same platform).
/// </summary>
public static class FlashMerger
{
    /// <param name="baseData">The base SPI image (typically your own chip dump).</param>
    /// <param name="sourceData">The source SPI image to copy regions from.</param>
    /// <param name="regionIndexes">Which region indices (0=FD, 1=BIOS, 2=ME, 3=GbE, 4=PDR) to replace.</param>
    public static RegionMergeResult MergeRegions(
        byte[] baseData,
        byte[] sourceData,
        IEnumerable<int> regionIndexes)
    {
        if (!IntelFlashDescriptor.IsValid(baseData))
            throw new InvalidOperationException("Base image has no valid Intel Flash Descriptor.");
        if (!IntelFlashDescriptor.IsValid(sourceData))
            throw new InvalidOperationException("Source image has no valid Intel Flash Descriptor.");

        var baseRegions   = IntelFlashDescriptor.ParseRegions(baseData)
                                                .ToDictionary(r => r.Index);
        var sourceRegions = IntelFlashDescriptor.ParseRegions(sourceData)
                                                .ToDictionary(r => r.Index);

        byte[] result = (byte[])baseData.Clone();
        var log   = new StringBuilder();
        int copied  = 0;
        int skipped = 0;

        foreach (int idx in regionIndexes)
        {
            if (!baseRegions.TryGetValue(idx, out var baseReg) || !baseReg.IsEnabled)
            {
                log.AppendLine($"  SKIP region {idx}: not present/enabled in base.");
                skipped++;
                continue;
            }
            if (!sourceRegions.TryGetValue(idx, out var srcReg) || !srcReg.IsEnabled)
            {
                log.AppendLine($"  SKIP {baseReg.Name}: not present/enabled in source.");
                skipped++;
                continue;
            }
            if (baseReg.Size != srcReg.Size)
            {
                log.AppendLine($"  SKIP {baseReg.Name}: size mismatch " +
                               $"(base {baseReg.Size:N0} B vs source {srcReg.Size:N0} B).");
                skipped++;
                continue;
            }
            if (srcReg.Base + srcReg.Size > sourceData.Length)
            {
                log.AppendLine($"  SKIP {baseReg.Name}: source region extends past end of source file.");
                skipped++;
                continue;
            }
            if (baseReg.Base + baseReg.Size > result.Length)
            {
                log.AppendLine($"  SKIP {baseReg.Name}: base region extends past end of base file.");
                skipped++;
                continue;
            }

            Array.Copy(sourceData, srcReg.Base, result, baseReg.Base, srcReg.Size);
            log.AppendLine($"  OK   {baseReg.Name}: " +
                           $"src 0x{srcReg.Base:X7}–0x{srcReg.Limit:X7} → " +
                           $"base 0x{baseReg.Base:X7} ({baseReg.SizeText})");
            copied++;
        }

        return new RegionMergeResult
        {
            Data           = result,
            Log            = log.ToString(),
            RegionsCopied  = copied,
            RegionsSkipped = skipped
        };
    }
}
