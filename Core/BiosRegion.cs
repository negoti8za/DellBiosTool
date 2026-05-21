namespace DellBiosTool.Core;

public enum RegionType
{
    Unknown,
    FlashDescriptor,
    MeRegion,
    BiosRegion,
    GbeRegion,
    PdrRegion,
    FirmwareVolume,
    NvramStore,
    Raw
}

public class BiosRegion
{
    public string Name { get; set; } = string.Empty;
    public RegionType Type { get; set; }
    public long Offset { get; set; }
    public long Size { get; set; }
    public string Info { get; set; } = string.Empty;
    public List<BiosRegion> Children { get; } = new();

    public string OffsetHex => $"0x{Offset:X8}";
    public string SizeHex => $"0x{Size:X8}";
    public string SizeStr => Size >= 1024 * 1024
        ? $"{Size / (1024 * 1024)} MB"
        : Size >= 1024 ? $"{Size / 1024} KB" : $"{Size} B";

    public override string ToString() => Name;
}
