using System.Globalization;

namespace SoKeToan.Core;

/// <summary>An error whose message is written for the person using the app.</summary>
public class UserError(string message) : Exception(message);

/// <summary>
/// Evaluates what people type into number cells: plain numbers in Vietnamese or English
/// style, and Excel-style formulas such as "=1.500.000*12+10%*200.000" or "=SUM(1;2;3)".
/// </summary>
public static class Formula
{
    /// <param name="whole">True for money: "1,500" then means 1500, not 1.5.</param>
    public static bool TryEval(string? text, bool whole, out decimal value)
    {
        value = 0;
        text = text?.Replace("₫", "").Trim() ?? "";
        if (text.Length == 0) return true;
        if (text[0] == '=') text = text[1..];
        try
        {
            var p = new Parser(text, whole);
            value = p.Parse();
            return Math.Abs(value) <= MaxMoney;
        }
        catch (Exception e) when (e is FormatException or OverflowException or DivideByZeroException)
        {
            return false;
        }
    }

    /// <summary>A million billion đồng: larger than any real entry, small enough that sums cannot overflow.</summary>
    const decimal MaxMoney = 1_000_000_000_000_000m;

    public static long RoundMoney(decimal v) => Math.Abs(v) <= MaxMoney
        ? (long)Math.Round(v, 0, MidpointRounding.AwayFromZero) : throw new UserError("Số tiền quá lớn. Vui lòng kiểm tra lại số lượng và đơn giá.");

    /// <summary>Reads one number. Dots and commas may be thousands or decimal marks.</summary>
    public static decimal ParseNumber(string s, bool whole)
    {
        s = s.Replace("\u00a0", "");
        int dots = s.Count(c => c == '.'), commas = s.Count(c => c == ',');
        if (dots > 0 && commas > 0)
        {
            char dec = s.LastIndexOf('.') > s.LastIndexOf(',') ? '.' : ',';
            char tho = dec == '.' ? ',' : '.';
            int decPos = s.LastIndexOf(dec);
            if (s.Count(c => c == dec) > 1 || !Grouped(s[..decPos], tho)) throw new FormatException();
            s = s.Replace(tho.ToString(), "").Replace(dec, '.');
        }
        else if (dots > 0)
        {
            if (Grouped(s, '.')) s = s.Replace(".", "");
            else if (dots > 1) throw new FormatException();
        }
        else if (commas > 0)
        {
            if ((commas > 1 || whole) && Grouped(s, ',')) s = s.Replace(",", "");
            else if (commas > 1) throw new FormatException();
            else s = s.Replace(',', '.');
        }
        return decimal.Parse(s, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
    }

    static bool Grouped(string s, char sep)
    {
        var parts = s.Split(sep);
        // "0.125" is a decimal; "1.500" is one thousand five hundred.
        return parts[0].Length is >= 1 and <= 3 && parts[0] != "0"
            && parts.Skip(1).All(p => p.Length == 3) && parts.All(p => p.All(char.IsAsciiDigit));
    }

    sealed class Parser(string s, bool whole)
    {
        int i;

        public decimal Parse()
        {
            var v = Sum();
            Skip();
            if (i != s.Length) throw new FormatException();
            return v;
        }

        void Skip() { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }
        bool Eat(char c) { Skip(); if (i < s.Length && s[i] == c) { i++; return true; } return false; }

        decimal Sum()
        {
            var v = Product();
            while (true)
            {
                if (Eat('+')) v += Product();
                else if (Eat('-')) v -= Product();
                else return v;
            }
        }

        decimal Product()
        {
            var v = Unary();
            while (true)
            {
                if (Eat('*') || Eat('x') || Eat('×')) v *= Unary();
                else if (Eat('/') || Eat(':')) v /= Unary();
                else return v;
            }
        }

        decimal Unary()
        {
            if (Eat('-')) return -Unary();
            if (Eat('+')) return Unary();
            var v = Atom();
            while (Eat('%')) v /= 100;
            return v;
        }

        decimal Atom()
        {
            if (Eat('(')) { var v = Sum(); if (!Eat(')')) throw new FormatException(); return v; }
            Skip();
            int start = i;
            if (i < s.Length && char.IsLetter(s[i]))
            {
                while (i < s.Length && char.IsLetter(s[i])) i++;
                return Call(s[start..i].ToUpperInvariant());
            }
            while (i < s.Length && (char.IsAsciiDigit(s[i]) || s[i] is '.' or ',')) i++;
            if (i == start) throw new FormatException();
            return ParseNumber(s[start..i], whole);
        }

        decimal Call(string name)
        {
            if (!Eat('(')) throw new FormatException();
            var args = new List<decimal> { Sum() };
            while (Eat(';')) args.Add(Sum());
            if (!Eat(')')) throw new FormatException();
            return name switch
            {
                "SUM" => args.Sum(),
                "AVERAGE" => args.Average(),
                "MIN" => args.Min(),
                "MAX" => args.Max(),
                "ROUND" when args.Count <= 2 => Round(args[0], args.Count == 2 ? (int)args[1] : 0),
                _ => throw new FormatException(),
            };
        }

        static decimal Round(decimal v, int digits)
        {
            if (digits is < -12 or > 12) throw new FormatException();
            if (digits >= 0) return Math.Round(v, digits, MidpointRounding.AwayFromZero);
            decimal f = 1; for (int k = 0; k < -digits; k++) f *= 10;
            return Math.Round(v / f, 0, MidpointRounding.AwayFromZero) * f;
        }
    }
}
