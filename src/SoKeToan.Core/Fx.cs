using System.Data;
using System.Globalization;
using Dapper;

namespace SoKeToan.Core;

/// <summary>Foreign amounts are whole cents; a rate is the number of đồng for one unit.</summary>
public static class Fx
{
    public const string Vnd = "VND";
    public static readonly string[] Currencies = [Vnd, "USD", "EUR", "SGD", "CNY", "THB", "MYR", "PHP", "IDR", "GBP", "JPY"];
    static readonly CultureInfo Vn = CultureInfo.GetCultureInfo("vi-VN");

    public static bool Foreign(string? currency) => !string.IsNullOrEmpty(currency) && currency != Vnd;
    /// <summary>Cash and bank accounts kept in foreign currency.</summary>
    public static bool ForeignAccount(string account) => account.StartsWith("1112") || account.StartsWith("1122");
    public static long Cents(decimal v) => Formula.RoundMoney(v * 100);
    public static long ToVnd(long cents, decimal rate) => Formula.RoundMoney(cents * rate / 100);
    public static string Text(long cents, string currency) => (cents / 100m).ToString("#,##0.00", Vn) + " " + currency;
    /// <summary>The share of an amount that belongs to part of a whole, rounded so that all shares add up exactly.</summary>
    public static long Share(long amount, long cumulative, long previous, long whole) => whole == 0 ? 0 : Part(amount, cumulative, whole) - Part(amount, previous, whole);
    static long Part(long amount, long part, long whole) => part == whole ? amount : (long)Math.Round((decimal)amount * part / whole, 0, MidpointRounding.AwayFromZero);

    public static void ComputeLine(InvoiceLine l, decimal rate) { l.FxAmount = Cents(l.Qty * l.Price); ComputeFromAmount(l, rate); }
    public static void ComputeFromAmount(InvoiceLine l, decimal rate)
    {
        l.FxVat = l.VatRate <= 0 ? 0 : Formula.RoundMoney(l.FxAmount * l.VatRate / 100m);
        (l.Amount, l.VatAmount) = (ToVnd(l.FxAmount, rate), ToVnd(l.FxVat, rate));
    }
}

/// <summary>Foreign-currency side of the books: deposits, exchange differences and period-end revaluation.</summary>
public class ForeignBooks(Books books)
{
    IDbConnection C => books.Db.Conn;

    /// <summary>Last rate used for a currency, to prefill new documents.</summary>
    public decimal LastRate(string currency) => decimal.Parse(C.QueryFirstOrDefault<string>("""
        SELECT rate FROM (SELECT date,rate,id FROM invoice WHERE currency=@currency UNION ALL SELECT date,rate,id FROM cash WHERE currency=@currency) ORDER BY date DESC,id DESC LIMIT 1
        """, new { currency }) ?? "0", CultureInfo.InvariantCulture);

    /// <summary>Deposits that can be set against an invoice: unused ones, plus those already used by it.</summary>
    public List<CashVoucher> Deposits(string kind, long partnerId, string currency, DateTime upTo, long invoiceId) => C.Query<CashVoucher>("""
        SELECT * FROM cash WHERE kind=@k AND partner_id=@partnerId AND currency=@currency AND contra_account=@acc AND date<=@upTo
        AND (invoice_id IS NULL OR (invoice_id=@invoiceId AND prepaid=1)) ORDER BY date,id
        """, new { k = kind == Invoice.Sale ? "T" : "C", partnerId, currency, acc = kind == Invoice.Sale ? "131" : "331", upTo, invoiceId }).AsList();

    /// <summary>Foreign balance and its book value in đồng. Revaluation entries are left out.</summary>
    public (long fx, long vnd) Balance(string account, string currency, DateTime asOf, long exceptJournal = 0) => C.QuerySingle<(long, long)>("""
        SELECT COALESCE(SUM(l.fx),0), COALESCE(SUM(l.debit-l.credit),0) FROM journal_line l JOIN journal j ON j.id=l.journal_id
        WHERE l.account=@account AND l.currency=@currency AND j.date<=@asOf AND j.source<>'FXREV' AND j.id<>@exceptJournal
        """, new { account, currency, asOf, exceptJournal });

    // ---------- Posting ----------

