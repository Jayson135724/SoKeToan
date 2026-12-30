using System.Data;
using Dapper;

namespace SoKeToan.Core;

public class Warehouse : GridRow
{
    public long Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Address { get; set; } = "";
    public string Keeper { get; set; } = "";
    public string Display => $"{Code} - {Name}";
}

public class StockDoc
{
    public const string Transfer = "CK", Adjust = "KK", Opening = "TD";
    public long Id { get; set; }
    public string Kind { get; set; } = Transfer;
    public string Number { get; set; } = "";
    public DateTime Date { get; set; } = DateTime.Today;
    public long WarehouseId { get; set; }
    public long? ToWarehouseId { get; set; }
    /// <summary>Account that carries losses, surpluses and count differences.</summary>
    public string Account { get; set; } = "632";
    public string Note { get; set; } = "";
    public string WarehouseName { get; set; } = "";
    public string ToName { get; set; } = "";
    public List<StockLine> Lines { get; set; } = [];
    public string KindName => Kind switch { Transfer => "Chuyển kho", Adjust => "Điều chỉnh", _ => "Tồn đầu kỳ" };
    public string Where => Kind == Transfer ? $"{WarehouseName} → {ToName}" : WarehouseName;
}

public class StockLine : GridRow
{
    public long ProductId { get; set; }
    public string Unit { get; set; } = "";
    /// <summary>Transfer: loaded. Adjustment: added (+) or removed (-). Opening: on hand.</summary>
    public decimal Qty { get; set; }
    /// <summary>Transfer only: weight received at the other end.</summary>
    public decimal Received { get; set; }
    /// <summary>Opening only: total value.</summary>
    public long Value { get; set; }
    public string Note { get; set; } = "";
    public long BaseQty { get; set; }
    public long BaseReceived { get; set; }
    /// <summary>Screen only, for stock counts.</summary>
    public decimal Book { get; set; }
    public decimal Counted { get; set; }
    /// <summary>Screen text only.</summary>
    public string BaseText { get; set; } = "";
}

/// <summary>One product in one month: what came in, what went out, and at which average cost.</summary>
public class CostMonth
{
    public long ProductId { get; set; }
    public DateTime Month { get; set; }
    public long OpenQty, OpenValue, InQty, InValue, SaleQty, SaleValue, CloseQty, CloseValue;
    /// <summary>Net loss per account; negative is a surplus.</summary>
    public Dictionary<string, (long qty, long value)> Adjust { get; } = [];
    public long AdjustQty => Adjust.Sum(a => a.Value.qty);
    public long AdjustValue => Adjust.Sum(a => a.Value.value);
}

/// <summary>Warehouse stock. Movements are read from invoices and stock slips, so the two can never disagree.</summary>
public class Stock(Books books)
{
    IDbConnection C => books.Db.Conn;

    public List<Warehouse> Warehouses() => C.Query<Warehouse>("SELECT * FROM warehouse ORDER BY code").AsList();

    public void SaveWarehouses(List<Warehouse> all)
    {
        Books.Check(all, w => w.Code, w => w.Name, "kho");
        books.SaveList("warehouse", all, w => w.Id, (w, id) => w.Id = id, w => w.Name, "code=@Code,name=@Name,address=@Address,keeper=@Keeper",
            "INSERT INTO warehouse(code,name,address,keeper) VALUES(@Code,@Name,@Address,@Keeper)");
    }

    // ---------- Slips ----------

    public List<StockDoc> Docs(DateTime from, DateTime to) => C.Query<StockDoc>("""
        SELECT d.*, w.name warehouse_name, COALESCE(t.name,'') to_name FROM stock_doc d JOIN warehouse w ON w.id=d.warehouse_id LEFT JOIN warehouse t ON t.id=d.to_warehouse_id
        WHERE d.date BETWEEN @from AND @to ORDER BY d.date DESC, d.id DESC
        """, new { from, to }).AsList();

