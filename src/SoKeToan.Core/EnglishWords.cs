namespace SoKeToan.Core;

/// <summary>Amounts in words the way commercial invoices state them.</summary>
public static class EnglishWords
{
    static readonly string[] Ones = ["ZERO", "ONE", "TWO", "THREE", "FOUR", "FIVE", "SIX", "SEVEN", "EIGHT", "NINE", "TEN", "ELEVEN", "TWELVE", "THIRTEEN", "FOURTEEN", "FIFTEEN", "SIXTEEN", "SEVENTEEN", "EIGHTEEN", "NINETEEN"];
    static readonly string[] Tens = ["", "", "TWENTY", "THIRTY", "FORTY", "FIFTY", "SIXTY", "SEVENTY", "EIGHTY", "NINETY"];

    public static string Money(long cents, string currency)
    {
        var name = currency switch { "USD" => "US DOLLARS", "EUR" => "EUROS", "SGD" => "SINGAPORE DOLLARS", "GBP" => "POUNDS STERLING", "JPY" => "JAPANESE YEN", _ => currency };
        return $"{name} {Number(cents / 100)}" + (cents % 100 != 0 ? $" AND CENTS {Number(cents % 100)}" : "") + " ONLY";
    }

    public static string Number(long n)
    {
        if (n < 20) return Ones[n];
        if (n < 100) return Tens[n / 10] + (n % 10 > 0 ? "-" + Ones[n % 10] : "");
        foreach (var (unit, name) in new[] { (1_000_000_000L, "BILLION"), (1_000_000L, "MILLION"), (1000L, "THOUSAND"), (100L, "HUNDRED") })
            if (n >= unit) return $"{Number(n / unit)} {name}" + (n % unit > 0 ? " " + Number(n % unit) : "");
        return "";
    }
}