    /// <summary>
    /// Đồng value at which a voucher clears its invoice. Deposits clear at their own rate, because that part of the
    /// invoice was recorded at it; later payments clear at the invoice rate, the last one taking whatever is left.
    /// </summary>
    long Settles(CashVoucher v, IDbTransaction tx)
    {
        if (v.InvoiceId == null || v.Prepaid) return v.Amount;
        var i = C.QuerySingle<Invoice>("SELECT * FROM invoice WHERE id=@InvoiceId", v, tx);
        var all = C.Query<CashVoucher>("SELECT * FROM cash WHERE invoice_id=@InvoiceId ORDER BY date,id", v, tx).ToList();
        long restFx = i.FxTotal - all.Where(x => x.Prepaid).Sum(x => x.FxAmount), rest = i.Total - all.Where(x => x.Prepaid).Sum(x => x.Amount);
        long before = all.Where(x => !x.Prepaid).TakeWhile(x => x.Id != v.Id).Sum(x => x.FxAmount);
        return Fx.Share(rest, before + v.FxAmount, before, restFx);
    }

    static List<JournalLine> Lines(CashVoucher v, long money, long contra)
    {
        bool receipt = v.Kind == CashVoucher.Receipt; int s = receipt ? 1 : -1;
        JournalLine Line(string acc, long signed, long? partner, bool fx) => new()
        { Account = acc, PartnerId = partner, Debit = Math.Max(signed, 0), Credit = Math.Max(-signed, 0), Currency = fx ? v.Currency : "", Fx = fx ? Math.Sign(signed) * v.FxAmount : 0 };
        var lines = new List<JournalLine>
        {
            Line(v.MoneyAccount, s * money, null, Fx.ForeignAccount(v.MoneyAccount)),
            Line(v.ContraAccount, -s * contra, v.PartnerId, Books.NeedsPartner(v.ContraAccount) || Fx.ForeignAccount(v.ContraAccount)),
        };
        long gain = s * (money - contra); // received more, or paid less, than the books said
        if (gain != 0) lines.Add(new() { Account = gain > 0 ? "515" : "635", Debit = Math.Max(-gain, 0), Credit = Math.Max(gain, 0), Note = gain > 0 ? "Lãi chênh lệch tỷ giá" : "Lỗ chênh lệch tỷ giá" });
        return lines.OrderBy(l => l.Debit == 0).ToList();
    }

    void Write(CashVoucher v, long money, long contra, IDbTransaction tx) => books.WriteJournal(new Journal
    { Id = v.JournalId, Number = v.Number, Date = v.Date, Source = "CASH", Description = v.Reason != "" ? v.Reason : v.Kind == "T" ? "Thu tiền" : "Chi tiền", Lines = Lines(v, money, contra) }, tx);

