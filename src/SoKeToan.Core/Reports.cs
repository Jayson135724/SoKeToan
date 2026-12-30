using System.Data;
using Dapper;

namespace SoKeToan.Core;

public enum ColKind { Text, Center, Money, Number, Date }
public enum RowStyle { Normal, Bold, Section }

public record ReportColumn(string Name, ColKind Kind, double Width);

public class ReportRow(object?[] cells, RowStyle style = RowStyle.Normal)
{
    public object?[] Cells { get; } = cells;
    public RowStyle Style { get; } = style;
    /// <summary>Row code other rows can refer to, e.g. "10".</summary>
    public string? Key { get; init; }
    /// <summary>This row's money cells are the signed sum of other rows. Excel export writes them as formulas.</summary>
    public (int sign, string key)[]? Expr { get; init; }
    /// <summary>Columns holding the total of all normal rows above.</summary>
    public int[]? SumColumns { get; init; }
}

public class Report
{
    public string Title { get; set; } = "";
    public string Subtitle { get; set; } = "";
    public bool Landscape { get; set; }
    public string Note { get; set; } = "";
    public List<ReportColumn> Columns { get; } = [];
    public List<ReportRow> Rows { get; } = [];

    public Report Col(string name, ColKind kind, double width) { Columns.Add(new(name, kind, width)); return this; }
    public void Add(params object?[] cells) => Rows.Add(new ReportRow(cells));
    public void Section(string text) => Rows.Add(new ReportRow([text, .. new object?[Columns.Count - 1]], RowStyle.Section));

    /// <summary>Adds a total row that sums the given columns over every normal row so far.</summary>
    public void Total(string label, int labelColumn, params int[] columns)
    {
        var cells = new object?[Columns.Count];
        cells[labelColumn] = label;
        foreach (int c in columns) cells[c] = Rows.Where(r => r.Style == RowStyle.Normal).Sum(r => r.Cells[c] is long v ? v : 0);
        Rows.Add(new ReportRow(cells, RowStyle.Bold) { SumColumns = columns });
    }
}

public class Reports(Books books)
{
    IDbConnection C => books.Db.Conn;

    static string Period(DateTime from, DateTime to) => $"Từ ngày {from:dd/MM/yyyy} đến ngày {to:dd/MM/yyyy}";
    static long? NullIfZero(long v) => v == 0 ? null : v;
    public static string VatName(int rate) => rate < 0 ? "KCT" : rate + "%";

    Dictionary<string, long> Movement(DateTime from, DateTime to, string amount = "l.debit-l.credit", bool skipClosing = false) =>
        C.Query<(string acc, long v)>($"""
            SELECT l.account, SUM({amount}) FROM journal_line l JOIN journal j ON j.id=l.journal_id
            WHERE j.date BETWEEN @from AND @to {(skipClosing ? "AND " + Books.NotClosing : "")} GROUP BY l.account
            """, new { from, to }).ToDictionary(x => x.acc, x => x.v);

    static long Sum(Dictionary<string, long> d, params string[] prefixes) =>
        d.Where(x => prefixes.Any(p => x.Key.StartsWith(p))).Sum(x => x.Value);

    // ---------- Income statement (form B02-DNN) ----------

    public Dictionary<string, long> ProfitFigures(DateTime from, DateTime to)
    {
        var net = Movement(from, to, skipClosing: true);
        var debit = Movement(from, to, "l.debit", true);
        var credit = Movement(from, to, "l.credit", true);
        var f = new Dictionary<string, long>
        {
            ["01"] = Sum(credit, "511"), ["02"] = Sum(debit, "511"), ["11"] = Sum(net, "611", "631", "632"),
            ["21"] = -Sum(net, "515"), ["22"] = Sum(net, "635"), ["24"] = Sum(net, "642"),
            ["31"] = -Sum(net, "711"), ["32"] = Sum(net, "811"), ["51"] = Sum(net, "821"),
        };
        foreach (var (key, expr) in ProfitExpr) f[key] = expr.Sum(e => e.sign * f[e.key]);
        return f;
    }

    static readonly (string key, (int sign, string key)[] expr)[] ProfitExpr =
    [
        ("10", [(1, "01"), (-1, "02")]), ("20", [(1, "10"), (-1, "11")]),
        ("30", [(1, "20"), (1, "21"), (-1, "22"), (-1, "24")]), ("40", [(1, "31"), (-1, "32")]),
        ("50", [(1, "30"), (1, "40")]), ("60", [(1, "50"), (-1, "51")]),
    ];

