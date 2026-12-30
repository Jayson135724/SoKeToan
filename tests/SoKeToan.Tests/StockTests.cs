using Dapper;
using SoKeToan.Core;

namespace SoKeToan.Tests;

public class StockTests
{
    static readonly DateTime D = new(2026, 11, 10), End = new(2026, 11, 30);

    sealed class Shop : IDisposable
    {
        public readonly TempBooks T = new(); public readonly Stock S; public readonly Product Rice; public readonly long A, B; readonly Partner c, n;
        public Shop()
        {
            S = new(T.B); c = T.Customer(); n = T.Supplier();
            S.SaveWarehouses([new() { Code = "A", Name = "Kho A" }, new() { Code = "B", Name = "Kho B" }]); (A, B) = (S.Warehouses()[0].Id, S.Warehouses()[1].Id);
            T.B.SaveProducts([new() { Code = "G", Name = "Gạo", Unit = "kg", Stocked = true, Conversions = "Tấn=1000; Bao=50" }]); Rice = T.B.Products()[0];
        }
        public Invoice Trade(string kind, DateTime d, long w, decimal qty, string unit, decimal price, bool deduct = true)
        {
            var l = new InvoiceLine { ProductId = Rice.Id, Description = "Gạo", Unit = unit, Qty = qty, Price = price, VatRate = 5, WarehouseId = w, Account = kind == "S" ? "5111" : "156" }; Books.ComputeLine(l);
            var i = new Invoice { Kind = kind, PartnerId = (kind == "S" ? c : n).Id, Date = d, DueDate = d, VatDeductible = deduct, Lines = [l] }; T.B.SaveInvoice(i); return i;
        }
        public StockDoc Doc(string kind, DateTime d, long from, long? to, decimal qty, decimal received = 0, long value = 0, string unit = "Tấn")
        {
            var x = new StockDoc { Kind = kind, Date = d, WarehouseId = from, ToWarehouseId = to, Lines = [new() { ProductId = Rice.Id, Unit = unit, Qty = qty, Received = received, Value = value }] }; S.SaveDoc(x); return x;
        }
        public void Dispose() => T.Dispose();
    }

    [Fact] // (100m + 360m) / 40 t = 11.5m a ton
    public void AverageCostByHand()
    {
        using var s = new Shop();
        s.Doc("TD", new(2026, 10, 31), s.A, null, 10, value: 100_000_000);
        s.T.B.SaveJournal(new Journal { Source = "OPEN", Date = new(2026, 10, 31), Lines = [new() { Account = "156", Debit = 100_000_000 }, new() { Account = "4111", Credit = 100_000_000 }] });
        s.Trade("P", D, s.A, 30, "tấn", 12_000_000);
        s.Doc("CK", D, s.A, s.B, 20, 19.9m);
        s.Trade("S", D.AddDays(1), s.B, 300, "Bao", 700_000); // 15 t
        Assert.Equal(172_500_000 + 1_150_000, s.S.PostCosts(D));
        Assert.Equal((20_000_000, 4_900_000), (s.S.OnHand(End)[(s.Rice.Id, s.A)], s.S.OnHand(End)[(s.Rice.Id, s.B)]));
        Assert.Equal((173_650_000, 286_350_000), (s.T.B.Balance("632", End), s.T.B.Balance("156", End)));
        // A late November invoice, then December: posting December brings November up to date as well.
        s.Trade("P", End, s.A, 10, "Tấn", 13_000_000); s.Trade("S", new(2026, 12, 5), s.A, 5000, "kg", 15_000); s.S.PostCosts(new(2026, 12, 9));
        Assert.All(s.S.Reconcile(D).Concat(s.S.Reconcile(new(2026, 12, 1))), r => Assert.Equal(r.ledger, r.stock));
        s.S.PostCosts(new(2026, 12, 9)); Assert.Equal(2, s.T.B.Journals(D.AddMonths(-3), D.AddMonths(3)).Count(j => j.Source == "COGS"));
    }

