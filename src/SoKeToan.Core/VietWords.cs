namespace SoKeToan.Core;

/// <summary>Spells money amounts in Vietnamese, as required on vouchers.</summary>
public static class VietWords
{
    static readonly string[] D = ["không", "một", "hai", "ba", "bốn", "năm", "sáu", "bảy", "tám", "chín"];

    public static string Money(long n)
    {
        if (n == 0) return "Không đồng";
        var s = (n < 0 ? "âm " : "") + Number(Math.Abs(n)) + " đồng";
        return char.ToUpper(s[0]) + s[1..];
    }

    static string Number(long n)
    {
        if (n >= 1_000_000_000)
        {
            long hi = n / 1_000_000_000, lo = n % 1_000_000_000;
            return Number(hi) + " tỷ" + (lo > 0 ? " " + Below(lo, true) : "");
        }
        return Below(n, false);
    }

    static string Below(long n, bool full)
    {
        var parts = new List<string>();
        foreach (var (unit, name) in new[] { (1_000_000L, " triệu"), (1000L, " nghìn"), (1L, "") })
        {
            int g = (int)(n / unit % 1000);
            if (g > 0) parts.Add(Three(g, full || parts.Count > 0) + name);
        }
        return string.Join(" ", parts);
    }

    static string Three(int n, bool full)
    {
        int h = n / 100, t = n / 10 % 10, u = n % 10;
        var w = new List<string>();
        if (h > 0 || full) w.Add(D[h] + " trăm");
        if (t == 0 && u > 0 && w.Count > 0) w.Add("lẻ");
        if (t == 1) w.Add("mười");
        if (t > 1) w.Add(D[t] + " mươi");
        if (u > 0)
            w.Add(u == 1 && t > 1 ? "mốt" : u == 5 && t > 0 ? "lăm" : D[u]);
        return string.Join(" ", w);
    }
}