    public Report ProfitAndLoss(DateTime from, DateTime to)
    {
        int days = (to - from).Days + 1;
        bool fullYear = from is { Month: 1, Day: 1 } && to is { Month: 12, Day: 31 } && from.Year == to.Year;
        // A full year is compared with last year, other periods with the same length just before.
        var (pf, pt) = fullYear ? (from.AddYears(-1), to.AddYears(-1)) : from.Day == 1 && to.AddDays(1).Day == 1
            ? (from.AddMonths(-Months(from, to)), from.AddDays(-1)) : (from.AddDays(-days), from.AddDays(-1));
        var now = ProfitFigures(from, to); var before = ProfitFigures(pf, pt);
        var r = new Report { Title = "BÁO CÁO KẾT QUẢ HOẠT ĐỘNG KINH DOANH", Subtitle = Period(from, to), Note = $"Kỳ trước: {pf:dd/MM/yyyy} đến {pt:dd/MM/yyyy}. Lập theo chỉ tiêu mẫu B02-DNN (Thông tư 133/2016/TT-BTC)." }
            .Col("Chỉ tiêu", ColKind.Text, 8).Col("Mã số", ColKind.Center, 1.3).Col("Kỳ này", ColKind.Money, 3).Col("Kỳ trước", ColKind.Money, 3);
        foreach (var (key, name) in new[]
        {
            ("01", "1. Doanh thu bán hàng và cung cấp dịch vụ"), ("02", "2. Các khoản giảm trừ doanh thu"),
            ("10", "3. Doanh thu thuần về bán hàng và cung cấp dịch vụ"), ("11", "4. Giá vốn hàng bán"),
            ("20", "5. Lợi nhuận gộp về bán hàng và cung cấp dịch vụ"), ("21", "6. Doanh thu hoạt động tài chính"),
            ("22", "7. Chi phí tài chính"), ("24", "8. Chi phí quản lý kinh doanh"),
            ("30", "9. Lợi nhuận thuần từ hoạt động kinh doanh"), ("31", "10. Thu nhập khác"), ("32", "11. Chi phí khác"),
            ("40", "12. Lợi nhuận khác"), ("50", "13. Tổng lợi nhuận kế toán trước thuế"),
            ("51", "14. Chi phí thuế thu nhập doanh nghiệp"), ("60", "15. Lợi nhuận sau thuế thu nhập doanh nghiệp"),
        })
        {
            var expr = ProfitExpr.FirstOrDefault(e => e.key == key).expr;
            r.Rows.Add(new ReportRow([name, key, now[key], before[key]], expr != null ? RowStyle.Bold : RowStyle.Normal) { Key = key, Expr = expr });
        }
        return r;
    }

    static int Months(DateTime from, DateTime to) => (to.Year - from.Year) * 12 + to.Month - from.Month + 1;

    // ---------- Balance sheet ----------

    static readonly (string group, string name, string[] prefixes)[] Fixed =
    [
        ("A", "Tiền và các khoản tương đương tiền", ["111", "112"]),
        ("A", "Đầu tư tài chính", ["121", "128", "228"]),
        ("A", "Hàng tồn kho", ["151", "152", "153", "154", "155", "156", "157"]),
        ("A", "Thuế GTGT được khấu trừ", ["133"]),
        ("A", "Tài sản cố định - nguyên giá", ["211"]),
        ("A", "Bất động sản đầu tư - nguyên giá", ["217"]),
        ("A", "Giá trị hao mòn lũy kế", ["214"]),
        ("A", "Xây dựng cơ bản dở dang", ["241"]),
        ("A", "Chi phí trả trước", ["242"]),
        ("A", "Dự phòng tổn thất tài sản", ["229"]),
        ("L", "Chi phí phải trả", ["335"]),
        ("L", "Vay và nợ thuê tài chính", ["341"]),
        ("L", "Dự phòng phải trả", ["352"]),
        ("L", "Quỹ khen thưởng, phúc lợi", ["353"]),
        ("L", "Quỹ phát triển khoa học và công nghệ", ["356"]),
        ("E", "Vốn đầu tư của chủ sở hữu", ["411"]),
        ("E", "Chênh lệch tỷ giá hối đoái", ["413"]),
        ("E", "Các quỹ thuộc vốn chủ sở hữu", ["418"]),
        ("E", "Cổ phiếu quỹ", ["419"]),
        ("E", "Lợi nhuận sau thuế chưa phân phối", ["421", "5", "6", "7", "8", "9"]),
    ];

    // Accounts that are an asset when in debit and a liability when in credit.
    static readonly (string prefix, string asset, string liability)[] TwoSided =
    [
        ("131", "Phải thu của khách hàng", "Người mua trả tiền trước"),
        ("331", "Trả trước cho người bán", "Phải trả người bán"),
        ("333", "Thuế và khoản khác phải thu Nhà nước", "Thuế và các khoản phải nộp Nhà nước"),
        ("334", "Phải thu khác", "Phải trả người lao động"),
        ("136", "Phải thu khác", "Phải trả khác"), ("138", "Phải thu khác", "Phải trả khác"), ("141", "Phải thu khác", "Phải trả khác"),
        ("336", "Phải thu khác", "Phải trả khác"), ("338", "Phải thu khác", "Phải trả khác"),
    ];

