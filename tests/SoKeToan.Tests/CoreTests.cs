using ClosedXML.Excel;
using Dapper;
using SoKeToan.Core;

namespace SoKeToan.Tests;

public sealed class TempBooks : IDisposable
{
    public string Dir { get; } = Path.Combine(Path.GetTempPath(), "skt-" + Guid.NewGuid().ToString("N"));
    public Books B { get; }
    public TempBooks(DateTime? sample = null)
    {
        B = new Books(new Database(Path.Combine(Dir, "data.db")));
        B.Db.Conn.Execute("PRAGMA synchronous=OFF"); // throwaway file
        if (sample is { } d) SampleData.Fill(B, d); else B.SaveCompany(new Company { Name = "Thử" });
    }
    public Partner Customer(string code = "K1") => Add(new Partner { Code = code, Name = "Khách " + code, IsCustomer = true });
    public Partner Supplier(string code = "N1") => Add(new Partner { Code = code, Name = "NCC " + code, IsSupplier = true });
    Partner Add(Partner p) { var l = B.Partners(); l.Add(p); B.SavePartners(l); return p; }
    public Invoice Inv(string kind, Partner p, DateTime d, long amount, int vat = 10, int due = 0, string? acc = null)
    {
        var l = new InvoiceLine { Description = "Hàng", Qty = 1, Price = amount, VatRate = vat, Account = acc ?? (kind == "S" ? "5111" : "156") };
        Books.ComputeLine(l);
        var i = new Invoice { Kind = kind, PartnerId = p.Id, Date = d, DueDate = d.AddDays(due), Lines = [l] };
        B.SaveInvoice(i); return i;
    }
    public CashVoucher Pay(string kind, Partner p, DateTime d, long amount, Invoice? i = null)
    {
        var v = new CashVoucher { Kind = kind, PartnerId = p.Id, Date = d, Amount = amount, InvoiceId = i?.Id, ContraAccount = kind == "T" ? "131" : "331" };
        B.SaveCash(v); return v;
    }
    public void Dispose() { B.Db.Dispose(); Directory.Delete(Dir, true); }
}

public class FormulaTests
{
    [Theory]
    [InlineData("1.500.000", true, 1500000)]
    [InlineData("1,500,000", true, 1500000)]
    [InlineData("1,500", true, 1500)]
    [InlineData("1,500", false, 1.5)]
    [InlineData("12,5", false, 12.5)]
    [InlineData("12.5", false, 12.5)]
    [InlineData("0.125", false, 0.125)]
    [InlineData("1.234,56", false, 1234.56)]
    [InlineData("1,234.56", false, 1234.56)]
    [InlineData("=1.500.000*12+200000", true, 18200000)]
    [InlineData("=(100+50)*10%", true, 15)]
    [InlineData("= 100 - 30 - 20", true, 50)]
    [InlineData("=-5+10/4", false, -2.5)]
    [InlineData("=SUM(1;2;3)*2", true, 12)]
    [InlineData("=ROUND(1234567;-3)", true, 1235000)]
    [InlineData("500.000 ₫", true, 500000)]
    [InlineData("", true, 0)]
    public void Evaluates(string text, bool whole, double expected)
    {
        Assert.True(Formula.TryEval(text, whole, out var v));
        Assert.Equal((decimal)expected, v);
    }

    [Theory]
    [InlineData("abc")] [InlineData("=1/0")] [InlineData("=1+")] [InlineData("1.50.000")] [InlineData("=(1+2")] [InlineData("=A1+B1")]
    [InlineData("99999999999999999999999999999999999")] [InlineData("=ROUND(1;9999999999999)")] [InlineData("=9999999999*9999999999")]
    public void Rejects(string text) => Assert.False(Formula.TryEval(text, true, out _));

