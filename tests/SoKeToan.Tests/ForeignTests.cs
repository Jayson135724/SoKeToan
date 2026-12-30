using Dapper;
using SoKeToan.Core;

namespace SoKeToan.Tests;

public class ForeignTests
{
    static readonly DateTime D = new(2026, 11, 2), Y = new(2026, 12, 31);

    static Invoice Bill(TempBooks t, string kind, Partner p, DateTime d, decimal usd, decimal rate, string cur = "USD", params long[] deposits)
    {
        var l = new InvoiceLine { Description = "Rice", Qty = 1, Price = usd, VatRate = 0, Account = kind == "S" ? "5111" : "156" }; Fx.ComputeLine(l, rate);
        var i = new Invoice { Kind = kind, PartnerId = p.Id, Date = d, DueDate = d, Currency = cur, Rate = rate, DepositIds = [.. deposits], Lines = [l] }; t.B.SaveInvoice(i); return i;
    }
    static CashVoucher Pay(TempBooks t, string kind, DateTime d, decimal usd, decimal rate, Partner? p = null, Invoice? i = null, string money = "1122", string? contra = null, string cur = "USD")
    {
        var v = new CashVoucher { Kind = kind, Date = d, Currency = cur, Rate = rate, FxAmount = Fx.Cents(usd), MoneyAccount = money, ContraAccount = contra ?? (kind == "T" ? "131" : "331"), PartnerId = p?.Id, InvoiceId = i?.Id }; t.B.SaveCash(v); return v;
    }
    static long Bal(TempBooks t, string acc) => t.B.Balance(acc, new(2030, 1, 1));

    [Fact]
    public void CollectionsAndConversionByHand()
    {
        using var t = new TempBooks(); var c = t.Customer(); var i = Bill(t, "S", c, D, 10_000, 26_000);
        Assert.Equal((260_000_000, 1_000_000), (i.Total, i.FxTotal));
        var first = Pay(t, "T", D.AddDays(5), 4_000, 26_200, c, i); Assert.Equal((104_800_000, 156_000_000, -800_000), (Bal(t, "1122"), Bal(t, "131"), Bal(t, "515")));
        Pay(t, "T", D.AddDays(9), 6_000, 25_900, c, i); Assert.Equal((0, 600_000), (Bal(t, "131"), Bal(t, "635")));
        Assert.Equal("Đã thanh toán", t.B.Invoices("S", D, D)[0].Status);
        // 10.000 USD cost 260.200.000: average 26.020
        Pay(t, "C", D.AddDays(12), 5_000, 26_100, money: "1122", contra: "1121"); Assert.Equal((130_500_000, 130_100_000, -1_200_000), (Bal(t, "1121"), Bal(t, "1122"), Bal(t, "515")));
        // Correcting the first receipt afterwards moves the average to 26.100, so the conversion no longer gains.
        first.Rate = 26_400; t.B.SaveCash(first); Assert.Equal((130_500_000, -1_600_000), (Bal(t, "1122"), Bal(t, "515")));
        Assert.Equal((500_000, 130_500_000), new ForeignBooks(t.B).Balance("1122", "USD", Y));
        // Changing the invoice rate changes what its receipts clear at.
        var e = t.B.GetInvoice(i.Id); e.Rate = 26_100; t.B.SaveInvoice(e); Assert.Equal((0, -1_200_000, 1_200_000), (Bal(t, "131"), Bal(t, "515"), Bal(t, "635")));
    }

    [Fact] // 3.000 x 25.800 + 7.000 x 26.000 = 259.400.000
    public void DepositPartUsesItsOwnRate()
    {
        using var t = new TempBooks(); var c = t.Customer(); var dep = Pay(t, "T", D, 3_000, 25_800, c); var old = Bill(t, "S", c, D.AddDays(-5), 500, 26_000);
        Assert.Equal(13_000_000, t.B.Invoices("S", D.AddDays(-5), D)[0].Outstanding); // the deposit does not pay an older invoice by itself
        var i = Bill(t, "S", c, D.AddDays(20), 10_000, 26_000, "USD", dep.Id); Assert.Equal((259_400_000, 700_000), (i.Total, t.B.Invoices("S", i.Date, i.Date)[0].FxOutstanding));
        Assert.Throws<UserError>(() => t.B.DeleteCash(dep.Id)); dep.Rate = 1; Assert.Throws<UserError>(() => t.B.SaveCash(dep));
        Pay(t, "T", D.AddDays(30), 7_000, 26_100, c, i); Assert.Equal((13_000_000, -700_000), (Bal(t, "131"), Bal(t, "515")));
        Assert.Throws<UserError>(() => t.B.DeleteInvoice(i.Id)); // has a later payment
        t.B.DeleteCash(t.B.CashVouchers(D.AddDays(30), D.AddDays(30))[0].Id); t.B.DeleteInvoice(i.Id);
        Assert.Single(new ForeignBooks(t.B).Deposits("S", c.Id, "USD", Y, 0)); // free again
    }