    /// <summary>Balance sheet amounts by line. Group A is assets, L liabilities, E equity.</summary>
    public Dictionary<(string group, string name), long> BalanceFigures(DateTime asOf)
    {
        // Receivables and payables are split per partner: one customer's advance must not hide another's debt.
        var balances = C.Query<(string acc, long net)>("""
            SELECT l.account, SUM(l.debit-l.credit) FROM journal_line l JOIN journal j ON j.id=l.journal_id
            WHERE j.date<=@asOf GROUP BY l.account, CASE WHEN l.account LIKE '131%' OR l.account LIKE '331%' THEN l.partner_id END
            """, new { asOf });
        var f = new Dictionary<(string, string), long>();
        foreach (var (acc, net) in balances)
        {
            var two = TwoSided.FirstOrDefault(t => acc.StartsWith(t.prefix));
            (string group, string name) line;
            if (two.prefix != null) line = net >= 0 ? ("A", two.asset) : ("L", two.liability);
            else if (Fixed.FirstOrDefault(x => x.prefixes.Any(acc.StartsWith)) is { group: not null } fx) line = (fx.group, fx.name);
            else line = acc[0] is '1' or '2' ? ("A", "Tài sản khác") : acc[0] == '3' ? ("L", "Phải trả khác") : ("E", "Vốn khác");
            f[line] = f.GetValueOrDefault(line) + (line.group == "A" ? net : -net);
        }
        return f;
    }

    public Report BalanceSheet(DateTime from, DateTime to)
    {
        var end = BalanceFigures(to); var start = BalanceFigures(from.AddDays(-1));
        var r = new Report { Title = "BÁO CÁO TÌNH HÌNH TÀI CHÍNH", Subtitle = $"Tại ngày {to:dd/MM/yyyy}", Note = "Bản rút gọn theo nhóm tài khoản, dùng để đối chiếu và quản lý." }
            .Col("Chỉ tiêu", ColKind.Text, 8).Col("Số cuối kỳ", ColKind.Money, 3).Col("Số đầu kỳ", ColKind.Money, 3);
        var order = TwoSided.Take(1).Select(t => t.asset).Concat(TwoSided.Select(t => t.asset)).Concat(TwoSided.Select(t => t.liability)).ToList();
        int n = 0;
        foreach (var (g, title, total) in new[] { ("A", "TÀI SẢN", "TỔNG CỘNG TÀI SẢN"), ("L", "NỢ PHẢI TRẢ", "Cộng nợ phải trả"), ("E", "VỐN CHỦ SỞ HỮU", "Cộng vốn chủ sở hữu") })
        {
            r.Section(title);
            var names = end.Keys.Concat(start.Keys).Where(k => k.group == g).Select(k => k.name).Distinct()
                .OrderBy(name => name.StartsWith("Tiền") ? -2 : order.Contains(name) && g == "A" ? -1 : 0)
                .ThenBy(name => Array.FindIndex(Fixed, x => x.name == name)).ThenBy(name => order.IndexOf(name));
            var keys = new List<(int, string)>();
            foreach (var name in names)
            {
                long e = end.GetValueOrDefault((g, name)), s = start.GetValueOrDefault((g, name));
                if (e == 0 && s == 0) continue;
                keys.Add((1, "r" + ++n));
                r.Rows.Add(new ReportRow([name, e, s]) { Key = "r" + n });
            }
            r.Rows.Add(new ReportRow([total, end.Where(x => x.Key.group == g).Sum(x => x.Value), start.Where(x => x.Key.group == g).Sum(x => x.Value)], RowStyle.Bold) { Key = g, Expr = [.. keys] });
        }
        r.Rows.Add(new ReportRow(["TỔNG CỘNG NGUỒN VỐN", end.Where(x => x.Key.group != "A").Sum(x => x.Value), start.Where(x => x.Key.group != "A").Sum(x => x.Value)], RowStyle.Bold) { Key = "LE", Expr = [(1, "L"), (1, "E")] });
        return r;
    }

    // ---------- Ledgers ----------

    public Report TrialBalance(DateTime from, DateTime to)
    {
        var open = Movement(new(2000, 1, 1), from.AddDays(-1));
        var dr = Movement(from, to, "l.debit"); var cr = Movement(from, to, "l.credit");
        var r = new Report { Title = "BẢNG CÂN ĐỐI TÀI KHOẢN", Subtitle = Period(from, to), Landscape = true }
            .Col("Số hiệu", ColKind.Center, 1.5).Col("Tên tài khoản", ColKind.Text, 6)
            .Col("Đầu kỳ - Nợ", ColKind.Money, 3).Col("Đầu kỳ - Có", ColKind.Money, 3).Col("Phát sinh Nợ", ColKind.Money, 3)
            .Col("Phát sinh Có", ColKind.Money, 3).Col("Cuối kỳ - Nợ", ColKind.Money, 3).Col("Cuối kỳ - Có", ColKind.Money, 3);
        foreach (var a in books.Accounts())
        {
            long o = open.GetValueOrDefault(a.Code), d = dr.GetValueOrDefault(a.Code), c = cr.GetValueOrDefault(a.Code), e = o + d - c;
            if (o == 0 && d == 0 && c == 0) continue;
            r.Add(a.Code, a.Name, NullIfZero(Math.Max(o, 0)), NullIfZero(Math.Max(-o, 0)), NullIfZero(d), NullIfZero(c), NullIfZero(Math.Max(e, 0)), NullIfZero(Math.Max(-e, 0)));
        }
        r.Total("Tổng cộng", 1, 2, 3, 4, 5, 6, 7);
        return r;
    }