    /// <summary>
    /// Reposts foreign vouchers from a date onward. Money leaving a foreign account goes out at the moving average rate,
    /// so a late or corrected document changes the gain or loss of everything after it.
    /// </summary>
    internal void Reflow(DateTime from, IDbTransaction tx)
    {
        var locked = C.ExecuteScalar<string>("SELECT value FROM setting WHERE key='LockDate'", transaction: tx);
        if (!string.IsNullOrEmpty(locked) && DateTime.ParseExact(locked, "yyyy-MM-dd", null) is var l && from <= l) from = l.AddDays(1);
        var all = C.Query<CashVoucher>("SELECT * FROM cash WHERE currency<>'VND' AND date>=@from ORDER BY date,id", new { from }, tx).ToList();
        bool Leaves(CashVoucher v) => v.Kind == CashVoucher.Payment && Fx.ForeignAccount(v.MoneyAccount);
        foreach (var v in all.Where(v => !Leaves(v))) Write(v, v.Amount, Settles(v, tx), tx);

        const string own = "NOT EXISTS(SELECT 1 FROM cash c WHERE c.journal_id=j.id AND c.kind='C' AND (c.money_account LIKE '1112%' OR c.money_account LIKE '1122%'))";
        const string foreign = "l.currency<>'' AND (l.account LIKE '1112%' OR l.account LIKE '1122%') AND j.source<>'FXREV'";
        var bal = C.Query<(string a, string c, long fx, long vnd)>($"SELECT l.account,l.currency,SUM(l.fx),SUM(l.debit-l.credit) FROM journal_line l JOIN journal j ON j.id=l.journal_id WHERE {foreign} AND j.date<@from GROUP BY 1,2", new { from }, tx)
            .ToDictionary(x => (x.a, x.c), x => (x.fx, x.vnd));
        var other = new Queue<(DateTime d, string a, string c, long fx, long vnd)>(C.Query<(DateTime, string, string, long, long)>(
            $"SELECT j.date,l.account,l.currency,l.fx,l.debit-l.credit FROM journal_line l JOIN journal j ON j.id=l.journal_id WHERE {foreign} AND {own} AND j.date>=@from ORDER BY j.date,j.id", new { from }, tx));
        void Move(string a, string c, long fx, long vnd) { var b = bal.GetValueOrDefault((a, c)); bal[(a, c)] = (b.fx + fx, b.vnd + vnd); }
        foreach (var v in all.Where(Leaves))
        {
            while (other.Count > 0 && other.Peek().d <= v.Date) { var o = other.Dequeue(); Move(o.a, o.c, o.fx, o.vnd); }
            var (fx, vnd) = bal.GetValueOrDefault((v.MoneyAccount, v.Currency));
            long money = fx <= 0 ? v.Amount : v.FxAmount <= fx ? Fx.Share(vnd, v.FxAmount, 0, fx) : vnd + Fx.ToVnd(v.FxAmount - fx, v.Rate);
            // Moving foreign money between own accounts is not a sale: no gain or loss.
            bool transfer = Fx.ForeignAccount(v.ContraAccount); long contra = transfer ? money : Settles(v, tx);
            Move(v.MoneyAccount, v.Currency, -v.FxAmount, -money); if (transfer) Move(v.ContraAccount, v.Currency, v.FxAmount, contra);
            Write(v, money, contra, tx);
        }
    }

    // ---------- Period-end revaluation ----------

    public record Item(string Account, string Currency, long? PartnerId, string Name, long FxAmount, long Vnd);

    /// <summary>
    /// Money, receivables and payables in foreign currency on a date. Deposits from customers and to suppliers are
    /// not monetary items and are left out.
    /// </summary>
    public List<Item> Monetary(DateTime asOf)
    {
        var r = C.Query<(string a, string c, long fx, long vnd)>("""
            SELECT l.account,l.currency,SUM(l.fx),SUM(l.debit-l.credit) FROM journal_line l JOIN journal j ON j.id=l.journal_id
            WHERE l.currency<>'' AND (l.account LIKE '1112%' OR l.account LIKE '1122%') AND j.source<>'FXREV' AND j.date<=@asOf GROUP BY 1,2
            """, new { asOf }).Select(x => new Item(x.a, x.c, null, "Tiền " + x.c, x.fx, x.vnd)).ToList();
        foreach (var o in Open(asOf)) { int s = o.kind == Invoice.Sale ? 1 : -1; r.Add(new(s > 0 ? "131" : "331", o.currency, o.partner, $"{o.number} - {o.name}", s * o.leftFx, s * o.leftVnd)); }
        // Opening balances and hand-written entries, when they are a debt rather than a deposit.
        foreach (var x in C.Query<(string a, string c, long p, string name, long fx, long vnd)>("""
            SELECT l.account,l.currency,l.partner_id,MAX(p.name),SUM(l.fx),SUM(l.debit-l.credit) FROM journal_line l JOIN journal j ON j.id=l.journal_id JOIN partner p ON p.id=l.partner_id
            WHERE l.currency<>'' AND j.source IN ('OPEN','MANUAL') AND j.date<=@asOf GROUP BY 1,2,3
            """, new { asOf }))
            if (x.a.StartsWith("131") ? x.fx > 0 : x.fx < 0) r.Add(new(x.a, x.c, x.p, x.name, x.fx, x.vnd));
        return r.Where(x => x.FxAmount != 0 || x.Vnd != 0).ToList();
    }

