using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using SoKeToan.Core;

namespace SoKeToan.App;

public class StockPage : PageBase
{
    readonly Books books; readonly Stock stock; readonly DataGrid hand = new() { IsReadOnly = true, CanUserSortColumns = false }, docs;
    readonly PeriodBar period = new("Năm nay"); readonly TextBlock setup = Ui.Hint(""), sum = new() { FontWeight = FontWeights.SemiBold, Margin = new(0, 10, 0, 0), TextWrapping = TextWrapping.Wrap };
    public TabControl Tabs { get; } = new();

    public StockPage(Books books)
    {
        this.books = books; stock = new(books);
        docs = Ui.List(Edit, ("Ngày", "Date", 110, ColKind.Date), ("Số phiếu", "Number", 110, ColKind.Text), ("Loại", "KindName", 120, ColKind.Text), ("Kho", "Where", -1, ColKind.Text), ("Ghi chú", "Note", -1, ColKind.Text));
        void New(string kind) { Ready(); if (new StockWindow(books, new StockDoc { Kind = kind }).ShowDialog() == true) Reload(); }
        var bar = Ui.Row(Ui.Btn("Tồn đầu kỳ", () => New(StockDoc.Opening)), Ui.Btn("Kiểm kê, điều chỉnh", () => New(StockDoc.Adjust)), Ui.Btn("Tính giá vốn", PostCosts), Ui.Btn("Chuyển kho", () => New(StockDoc.Transfer), "Primary"));
        period.Changed += Reload;
        var docBar = Ui.Row(Ui.Btn("Mở / Sửa", Edit), Ui.Btn("In phiếu", Print), Ui.Btn("Xóa", Delete, "DangerButton")); docBar.Margin = new(0, 20, 0, 0); docBar.VerticalAlignment = VerticalAlignment.Top;
        period.Children.Add(docBar);
        Tabs.Items.Add(new TabItem { Header = "Tồn kho hôm nay", Content = Top(Ui.Layout(setup, hand, sum)) });
        Tabs.Items.Add(new TabItem { Header = "Phiếu kho", Content = Top(Ui.Layout(period, docs, Ui.Hint("Nhập kho khi mua và xuất kho khi bán được lấy tự động từ hóa đơn, không cần lập phiếu riêng."))) });
        Content = Ui.Page("Kho hàng", bar, null, Tabs);
    }
    static UIElement Top(FrameworkElement e) { e.Margin = new(0, 14, 0, 0); return e; }

    void Ready()
    {
        if (stock.Warehouses().Count == 0) throw new UserError("Chưa có kho nào. Vào Danh mục, thẻ Kho, để thêm kho trước.");
        if (!books.Products().Any(p => p.Stocked)) throw new UserError("Chưa có hàng hóa nào theo dõi kho. Vào Danh mục, thẻ Hàng hóa, đánh dấu cột Theo dõi kho.");
    }

    StockDoc Selected() { Tabs.SelectedIndex = 1; return docs.SelectedItem as StockDoc ?? throw new UserError("Vui lòng chọn một phiếu kho trong danh sách trước."); }
    void Edit() { if (new StockWindow(books, stock.GetDoc(Selected().Id)).ShowDialog() == true) Reload(); }
    void Print() { var d = stock.GetDoc(Selected().Id); Ui.OpenPdf(d.Number, f => PdfFiles.Save(new Reports(books).StockSlip(d), books.Company, f)); }
    void Delete()
    {
        var d = Selected();
        if (!Dialogs.Confirm($"Xóa phiếu {d.Number} ({d.KindName}, {d.Where})?\n\nPhiếu đã xóa không thể khôi phục.", "Xóa phiếu")) return;
        stock.DeleteDoc(d.Id); Reload();
    }