    public Report GeneralJournal(DateTime from, DateTime to)
    {
        var r = new Report { Title = "SỔ NHẬT KÝ CHUNG", Subtitle = Period(from, to), Landscape = true }
            .Col("Ngày", ColKind.Date, 2).Col("Số chứng từ", ColKind.Text, 2.2).Col("Diễn giải", ColKind.Text, 8)
            .Col("Tài khoản", ColKind.Center, 1.7).Col("Nợ", ColKind.Money, 3).Col("Có", ColKind.Money, 3);
        foreach (var x in C.Query<(DateTime d, string n, string desc, string acc, long dr, long cr)>("""
            SELECT j.date,j.number,CASE WHEN l.note<>'' THEN l.note ELSE j.description END,l.account,l.debit,l.credit
            FROM journal_line l JOIN journal j ON j.id=l.journal_id WHERE j.date BETWEEN @from AND @to ORDER BY j.date,j.id,l.id
            """, new { from, to }))
            r.Add(x.d, x.n, x.desc, x.acc, NullIfZero(x.dr), NullIfZero(x.cr));
        r.Total("Tổng cộng", 2, 4, 5);
        return r;
    }

    public Report Ledger(string account, DateTime from, DateTime to)
    {
        var name = C.ExecuteScalar<string>("SELECT name FROM account WHERE code=@account", new { account });
        return Detail("SỔ CHI TIẾT TÀI KHOẢN", $"Tài khoản {account} - {name}", "l.account LIKE @key || '%'", account, from, to);
    }

    public Report PartnerStatement(long partnerId, DateTime from, DateTime to)
    {
        var name = C.ExecuteScalar<string>("SELECT name FROM partner WHERE id=@partnerId", new { partnerId });
        return Detail("SỔ CHI TIẾT CÔNG NỢ", $"Đối tượng: {name}", "l.partner_id=@key AND (l.account LIKE '131%' OR l.account LIKE '331%')", partnerId, from, to);
    }

    Report Detail(string title, string who, string where, object key, DateTime from, DateTime to)
    {
        var r = new Report { Title = title, Subtitle = who + "\n" + Period(from, to), Landscape = true }
            .Col("Ngày", ColKind.Date, 2).Col("Số chứng từ", ColKind.Text, 2.2).Col("Diễn giải", ColKind.Text, 7).Col("TK đối ứng", ColKind.Center, 2.2)
            .Col("Nợ", ColKind.Money, 3).Col("Có", ColKind.Money, 3).Col("Số dư", ColKind.Money, 3);
        long bal = C.ExecuteScalar<long>($"SELECT COALESCE(SUM(l.debit-l.credit),0) FROM journal_line l JOIN journal j ON j.id=l.journal_id WHERE {where} AND j.date<@from", new { key, from });
        r.Rows.Add(new ReportRow([null, null, "Số dư đầu kỳ", null, null, null, bal], RowStyle.Bold));
        // The other side of the entry: accounts posted opposite to this line.
        foreach (var x in C.Query<(DateTime d, string n, string desc, string? contra, long dr, long cr)>($"""
            SELECT j.date,j.number,CASE WHEN l.note<>'' THEN l.note ELSE j.description END,
            (SELECT group_concat(DISTINCT o.account) FROM journal_line o WHERE o.journal_id=j.id AND (o.debit>0)<>(l.debit>0)),l.debit,l.credit
            FROM journal_line l JOIN journal j ON j.id=l.journal_id WHERE {where} AND j.date BETWEEN @from AND @to ORDER BY j.date,j.id,l.id
            """, new { key, from, to }))
        {
            bal += x.dr - x.cr;
            r.Add(x.d, x.n, x.desc, x.contra?.Replace(",", ", "), NullIfZero(x.dr), NullIfZero(x.cr), bal);
        }
        r.Total("Cộng phát sinh", 2, 4, 5);
        r.Rows.Add(new ReportRow([null, null, "Số dư cuối kỳ", null, null, null, bal], RowStyle.Bold));
        r.Note = "Số dư dương là dư Nợ, số dư âm là dư Có.";
        return r;
    }

    // ---------- Receivables / payables by age ----------