    [Fact]
    public void PayingSuppliersInBoughtDollars()
    {
        using var t = new TempBooks(); var s = t.Supplier(); var i = Bill(t, "P", s, D, 800, 26_000);
        Pay(t, "C", D.AddDays(1), 1_000, 26_300, money: "1121", contra: "1122"); Pay(t, "C", D.AddDays(2), 800, 26_350, s, i);
        Assert.Equal((0, 5_260_000, 240_000), (Bal(t, "331"), Bal(t, "1122"), Bal(t, "635")));
        Pay(t, "C", D.AddDays(3), 200, 26_500, money: "1122", contra: "1112"); Assert.Equal((0, 5_260_000, 240_000), (Bal(t, "1122"), Bal(t, "1112"), Bal(t, "635"))); // own accounts: no gain
    }

    [Fact]
    public void RevaluationLeavesOutDepositsAndReverses()
    {
        using var t = new TempBooks(); var c = t.Customer(); var c2 = t.Customer("K2"); var fb = new ForeignBooks(t.B);
        Bill(t, "S", c, D, 10_000, 26_000); Pay(t, "T", D, 1_000, 26_000, c2); // 1.000 USD in the bank, owed as a deposit
        Assert.Throws<UserError>(() => fb.Revalue(Y, new Dictionary<string, decimal>()));
        Assert.Equal(5_500_000, fb.Revalue(Y, new Dictionary<string, decimal> { ["USD"] = 26_500 }));
        Assert.Equal((-5_500_000, 0, 26_500_000, 239_000_000), (t.B.Balance("515", Y), t.B.Balance("413", Y), t.B.Balance("1122", Y), t.B.Balance("131", Y)));
        Assert.Equal((0, 26_000_000), (Bal(t, "515"), Bal(t, "1122"))); // reversed on 1 January
        Assert.Equal(-1_100_000, fb.Revalue(Y, new Dictionary<string, decimal> { ["USD"] = 25_900 })); // running again replaces it
        Assert.Equal(2, t.B.Journals(D, Y.AddDays(5)).Count(j => j.Source == "FXREV"));
        t.B.DeleteJournal(t.B.Journals(Y, Y).Single(j => j.Source == "FXREV").Id); Assert.DoesNotContain(t.B.Journals(D, Y.AddDays(5)), j => j.Source == "FXREV");
    }

    [Fact]
    public void Refusals()
    {
        using var t = new TempBooks(); var c = t.Customer(); var i = Bill(t, "S", c, D, 1_000, 26_000);
        void Bad(string text, Action a) => Assert.Contains(text, Assert.Throws<UserError>(a).Message);
        Bad("cùng loại tiền", () => Pay(t, "T", D, 10, 28_000, c, i, cur: "EUR")); Bad("chỉ còn", () => Pay(t, "T", D, 1_000.01m, 26_000, c, i)); Bad("tỷ giá", () => Pay(t, "T", D, 10, 0, c, i));
        Bad("loại tiền", () => t.B.SaveCash(new() { Kind = "T", Date = D, MoneyAccount = "1122", ContraAccount = "711", Amount = 5 }));
        Bad("ngoại tệ", () => t.B.SaveJournal(new() { Date = D, Description = "x", Lines = [new() { Account = "1122", Debit = 5 }, new() { Account = "4111", Credit = 5 }] }));
        Pay(t, "T", D, 600, 26_000, c, i); var e = t.B.GetInvoice(i.Id); e.Currency = "EUR"; Bad("loại tiền", () => t.B.SaveInvoice(e));
        e = t.B.GetInvoice(i.Id); e.Lines[0].Price = 500; Fx.ComputeLine(e.Lines[0], 26_000); Bad("đã thanh toán", () => t.B.SaveInvoice(e));
        var dep = Pay(t, "T", D, 50, 26_000, c); Bad("cọc", () => Bill(t, "S", c, D.AddDays(1), 40, 26_000, "USD", dep.Id)); Bad("cọc", () => Bill(t, "S", c, D.AddDays(-1), 400, 26_000, "USD", dep.Id));
    }

