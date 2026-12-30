using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using SoKeToan.Core;

namespace SoKeToan.App;

public class InvoicesPage : PageBase
{
    readonly Books books; readonly string kind; readonly DataGrid list;
    readonly PeriodBar period = new("Năm nay"); readonly TextBox search = new() { Width = 260 };
    readonly TextBlock sum = new() { FontWeight = FontWeights.SemiBold, Margin = new(0, 10, 0, 0) };
    List<Invoice> all = [];

    public InvoicesPage(Books books, string kind)
    {
        this.books = books; this.kind = kind; bool sale = kind == Invoice.Sale;
        list = Ui.List(Edit, ("Ngày", "Date", 105, ColKind.Date), ("Số", "Number", 95, ColKind.Text), ("Số HĐ điện tử", "EInvoiceNo", 120, ColKind.Text), (sale ? "Khách hàng" : "Nhà cung cấp", "PartnerName", -1, ColKind.Text),
            ("Tổng tiền", "Total", 125, ColKind.Money), ("Còn nợ", "Outstanding", 125, ColKind.Money), ("Hạn thanh toán", "DueDate", 120, ColKind.Date));
        list.Columns.Insert(4, Ui.Column("Nguyên tệ", new System.Windows.Data.Binding("FxText"), 150, ColKind.Money));
        list.Columns.Insert(4, Ui.Badge("Tình trạng", "Status", 145)); // next to the name, so it never scrolls out of view
        period.Children.Add(Ui.Field("Tìm theo tên, số hóa đơn", search));
        period.Changed += Reload; search.TextChanged += (_, _) => Show();
        var bar = Ui.Row(Ui.Btn(sale ? "Lập hóa đơn mới" : "Nhập hóa đơn mới", () => { if (new InvoiceWindow(books, kind).ShowDialog() == true) Reload(); }, "Primary"),
            Ui.Btn("Mở / Sửa", Edit), Ui.Btn(sale ? "Thu tiền" : "Trả tiền", Pay), Ui.Btn("In phiếu", () => Output.Invoice(books, Selected().Id)), Ui.Btn("Xóa", Delete, "DangerButton"));
        bar.Margin = new(0, 0, 0, 14);
        Content = Ui.Page(sale ? "Bán hàng" : "Mua hàng và chi phí", bar, period, list, sum);
    }

    Invoice Selected() => list.SelectedItem as Invoice ?? throw new UserError("Vui lòng chọn một hóa đơn trong danh sách trước.");
    void Edit() { if (new InvoiceWindow(books, kind, Selected().Id).ShowDialog() == true) Reload(); }

    void Pay()
    {
        var i = Selected();
        if (i.Outstanding <= 0) throw new UserError($"Hóa đơn {i.Number} đã được thanh toán đủ.");
        if (new CashWindow(books, kind == Invoice.Sale ? CashVoucher.Receipt : CashVoucher.Payment, invoice: i).ShowDialog() == true) Reload();
    }

    void Delete()
    {
        var i = Selected();
        if (!Dialogs.Confirm($"Xóa hóa đơn {i.Number} của {i.PartnerName}, số tiền {Ui.Money(i.Total)} đ?\n\nHóa đơn đã xóa không thể khôi phục.", "Xóa hóa đơn")) return;
        books.DeleteInvoice(i.Id); Reload();
    }

    public override void Reload() { all = books.Invoices(kind, period.From, period.To); Show(); }

    void Show()
    {
        var rows = all.Where(i => Ui.Match($"{i.Number} {i.EInvoiceNo} {i.PartnerName} {i.Status}", search.Text)).ToList();
        list.ItemsSource = rows; list.Columns[5].Visibility = all.Any(i => i.IsForeign) ? Visibility.Visible : Visibility.Collapsed;
        sum.Text = rows.Count == 0 ? "Chưa có hóa đơn nào trong kỳ này." : $"{rows.Count} hóa đơn     Tổng tiền: {Ui.Money(rows.Sum(i => i.Total))} đ     Còn nợ: {Ui.Money(rows.Sum(i => i.Outstanding))} đ";
    }
}