    public Report Aging(string kind, DateTime asOf)
    {
        bool sale = kind == Invoice.Sale;
        var (items, advances) = books.OpenItems(kind, asOf);
        var names = books.Partners().ToDictionary(p => p.Id, p => p);
        var r = new Report { Title = sale ? "TỔNG HỢP CÔNG NỢ PHẢI THU" : "TỔNG HỢP CÔNG NỢ PHẢI TRẢ", Subtitle = $"Đến ngày {asOf:dd/MM/yyyy}", Landscape = true, Note = "Khoản thanh toán không gắn hóa đơn được trừ vào hóa đơn đến hạn sớm nhất." }
            .Col("Mã", ColKind.Text, 1.8).Col(sale ? "Khách hàng" : "Nhà cung cấp", ColKind.Text, 5.5).Col("Chưa đến hạn", ColKind.Money, 2.7)
            .Col("Quá hạn 1-30 ngày", ColKind.Money, 2.7).Col("Quá hạn 31-90 ngày", ColKind.Money, 2.7).Col("Quá hạn trên 90 ngày", ColKind.Money, 2.7)
            .Col(sale ? "Khách trả trước" : "Đã trả trước", ColKind.Money, 2.7).Col(sale ? "Còn phải thu" : "Còn phải trả", ColKind.Money, 2.9);
        foreach (var id in items.Where(i => i.Open > 0).Select(i => i.PartnerId).Concat(advances.Keys).Distinct().OrderBy(i => names[i].Name))
        {
            long Bucket(int lo, int hi) => items.Where(i => i.PartnerId == id && (asOf - i.Due).Days >= lo && (asOf - i.Due).Days <= hi).Sum(i => i.Open);
            long a = Bucket(-1_000_000, 0), b = Bucket(1, 30), c = Bucket(31, 90), d = Bucket(91, 1_000_000), adv = advances.GetValueOrDefault(id);
            r.Add(names[id].Code, names[id].Name, NullIfZero(a), NullIfZero(b), NullIfZero(c), NullIfZero(d), NullIfZero(adv), a + b + c + d - adv);
        }
        r.Total("Tổng cộng", 1, 2, 3, 4, 5, 6, 7);
        return r;
    }

    // ---------- VAT ----------

    record VatRow(DateTime Date, string EInvoiceNo, string Number, string Name, string TaxCode, int VatRate, bool VatDeductible, long Amount, long Vat);

    List<VatRow> VatRows(string kind, DateTime from, DateTime to) =>
        C.Query<(DateTime d, string e, string n, string name, string tax, int rate, bool ded, long amt, long vat)>("""
            SELECT i.date,i.e_invoice_no,i.number,p.name,p.tax_code,l.vat_rate,i.vat_deductible,SUM(l.amount),SUM(l.vat_amount)
            FROM invoice_line l JOIN invoice i ON i.id=l.invoice_id JOIN partner p ON p.id=i.partner_id
            WHERE i.kind=@kind AND i.date BETWEEN @from AND @to GROUP BY i.id,l.vat_rate ORDER BY i.date,i.id,l.vat_rate
            """.Replace("i.vat_deductible,SUM", "MAX(i.vat_deductible),SUM"), new { kind, from, to })
        .Select(x => new VatRow(x.d, x.e, x.n, x.name, x.tax, x.rate, x.ded, x.amt, x.vat)).ToList();

    public Report VatList(string kind, DateTime from, DateTime to)
    {
        bool sale = kind == Invoice.Sale;
        var r = new Report { Title = sale ? "BẢNG KÊ HÓA ĐƠN BÁN RA" : "BẢNG KÊ HÓA ĐƠN MUA VÀO", Subtitle = Period(from, to), Landscape = true }
            .Col("Ngày", ColKind.Date, 2).Col("Số HĐ điện tử", ColKind.Text, 2.3).Col("Số nội bộ", ColKind.Text, 2)
            .Col(sale ? "Người mua" : "Người bán", ColKind.Text, 5.5).Col("Mã số thuế", ColKind.Text, 2.5)
            .Col("Giá trị chưa thuế", ColKind.Money, 3).Col("Thuế suất", ColKind.Center, 1.5).Col("Tiền thuế", ColKind.Money, 2.7);
        if (!sale) r.Col("Khấu trừ", ColKind.Center, 1.5);
        foreach (var x in VatRows(kind, from, to))
        {
            object?[] cells = [x.Date, x.EInvoiceNo, x.Number, x.Name, x.TaxCode, x.Amount, VatName(x.VatRate), x.Vat];
            r.Rows.Add(new ReportRow(sale ? cells : [.. cells, x.VatDeductible ? "Có" : "Không"]));
        }
        r.Total("Tổng cộng", 3, 5, 7);
        return r;
    }