    [Theory]
    [InlineData(0, "Không đồng")]
    [InlineData(15, "Mười lăm đồng")]
    [InlineData(21, "Hai mươi mốt đồng")]
    [InlineData(105, "Một trăm lẻ năm đồng")]
    [InlineData(1_000_005, "Một triệu không trăm lẻ năm đồng")]
    [InlineData(1_250_000, "Một triệu hai trăm năm mươi nghìn đồng")]
    [InlineData(12_345_678, "Mười hai triệu ba trăm bốn mươi lăm nghìn sáu trăm bảy mươi tám đồng")]
    [InlineData(2_000_000_000, "Hai tỷ đồng")]
    [InlineData(1_005_000_000, "Một tỷ không trăm lẻ năm triệu đồng")]
    public void Words(long n, string expected) => Assert.Equal(expected, VietWords.Money(n));
}

public class PayrollTests
{
    static PayrollLine Run(string month, long basic, long insured, int dep = 0, long exempt = 0, string mode = "LT", decimal days = 26)
    {
        using var t = new TempBooks();
        t.B.SaveEmployees([new() { Code = "1", Name = "A", BaseSalary = basic, InsuredSalary = insured, Dependents = dep, ExemptAllowance = exempt, TaxMode = mode }]);
        var p = t.B.GetPayroll(month); p.Lines[0].WorkDays = days; t.B.Recompute(p); return p.Lines[0];
    }

    [Fact] // 40m - 3.15m insurance - 15.5m - 6.2m = 15.15m taxed: 10m x 5% + 5.15m x 10%
    public void ProgressiveTax()
    {
        var l = Run("2026-11", 40_000_000, 30_000_000, 1, 730_000);
        Assert.Equal((2_400_000, 450_000, 300_000), (l.EmpBhxh, l.EmpBhyt, l.EmpBhtn));
        Assert.Equal(15_150_000, l.TaxableIncome);
        Assert.Equal(1_015_000, l.Pit);
        Assert.Equal(36_565_000, l.Net);
        Assert.Equal((5_250_000, 900_000, 300_000, 600_000), (l.ErBhxh, l.ErBhyt, l.ErBhtn, l.ErKpcd));
    }

    [Theory] // Quick formulas: 20% - 3.5m, 30% - 9.5m, 35% - 14.5m
    [InlineData(50_000_000, 6_500_000)] [InlineData(80_000_000, 14_500_000)] [InlineData(150_000_000, 38_000_000)]
    [InlineData(10_000_000, 500_000)] [InlineData(30_000_000, 2_500_000)] [InlineData(100_000_000, 20_500_000)]
    public void AllBrackets(long taxable, long tax) => Assert.Equal(tax, Run("2026-11", taxable + 15_500_000, 0).Pit);

    [Theory] // BHXH cap 20 x reference salary, BHTN cap 20 x regional minimum wage
    [InlineData("2026-06", 3_744_000, 1_062_000)] [InlineData("2026-07", 4_048_000, 1_062_000)] [InlineData("2027-01", 4_048_000, 1_140_000)]
    public void CapsFollowTheMonth(string month, long bhxh, long bhtn)
    {
        var l = Run(month, 200_000_000, 200_000_000);
        Assert.Equal((bhxh, bhtn), (l.EmpBhxh, l.EmpBhtn));
    }

    [Fact] public void BelowDeductionPaysNoTax() => Assert.Equal(0, Run("2026-11", 15_000_000, 0).Pit);
    [Fact] public void HalfMonth() => Assert.Equal(5_000_000, Run("2026-11", 10_000_000, 0, days: 13).Gross);
    [Fact] public void FlatTen() => Assert.Equal(1_000_000, Run("2026-11", 10_000_000, 0, exempt: 500_000, mode: "10").Pit);

    [Fact]
    public void PostUnpostAndProtect()
    {
        using var t = new TempBooks();
        t.B.SaveEmployees([new() { Code = "1", Name = "A", BaseSalary = 20_000_000, InsuredSalary = 10_000_000 }]);
        var p = t.B.GetPayroll("2026-11"); p.Lines[0].OtherDeduction = 100_000;
        t.B.SavePayroll(p, true);
        Assert.Equal(-p.Lines[0].Net, t.B.Balance("334", new(2026, 11, 30)));
        Assert.Throws<UserError>(() => t.B.SavePayroll(t.B.GetPayroll("2026-11"), false));
        Assert.Throws<UserError>(() => t.B.DeleteJournal(p.JournalId!.Value));
        t.B.UnpostPayroll("2026-11");
        Assert.Equal(0, t.B.Balance("334", new(2026, 11, 30)));
        Assert.Equal(100_000, t.B.GetPayroll("2026-11").Lines[0].OtherDeduction);
    }
}