public class InvoiceWindow : AppWindow
{
    readonly Books books; readonly Invoice inv; readonly bool sale;
    readonly SearchBox partner; readonly DatePicker date = new(), due = new();
    readonly TextBox eno = new() { Width = 160 }, note = new() { Width = 420 };
    readonly CheckBox deduct = new() { Content = "Thuế GTGT được khấu trừ", Margin = new(0, 24, 0, 0) };
    readonly TextBlock totals = new() { TextAlignment = TextAlignment.Right, FontSize = 16, LineHeight = 25 };
    List<Partner> partners = []; readonly List<Product> products; readonly List<Pick> productPicks, accounts, warehouses; readonly Dictionary<long, Product> byId;
    string saved = ""; string cur; readonly Button depositBtn, exportBtn; readonly FrameworkElement rateField;
    readonly ComboBox currency = new() { Width = 90, ItemsSource = Fx.Currencies }; readonly NumBox rate = new(false) { Width = 110 };
    public ComboBox CurrencyBox => currency; public NumBox RateBox => rate; public Invoice Current => inv;
    bool Foreign => Fx.Foreign(cur);
    public EditGrid<InvoiceLine> Lines { get; }
    public SearchBox PartnerBox => partner;

    public InvoiceWindow(Books books, string kind, long id = 0) : base("", 1400, 800)
    {
        this.books = books; sale = kind == Invoice.Sale;
        inv = id == 0 ? new Invoice { Kind = kind, DueDate = DateTime.Today.AddDays(30) } : books.GetInvoice(id);
        Title = id == 0 ? (sale ? "Lập hóa đơn bán hàng" : "Nhập hóa đơn mua hàng") : $"Hóa đơn {inv.Number}";
        cur = inv.Currency; currency.SelectedItem = cur; rate.Value = inv.Rate;
        products = books.Products(); productPicks = products.Select(p => new Pick(p.Id, p.Display)).ToList();
        accounts = Pick.Accounts(books.PostingAccounts());
        byId = products.ToDictionary(p => p.Id); warehouses = new Stock(books).Warehouses().Select(w => new Pick(w.Id, w.Name)).ToList();
        partner = new SearchBox([]) { Width = 400 }; LoadPartners();

        Lines = new EditGrid<InvoiceLine>()
            .Pick("Mã hàng", "ProductId", 170, () => productPicks).Pick("Kho", "WarehouseId", 165, () => warehouses).Text("Tên hàng hóa, dịch vụ", "Description", -1).Pick("ĐVT", "Unit", 80, UnitsOf, freeText: true)
            .Number("Số lượng", "Qty", 90).Number("Đơn giá", "Price", 120).Number("Tiền ngoại tệ", "FxValue", 130).Money("Thành tiền (đ)", "Amount", 140)
            .Pick("Thuế suất", "VatRate", 85, () => Pick.Vat).Money("Tiền thuế (đ)", "VatAmount", 120).Text("Quy ra kho", "BaseText", 200, true)
            .Pick(sale ? "TK doanh thu" : "TK hàng / chi phí", "Account", 190, () => accounts);
        Lines.Show("Kho", warehouses.Count > 0); Lines.Show("Quy ra kho", warehouses.Count > 0);
        Lines.NewRow = l => { l.Account = sale ? "5111" : "156"; l.Qty = 1; if (Foreign) l.VatRate = 0; };
        Lines.CellChanged = Recalculate; Lines.Edited += ShowTotals;

        partner.Value = inv.PartnerId == 0 ? null : inv.PartnerId; date.SelectedDate = inv.Date; due.SelectedDate = inv.DueDate;
        eno.Text = inv.EInvoiceNo; note.Text = inv.Note; deduct.IsChecked = inv.VatDeductible; Lines.Load(inv.Lines);
        foreach (var l in inv.Lines) { l.Factor = FactorOf(l); ShowBase(l); }
        date.SelectedDateChanged += (_, e) =>
        {   // Keep the same payment term when the invoice date moves.
            if (e.RemovedItems.Count > 0 && e.AddedItems.Count > 0 && due.SelectedDate is { } d) due.SelectedDate = d + ((DateTime)e.AddedItems[0]! - (DateTime)e.RemovedItems[0]!);
        };

        var add = Ui.Btn("+ Thêm mới", AddPartner); add.VerticalAlignment = VerticalAlignment.Top; add.Margin = new(-6, 24, 14, 0);
        var head = Ui.Row(Ui.Field(sale ? "Khách hàng (gõ tên để tìm)" : "Nhà cung cấp (gõ tên để tìm)", partner), add, Ui.Field("Ngày hóa đơn", date), Ui.Field("Hạn thanh toán", due), Ui.Field("Số hóa đơn điện tử", eno), Ui.Field("Ghi chú", note));
        if (!sale) head.Children.Add(deduct);
        rateField = Ui.Field("Tỷ giá (đồng)", rate); head.Children.Insert(4, Ui.Field("Loại tiền", currency)); head.Children.Insert(5, rateField);
        currency.SelectionChanged += (_, _) => SwitchCurrency(); rate.ValueEdited += Reprice;
        depositBtn = Ui.Btn(sale ? "Tiền cọc đã nhận" : "Tiền cọc đã trả", ChooseDeposits); exportBtn = Ui.Btn("Thông tin xuất khẩu", () => { new ExportWindow(inv, books.Company).ShowDialog(); });
        var rowBtns = Ui.Row(Ui.Btn("Thêm dòng", Lines.AddRow), Ui.Btn("Xóa dòng đang chọn", Lines.DeleteCurrentRow), depositBtn, exportBtn); ShowCurrency(); rowBtns.Margin = new(0, 0, 0, 8);

        var bottom = new Grid { Margin = new(0, 12, 0, 0) }; bottom.ColumnDefinitions.Add(new()); bottom.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        var left = Ui.Stack(Ui.Hint("Ô số nhận công thức như Excel, ví dụ =1500000*12. Có thể sao chép từ Excel rồi bấm Ctrl+V để dán."),
            Ui.Row(Ui.Btn("Lưu", () => Save(false), "Primary"), Ui.Btn("Lưu và in", () => Save(true)), Ui.Btn("Đóng", Close)));
        Grid.SetColumn(totals, 1); totals.Margin = new(20, 0, 4, 0); bottom.Children.Add(left); bottom.Children.Add(totals);
        var root = Ui.Layout(Ui.Stack(head, rowBtns), Lines, bottom); root.Margin = new(20, 16, 20, 16); SetRoot(root);
        ShowTotals(); saved = Snapshot();
        Closing += (_, e) =>
        {
            Lines.Finish();
            if (Snapshot() != saved && !Dialogs.Confirm("Hóa đơn có thay đổi chưa lưu. Đóng mà không lưu?", "Đóng, không lưu", "Quay lại")) e.Cancel = true;
        };
    }