    [Fact]
    public void SellingEverythingLeavesNoValue()
    {
        using var s = new Shop(); s.Trade("P", D, s.A, 3, "kg", 33.33m, deduct: false); s.Trade("S", D, s.A, 3, "kg", 50); s.S.PostCosts(D);
        Assert.Equal((0, 0), (s.T.B.Balance("156", End), s.S.Costs(D)[0].CloseValue)); Assert.Equal(105, s.T.B.Balance("632", End)); // 100 + 5 non-deductible VAT
    }

    [Fact]
    public void Refusals()
    {
        using var s = new Shop();
        Assert.Contains("Quy đổi", Assert.Throws<UserError>(() => s.Trade("P", D, s.A, 1, "Thùng", 1)).Message);
        s.Trade("P", D, s.A, 1, "Tấn", 10_000_000); s.Trade("S", D, s.A, 1.5m, "Tấn", 12_000_000);
        Assert.Contains("500 kg", Assert.Throws<UserError>(() => s.S.PostCosts(D)).Message);
        Assert.Throws<UserError>(() => s.Doc("CK", D, s.A, s.A, 1, 1)); Assert.Throws<UserError>(() => s.Doc("CK", D, s.A, s.B, 1, -1));
        var p = s.T.B.Products(); p[0].Unit = "g"; Assert.Throws<UserError>(() => s.T.B.SaveProducts(p));
        p = s.T.B.Products(); p[0].Conversions = "Tấn"; Assert.Throws<UserError>(() => s.T.B.SaveProducts(p));
        Assert.Throws<UserError>(() => s.S.SaveWarehouses([]));
        var co = s.T.B.Company; co.LockDate = End; s.T.B.SaveCompany(co); Assert.Throws<UserError>(() => s.Doc("KK", D, s.A, null, 1));
    }

    [Fact]
    public void AvailableLooksAhead()
    {
        using var s = new Shop(); s.Trade("P", D, s.A, 10, "Tấn", 1); var sold = s.Trade("S", D.AddDays(5), s.A, 8, "Tấn", 1);
        Assert.Equal(0, s.S.Available(s.Rice.Id, s.A, D.AddDays(-1)));       // nothing there yet
        Assert.Equal(2_000_000, s.S.Available(s.Rice.Id, s.A, D.AddDays(1))); // 8 t are already promised for later
        Assert.Equal(10_000_000, s.S.Available(s.Rice.Id, s.A, D.AddDays(1), exceptInvoice: sold.Id)); Assert.Equal(0, s.S.Available(s.Rice.Id, s.B, D));
    }

    [Fact]
    public void BothReadingsAreShown()
    {
        var p = new Product { Name = "Gạo", Unit = "kg", Conversions = "Tấn=1000; Bao=50" };
        Assert.Equal("25.500 kg (25,5 Tấn)", Units.Text(p, Units.ToStock(p, "Tấn", 25.5m))); Assert.Equal("25.500.000 kg (25.500 Tấn)", Units.Text(p, Units.ToStock(p, "Tấn", 25500))); Assert.Equal("30 kg", Units.Text(p, 30_000));
    }