    void PostCosts()
    {
        var t = DateTime.Today; var now = new DateTime(t.Year, t.Month, 1); var before = now.AddMonths(-1);
        int c = Dialogs.Choose("Tính giá vốn theo bình quân gia quyền cuối tháng rồi tự lập bút toán giá vốn và hao hụt.\n\nBấm lại được nhiều lần. Các tháng trước chưa khóa sổ cũng được tính lại, để hóa đơn nhập trễ không bị sót.", $"Tháng {now:MM/yyyy}", $"Tháng {before:MM/yyyy}", "Quay lại");
        if (c == 2) return;
        var m = c == 0 ? now : before; long v = stock.PostCosts(m); Reload();
        var diff = stock.Reconcile(m).Where(r => r.stock != r.ledger).ToList();
        Dialogs.Info($"Đã ghi sổ giá vốn và hao hụt tháng {m:MM/yyyy}: {Ui.Money(v)} đ."
            + string.Concat(diff.Select(r => $"\n\nLưu ý: tài khoản {r.account} trên sổ là {Ui.Money(r.ledger)} đ, còn giá trị kho là {Ui.Money(r.stock)} đ. Kiểm tra số dư đầu kỳ và bút toán nhập tay vào tài khoản này.")));
    }

    public override void Reload()
    {
        var t = DateTime.Today; var r = new Reports(books).StockOnHand(t); Ui.Fill(hand, r); docs.ItemsSource = stock.Docs(period.From, period.To);
        bool empty = r.Rows.Count == 0 || stock.Warehouses().Count == 0;
        setup.Text = empty ? "Để bắt đầu: (1) thêm kho trong Danh mục, thẻ Kho; (2) đánh dấu Theo dõi kho cho hàng hóa; (3) bấm Tồn đầu kỳ để nhập số đang có." : ""; setup.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        var names = books.Products().ToDictionary(p => p.Id); var ws = stock.Warehouses().ToDictionary(w => w.Id, w => w.Name);
        var minus = stock.OnHand(t).Where(x => x.Value < 0).Select(x => $"{names[x.Key.product].Name} tại {ws[x.Key.warehouse]}: {Units.Text(names[x.Key.product], x.Value)}").ToList();
        sum.Foreground = Ui.Brush(minus.Count > 0 ? "Danger" : "Ink");
        sum.Text = minus.Count > 0 ? "Đang âm kho: " + string.Join("; ", minus) : empty ? "" : $"Giá trị tồn kho ước tính: {Ui.Money(stock.Costs(t).Where(c => c.Month == new DateTime(t.Year, t.Month, 1)).Sum(c => c.CloseValue))} đ";
    }
}

public class StockWindow : AppWindow
{
    readonly Books books; readonly Stock stock; readonly StockDoc d; readonly DatePicker date = new(); readonly SearchBox from, to, account; readonly TextBox note = new() { Width = 420 };
    readonly Dictionary<long, Product> products; Dictionary<(long, long), long> hand = []; string saved = ""; bool done;
    public EditGrid<StockLine> Lines { get; } public SearchBox From => from; public SearchBox To => to;