public class BooksTests
{
    static readonly DateTime D = new(2026, 11, 10);

    [Fact]
    public void InvoicePostsAndIsPaid()
    {
        using var t = new TempBooks(); var c = t.Customer();
        var i = t.Inv("S", c, D, 1_000_000, 8, 10);
        Assert.Equal("BH00001", i.Number);
        Assert.Equal((1_080_000, -1_000_000, -80_000), (t.B.Balance("131", D), t.B.Balance("511", D), t.B.Balance("33311", D)));
        Invoice Get(DateTime now) => t.B.Invoices("S", D, D, now).Single();
        Assert.Equal("Chưa thanh toán", Get(D).Status);
        Assert.Equal("Quá hạn", Get(D.AddDays(11)).Status);
        t.Pay("T", c, D, 500_000, i);
        Assert.Equal((580_000, "Trả một phần"), (Get(D).Outstanding, Get(D).Status));
        Assert.Throws<UserError>(() => t.Pay("T", c, D, 580_001, i));
        Assert.Throws<UserError>(() => t.B.DeleteInvoice(i.Id));
        t.Pay("T", c, D, 580_000); // not tied to the invoice: settles it anyway
        Assert.Equal("Đã thanh toán", Get(D).Status);
    }

    [Fact]
    public void EditingKeepsNumberAndReposts()
    {
        using var t = new TempBooks(); var c = t.Customer(); var i = t.Inv("S", c, D, 1_000_000);
        var e = t.B.GetInvoice(i.Id); e.Lines[0].Price = 2_000_000; Books.ComputeLine(e.Lines[0]); t.B.SaveInvoice(e);
        Assert.Equal(i.Number, e.Number);
        Assert.Equal(2_200_000, t.B.Balance("131", D));
        t.B.DeleteInvoice(i.Id);
        Assert.Equal(0, t.B.Db.Conn.ExecuteScalar<long>("SELECT count(*) FROM journal_line"));
    }

    [Fact]
    public void NonDeductibleVatGoesToCost()
    {
        using var t = new TempBooks(); var s = t.Supplier();
        var l = new InvoiceLine { Description = "x", Qty = 3, Price = 333.5m, VatRate = 10, Account = "6422" }; Books.ComputeLine(l);
        Assert.Equal((1001, 100), (l.Amount, l.VatAmount));
        t.B.SaveInvoice(new Invoice { Kind = "P", PartnerId = s.Id, Date = D, DueDate = D, VatDeductible = false, Lines = [l] });
        Assert.Equal((1101, 0), (t.B.Balance("6422", D), t.B.Balance("133", D)));
    }

    [Fact]
    public void FixedAssetVatUses1332()
    {
        using var t = new TempBooks(); t.Inv("P", t.Supplier(), D, 50_000_000, 10, acc: "2111");
        Assert.Equal((5_000_000, 0), (t.B.Balance("1332", D), t.B.Balance("1331", D)));
    }

    [Fact]
    public void LockedPeriodRefusesChanges()
    {
        using var t = new TempBooks(); var c = t.Customer(); var i = t.Inv("S", c, D, 1000);
        var co = t.B.Company; co.LockDate = D; t.B.SaveCompany(co);
        Assert.Equal(D, t.B.Company.LockDate);
        Assert.Throws<UserError>(() => t.B.DeleteInvoice(i.Id));
        Assert.Throws<UserError>(() => t.Inv("S", c, D, 1000));
        var e = t.B.GetInvoice(i.Id); e.Date = e.DueDate = D.AddDays(1); // moving it out of the locked period
        Assert.Throws<UserError>(() => t.B.SaveInvoice(e));
        t.Inv("S", c, D.AddDays(1), 1000);
    }

