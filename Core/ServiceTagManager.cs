using System.Text;

namespace DellBiosTool.Core;

public class ServiceTagHit
{
    public long Offset { get; set; }
    public string Context { get; set; } = string.Empty;
    public bool Selected { get; set; } = true;
}

public static class ServiceTagManager
{
    /// <summary>
    /// Find all ASCII occurrences of the service tag in the BIN.
    /// </summary>
    public static List<ServiceTagHit> FindAll(byte[] data, string serviceTag)
    {
        var results = new List<ServiceTagHit>();
        if (string.IsNullOrEmpty(serviceTag) || data == null || data.Length == 0)
            return results;

        byte[] pattern = Encoding.ASCII.GetBytes(serviceTag);

        for (long i = 0; i <= data.Length - pattern.Length; i++)
        {
            bool match = true;
            for (int j = 0; j < pattern.Length; j++)
            {
                if (data[i + j] != pattern[j]) { match = false; break; }
            }
            if (!match) continue;

            int ctxStart = (int)Math.Max(0, i - 8);
            int ctxEnd = (int)Math.Min(data.Length - 1, i + pattern.Length + 7);
            var ctx = BuildContext(data, ctxStart, i, i + pattern.Length - 1, ctxEnd);

            results.Add(new ServiceTagHit { Offset = i, Context = ctx });
        }

        return results;
    }

    /// <summary>
    /// Patch all selected occurrences in the BIN data (in-place).
    /// New tag is padded with 0x00 if shorter than old tag.
    /// </summary>
    public static int PatchAll(byte[] data, string oldTag, string newTag, IEnumerable<ServiceTagHit> hits)
    {
        byte[] oldBytes = Encoding.ASCII.GetBytes(oldTag);
        byte[] newBytes = Encoding.ASCII.GetBytes(newTag);
        int count = 0;

        foreach (var hit in hits.Where(h => h.Selected))
        {
            long offset = hit.Offset;
            // Verify the old tag is still at this offset
            bool valid = true;
            for (int j = 0; j < oldBytes.Length; j++)
                if (data[offset + j] != oldBytes[j]) { valid = false; break; }
            if (!valid) continue;

            // Write new tag
            for (int j = 0; j < oldBytes.Length; j++)
                data[offset + j] = j < newBytes.Length ? newBytes[j] : (byte)0x00;

            count++;
        }

        return count;
    }

    /// <summary>
    /// Convert service tag (base-36) to express service code (decimal string).
    /// Service tags are uppercase alphanumeric base-36.
    /// </summary>
    public static string ServiceTagToExpressCode(string serviceTag)
    {
        if (string.IsNullOrWhiteSpace(serviceTag)) return string.Empty;
        try
        {
            ulong value = 0;
            foreach (char c in serviceTag.ToUpperInvariant())
            {
                int digit;
                if (c >= '0' && c <= '9') digit = c - '0';
                else if (c >= 'A' && c <= 'Z') digit = c - 'A' + 10;
                else return string.Empty; // invalid char
                checked { value = value * 36 + (ulong)digit; }
            }
            return value.ToString();
        }
        catch (OverflowException)
        {
            return string.Empty;
        }
    }

    /// <summary>
    /// Convert express service code (decimal) back to service tag (base-36).
    /// </summary>
    public static string ExpressCodeToServiceTag(string expressCode)
    {
        if (!ulong.TryParse(expressCode, out ulong value)) return string.Empty;
        if (value == 0) return "0";

        const string chars = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ";
        var sb = new StringBuilder();
        while (value > 0)
        {
            sb.Insert(0, chars[(int)(value % 36)]);
            value /= 36;
        }
        return sb.ToString();
    }

    private static string BuildContext(byte[] data, int ctxStart, long tagStart, long tagEnd, int ctxEnd)
    {
        var sb = new StringBuilder();
        for (int i = ctxStart; i <= ctxEnd; i++)
        {
            if (i == tagStart) sb.Append('[');
            if (data[i] >= 0x20 && data[i] <= 0x7E)
                sb.Append((char)data[i]);
            else
                sb.Append($"\\x{data[i]:X2}");
            if (i == tagEnd) sb.Append(']');
        }
        return sb.ToString();
    }
}