    public StockDoc GetDoc(long id)
    {
        var d = C.QuerySingle<StockDoc>("SELECT d.*, w.name warehouse_name, COALESCE(t.name,'') to_name FROM stock_doc d JOIN warehouse w ON w.id=d.warehouse_id LEFT JOIN warehouse t ON t.id=d.to_warehouse_id WHERE d.id=@id", new { id });
        d.Lines = C.Query<StockLine>("SELECT * FROM stock_line WHERE doc_id=@id ORDER BY id", new { id }).AsList();
        return d;
    }

    public void SaveDoc(StockDoc d)
    {
        bool transfer = d.Kind == StockDoc.Transfer;
        if (d.WarehouseId == 0) throw new UserError(transfer ? "Vui lòng chọn kho xuất." : "Vui lòng chọn kho.");
        if (transfer && (d.ToWarehouseId ?? 0) == 0) throw new UserError("Vui lòng chọn kho nhận.");
        if (transfer && d.ToWarehouseId == d.WarehouseId) throw new UserError("Kho xuất và kho nhận phải khác nhau.");
        if (!transfer) d.ToWarehouseId = null;
        if (d.Lines.Count == 0) throw new UserError("Phiếu cần ít nhất một dòng hàng hóa.");
        books.Posting(d.Account, "tài khoản hao hụt, chênh lệch");
        var products = books.Products().ToDictionary(p => p.Id); int n = 0;
        foreach (var l in d.Lines)
        {
            n++;
            if (!products.TryGetValue(l.ProductId, out var p) || !p.Stocked) throw new UserError($"Dòng {n}: chọn hàng hóa có theo dõi kho.");
            l.BaseQty = Units.ToStock(p, l.Unit, l.Qty); l.BaseReceived = transfer ? Units.ToStock(p, l.Unit, l.Received) : 0;
            if (l.BaseQty == 0) throw new UserError($"Dòng {n}: chưa nhập số lượng.");
            if (d.Kind != StockDoc.Adjust && (l.BaseQty < 0 || l.BaseReceived < 0)) throw new UserError($"Dòng {n}: số lượng không được âm.");
            if (l.Value < 0) throw new UserError($"Dòng {n}: giá trị không được âm.");
            if (d.Kind != StockDoc.Opening) l.Value = 0;
        }
        (d.Id, d.Number) = books.InTx(tx =>
        {
            books.CheckOpen(d.Date, tx);
            if (d.Id != 0) books.CheckOpen(C.ExecuteScalar<DateTime>("SELECT date FROM stock_doc WHERE id=@Id", d, tx), tx);
            var number = d.Number;
            if (number == "") number = d.Kind + (C.ExecuteScalar<long>("SELECT COALESCE(MAX(CAST(substr(number,3) AS INTEGER)),0) FROM stock_doc WHERE kind=@Kind", d, tx) + 1).ToString("00000");
            var row = new { d.Id, d.Kind, number, d.Date, d.WarehouseId, d.ToWarehouseId, d.Account, d.Note };
            long id = d.Id;
            if (id == 0)
                id = C.ExecuteScalar<long>("INSERT INTO stock_doc(kind,number,date,warehouse_id,to_warehouse_id,account,note) VALUES(@Kind,@number,@Date,@WarehouseId,@ToWarehouseId,@Account,@Note) RETURNING id", row, tx);
            else
                C.Execute("UPDATE stock_doc SET date=@Date,warehouse_id=@WarehouseId,to_warehouse_id=@ToWarehouseId,account=@Account,note=@Note WHERE id=@Id; DELETE FROM stock_line WHERE doc_id=@Id;", row, tx);
            foreach (var l in d.Lines)
                C.Execute("INSERT INTO stock_line(doc_id,product_id,unit,qty,received,value,note,base_qty,base_received) VALUES(@id,@ProductId,@Unit,@Qty,@Received,@Value,@Note,@BaseQty,@BaseReceived)",
                    new { id, l.ProductId, l.Unit, l.Qty, l.Received, l.Value, l.Note, l.BaseQty, l.BaseReceived }, tx);
            return (id, number);
        });
    }