    public Report VatSummary(DateTime from, DateTime to)
    {
        var sales = VatRows(Invoice.Sale, from, to); var buys = VatRows(Invoice.Purchase, from, to);
        // Input VAT not yet used up at the start of the period, whether or not offsets were posted each month.
        long carry = Math.Max(0, books.Balance("133", from.AddDays(-1)) + books.Balance("33311", from.AddDays(-1)));
        var r = new Report { Title = "TỔNG HỢP THUẾ GIÁ TRỊ GIA TĂNG", Subtitle = Period(from, to), Note = "Tổng hợp từ hóa đơn đã nhập, dùng để đối chiếu trước khi kê khai tờ khai 01/GTGT." }
            .Col("Nội dung", ColKind.Text, 8).Col("Giá trị chưa thuế", ColKind.Money, 3.2).Col("Tiền thuế", ColKind.Money, 3.2);
        r.Section("THUẾ ĐẦU RA (BÁN HÀNG)");
        var outKeys = new List<(int, string)>();
        foreach (var g in sales.GroupBy(s => s.VatRate).OrderBy(g => g.Key))
        {
            outKeys.Add((1, "o" + g.Key));
            r.Rows.Add(new ReportRow([g.Key < 0 ? "Hàng hóa, dịch vụ không chịu thuế" : $"Thuế suất {g.Key}%", g.Sum(x => x.Amount), g.Sum(x => x.Vat)]) { Key = "o" + g.Key });
        }
        r.Rows.Add(new ReportRow(["Cộng đầu ra", sales.Sum(x => x.Amount), sales.Sum(x => x.Vat)], RowStyle.Bold) { Key = "O", Expr = [.. outKeys] });
        r.Section("THUẾ ĐẦU VÀO (MUA HÀNG)");
        var ded = buys.Where(b => b.VatDeductible).ToList(); var non = buys.Where(b => !b.VatDeductible).ToList();
        r.Rows.Add(new ReportRow(["Hóa đơn được khấu trừ", ded.Sum(x => x.Amount), ded.Sum(x => x.Vat)]) { Key = "I" });
        if (non.Count > 0) r.Add("Hóa đơn không được khấu trừ (đã tính vào chi phí)", non.Sum(x => x.Amount), non.Sum(x => x.Vat));
        r.Section("KẾT QUẢ");
        r.Add("Thuế còn được khấu trừ kỳ trước chuyển sang", null, carry);
        long due = sales.Sum(x => x.Vat) - ded.Sum(x => x.Vat) - carry;
        r.Rows.Add(new ReportRow([due >= 0 ? "Thuế GTGT phải nộp kỳ này" : "Thuế GTGT còn được khấu trừ chuyển kỳ sau", null, Math.Abs(due)], RowStyle.Bold));
        return r;
    }

    // ---------- Foreign currency ----------

    public Report ForeignLedger(string account, string currency, DateTime from, DateTime to)
    {
        var name = C.ExecuteScalar<string>("SELECT name FROM account WHERE code=@account", new { account });
        var r = new Report { Title = "SỔ CHI TIẾT NGOẠI TỆ", Subtitle = $"Tài khoản {account} - {name} - {currency}\n{Period(from, to)}", Landscape = true, Note = "Số dư dương là dư Nợ. Không gồm bút toán đánh giá lại cuối kỳ." }
            .Col("Ngày", ColKind.Date, 2).Col("Số chứng từ", ColKind.Text, 2.2).Col("Diễn giải", ColKind.Text, 5.5).Col("Nợ " + currency, ColKind.Number, 2.5).Col("Nợ VND", ColKind.Money, 2.9)
            .Col("Có " + currency, ColKind.Number, 2.5).Col("Có VND", ColKind.Money, 2.9).Col("Dư " + currency, ColKind.Number, 2.6).Col("Dư VND", ColKind.Money, 3);
        const string where = "l.account LIKE @account || '%' AND l.currency=@currency AND j.source<>'FXREV'";
        var (fx, vnd) = C.QuerySingle<(long, long)>($"SELECT COALESCE(SUM(l.fx),0),COALESCE(SUM(l.debit-l.credit),0) FROM journal_line l JOIN journal j ON j.id=l.journal_id WHERE {where} AND j.date<@from", new { account, currency, from });
        r.Rows.Add(new ReportRow([null, null, "Số dư đầu kỳ", null, null, null, null, fx / 100m, vnd], RowStyle.Bold));
        foreach (var x in C.Query<(DateTime d, string n, string desc, long fx, long dr, long cr)>($"SELECT j.date,j.number,j.description,l.fx,l.debit,l.credit FROM journal_line l JOIN journal j ON j.id=l.journal_id WHERE {where} AND j.date BETWEEN @from AND @to ORDER BY j.date,j.id,l.id", new { account, currency, from, to }))
        {
            fx += x.fx; vnd += x.dr - x.cr;
            r.Add(x.d, x.n, x.desc, x.fx > 0 ? x.fx / 100m : null, NullIfZero(x.dr), x.fx < 0 ? -x.fx / 100m : null, NullIfZero(x.cr), fx / 100m, vnd);
        }
        r.Rows.Add(new ReportRow([null, null, "Số dư cuối kỳ", null, null, null, null, fx / 100m, vnd], RowStyle.Bold));
        return r;
    }

    public Report ForeignOpen(DateTime asOf)
    {
        var r = new Report { Title = "CÔNG NỢ NGOẠI TỆ THEO HÓA ĐƠN", Subtitle = $"Đến ngày {asOf:dd/MM/yyyy}", Landscape = true }
            .Col("Loại", ColKind.Text, 1.8).Col("Số", ColKind.Text, 2).Col("Đối tượng", ColKind.Text, 5).Col("Ngày", ColKind.Date, 2).Col("Hạn", ColKind.Date, 2).Col("Tiền", ColKind.Center, 1.3).Col("Tổng hóa đơn", ColKind.Number, 2.6)
            .Col("Đã trả, đã cọc", ColKind.Number, 2.6).Col("Còn lại", ColKind.Number, 2.6).Col("Tỷ giá ghi sổ", ColKind.Number, 2).Col("Còn lại (VND)", ColKind.Money, 3);
        foreach (var o in new ForeignBooks(books).Open(asOf))
            r.Add(o.kind == Invoice.Sale ? "Phải thu" : "Phải trả", o.number, o.name, o.date, o.due, o.currency, o.fx / 100m, o.paidFx / 100m, o.leftFx / 100m, o.rate, o.leftVnd);
        return r;
    }