    /// <summary>Foreign invoices with what is still owed on a date.</summary>
    public List<(string kind, long partner, string name, string number, DateTime date, DateTime due, string currency, decimal rate, long fx, long paidFx, long leftFx, long leftVnd)> Open(DateTime asOf)
    {
        var paid = C.Query<(long i, long fx, long vnd)>("""
            SELECT c.invoice_id,SUM(c.fx_amount),SUM((SELECT ABS(l.debit-l.credit) FROM journal_line l WHERE l.journal_id=c.journal_id AND l.account=c.contra_account))
            FROM cash c WHERE c.invoice_id IS NOT NULL AND c.currency<>'VND' AND c.date<=@asOf GROUP BY c.invoice_id
            """, new { asOf }).ToDictionary(x => x.i);
        return C.Query<Invoice>("SELECT i.*,p.name partner_name FROM invoice i JOIN partner p ON p.id=i.partner_id WHERE i.currency<>'VND' AND i.date<=@asOf ORDER BY i.due_date,i.id", new { asOf })
            .Select(i => { var p = paid.GetValueOrDefault(i.Id); return (i.Kind, i.PartnerId, i.PartnerName, i.Number, i.Date, i.DueDate, i.Currency, i.Rate, i.FxTotal, p.fx, i.FxTotal - p.fx, i.Total - p.vnd); })
            .Where(x => x.Item11 != 0 || x.Item12 != 0).ToList();
    }

    /// <summary>
    /// Restates foreign balances at the given rates through 413 into 515 or 635, and reverses the entry the next day so that
    /// documents keep clearing at the rate they were recorded with. Over both periods the result is the same as without reversal.
    /// </summary>
    public long Revalue(DateTime date, IReadOnlyDictionary<string, decimal> rates)
    {
        var items = Monetary(date);
        if (items.Count == 0) throw new UserError($"Không có số dư ngoại tệ nào đến ngày {date:dd/MM/yyyy}.");
        if (items.FirstOrDefault(i => rates.GetValueOrDefault(i.Currency) <= 0) is { } miss) throw new UserError($"Vui lòng nhập tỷ giá cuối kỳ của {miss.Currency}.");
        return books.InTx(tx =>
        {
            books.CheckOpen(date, tx);
            Remove(date, tx);
            var diffs = items.GroupBy(i => (i.Account, i.Currency, i.PartnerId)).Select(g => (g.Key, d: g.Sum(i => Fx.ToVnd(i.FxAmount, rates[i.Currency]) - i.Vnd))).Where(x => x.d != 0).ToList();
            if (diffs.Count == 0) return 0;
            long up = diffs.Where(x => x.d > 0).Sum(x => x.d), down = -diffs.Where(x => x.d < 0).Sum(x => x.d), net = up - down;
            var lines = diffs.Select(x => new JournalLine { Account = x.Key.Account, PartnerId = x.Key.PartnerId, Currency = x.Key.Currency, Debit = Math.Max(x.d, 0), Credit = Math.Max(-x.d, 0), Note = "Đánh giá lại " + x.Key.Currency }).ToList();
            if (down > 0) lines.Add(new() { Account = "413", Debit = down }); if (up > 0) lines.Add(new() { Account = "413", Credit = up });
            if (net != 0) { lines.Add(new() { Account = "413", Debit = Math.Max(net, 0), Credit = Math.Max(-net, 0) }); lines.Add(new() { Account = net > 0 ? "515" : "635", Debit = Math.Max(-net, 0), Credit = Math.Max(net, 0) }); }
            books.WriteJournal(new Journal { Number = $"DG{date:yyyyMMdd}", Date = date, Source = "FXREV", Description = "Đánh giá lại số dư ngoại tệ cuối kỳ", Lines = lines }, tx);
            books.WriteJournal(new Journal
            {
                Number = $"DGH{date:yyyyMMdd}", Date = date.AddDays(1), Source = "FXREV", Description = $"Hoàn nhập đánh giá lại ngoại tệ ngày {date:dd/MM/yyyy}",
                Lines = lines.Select(l => new JournalLine { Account = l.Account, PartnerId = l.PartnerId, Currency = l.Currency, Debit = l.Credit, Credit = l.Debit, Note = l.Note }).ToList(),
            }, tx);
            return net;
        });
    }

    internal void Remove(DateTime date, IDbTransaction tx) => C.Execute("DELETE FROM journal WHERE source='FXREV' AND number IN (@a,@b)", new { a = $"DG{date:yyyyMMdd}", b = $"DGH{date:yyyyMMdd}" }, tx);
}