    [Fact]
    public void JournalRules()
    {
        using var t = new TempBooks();
        void Bad(params JournalLine[] l) => Assert.Throws<UserError>(() => t.B.SaveJournal(new Journal { Date = D, Description = "x", Lines = [.. l] }));
        Bad(new() { Account = "1111", Debit = 5 }, new() { Account = "4111", Credit = 4 });
        Bad(new() { Account = "111", Debit = 5 }, new() { Account = "4111", Credit = 5 });
        Bad(new() { Account = "131", Debit = 5 }, new() { Account = "4111", Credit = 5 });
        Bad(new() { Account = "9999", Debit = 5 }, new() { Account = "4111", Credit = 5 });
        Bad(new() { Account = "1111", Debit = 5, Credit = 5 }, new() { Account = "4111", Credit = 5 });
        Assert.Empty(t.B.Journals(D, D)); // nothing half written
    }

    [Fact]
    public void AccountRules()
    {
        using var t = new TempBooks(sample: new(2026, 11, 20));
        void Bad(Action<List<Account>> change) { var a = t.B.Accounts(); change(a); Assert.Throws<UserError>(() => t.B.SaveAccounts(a)); }
        Bad(a => a.RemoveAll(x => x.Code == "156"));
        Bad(a => a.Add(new() { Code = "1561", Name = "x" })); // 156 already has entries
        Bad(a => a.Add(new() { Code = "1311", Name = "x" })); // 131 is used automatically
        Bad(a => a.Add(new() { Code = "15a", Name = "x" }));
        var ok = t.B.Accounts(); ok.Add(new() { Code = "64221", Name = "Điện nước" }); ok.RemoveAll(x => x.Code == "2147");
        Assert.Throws<UserError>(() => t.B.SaveAccounts(ok)); // 6422 has entries too
        ok.RemoveAll(x => x.Code == "64221"); ok.Add(new() { Code = "1521", Name = "Vật liệu chính" }); t.B.SaveAccounts(ok);
        Assert.Contains(t.B.PostingAccounts(), a => a.Code == "1521"); Assert.DoesNotContain(t.B.PostingAccounts(), a => a.Code == "152");
    }

    [Fact]
    public void ListsSwapCodesAndProtectUsedRows()
    {
        using var t = new TempBooks(); var a = t.Customer("A"); t.Customer("B"); t.Inv("S", a, D, 1000);
        var l = t.B.Partners(); (l[0].Code, l[1].Code) = (l[1].Code, l[0].Code); t.B.SavePartners(l);
        Assert.Equal("B", t.B.Partners().Single(p => p.Id == a.Id).Code);
        Assert.Throws<UserError>(() => t.B.SavePartners(t.B.Partners().Where(p => p.Id != a.Id).ToList()));
        Assert.Equal(["B", "A"], t.B.Partners().OrderBy(p => p.Id).Select(p => p.Code)); // rolled back intact
    }

    [Fact]
    public void YearCloseMovesProfitOnce()
    {
        using var t = new TempBooks(sample: new(2026, 12, 31));
        var r = new Reports(t.B); DateTime a = new(2026, 1, 1), z = new(2026, 12, 31);
        long profit = r.ProfitFigures(a, z)["60"]; var sheet = r.BalanceFigures(z).Where(x => x.Value != 0).ToHashSet();
        Assert.NotEqual(0, profit);
        Assert.Equal(profit, t.B.CloseYear(2026)); Assert.Equal(profit, t.B.CloseYear(2026));
        Assert.Equal((-profit, 0), (t.B.Balance("4212", z), t.B.Balance("911", z)));
        Assert.Equal(profit, r.ProfitFigures(a, z)["60"]); // reports are unchanged by closing
        Assert.Equal(sheet, r.BalanceFigures(z).Where(x => x.Value != 0).ToHashSet());
        Assert.All(new[] { "5", "6", "7", "8" }, x => Assert.Equal(0, t.B.Balance(x, z)));
    }