    string Snapshot() => JsonSerializer.Serialize(new { partner.Value, date.SelectedDate, Due = due.SelectedDate, eno.Text, Note = note.Text, deduct.IsChecked, C = cur, R = rate.Text, D = string.Join(",", inv.DepositIds), E = $"{inv.ContractNo}|{inv.Incoterm}|{inv.PortLoading}|{inv.PortDischarge}|{inv.PaymentTerms}|{inv.Vessel}", Rows = Lines.Rows.Where(Filled) });
    static bool Filled(InvoiceLine l) => l.ProductId != null || l.Description.Trim() != "" || l.Amount != 0 || l.Price != 0;

    void LoadPartners() { partners = books.Partners(); partner.SetItems(Pick.Partners(partners.Where(p => (sale ? p.IsCustomer : p.IsSupplier) || p.Id == inv.PartnerId))); }

    void AddPartner()
    {
        var w = new PartnerWindow(books, sale); if (w.ShowDialog() != true) return;
        LoadPartners(); partner.Value = w.Partner.Id;
    }

    List<Pick> UnitsOf(InvoiceLine l) => l.ProductId is { } id && byId.TryGetValue(id, out var p) ? Units.Parse(p).Select(u => new Pick(u.name, u.name)).ToList() : [];
    decimal FactorOf(InvoiceLine l) => l.ProductId is { } id && byId.TryGetValue(id, out var p) ? Units.Factor(p, l.Unit) ?? 1 : 1;
    void ShowBase(InvoiceLine l)
    {
        if (l.ProductId is not { } id || !byId.TryGetValue(id, out var p) || !p.Stocked) { l.BaseText = ""; return; }
        l.BaseText = Units.Factor(p, l.Unit) == null ? "Chưa có quy đổi" : Units.Text(p, Units.ToStock(p, l.Unit, l.Qty));
    }

