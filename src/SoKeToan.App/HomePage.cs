using System.Windows;
using System.Windows.Controls;
using SoKeToan.Core;

namespace SoKeToan.App;

public record DueRow(string Type, string Number, string Partner, DateTime Due, string When, long Amount, string Kind, long Id);

public class HomePage : PageBase
{
    readonly MainWindow main;
    readonly WrapPanel tiles = new() { Margin = new(0, 4, 0, 6) };
    readonly DataGrid due;
    readonly TextBlock none = Ui.Hint("Không có khoản nào quá hạn hoặc đến hạn trong 7 ngày tới.");

    public HomePage(MainWindow main)
    {
        this.main = main;
        due = Ui.List(Open, ("Loại", "Type", 120, ColKind.Text), ("Số", "Number", 110, ColKind.Text), ("Khách hàng / Nhà cung cấp", "Partner", -1, ColKind.Text),
            ("Hạn thanh toán", "Due", 140, ColKind.Date), ("Tình trạng", "When", 170, ColKind.Text), ("Số tiền còn lại", "Amount", 160, ColKind.Money));
        Button New(string text, string page, Action work) => Ui.Btn(text, () => { work(); main.Go(page); }, "Primary");
        var b = main.Books;
        var quick = Ui.Row(
            New("Lập hóa đơn bán", "Bán hàng", () => new InvoiceWindow(b, Invoice.Sale).ShowDialog()), New("Nhập hóa đơn mua", "Mua hàng", () => new InvoiceWindow(b, Invoice.Purchase).ShowDialog()),
            New("Lập phiếu thu", "Thu chi", () => new CashWindow(b, CashVoucher.Receipt).ShowDialog()), New("Lập phiếu chi", "Thu chi", () => new CashWindow(b, CashVoucher.Payment).ShowDialog()));
        quick.Margin = new(0, 0, 0, 14);
        var head = new TextBlock { Text = "Công nợ cần xử lý", FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new(0, 8, 0, 8) };
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Content = Ui.Stack(Ui.Title("Tổng quan"), quick, tiles, head, none, due, Ui.Hint("Bấm đúp vào một dòng để mở hóa đơn.")) };
        // The list shows all its rows, so the wheel should move the page, not the list.
        due.PreviewMouseWheel += (_, e) => { e.Handled = true; scroll.ScrollToVerticalOffset(scroll.VerticalOffset - e.Delta); };
        Content = scroll;
    }

    void Open()
    {
        if (due.SelectedItem is DueRow r && new InvoiceWindow(main.Books, r.Kind, r.Id).ShowDialog() == true) Reload();
    }

    static FrameworkElement Tile(string label, long value)
    {
        var v = new TextBlock { Text = Ui.Money(value) + " đ", FontSize = 21, FontWeight = FontWeights.SemiBold };
        if (value < 0) v.Foreground = Ui.Brush("Danger");
        var c = Ui.Card(Ui.Stack(Ui.Label(label), v)); c.MinWidth = 232; c.Margin = new(0, 0, 12, 12);
        return c;
    }

    public override void Reload()
    {
        var b = main.Books; var t = DateTime.Today; var m = new DateTime(t.Year, t.Month, 1);
        var bal = new Reports(b).BalanceFigures(t); var p = new Reports(b).ProfitFigures(m, t);
        long income = p["10"] + p["21"] + p["31"];
        tiles.Children.Clear();
        foreach (var (l, v) in new[]
        {
            ("Tiền mặt", b.Balance("111", t)), ("Tiền gửi ngân hàng", b.Balance("112", t)),
            ("Khách hàng còn nợ", bal.GetValueOrDefault(("A", "Phải thu của khách hàng"))), ("Còn nợ nhà cung cấp", bal.GetValueOrDefault(("L", "Phải trả người bán"))),
            ($"Doanh thu tháng {t.Month}", income), ($"Chi phí tháng {t.Month}", income - p["60"]), ($"Lợi nhuận tháng {t.Month}", p["60"]),
        }) tiles.Children.Add(Tile(l, v));

        var names = b.Partners().ToDictionary(x => x.Id, x => x.Name);
        var rows = new[] { Invoice.Sale, Invoice.Purchase }.SelectMany(k => b.OpenItems(k, t).items.Where(i => i is { Open: > 0, InvoiceId: not null } && i.Due <= t.AddDays(7))
            .Select(i => new DueRow(k == Invoice.Sale ? "Phải thu" : "Phải trả", i.Number, names[i.PartnerId], i.Due,
                i.Due < t ? $"Quá hạn {(t - i.Due).Days} ngày" : i.Due == t ? "Đến hạn hôm nay" : $"Còn {(i.Due - t).Days} ngày", i.Open, k, i.InvoiceId!.Value))).OrderBy(r => r.Due).ToList();
        due.ItemsSource = rows;
        due.Visibility = rows.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        none.Visibility = rows.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
    }
}