    [Fact]
    public void AgingBuckets()
    {
        using var t = new TempBooks(); var c = t.Customer(); var c2 = t.Customer("K2");
        var asOf = new DateTime(2026, 12, 31);
        t.Inv("S", c, asOf.AddDays(-100), 100, 0); t.Inv("S", c, asOf.AddDays(-30), 200, 0); t.Inv("S", c, asOf.AddDays(-31), 300, 0); t.Inv("S", c, asOf, 400, 0);
        t.Pay("T", c, asOf, 150); t.Pay("T", c2, asOf, 70);
        var r = new Reports(t.B).Aging("S", asOf);
        Assert.Equal([400L, 200L, 250L, null, null, 850L], r.Rows[0].Cells[2..]);
        Assert.Equal([null, null, null, null, 70L, -70L], r.Rows[1].Cells[2..]);
        Assert.Equal(t.B.Balance("131", asOf), r.Rows[2].Cells[7]);
    }

    [Fact]
    public void VatSummaryCarriesForward()
    {
        using var t = new TempBooks(); var c = t.Customer(); var s = t.Supplier();
        t.Inv("P", s, new(2026, 10, 5), 1_000_000); t.Inv("S", c, new(2026, 10, 6), 400_000); t.Inv("S", c, D, 2_000_000);
        var r = new Reports(t.B).VatSummary(new(2026, 11, 1), new(2026, 11, 30));
        Assert.Equal(140_000L, r.Rows[^1].Cells[2]); // 200k output less 60k carried from October
    }

    [Fact]
    public void BackupAndRestore()
    {
        using var t = new TempBooks(sample: new(2026, 11, 20));
        var file = Path.Combine(t.Dir, "b.skt"); long n = t.B.Journals(new(2000, 1, 1), new(2100, 1, 1)).Count;
        t.B.Db.BackupTo(file); t.Inv("S", t.Customer("Z"), D, 5);
        t.B.Db.RestoreFrom(file);
        Assert.Equal(n, t.B.Journals(new(2000, 1, 1), new(2100, 1, 1)).Count);
        var junk = Path.Combine(t.Dir, "junk.skt"); File.WriteAllText(junk, "không phải bản sao lưu, chỉ là văn bản thường");
        Assert.Throws<UserError>(() => t.B.Db.RestoreFrom(junk));
        Assert.Equal(n, t.B.Journals(new(2000, 1, 1), new(2100, 1, 1)).Count);
    }

    /// <summary>Random work of every kind must leave the books balanced and all reports in agreement.</summary>
    [Theory]
    [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(4)]
    public void RandomWorkStaysBalanced(int seed)
    {
        using var t = new TempBooks(); var rnd = new Random(seed);
        var cs = new[] { t.Customer("A"), t.Customer("B") }; var ss = new[] { t.Supplier("X"), t.Supplier("Y") };
        var inv = new List<Invoice>(); var start = new DateTime(2026, 1, 1); int refused = 0;
        for (int k = 0; k < 150; k++)
        {
            var d = start.AddDays(rnd.Next(360)); string kind = rnd.Next(2) == 0 ? "S" : "P"; var who = (kind == "S" ? cs : ss)[rnd.Next(2)];
            try
            {
                switch (rnd.Next(6))
                {
                    case 0 or 1: inv.Add(t.Inv(kind, who, d, rnd.Next(1, 9_999_999), new[] { -1, 0, 5, 8, 10 }[rnd.Next(5)], rnd.Next(60), kind == "S" ? "5111" : new[] { "156", "6422", "2111" }[rnd.Next(3)])); break;
                    case 2 when inv.Count > 0: var i = inv[rnd.Next(inv.Count)]; t.Pay(i.Kind == "S" ? "T" : "C", new Partner { Id = i.PartnerId }, d, rnd.Next(1, (int)i.Total + 1000), i); break;
                    case 3: t.Pay(kind == "S" ? "T" : "C", who, d, rnd.Next(1, 5_000_000)); break;
                    case 4 when inv.Count > 0: var x = inv[rnd.Next(inv.Count)]; t.B.DeleteInvoice(x.Id); inv.Remove(x); break;
                    case 5: long v = rnd.Next(1, 999_999); t.B.SaveJournal(new Journal { Date = d, Description = "x", Lines = [new() { Account = "632", Debit = v }, new() { Account = "156", Credit = v }] }); break;
                }
            }
            catch (UserError) { refused++; }
        }
        Assert.InRange(refused, 1, 100);
        var r = new Reports(t.B); DateTime from = new(2026, 4, 1), to = new(2026, 9, 30);
        var tb = r.TrialBalance(from, to).Rows[^1].Cells;
        Assert.Equal(tb[2], tb[3]); Assert.Equal(tb[4], tb[5]); Assert.Equal(tb[6], tb[7]);
        foreach (var at in new[] { from, to })
        {
            var f = r.BalanceFigures(at);
            Assert.Equal(f.Where(x => x.Key.group == "A").Sum(x => x.Value), f.Where(x => x.Key.group != "A").Sum(x => x.Value));
            Assert.Equal(t.B.Balance("131", at), r.Aging("S", at).Rows[^1].Cells[7]);
            Assert.Equal(-t.B.Balance("331", at), r.Aging("P", at).Rows[^1].Cells[7]);
        }
        Assert.Equal(-(t.B.Balance("5", to) + t.B.Balance("6", to)), r.ProfitFigures(new(2026, 1, 1), to)["60"]);
    }
}