    // ---------- Currency ----------

    void ShowCurrency()
    {
        rateField.Visibility = depositBtn.Visibility = Foreign ? Visibility.Visible : Visibility.Collapsed; exportBtn.Visibility = Foreign && sale ? Visibility.Visible : Visibility.Collapsed;
        Lines.Show("Tiền ngoại tệ", Foreign); Lines.ReadOnly("Thành tiền (đ)", Foreign); Lines.ReadOnly("Tiền thuế (đ)", Foreign);
    }

    void SwitchCurrency()
    {
        var next = (string)currency.SelectedItem; if (next == cur) return;
        if (!Lines.Finish()) { currency.SelectedItem = cur; Dialogs.Error("Có ô chưa nhập đúng. Vui lòng sửa lại trước khi đổi loại tiền."); return; }
        bool was = Foreign; decimal old = rate.Value; cur = next; inv.DepositIds = [];
        if (Foreign) rate.Value = new ForeignBooks(books).LastRate(cur); else rate.Value = 1;
        foreach (var l in Lines.Rows.Where(Filled))
        {
            if (!was && rate.Value > 0) l.Price = Math.Round(l.Price / rate.Value, 2); else if (was && !Foreign) l.Price = Math.Round(l.Price * old, 0);
            if (!was && sale) l.VatRate = 0; // exports carry 0 %
        }
        ShowCurrency(); Reprice();
    }

    void Reprice() { foreach (var l in Lines.Rows.Where(Filled)) { if (Foreign) Fx.ComputeFromAmount(l, rate.Value); if (!Foreign || l.FxAmount == 0) Compute(l); l.Refresh(); } ShowTotals(); }
    void Compute(InvoiceLine l) { if (Foreign) Fx.ComputeLine(l, rate.Value); else Books.ComputeLine(l); }

    void ChooseDeposits()
    {
        if (partner.Value is not long id) throw new UserError(sale ? "Vui lòng chọn khách hàng trước." : "Vui lòng chọn nhà cung cấp trước.");
        new DepositWindow(books, inv, id, cur, date.SelectedDate ?? DateTime.Today).ShowDialog(); ShowTotals();
    }

    void Recalculate(InvoiceLine l, string field)
    {
        if (field == "ProductId" && products.FirstOrDefault(p => p.Id == l.ProductId) is { } p)
        {
            l.Description = p.Name; l.Unit = p.Unit; l.Price = sale ? p.SalePrice : p.BuyPrice; l.VatRate = Foreign ? 0 : p.VatRate;
            if (Foreign) l.Price = rate.Value > 0 ? Math.Round(l.Price / rate.Value, 4) : 0; l.Account = sale ? p.RevenueAccount : p.Stocked ? p.StockAccount : l.Account; l.Factor = 1;
            if (p.Stocked) l.WarehouseId ??= Lines.Rows.LastOrDefault(x => x != l && x.WarehouseId != null)?.WarehouseId ?? (warehouses.Count == 1 ? warehouses[0].Value as long? : null);
            else l.WarehouseId = null;
        }
        if (field == "Unit")
        {   // Prices follow the unit: 15.500 a kg becomes 15.500.000 a ton.
            var f = FactorOf(l); if (f != l.Factor) { l.Price = l.Price * f / l.Factor; l.Factor = f; Compute(l); }
        }
        ShowBase(l);
        // Amount and tax can be overtyped to match the supplier's rounding.
        if (field is "ProductId" or "Qty" or "Price") Compute(l);
        else if (Foreign && field is "VatRate" or "FxValue") Fx.ComputeFromAmount(l, rate.Value);
        else if (field is "VatRate" or "Amount") Books.ComputeVat(l);
    }