    public void DeleteDoc(long id) => books.InTx(tx =>
    {
        books.CheckOpen(C.ExecuteScalar<DateTime>("SELECT date FROM stock_doc WHERE id=@id", new { id }, tx), tx);
        C.Execute("DELETE FROM stock_doc WHERE id=@id", new { id }, tx);
        return 0;
    });

    // ---------- Quantities ----------

    /// <summary>Quantity on hand per product and warehouse at the end of a day.</summary>
    public Dictionary<(long product, long warehouse), long> OnHand(DateTime asOf) =>
        C.Query<(long p, long w, long q)>("SELECT product_id,warehouse_id,SUM(qty) FROM stock_move WHERE date<=@asOf GROUP BY product_id,warehouse_id", new { asOf })
            .ToDictionary(x => (x.p, x.w), x => x.q);

    /// <summary>
    /// Lowest balance from a day onward, without one document. Taking out more than this would
    /// leave the warehouse negative on that day or on a later one.
    /// </summary>
    public long Available(long product, long warehouse, DateTime from, long exceptInvoice = 0, long exceptDoc = 0)
    {
        var days = C.Query<(DateTime d, long q)>("""
            SELECT date,SUM(qty) FROM stock_move WHERE product_id=@product AND warehouse_id=@warehouse
            AND NOT (source='I' AND doc_id=@exceptInvoice) AND NOT (source='S' AND doc_id=@exceptDoc) GROUP BY date ORDER BY date
            """, new { product, warehouse, exceptInvoice, exceptDoc });
        long bal = 0; long? min = null;
        foreach (var (d, q) in days)
        {
            if (d > from) min = Math.Min(min ?? bal, bal);
            bal += q;
            if (d >= from) min = Math.Min(min ?? bal, bal);
        }
        return min ?? bal;
    }

    /// <summary>Largest quantity ever used on one line for a product, to spot a slipped decimal mark.</summary>
    public long LargestLine(long product, long exceptInvoice) => C.ExecuteScalar<long>(
        "SELECT COALESCE(MAX(ABS(base_qty)),0) FROM invoice_line WHERE product_id=@product AND invoice_id<>@exceptInvoice", new { product, exceptInvoice });

    // ---------- Cost ----------

    static DateTime MonthOf(DateTime d) => new(d.Year, d.Month, 1);

    /// <summary>
    /// Monthly weighted average cost per product across all warehouses, from the first movement to the given month.
    /// Average = (opening value + purchases) / (opening quantity + purchased quantity).
    /// </summary>
    public List<CostMonth> Costs(DateTime month, bool strict = false)
    {
        month = MonthOf(month);
        var rows = C.Query<(long p, string m, string kind, string? acc, long q, long v)>("""
            SELECT product_id,substr(date,1,7),kind,account,SUM(qty),SUM(value) FROM stock_move WHERE date<@end GROUP BY 1,2,3,4
            """, new { end = month.AddMonths(1) }).ToList();
        var result = new List<CostMonth>();
        foreach (var g in rows.GroupBy(r => r.p))
        {
            long qty = 0, value = 0;
            for (var m = DateTime.ParseExact(g.Min(r => r.m)! + "-01", "yyyy-MM-dd", null); m <= month; m = m.AddMonths(1))
            {
                var key = m.ToString("yyyy-MM"); var now = g.Where(r => r.m == key).ToList();
                var c = new CostMonth { ProductId = g.Key, Month = m, OpenQty = qty, OpenValue = value };
                c.InQty = now.Where(r => r.kind == "IN").Sum(r => r.q); c.InValue = now.Where(r => r.kind == "IN").Sum(r => r.v);
                c.SaleQty = -now.Where(r => r.kind == "SALE").Sum(r => r.q);
                var adj = now.Where(r => r.kind == "ADJ" && r.q != 0).ToList(); long adjQty = -adj.Sum(r => r.q);
                long have = c.OpenQty + c.InQty, worth = c.OpenValue + c.InValue, outQty = c.SaleQty + adjQty;
                c.CloseQty = have - outQty;
                if (strict && c.CloseQty < 0)
                {
                    var p = books.Products().Single(x => x.Id == g.Key);
                    throw new UserError($"{p.Name}: tháng {m:MM/yyyy} xuất nhiều hơn tồn {Units.Text(p, -c.CloseQty)}. Kiểm tra lại hóa đơn mua, bán và phiếu kho trước khi tính giá vốn.");
                }
                long At(long q) => have <= 0 ? 0 : (long)Math.Round((decimal)worth * q / have, 0, MidpointRounding.AwayFromZero);
                // When everything has left, the last đồng leaves too.
                long outValue = c.CloseQty == 0 ? worth : At(outQty);
                c.SaleValue = adj.Count == 0 ? outValue : At(c.SaleQty);
                long left = outValue - c.SaleValue;
                for (int i = 0; i < adj.Count; i++)
                {
                    long v = i == adj.Count - 1 ? left : At(-adj[i].q); left -= v;
                    c.Adjust[adj[i].acc!] = (-adj[i].q, v);
                }
                c.CloseValue = worth - outValue;
                (qty, value) = (c.CloseQty, c.CloseValue);
                result.Add(c);
            }
        }
        return result;
    }