public class InstallerTests
{
    [Fact]
    public void InstallUpdateUninstall()
    {
        var root = Path.Combine(Path.GetTempPath(), "skt cài đặt " + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        var i = SoKeToan.App.Installer.ForTest(root); var src = Path.Combine(root, "CaiDat-SoKeToan.exe"); var link = Path.Combine(root, "Desktop", SoKeToan.App.Installer.LinkName);
        File.WriteAllText(src, "v1"); i.Install(src);
        Assert.True(i.Installed && File.Exists(link) && File.Exists(Path.Combine(root, "StartMenu", SoKeToan.App.Installer.LinkName)));
        File.WriteAllText(src, "v2"); i.Install(src); Assert.Equal("v2", File.ReadAllText(i.Exe));
        File.WriteAllText(src, "v3");
        using (File.Open(i.Exe, FileMode.Open, FileAccess.Read, FileShare.Read)) Assert.Contains("đang mở", Assert.Throws<UserError>(() => i.Install(src)).Message);
        Assert.Equal("v2", File.ReadAllText(i.Exe)); // the working version survives a refused update
        i.Uninstall(); Assert.False(File.Exists(link));
        for (int n = 0; n < 60 && Directory.Exists(Path.Combine(root, "Programs")); n++) Thread.Sleep(200);
        Assert.False(Directory.Exists(Path.Combine(root, "Programs")));
        Assert.Null(Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\SoKeToan-Test"));
        Directory.Delete(root, true);
    }
}

public class FileTests
{
    static IEnumerable<Report> All(Reports r, Books b)
    {
        DateTime a = new(2026, 11, 1), z = new(2026, 11, 30);
        yield return r.ProfitAndLoss(a, z); yield return r.BalanceSheet(a, z); yield return r.TrialBalance(a, z); yield return r.GeneralJournal(a, z);
        yield return r.Ledger("111", a, z); yield return r.PartnerStatement(b.Partners().First(p => p.IsCustomer).Id, a, z);
        yield return r.Aging("S", z); yield return r.Aging("P", z); yield return r.VatList("S", a, z); yield return r.VatList("P", a, z);
        yield return r.VatSummary(a, z); yield return r.ForeignOpen(z); yield return r.ForeignLedger("1122", "USD", a, z); yield return r.StockMovement(a, z); yield return r.StockOnHand(z); yield return r.PayrollTable(b.GetPayroll("2026-11"));
    }

    internal static void CheckReports(int half)
    {
        using var t = new TempBooks(sample: new(2026, 12, 31)); int n = 0, formulas = 0;
        var all = All(new Reports(t.B), t.B).ToList(); Assert.Equal(16, all.Count);
        foreach (var rep in all.Skip(half * 8).Take(8))
        {
            var x = Path.Combine(t.Dir, $"r{n}.xlsx"); ExcelFiles.Save(rep, t.B.Company, x);
            var pdf = Path.Combine(t.Dir, $"r{n++}.pdf"); PdfFiles.Save(rep, t.B.Company, pdf);
            Assert.True(new FileInfo(pdf).Length > 5000);
            using var wb = new XLWorkbook(x); wb.RecalculateAllFormulas(); var ws = wb.Worksheet(1);
            for (int i = 0; i < rep.Rows.Count; i++)
                for (int c = 0; c < rep.Columns.Count; c++)
                    if (ws.Cell(8 + i, c + 1) is { HasFormula: true } cell) { formulas++; Assert.Equal((double)(long)rep.Rows[i].Cells[c]!, cell.Value.GetNumber()); }
        }
        Assert.Equal(8, n); Assert.True(formulas > 15, $"{formulas}");
    }

    [Fact]
    public void ListsRoundTripThroughExcel()
    {
        using var t = new TempBooks(sample: new(2026, 11, 20)); var f = Path.Combine(t.Dir, "l.xlsx");
        var before = t.B.Partners(); ExcelLists.Partners.Export(before, f);
        var into = new List<Partner>(); Assert.Equal((6, 0), ExcelLists.Partners.Import(f, into));
        Assert.Equal(before.Select(p => (p.Code, p.Name, p.TaxCode, p.IsCustomer)), into.Select(p => (p.Code, p.Name, p.TaxCode, p.IsCustomer)));
        Assert.Equal((0, 6), ExcelLists.Partners.Import(f, into));
        ExcelLists.Products.Export(t.B.Products(), f); var pr = new List<Product>(); ExcelLists.Products.Import(f, pr);
        Assert.Equal(t.B.Products().Select(p => (p.Code, p.SalePrice, p.VatRate)), pr.Select(p => (p.Code, p.SalePrice, p.VatRate)));
        ExcelLists.Employees.Export(t.B.Employees(), f); var em = new List<Employee>(); ExcelLists.Employees.Import(f, em);
        Assert.Equal(t.B.Employees().Select(p => (p.Code, p.BaseSalary, p.Dependents)), em.Select(p => (p.Code, p.BaseSalary, p.Dependents)));
        Assert.Throws<UserError>(() => ExcelLists.Employees.Import(Path.Combine(t.Dir, "l.xlsx").Replace("l.xlsx", "data.db"), em));
    }

    [Fact]
    public void Vouchers()
    {
        using var t = new TempBooks(sample: new(2026, 12, 31)); var co = t.B.Company; var i = t.B.GetInvoice(t.B.Invoices("S", new(2026, 1, 1), new(2026, 12, 31))[0].Id);
        PdfFiles.SaveInvoice(i, t.B.Partners().Single(p => p.Id == i.PartnerId), co, Path.Combine(t.Dir, "i.pdf"));
        PdfFiles.SaveVoucher(t.B.CashVouchers(new(2026, 1, 1), new(2026, 12, 31))[0], "", co, Path.Combine(t.Dir, "v.pdf"));
        PdfFiles.SavePayslips(t.B.GetPayroll("2026-11"), t.B.ParamsFor("2026-11"), co, Path.Combine(t.Dir, "p.pdf"));
        var ex = t.B.GetInvoice(t.B.Invoices("S", new(2026, 1, 1), new(2026, 12, 31)).First(x => x.IsForeign).Id); PdfFiles.SaveCommercialInvoice(ex, t.B.Partners().Single(p => p.Id == ex.PartnerId), t.B.Products().ToDictionary(p => p.Id), co, Path.Combine(t.Dir, "c.pdf"));
        if (Environment.GetEnvironmentVariable("SKT_KEEP") is { } keep)
        {
            Directory.CreateDirectory(keep); int n = 0;
            foreach (var f in new[] { "i", "v", "p", "c" }) File.Copy(Path.Combine(t.Dir, f + ".pdf"), Path.Combine(keep, f + ".pdf"), true);
            foreach (var r in All(new Reports(t.B), t.B)) { PdfFiles.Save(r, co, Path.Combine(keep, $"r{n}.pdf")); ExcelFiles.Save(r, co, Path.Combine(keep, $"r{n++}.xlsx")); }
        }
    }
}

// Two classes so the halves run side by side.
public class ReportFilesATests { [Fact] public void ExportAndExcelFormulasAgree() => FileTests.CheckReports(0); }
public class ReportFilesBTests { [Fact] public void ExportAndExcelFormulasAgree() => FileTests.CheckReports(1); }