    [Fact]
    public void OpeningDollarsFeedTheAverage()
    {
        using var t = new TempBooks(); t.B.SaveJournal(new() { Source = "OPEN", Date = D, Lines = [new() { Account = "1122", Debit = 52_000_000, Currency = "USD", Fx = 200_000 }, new() { Account = "4111", Credit = 52_000_000 }] });
        Pay(t, "C", D.AddDays(1), 2_000, 26_500, money: "1122", contra: "1121"); Assert.Equal((0, -1_000_000), (Bal(t, "1122"), Bal(t, "515")));
    }

    [Fact]
    public void AmountsInEnglish()
    {
        Assert.Equal("US DOLLARS EIGHTY-ONE THOUSAND ONE HUNDRED FIVE AND CENTS FIFTY ONLY", EnglishWords.Money(8_110_550, "USD"));
        Assert.Equal("EUROS ONE MILLION TWELVE ONLY", EnglishWords.Money(100_001_200, "EUR")); Assert.Equal("US DOLLARS ZERO AND CENTS FIVE ONLY", EnglishWords.Money(5, "USD"));
    }

    [Theory] [InlineData(1)] [InlineData(2)] [InlineData(3)]
    public void RandomExportTradeStaysConsistent(int seed)
    {
        using var t = new TempBooks(); var r = new Random(seed); var c = t.Customer(); var s = t.Supplier(); var start = new DateTime(2026, 1, 1); var fb = new ForeignBooks(t.B); var bills = new List<Invoice>(); int refused = 0;
        Pay(t, "C", start, 500_000, 26_000, money: "1121", contra: "1122");
        for (int k = 0; k < 110; k++)
        {
            var d = start.AddDays(r.Next(1, 300)); decimal rate = r.Next(25_000, 27_500), usd = r.Next(100, 900_000) / 100m; string kind = r.Next(3) > 0 ? "S" : "P"; var p = kind == "S" ? c : s;
            try
            {
                switch (r.Next(7))
                {
                    case 0 or 1: var free = fb.Deposits(kind, p.Id, "USD", d, 0); bills.Add(Bill(t, kind, p, d, usd, rate, "USD", free.Count > 0 && r.Next(2) == 0 ? [free[0].Id] : [])); break;
                    case 2: Pay(t, kind == "S" ? "T" : "C", d, usd / 4, rate, p); break;
                    case 3 or 4 when bills.Count > 0: var b = t.B.Invoices("S", start, Y).Concat(t.B.Invoices("P", start, Y)).Where(x => x.FxOutstanding > 0).OrderBy(_ => r.Next()).First(); Pay(t, b.Kind == "S" ? "T" : "C", d, r.Next(2) == 0 ? b.FxOutstanding / 100m : usd, rate, b.Kind == "S" ? c : s, b); break;
                    case 5: Pay(t, "C", d, usd, rate, money: "1122", contra: "1121"); break;
                    case 6 when bills.Count > 0: var x1 = t.B.GetInvoice(bills[r.Next(bills.Count)].Id); x1.Rate = rate; t.B.SaveInvoice(x1); break;
                }
            }
            catch (UserError) { refused++; }
            catch (InvalidOperationException) { } // nothing open to pay
        }
        Assert.InRange(refused, 0, 60); var end = new DateTime(2030, 1, 1);
        foreach (var kind in new[] { "S", "P" })
        {
            var open = fb.Open(end).Where(o => o.kind == kind).ToList(); Assert.All(open, o => Assert.True(o.leftFx > 0)); // fully paid means no đồng left over either
            long dep = fb.Deposits(kind, kind == "S" ? c.Id : s.Id, "USD", end, 0).Sum(v => v.Amount); Assert.Equal(open.Sum(o => o.leftVnd) - dep, (kind == "S" ? 1 : -1) * Bal(t, kind == "S" ? "131" : "331"));
        }
        long fx = t.B.Db.Conn.ExecuteScalar<long>("SELECT SUM(l.fx) FROM journal_line l WHERE l.account='1122'"); var (bf, bv) = fb.Balance("1122", "USD", end); Assert.Equal(fx, bf); Assert.InRange((decimal)bv / bf * 100, 25_000, 27_500);
        Assert.Equal(0, t.B.Db.Conn.ExecuteScalar<long>("SELECT SUM(debit-credit) FROM journal_line"));
        long before = Bal(t, "515") + Bal(t, "635"); fb.Revalue(Y, new Dictionary<string, decimal> { ["USD"] = 26_700 }); Assert.Equal(before, Bal(t, "515") + Bal(t, "635"));
        Pay(t, "C", Y.AddDays(9), bf / 100m, 26_400, money: "1122", contra: "1121"); Assert.Equal((0, 0), fb.Balance("1122", "USD", end)); // the last dollar takes the last đồng
    }
}