    public StockWindow(Books books, StockDoc d) : base("", 1120, 720)
    {
        this.books = books; this.d = d; stock = new(books); products = books.Products().Where(p => p.Stocked).ToDictionary(p => p.Id);
        bool ck = d.Kind == StockDoc.Transfer, kk = d.Kind == StockDoc.Adjust;
        Title = (ck ? "Phiếu chuyển kho" : kk ? "Kiểm kê, điều chỉnh kho" : "Tồn kho đầu kỳ") + (d.Id == 0 ? "" : " " + d.Number);
        var ws = stock.Warehouses().Select(w => new Pick(w.Id, w.Display)).ToList(); var picks = products.Values.Select(p => new Pick(p.Id, p.Display)).ToList();
        from = new SearchBox(ws) { Width = 260 }; to = new SearchBox(ws) { Width = 260 }; account = new SearchBox(Pick.Accounts(books.PostingAccounts())) { Width = 300 };
        date.SelectedDate = d.Date; from.Value = d.WarehouseId != 0 ? d.WarehouseId : ws.Count == 1 || !ck ? ws.FirstOrDefault()?.Value : null; to.Value = d.ToWarehouseId; account.Value = d.Account; note.Text = d.Note;

        Lines = new EditGrid<StockLine>().Pick("Hàng hóa", "ProductId", -1, () => picks).Pick("ĐVT", "Unit", 90, l => products.TryGetValue(l.ProductId, out var p) ? Units.Parse(p).Select(u => new Pick(u.name, u.name)).ToList() : [], freeText: true);
        if (ck) Lines.Number("SL xuất", "Qty", 120).Number("SL thực nhận", "Received", 130);
        else if (kk) Lines.Number("Tồn trên sổ", "Book", 130, true).Number("Thực đếm", "Counted", 130).Number("Chênh lệch", "Qty", 120);
        else Lines.Number("Số lượng", "Qty", 130).Money("Tổng giá trị", "Value", 160);
        Lines.Text("Quy đổi", "BaseText", 220, true).Text("Ghi chú", "Note", 180);
        Lines.CellChanged = Changed; Lines.Load(d.Lines);
        foreach (var l in d.Lines) Show(l);
        date.SelectedDateChanged += (_, _) => Recount(); from.Picked += Recount; Recount();

        var head = Ui.Row(Ui.Field("Ngày", date), Ui.Field(ck ? "Từ kho" : "Kho", from)); if (ck) head.Children.Add(Ui.Field("Đến kho", to));
        if (d.Kind != StockDoc.Opening) head.Children.Add(Ui.Field("Tài khoản hao hụt, chênh lệch", account)); head.Children.Add(Ui.Field("Ghi chú", note));
        var row = Ui.Row(Ui.Btn("Thêm dòng", Lines.AddRow), Ui.Btn("Xóa dòng đang chọn", Lines.DeleteCurrentRow)); row.Margin = new(0, 0, 0, 8);
        var hint = Ui.Hint(ck ? "Nhập số lượng thực nhận ở kho đến. Phần thiếu được tính là hao hụt và ghi vào chi phí khi tính giá vốn." : kk ? "Nhập số thực đếm, phần mềm tự tính chênh lệch so với sổ." : "Nhập số lượng và tổng giá trị đang có. Tổng giá trị các kho phải khớp với số dư đầu kỳ tài khoản 156 trong Nhật ký chung.");
        var root = Ui.Layout(Ui.Stack(head, row), Lines, Ui.Stack(hint, Ui.Row(Ui.Btn("Lưu", Save, "Primary"), Ui.Btn("Đóng", Close)))); root.Margin = new(22, 18, 22, 18); SetRoot(root);
        saved = Snapshot();
        Closing += (_, e) => { Lines.Finish(); if (!done && Snapshot() != saved && !Dialogs.Confirm("Phiếu có thay đổi chưa lưu. Đóng mà không lưu?", "Đóng, không lưu", "Quay lại")) e.Cancel = true; };
    }

    static bool Filled(StockLine l) => l.ProductId != 0 || l.Qty != 0;
    string Snapshot() => JsonSerializer.Serialize(new { date.SelectedDate, F = from.Value, T = to.Value, A = account.Value, note.Text, Rows = Lines.Rows.Where(Filled).Select(l => new { l.ProductId, l.Unit, l.Qty, l.Received, l.Value, l.Note }) });

    void Changed(StockLine l, string field)
    {
        if (!products.TryGetValue(l.ProductId, out var p)) { l.BaseText = ""; return; }
        if (field == "ProductId" && Units.Factor(p, l.Unit) == null) l.Unit = Units.Parse(p).OrderByDescending(u => u.factor).First().name; // tons before kilograms
        if (field == "Qty" && d.Kind == StockDoc.Transfer) l.Received = l.Qty;
        if (field is "ProductId" or "Unit") { SetBook(l); if (d.Kind == StockDoc.Adjust) l.Qty = 0; l.Counted = l.Book; }
        if (field == "Counted") l.Qty = l.Counted - l.Book;
        if (field == "Qty") l.Counted = l.Book + l.Qty;
        Show(l);
    }

