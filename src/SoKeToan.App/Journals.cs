using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using SoKeToan.Core;

namespace SoKeToan.App;

public class JournalPage : PageBase
{
    readonly Books books; readonly DataGrid list; readonly PeriodBar period = new(); readonly TextBox search = new() { Width = 260 };
    List<Journal> all = [];

    public JournalPage(Books books)
    {
        this.books = books;
        list = Ui.List(Edit, ("Ngày", "Date", 110, ColKind.Date), ("Số chứng từ", "Number", 125, ColKind.Text), ("Diễn giải", "Description", -1, ColKind.Text), ("Nguồn", "SourceName", 130, ColKind.Text), ("Số tiền", "Total", 155, ColKind.Money));
        period.Children.Add(Ui.Field("Tìm theo diễn giải, số chứng từ", search)); period.Changed += Reload; search.TextChanged += (_, _) => Show();
        var bar = Ui.Row(Ui.Btn("Thêm bút toán", () => Open(new Journal()), "Primary"), Ui.Btn("Mở / Sửa", Edit), Ui.Btn("Xóa", Delete, "DangerButton"),
            Ui.Btn("Số dư đầu kỳ", () => Open(books.OpeningBalance() ?? new Journal { Source = "OPEN", Date = new DateTime(DateTime.Today.Year, 1, 1).AddDays(-1), Description = "Số dư đầu kỳ" })), Ui.Btn("Kết chuyển cuối năm", CloseYear));
        bar.Margin = new(0, 0, 0, 14);
        Content = Ui.Page("Nhật ký chung", bar, period, list, Ui.Hint("Bút toán bán hàng, mua hàng, thu chi và lương được lập tự động. Giá vốn được tính trong mục Kho hàng. Muốn sửa, hãy mở chứng từ gốc."));
    }

    Journal Selected() => list.SelectedItem as Journal ?? throw new UserError("Vui lòng chọn một bút toán trong danh sách trước.");
    void Open(Journal j) { if (new JournalWindow(books, j).ShowDialog() == true) Reload(); }
    void Edit() => Open(books.GetJournal(Selected().Id));
    void Delete()
    {
        var j = Selected();
        if (!Dialogs.Confirm($"Xóa bút toán {j.Number}: {j.Description}?\n\nBút toán đã xóa không thể khôi phục.", "Xóa bút toán")) return;
        books.DeleteJournal(j.Id); Reload();
    }
    void CloseYear()
    {
        int now = DateTime.Today.Year, y = DateTime.Today.Month == 12 ? now : now - 1;
        int c = Dialogs.Choose($"Kết chuyển doanh thu, chi phí sang tài khoản 911 và 4212.\n\nCó thể làm lại khi số liệu trong năm thay đổi; bút toán cũ sẽ được thay thế.", $"Năm {y}", $"Năm {(y == now ? now - 1 : now)}", "Quay lại");
        if (c == 2) return;
        if (c == 1) y = y == now ? now - 1 : now;
        long profit = books.CloseYear(y); Reload();
        Dialogs.Info($"Đã kết chuyển năm {y}. {(profit >= 0 ? "Lợi nhuận" : "Lỗ")}: {Ui.Money(Math.Abs(profit))} đ.");
    }
    public override void Reload() { all = books.Journals(period.From, period.To); Show(); }
    void Show() => list.ItemsSource = all.Where(j => Ui.Match($"{j.Number} {j.Description} {j.SourceName}", search.Text)).ToList();
}

public class JournalWindow : AppWindow
{
    readonly Books books; readonly Journal j; readonly DatePicker date = new(); readonly TextBox text = new() { Width = 560 };
    readonly TextBlock totals = new() { FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new(0, 10, 0, 10) };
    readonly bool readOnly; string saved = ""; bool done;
    public EditGrid<JournalLine> Lines { get; }