    void ShowTotals()
    {
        long s = Lines.Rows.Sum(l => l.Amount), v = Lines.Rows.Sum(l => l.VatAmount);
        totals.Inlines.Clear();
        if (Foreign)
        {
            long fx = Lines.Rows.Sum(l => l.FxAmount + l.FxVat); var used = partner.Value is long id ? new ForeignBooks(books).Deposits(inv.Kind, id, cur, date.SelectedDate ?? DateTime.Today, inv.Id).Where(d => inv.DepositIds.Contains(d.Id)).ToList() : []; long dep = used.Sum(d => d.FxAmount);
            if (dep > 0) totals.Inlines.Add($"Đã cọc:  {Fx.Text(dep, cur)}     Còn lại:  {Fx.Text(fx - dep, cur)}\n");
            totals.Inlines.Add($"Ghi sổ:  {Ui.Money(used.Sum(d => d.Amount) + Fx.ToVnd(fx - dep, rate.Value))} đ\n");
            totals.Inlines.Add(new System.Windows.Documents.Run($"Tổng cộng:  {Fx.Text(fx, cur)}") { FontWeight = FontWeights.Bold, FontSize = 20 });
            return;
        }
        totals.Inlines.Add($"Tiền hàng:  {Ui.Money(s)} đ\nThuế GTGT:  {Ui.Money(v)} đ\n");
        totals.Inlines.Add(new System.Windows.Documents.Run($"Tổng cộng:  {Ui.Money(s + v)} đ") { FontWeight = FontWeights.Bold, FontSize = 20 });
    }

    /// <summary>Catches a slipped decimal mark and sales beyond what the warehouse holds.</summary>
    bool StockOk()
    {
        var goods = inv.Lines.Where(l => l.ProductId is { } id && byId.TryGetValue(id, out var p) && p.Stocked && l.WarehouseId != null && Units.Factor(p, l.Unit) != null).Select(l => (l, p: byId[l.ProductId!.Value])).ToList();
        foreach (var (l, p) in goods)
        {
            long q = Units.ToStock(p, l.Unit, l.Qty), usual = new Stock(books).LargestLine(p.Id, inv.Id);
            if (usual > 0 && q > usual * 20 && !Dialogs.Confirm($"Số lượng {p.Name} lớn bất thường: {Units.Text(p, q)}.\n\nLần nhiều nhất trước đây là {Units.Text(p, usual)}. Dấu chấm là hàng nghìn, dấu phẩy là số lẻ: 25,5 khác 25.500. Vẫn lưu?", "Vẫn lưu", "Quay lại")) return false;
        }
        return !sale || StockCheck.Ask(books, goods.Select(g => (g.p, g.l.WarehouseId!.Value, Units.ToStock(g.p, g.l.Unit, g.l.Qty))), inv.Date, exceptInvoice: inv.Id);
    }