    // ---------- Stock ----------

    static decimal Q(long stock) => (decimal)stock / Units.Scale;

    public Report StockOnHand(DateTime asOf)
    {
        var stock = new Stock(books); var hand = stock.OnHand(asOf); var ws = stock.Warehouses(); var products = books.Products().Where(p => p.Stocked).ToList();
        var r = new Report { Title = "TỒN KHO THEO TỪNG KHO", Subtitle = $"Đến ngày {asOf:dd/MM/yyyy}", Landscape = true, Note = "Số lượng tính theo đơn vị gốc của từng mặt hàng." }
            .Col("Mã hàng", ColKind.Text, 2.2).Col("Tên hàng", ColKind.Text, 5).Col("ĐVT", ColKind.Center, 1.2);
        foreach (var w in ws) r.Col(w.Name, ColKind.Number, 2.8);
        r.Col("Tổng cộng", ColKind.Number, 2.8).Col("Quy đổi", ColKind.Text, 3.2);
        foreach (var p in products)
        {
            var q = ws.Select(w => hand.GetValueOrDefault((p.Id, w.Id))).ToList(); long sum = q.Sum();
            var big = Units.Parse(p).Skip(1).OrderByDescending(u => u.factor).FirstOrDefault();
            r.Rows.Add(new ReportRow([p.Code, p.Name, p.Unit, .. q.Select(x => x == 0 ? null : (object?)Q(x)), Q(sum), big.factor > 0 ? $"{Q(sum) / big.factor:#,##0.###} {big.name}" : ""]));
        }
        return r;
    }

    public Report StockMovement(DateTime from, DateTime to)
    {
        // Average cost is worked out per month, so the report always covers whole months.
        from = new(from.Year, from.Month, 1); to = new DateTime(to.Year, to.Month, 1).AddMonths(1).AddDays(-1);
        var products = books.Products().ToDictionary(p => p.Id);
        var r = new Report { Title = "TỔNG HỢP NHẬP - XUẤT - TỒN", Subtitle = Period(from, to), Landscape = true, Note = "Giá vốn bình quân gia quyền cuối tháng, tính chung các kho. Xuất khác gồm hao hụt, điều chỉnh; số âm là thừa." }
            .Col("Tên hàng", ColKind.Text, 4.4).Col("ĐVT", ColKind.Center, 1.1).Col("SL đầu kỳ", ColKind.Number, 2.1).Col("Giá trị đầu kỳ", ColKind.Money, 2.7).Col("SL nhập", ColKind.Number, 2.1).Col("Giá trị nhập", ColKind.Money, 2.7)
            .Col("SL bán", ColKind.Number, 2.1).Col("Giá vốn bán", ColKind.Money, 2.7).Col("SL xuất khác", ColKind.Number, 1.9).Col("Giá trị xuất khác", ColKind.Money, 2.4).Col("SL cuối kỳ", ColKind.Number, 2.1).Col("Giá trị cuối kỳ", ColKind.Money, 2.7);
        foreach (var g in new Stock(books).Costs(to).Where(c => c.Month >= from).GroupBy(c => c.ProductId).OrderBy(g => products[g.Key].Code))
        {
            var a = g.First(); var z = g.Last(); var p = products[g.Key];
            r.Add(p.Name, p.Unit, Q(a.OpenQty), a.OpenValue, Q(g.Sum(c => c.InQty)), g.Sum(c => c.InValue), Q(g.Sum(c => c.SaleQty)), g.Sum(c => c.SaleValue), Q(g.Sum(c => c.AdjustQty)), g.Sum(c => c.AdjustValue), Q(z.CloseQty), z.CloseValue);
        }
        r.Total("Tổng cộng", 0, 3, 5, 7, 9, 11);
        return r;
    }