    public JournalWindow(Books books, Journal j) : base("", 1260, 720)
    {
        this.books = books; this.j = j; readOnly = j.Source is not ("MANUAL" or "OPEN" or "CLOSE");
        Title = j.Source == "OPEN" ? "Số dư đầu kỳ" : j.Id == 0 ? "Thêm bút toán" : "Bút toán " + j.Number;
        var money = Fx.Currencies.Skip(1).Select(c => new Pick(c, c)).Prepend(new Pick("", "")).ToList();
        var acc = Pick.Accounts(books.PostingAccounts()); var partners = new List<Pick> { new(null, "") }; partners.AddRange(Pick.Partners(books.Partners()));
        Lines = new EditGrid<JournalLine>().Pick("Tài khoản", "Account", 280, () => acc).Pick("Đối tượng (cho 131, 331)", "PartnerId", 230, () => partners)
            .Money("Nợ", "Debit", 145).Money("Có", "Credit", 145).Pick("Ngoại tệ", "Currency", 90, () => money).Number("Số ngoại tệ", "FxValue", 125).Text("Ghi chú", "Note", -1);
        Lines.Load(j.Lines); Lines.Edited += Totals; Lines.IsReadOnly = readOnly;
        date.SelectedDate = j.Date; text.Text = j.Description; date.IsEnabled = !readOnly; text.IsReadOnly = readOnly;
        var head = Ui.Row(Ui.Field("Ngày", date), Ui.Field("Diễn giải", text));
        if (j.Id == 0 && j.Source == "MANUAL")
        {
            var t = new ComboBox { Width = 260, ItemsSource = JournalTemplate.All, DisplayMemberPath = "Name" };
            t.SelectionChanged += (_, _) =>
            {
                if (t.SelectedItem is not JournalTemplate x) return;
                text.Text = x.Description; Lines.Load([.. x.Debit.Select(a => new JournalLine { Account = a }), .. x.Credit.Select(a => new JournalLine { Account = a })]); Totals();
            };
            head.Children.Insert(0, Ui.Field("Mẫu có sẵn (không bắt buộc)", t));
        }
        var top = Ui.Stack(head);
        if (j.Source == "OPEN") top.Children.Add(Ui.Hint("Nhập số dư từng tài khoản tại ngày trước khi bắt đầu dùng phần mềm. Công nợ 131 và 331 nhập riêng từng khách hàng, nhà cung cấp. Tài khoản 1112, 1122 cần ghi thêm loại tiền và số ngoại tệ. Có thể dán từ Excel."));
        if (readOnly) top.Children.Add(Ui.Hint("Bút toán này được lập tự động, chỉ xem. Muốn sửa, hãy mở chứng từ gốc."));
        var buttons = readOnly ? Ui.Row(Ui.Btn("Đóng", Close)) : Ui.Row(Ui.Btn("Lưu", Save, "Primary"), Ui.Btn("Đóng", Close));
        if (!readOnly) { var r = Ui.Row(Ui.Btn("Thêm dòng", Lines.AddRow), Ui.Btn("Xóa dòng đang chọn", Lines.DeleteCurrentRow)); r.Margin = new(0, 0, 0, 8); top.Children.Add(r); }
        var root = Ui.Layout(top, Lines, Ui.Stack(totals, buttons)); root.Margin = new(20, 16, 20, 16); SetRoot(root);
        Totals(); saved = Snapshot();
        Closing += (_, e) =>
        {
            Lines.Finish();
            if (!done && !readOnly && Snapshot() != saved && !Dialogs.Confirm("Bút toán có thay đổi chưa lưu. Đóng mà không lưu?", "Đóng, không lưu", "Quay lại")) e.Cancel = true;
        };
    }

    static bool Filled(JournalLine l) => !string.IsNullOrEmpty(l.Account) || l.Debit != 0 || l.Credit != 0;
    string Snapshot() => JsonSerializer.Serialize(new { date.SelectedDate, text.Text, Rows = Lines.Rows.Where(Filled) });
    void Totals()
    {
        long d = Lines.Rows.Sum(l => l.Debit), c = Lines.Rows.Sum(l => l.Credit);
        totals.Text = $"Tổng Nợ: {Ui.Money(d)}     Tổng Có: {Ui.Money(c)}     " + (d == c ? "Đã cân" : $"Lệch {Ui.Money(Math.Abs(d - c))}");
        totals.Foreground = Ui.Brush(d == c ? "Ink" : "Danger");
    }
    public void Save()
    {
        Lines.MustFinish(); j.Date = date.SelectedDate ?? throw new UserError("Vui lòng nhập ngày."); j.Description = text.Text.Trim(); j.Lines = Lines.Rows.Where(Filled).ToList();
        books.SaveJournal(j); done = true; Done();
    }
}