    /// <summary>
    /// Posts cost of goods sold and losses for every open month up to the given one. Running it again replaces
    /// the earlier entries, so late or corrected documents are picked up. Returns the total posted for that month.
    /// </summary>
    public long PostCosts(DateTime month)
    {
        month = MonthOf(month);
        var costs = Costs(month, strict: true);
        if (costs.Count == 0) throw new UserError($"Chưa có phát sinh kho nào đến tháng {month:MM/yyyy}.");
        var acc = books.Products().ToDictionary(p => p.Id, p => p.StockAccount); var locked = books.Company.LockDate;
        long total = 0;
        books.InTx(tx =>
        {
            foreach (var g in costs.GroupBy(c => c.Month).OrderBy(g => g.Key))
            {
                var end = g.Key.AddMonths(1).AddDays(-1);
                if (locked is { } l && end <= l) continue;
                var number = "GV" + g.Key.ToString("yyyyMM");
                C.Execute("DELETE FROM journal WHERE number=@number AND source='COGS'", new { number }, tx);
                var post = new Dictionary<string, long>(); // debit positive
                void Add(string a, long v) => post[a] = post.GetValueOrDefault(a) + v;
                foreach (var c in g)
                {
                    Add("632", c.SaleValue); foreach (var (a, x) in c.Adjust) Add(a, x.value);
                    Add(acc[c.ProductId], -c.SaleValue - c.AdjustValue);
                }
                if (post.All(p => p.Value == 0)) continue;
                books.WriteJournal(new Journal
                {
                    Number = number, Date = end, Source = "COGS", Description = $"Giá vốn hàng bán và hao hụt tháng {g.Key:MM/yyyy}",
                    Lines = post.Where(p => p.Value != 0).OrderBy(p => p.Value < 0).Select(p => new JournalLine { Account = p.Key, Debit = Math.Max(p.Value, 0), Credit = Math.Max(-p.Value, 0) }).ToList(),
                }, tx);
                if (g.Key == month) total = g.Sum(c => c.SaleValue + c.AdjustValue);
            }
            return 0;
        });
        return total;
    }

    /// <summary>Stock value by slips against the ledger, per stock account, after costs are posted for the month.</summary>
    public List<(string account, long stock, long ledger)> Reconcile(DateTime month)
    {
        var end = MonthOf(month).AddMonths(1).AddDays(-1); var products = books.Products().ToDictionary(p => p.Id);
        return Costs(month).Where(c => c.Month == MonthOf(month)).GroupBy(c => products[c.ProductId].StockAccount)
            .Select(g => (g.Key, g.Sum(c => c.CloseValue), books.Balance(g.Key, end))).ToList();
    }
}