    void Show(StockLine l)
    {
        if (!products.TryGetValue(l.ProductId, out var p)) return;
        l.BaseText = Units.Factor(p, l.Unit) is null ? "Chưa có quy đổi" : Units.Text(p, Units.ToStock(p, l.Unit, l.Qty)); l.Refresh();
    }

    void SetBook(StockLine l)
    {
        if (!products.TryGetValue(l.ProductId, out var p) || from.Value is not long w || Units.Factor(p, l.Unit) is not { } f) return;
        long q = hand.GetValueOrDefault((l.ProductId, w));
        if (d.Id != 0 && d.WarehouseId == w && date.SelectedDate >= d.Date) q -= d.Lines.Where(x => x.ProductId == l.ProductId).Sum(x => x.BaseQty); // the slip being edited is already on the books
        l.Book = (decimal)q / Units.Scale / f;
    }

    void Recount()
    {
        hand = stock.OnHand(date.SelectedDate ?? DateTime.Today);
        foreach (var l in Lines.Rows) { SetBook(l); l.Counted = l.Book + l.Qty; l.Refresh(); }
    }

    public void Save()
    {
        Lines.MustFinish();
        var n = new StockDoc
        {
            Id = d.Id, Kind = d.Kind, Number = d.Number, Date = date.SelectedDate ?? throw new UserError("Vui lòng nhập ngày."), WarehouseId = from.Value as long? ?? 0, ToWarehouseId = to.Value as long?, Account = account.Value as string ?? "", Note = note.Text.Trim(),
            Lines = Lines.Rows.Where(l => Filled(l) && !(d.Kind == StockDoc.Adjust && l.Qty == 0)).ToList(),
        };
        if (d.Kind == StockDoc.Adjust && n.Lines.Count == 0) throw new UserError("Số thực đếm khớp với sổ, không cần lập phiếu điều chỉnh.");
        if (d.Kind == StockDoc.Transfer && n.Lines.FirstOrDefault(l => l.Received > l.Qty) is { } more && !Dialogs.Confirm($"{products.GetValueOrDefault(more.ProductId)?.Name}: số thực nhận lớn hơn số xuất. Vẫn lưu?", "Vẫn lưu", "Quay lại")) return;
        if (d.Kind != StockDoc.Opening && !StockCheck.Ask(books, n.Lines.Where(l => products.ContainsKey(l.ProductId)).Select(l => (products[l.ProductId], n.WarehouseId, d.Kind == StockDoc.Transfer ? Units.ToStock(products[l.ProductId], l.Unit, l.Qty) : -Units.ToStock(products[l.ProductId], l.Unit, l.Qty))), n.Date, exceptDoc: n.Id)) return;
        stock.SaveDoc(n); done = true; Done();
    }
}

public static class StockCheck
{
    /// <summary>Warns before a document would take more out of a warehouse than it holds. True means go ahead.</summary>
    public static bool Ask(Books books, IEnumerable<(Product p, long w, long outgoing)> lines, DateTime date, long exceptInvoice = 0, long exceptDoc = 0)
    {
        var stock = new Stock(books); var names = stock.Warehouses().ToDictionary(w => w.Id, w => w.Name);
        var low = lines.GroupBy(l => (l.p.Id, l.w)).Select(g => (g.First().p, g.Key.w, need: g.Sum(l => l.outgoing))).Where(x => x.need > 0)
            .Select(x => (x.p, x.w, x.need, have: stock.Available(x.p.Id, x.w, date, exceptInvoice, exceptDoc))).Where(x => x.need > x.have)
            .Select(x => $"• {x.p.Name} tại {names.GetValueOrDefault(x.w, "kho")}: cần {Units.Text(x.p, x.need)}, còn {Units.Text(x.p, x.have)}").ToList();
        return low.Count == 0 || Dialogs.Confirm("Không đủ hàng trong kho:\n\n" + string.Join("\n", low) + "\n\nKiểm tra lại số lượng, đơn vị tính và dấu phẩy. Vẫn lưu?", "Vẫn lưu", "Quay lại");
    }
}