    [Theory]
    [InlineData(1)] [InlineData(2)] [InlineData(3)]
    public void RandomTradingMatchesLedger(int seed)
    {
        using var s = new Shop(); var r = new Random(seed); var start = new DateTime(2026, 1, 1); s.Trade("P", start, s.A, 900, "Tấn", 12_345_678); s.Doc("CK", start, s.A, s.B, 450, 449.5m);
        for (int k = 0; k < 90; k++)
        {
            var d = start.AddDays(r.Next(180)); long w = r.Next(2) == 0 ? s.A : s.B; decimal q = r.Next(1, 4000) / 1000m;
            switch (r.Next(5))
            {
                case 0: s.Trade("P", d, w, q, "Tấn", r.Next(9_000_000, 16_000_000), r.Next(4) > 0); break;
                case 1 or 2: s.Trade("S", d, w, r.Next(1, 60), "Bao", 900_000); break;
                case 3: s.Doc("CK", d, w, w == s.A ? s.B : s.A, q, q * 0.995m); break;
                default: s.Doc("KK", d, w, null, r.Next(-50, 50) is 0 ? 1 : r.Next(-50, -1), unit: "kg"); break;
            }
        }
        var last = new DateTime(2026, 6, 1); s.S.PostCosts(last);
        for (int m = 1; m <= 6; m++) Assert.All(s.S.Reconcile(new(2026, m, 1)), x => Assert.Equal(x.ledger, x.stock));
        var rep = new Reports(s.T.B).StockMovement(new(2026, 2, 1), new(2026, 5, 9)).Rows[0].Cells;
        Assert.Equal((decimal)rep[2]! + (decimal)rep[4]! - (decimal)rep[6]! - (decimal)rep[8]!, (decimal)rep[10]!); Assert.Equal((long)rep[3]! + (long)rep[5]! - (long)rep[7]! - (long)rep[9]!, (long)rep[11]!);
        Assert.Equal(s.S.OnHand(new(2026, 5, 31)).Values.Sum() / 1000m, (decimal)rep[10]!);
    }

    [Fact]
    public void SampleCompanyAddsUp()
    {
        using var t = new TempBooks(sample: new(2026, 12, 31)); var s = new Stock(t.B);
        for (int m = 10; m <= 12; m++) Assert.All(s.Reconcile(new(2026, m, 1)), x => Assert.Equal(x.ledger, x.stock));
        Assert.All(s.OnHand(new(2026, 12, 31)), x => Assert.True(x.Value >= 0)); Assert.True(new Reports(t.B).ProfitFigures(new(2026, 12, 1), new(2026, 12, 31))["60"] > 0);
    }

    [Theory] [InlineData(1)] [InlineData(5)] [InlineData(28)] // the sample must also work early in a month
    public void SampleWorksOnAnyDay(int day) { using var t = new TempBooks(sample: new(2027, 2, day)); }

    [Fact]
    public void UpgradesVersion1Books()
    {
        using var t = new TempBooks(); var c = t.Customer(); t.Inv("S", c, D, 1_000_000); var path = t.B.Db.Path; var file = Path.Combine(t.Dir, "v1.db");
        t.B.Db.BackupTo(file);
        using (var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={file};Pooling=False"))
        {
            db.Open(); foreach (var (tb, cols) in new[] { ("product", "name_en"), ("invoice", "currency rate fx_total contract_no incoterm port_loading port_discharge payment_terms vessel"), ("invoice_line", "fx_amount fx_vat"), ("cash", "currency rate fx_amount prepaid"), ("journal_line", "currency fx") }) foreach (var col in cols.Split(' ')) db.Execute($"ALTER TABLE {tb} DROP COLUMN {col}");
            db.Execute("DROP INDEX ix_cash_invoice; DROP VIEW stock_move; DROP TABLE stock_line; DROP TABLE stock_doc; DROP INDEX ix_il_product; ALTER TABLE invoice_line DROP COLUMN base_qty; ALTER TABLE invoice_line DROP COLUMN warehouse_id; ALTER TABLE product DROP COLUMN stocked; ALTER TABLE product DROP COLUMN conversions; ALTER TABLE product DROP COLUMN stock_account; DROP TABLE warehouse; PRAGMA user_version=1;");
        }
        File.Copy(file, file + ".skt");
        using (var up = new Database(file)) { var b = new Books(up); Assert.Equal(1_100_000, b.Balance("131", D)); Assert.Single(b.GetInvoice(1).Lines); Assert.Empty(new Stock(b).Warehouses()); }
        Assert.True(File.Exists(file + ".truoc-nang-cap-v3.skt"));
        t.B.Db.RestoreFrom(file + ".skt"); Assert.Empty(new Stock(t.B).Warehouses()); // an old backup restores into the new version
    }
}