    public Report StockCard(long productId, long? warehouseId, DateTime from, DateTime to)
    {
        var p = books.Products().Single(x => x.Id == productId); var ws = new Stock(books).Warehouses().ToDictionary(w => w.Id, w => w.Name);
        var where = "m.product_id=@productId AND (@warehouseId IS NULL OR m.warehouse_id=@warehouseId)";
        var r = new Report { Title = "THẺ KHO", Subtitle = $"{p.Display} - {(warehouseId is { } id ? ws[id] : "Tất cả các kho")}\n{Period(from, to)}", Note = $"Đơn vị: {p.Unit}" }
            .Col("Ngày", ColKind.Date, 2).Col("Số phiếu", ColKind.Text, 2).Col("Nội dung", ColKind.Text, 5).Col("Kho", ColKind.Text, 3).Col("Nhập", ColKind.Number, 2.3).Col("Xuất", ColKind.Number, 2.3).Col("Tồn", ColKind.Number, 2.4);
        long bal = C.ExecuteScalar<long>($"SELECT COALESCE(SUM(qty),0) FROM stock_move m WHERE {where} AND m.date<@from", new { productId, warehouseId, from });
        r.Rows.Add(new ReportRow([null, null, "Tồn đầu kỳ", null, null, null, Q(bal)], RowStyle.Bold)); long inn = 0, outt = 0;
        foreach (var m in C.Query<(DateTime d, string n, string kind, long w, long q, string? partner, string? dk)>($"""
            SELECT m.date,m.number,m.kind,m.warehouse_id,m.qty,(SELECT p.name FROM invoice i JOIN partner p ON p.id=i.partner_id WHERE m.source='I' AND i.id=m.doc_id),
            (SELECT d.kind FROM stock_doc d WHERE m.source='S' AND d.id=m.doc_id) FROM stock_move m WHERE {where} AND m.date BETWEEN @from AND @to AND m.qty<>0 ORDER BY m.date,m.qty<0,m.number
            """, new { productId, warehouseId, from, to }))
        {
            bal += m.q; if (m.q > 0) inn += m.q; else outt -= m.q;
            var text = m.dk switch { "CK" => m.q > 0 ? "Nhận chuyển kho" : "Xuất chuyển kho", "KK" => "Điều chỉnh, kiểm kê", "TD" => "Tồn đầu kỳ", _ => (m.kind == "IN" ? "Mua của " : "Bán cho ") + m.partner };
            r.Add(m.d, m.n, text, ws[m.w], m.q > 0 ? Q(m.q) : null, m.q < 0 ? Q(-m.q) : null, Q(bal));
        }
        r.Rows.Add(new ReportRow([null, null, "Tồn cuối kỳ", null, Q(inn), Q(outt), Q(bal)], RowStyle.Bold));
        return r;
    }

    public Report StockSlip(StockDoc d)
    {
        var products = books.Products().ToDictionary(p => p.Id); bool ck = d.Kind == StockDoc.Transfer;
        var r = new Report { Title = ck ? "PHIẾU CHUYỂN KHO" : d.Kind == StockDoc.Adjust ? "PHIẾU ĐIỀU CHỈNH KHO" : "TỒN KHO ĐẦU KỲ", Subtitle = $"Số {d.Number} - Ngày {d.Date:dd/MM/yyyy}\n{(ck ? $"Từ {d.WarehouseName} đến {d.ToName}" : d.WarehouseName)}", Note = d.Note }
            .Col("STT", ColKind.Center, 1).Col("Tên hàng", ColKind.Text, 6).Col("ĐVT", ColKind.Center, 1.5).Col(ck ? "SL xuất" : "Số lượng", ColKind.Number, 2.5);
        if (ck) r.Col("SL thực nhận", ColKind.Number, 2.5).Col("Hao hụt", ColKind.Number, 2.2); if (d.Kind == StockDoc.Opening) r.Col("Giá trị", ColKind.Money, 3); r.Col("Ghi chú", ColKind.Text, 3);
        int n = 0;
        foreach (var l in d.Lines)
        {
            object?[] c = [(++n).ToString(), products[l.ProductId].Name, l.Unit, l.Qty];
            r.Rows.Add(new ReportRow(ck ? [.. c, l.Received, l.Qty - l.Received, l.Note] : d.Kind == StockDoc.Opening ? [.. c, l.Value, l.Note] : [.. c, l.Note]));
        }
        return r;
    }

    // ---------- Payroll ----------

    public Report PayrollTable(Payroll p)
    {
        var r = new Report { Title = "BẢNG THANH TOÁN TIỀN LƯƠNG", Subtitle = $"Tháng {p.Month[5..]}/{p.Month[..4]} - Công chuẩn: {p.StandardDays:0.##} ngày", Landscape = true }
            .Col("Mã", ColKind.Text, 1.5).Col("Họ và tên", ColKind.Text, 3.6).Col("Lương cơ bản", ColKind.Money, 2.3).Col("Công", ColKind.Number, 1.1)
            .Col("Phụ cấp", ColKind.Money, 2.1).Col("Thưởng", ColKind.Money, 2.1).Col("Tổng thu nhập", ColKind.Money, 2.4).Col("BHXH 8%", ColKind.Money, 2)
            .Col("BHYT 1,5%", ColKind.Money, 1.8).Col("BHTN 1%", ColKind.Money, 1.8).Col("Thuế TNCN", ColKind.Money, 2.1).Col("Trừ khác", ColKind.Money, 2).Col("Thực lĩnh", ColKind.Money, 2.4);
        var rules = books.ParamsFor(p.Month);
        foreach (var (i, n, v) in new[] { (7, "BHXH", rules.EmpBhxh), (8, "BHYT", rules.EmpBhyt), (9, "BHTN", rules.EmpBhtn) })
            r.Columns[i] = r.Columns[i] with { Name = $"{n} {v:0.##}%" };
        foreach (var l in p.Lines)
            r.Add(l.Code, l.Name, l.BaseSalary, l.WorkDays, l.TaxableAllowance + l.ExemptAllowance, l.Bonus, l.Gross, l.EmpBhxh, l.EmpBhyt, l.EmpBhtn, l.Pit, l.OtherDeduction, l.Net);
        r.Total("Tổng cộng", 1, 2, 4, 5, 6, 7, 8, 9, 10, 11, 12);
        return r;
    }
}
