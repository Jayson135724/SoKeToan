using System.Globalization;

namespace SoKeToan.Core;

/// <summary>
/// Units a product is traded in. The product keeps one stock unit (for rice: kg); others are written
/// as "Tấn=1000; Bao=50", meaning one Tấn is 1000 kg.
/// </summary>
public static class Units
{
    /// <summary>Stock is kept in thousandths of the stock unit as whole numbers, so grams never get lost to rounding.</summary>
    public const long Scale = 1000;

    public static List<(string name, decimal factor)> Parse(Product p)
    {
        var list = new List<(string, decimal)> { (p.Unit.Trim(), 1) };
        foreach (var part in p.Conversions.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int eq = part.IndexOf('=');
            if (eq <= 0 || !Formula.TryEval(part[(eq + 1)..], false, out var f) || f <= 0)
                throw new UserError($"Quy đổi \"{part}\" của {p.Name} chưa đúng. Ví dụ đúng: Tấn=1000; Bao=50");
            var name = part[..eq].Trim();
            if (list.Any(x => Same(x.Item1, name))) throw new UserError($"Đơn vị \"{name}\" của {p.Name} bị lặp.");
            list.Add((name, f));
        }
        return list;
    }

    public static bool Same(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.CurrentCultureIgnoreCase);

    public static decimal? Factor(Product p, string unit)
    {
        foreach (var (n, f) in Parse(p)) if (Same(n, unit)) return f;
        return null;
    }

    public static long ToStock(Product p, string unit, decimal qty)
    {
        var f = Factor(p, unit) ?? throw new UserError($"{p.Name}: đơn vị \"{unit}\" chưa có quy đổi ra {p.Unit}. Bổ sung trong Danh mục, cột Quy đổi.");
        var v = qty * f * Scale;
        if (Math.Abs(v) > 1_000_000_000_000_000m) throw new UserError($"{p.Name}: số lượng quá lớn.");
        return (long)Math.Round(v, 0, MidpointRounding.AwayFromZero);
    }

    /// <summary>"25.500 kg (25,5 Tấn)": both readings side by side, so a misplaced decimal mark is easy to see.</summary>
    public static string Text(Product p, long stock)
    {
        decimal q = (decimal)stock / Scale; var c = CultureInfo.GetCultureInfo("vi-VN");
        var s = $"{q.ToString("#,##0.###", c)} {p.Unit}";
        var big = Parse(p).Skip(1).Where(u => u.factor <= Math.Abs(q)).OrderByDescending(u => u.factor).FirstOrDefault();
        return big.factor > 0 ? $"{s} ({(q / big.factor).ToString("#,##0.###", c)} {big.name})" : s;
    }
}