    public void Save(bool print)
    {
        Lines.MustFinish();
        inv.PartnerId = partner.Value as long? ?? 0; inv.EInvoiceNo = eno.Text.Trim(); inv.Note = note.Text.Trim(); inv.VatDeductible = deduct.IsChecked == true;
        inv.Date = date.SelectedDate ?? throw new UserError("Vui lòng nhập ngày hóa đơn."); inv.DueDate = due.SelectedDate ?? throw new UserError("Vui lòng nhập hạn thanh toán.");
        inv.Lines = Lines.Rows.Where(Filled).ToList(); if (Foreign) rate.Read(); inv.Currency = cur; inv.Rate = Foreign ? rate.Value : 1;
        if (!RateCheck.Ask(books, cur, inv.Rate)) return;

        var until = books.Company.Vat8Until;
        if (inv.Date > until && inv.Lines.Any(l => l.VatRate == 8))
        {
            int c = Dialogs.Choose($"Mức thuế 8% chỉ áp dụng đến hết ngày {until:dd/MM/yyyy}, nhưng hóa đơn này đề ngày {inv.Date:dd/MM/yyyy}.", "Đổi sang 10%", "Giữ 8%", "Quay lại");
            if (c == 2) return;
            if (c == 0) { foreach (var l in inv.Lines.Where(l => l.VatRate == 8)) { l.VatRate = 10; Books.ComputeVat(l); l.Refresh(); } ShowTotals(); }
        }
        if (!StockOk()) return;
        if (!sale && inv.EInvoiceNo != "" && books.Invoices(Invoice.Purchase, new(2000, 1, 1), new(2100, 1, 1)).FirstOrDefault(i => i.Id != inv.Id && i.PartnerId == inv.PartnerId && i.EInvoiceNo == inv.EInvoiceNo) is { } same
            && !Dialogs.Confirm($"Hóa đơn điện tử số {inv.EInvoiceNo} của nhà cung cấp này đã được nhập ở phiếu {same.Number}. Vẫn lưu?", "Vẫn lưu", "Quay lại")) return;
        books.SaveInvoice(inv);
        saved = Snapshot();
        if (print) Output.Invoice(books, inv.Id);
        Done();
    }
}

public class PartnerWindow : AppWindow
{
    public Partner Partner { get; } = new();
    public PartnerWindow(Books books, bool customer) : base(customer ? "Thêm khách hàng" : "Thêm nhà cung cấp", 560, 520)
    {
        var all = books.Partners(); string prefix = customer ? "KH" : "NCC"; int n = 1;
        while (all.Any(p => p.Code.Equals($"{prefix}{n:00}", StringComparison.OrdinalIgnoreCase))) n++;
        TextBox code = new() { Text = $"{prefix}{n:00}" }, name = new(), tax = new(), addr = new(), phone = new();
        void Save()
        {
            (Partner.Code, Partner.Name, Partner.TaxCode, Partner.Address, Partner.Phone) = (code.Text.Trim(), name.Text.Trim(), tax.Text.Trim(), addr.Text.Trim(), phone.Text.Trim());
            Partner.IsCustomer = customer; Partner.IsSupplier = !customer;
            books.SavePartners([.. books.Partners(), Partner]); Done();
        }
        var s = Ui.Stack(Ui.Field("Mã", code), Ui.Field("Tên", name), Ui.Field("Mã số thuế", tax), Ui.Field("Địa chỉ", addr), Ui.Field("Điện thoại", phone), Ui.Row(Ui.Btn("Lưu", Save, "Primary"), Ui.Btn("Đóng", Close)));
        s.Margin = new(22, 18, 8, 18); SetRoot(s); Loaded += (_, _) => name.Focus();
    }
}

public static class Output
{
    public static void Invoice(Books b, long id)
    {
        var i = b.GetInvoice(id); var p = b.Partners().Single(x => x.Id == i.PartnerId);
        if (i is { IsForeign: true, Kind: Core.Invoice.Sale }) { var goods = b.Products().ToDictionary(x => x.Id); Ui.OpenPdf($"Commercial Invoice {i.Number} {p.Name}", f => PdfFiles.SaveCommercialInvoice(i, p, goods, b.Company, f)); return; }
        Ui.OpenPdf($"{i.Number} {p.Name}", f => PdfFiles.SaveInvoice(i, p, b.Company, f));
    }
    public static void Voucher(Books b, CashVoucher v)
    {
        var p = b.Partners().FirstOrDefault(x => x.Id == v.PartnerId); v.PartnerName = p?.Name ?? "";
        Ui.OpenPdf(v.Number, f => PdfFiles.SaveVoucher(v, p?.Address ?? "", b.Company, f));
    }
}
