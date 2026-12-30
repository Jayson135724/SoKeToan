using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using SoKeToan.Core;

namespace SoKeToan.App;

public record DueRow(string Type, string Number, string Partner, DateTime Due, string When, long Amount, string Kind, long Id);

public class HomePage : PageBase
{
    readonly MainWindow main; readonly UniformGrid tiles = new() { Columns = 4, Margin = new(0, 0, -14, 0) }, middle = new() { Columns = 2, Margin = new(0, 0, -14, 0) };
    readonly BarChart chart = new(); readonly StackPanel side = new(); readonly DataGrid due; readonly TextBlock none = Ui.Hint("Không có khoản nào quá hạn hoặc đến hạn trong 7 ngày tới."), date = new() { FontSize = 15, Foreground = Ui.Brush("Muted") };

    public HomePage(MainWindow main)
    {
        this.main = main; var b = main.Books;
        due = Ui.List(Open, ("Loại", "Type", 100, ColKind.Text), ("Số", "Number", 110, ColKind.Text), ("Khách hàng / Nhà cung cấp", "Partner", -1, ColKind.Text), ("Hạn thanh toán", "Due", 140, ColKind.Date), ("Số tiền còn lại", "Amount", 160, ColKind.Money));
        due.Columns.Insert(4, Ui.Badge("Tình trạng", "When", 180)); due.BorderThickness = new(0);
        Button New(string text, string page, Action work, bool main1 = false) => Ui.Btn(text, () => { work(); main.Go(page); }, main1 ? "Primary" : null);
        var quick = Ui.Row(New("Lập phiếu thu", "Thu chi", () => new CashWindow(b, CashVoucher.Receipt).ShowDialog()), New("Lập phiếu chi", "Thu chi", () => new CashWindow(b, CashVoucher.Payment).ShowDialog()),
            New("Nhập hóa đơn mua", "Mua hàng", () => new InvoiceWindow(b, Invoice.Purchase).ShowDialog()), New("Lập hóa đơn bán", "Bán hàng", () => new InvoiceWindow(b, Invoice.Sale).ShowDialog(), true));
        foreach (FrameworkElement x in quick.Children) x.Margin = new(8, 3, 0, 3);
        quick.HorizontalAlignment = HorizontalAlignment.Right; quick.VerticalAlignment = VerticalAlignment.Center;
        var top = new Grid { Margin = new(0, 0, 0, 16) }; top.ColumnDefinitions.Add(new() { Width = GridLength.Auto }); top.ColumnDefinitions.Add(new());
        Grid.SetColumn(quick, 1); top.Children.Add(Ui.Stack(Ui.Title("Tổng quan"), date)); top.Children.Add(quick);
        middle.Children.Add(Space(Ui.Card(Ui.Stack(Head("Doanh thu và chi phí 6 tháng"), chart)))); middle.Children.Add(Space(Ui.Card(side)));
        var list = Ui.Card(Ui.Stack(Head("Công nợ cần xử lý"), none, due, Ui.Hint("Bấm đúp vào một dòng để mở hóa đơn.")));
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Padding = new(0, 0, 8, 0), Content = Ui.Stack(top, tiles, middle, list) };
        // The list shows all its rows, so the wheel should move the page, not the list.
        due.PreviewMouseWheel += (_, e) => { e.Handled = true; scroll.ScrollToVerticalOffset(scroll.VerticalOffset - e.Delta); };
        scroll.SizeChanged += (_, e) => { tiles.Columns = e.NewSize.Width > 980 ? 4 : 2; middle.Columns = e.NewSize.Width > 860 ? 2 : 1; };
        Content = scroll;
    }

    static T Space<T>(T e) where T : FrameworkElement { e.Margin = new(0, 0, 14, 14); return e; }
    static TextBlock Head(string t) => new() { Text = t, FontSize = 17, FontWeight = FontWeights.SemiBold, Margin = new(0, 0, 0, 12) };

    void Open() { if (due.SelectedItem is DueRow r && new InvoiceWindow(main.Books, r.Kind, r.Id).ShowDialog() == true) Reload(); }

    static FrameworkElement Tile(string glyph, string label, long value)
    {
        var icon = new Border { Width = 38, Height = 38, CornerRadius = new(10), Background = Ui.Brush("AccentSoft"), Child = Ui.Glyph(glyph, 18), HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, 0, 12, 0) };
        var g = (TextBlock)icon.Child; g.HorizontalAlignment = HorizontalAlignment.Center; g.Foreground = Ui.Brush("Accent"); g.Margin = new(0);
        var v = new TextBlock { Text = Ui.Money(value) + " đ", FontSize = 20, FontWeight = FontWeights.SemiBold, Foreground = Ui.Brush(value < 0 ? "Danger" : "Ink") };
        var d = new DockPanel(); d.Children.Add(icon); d.Children.Add(Ui.Stack(new TextBlock { Text = label, Foreground = Ui.Brush("Muted") }, new Viewbox { Child = v, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left }));
        return Space(Ui.Card(d));
    }

    static UIElement Line(string label, string value, bool strong = false, bool bad = false)
    {
        var d = new DockPanel { Margin = new(0, 7, 0, 7) }; var v = new TextBlock { Text = value, FontWeight = FontWeights.SemiBold, FontSize = strong ? 18 : 15.5, Foreground = Ui.Brush(bad ? "Danger" : "Ink") };
        DockPanel.SetDock(v, Dock.Right); d.Children.Add(v); d.Children.Add(new TextBlock { Text = label, Foreground = Ui.Brush(strong ? "Ink" : "Muted"), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 12, 0) });
        return d;
    }

    public override void Reload()
    {
        var b = main.Books; var t = DateTime.Today; var m = new DateTime(t.Year, t.Month, 1); var rep = new Reports(b);
        date.Text = $"{t:dddd, dd/MM/yyyy}";
        var bal = rep.BalanceFigures(t);
        tiles.Children.Clear();
        tiles.Children.Add(Tile("\uE8C7", "Tiền mặt", b.Balance("111", t))); tiles.Children.Add(Tile("\uE825", "Tiền gửi ngân hàng", b.Balance("112", t)));
        tiles.Children.Add(Tile("\uE716", "Khách hàng còn nợ", bal.GetValueOrDefault(("A", "Phải thu của khách hàng")))); tiles.Children.Add(Tile("\uE719", "Còn nợ nhà cung cấp", bal.GetValueOrDefault(("L", "Phải trả người bán"))));

        var months = Enumerable.Range(-5, 6).Select(k => { var s = m.AddMonths(k); var p = rep.ProfitFigures(s, s.AddMonths(1).AddDays(-1)); long inc = p["10"] + p["21"] + p["31"]; return ($"T{s.Month}/{s:yy}", inc, inc - p["60"]); }).ToList();
        chart.Show("Doanh thu", "Chi phí", months); var now = months[^1];
        side.Children.Clear(); side.Children.Add(Head($"Tháng {t:MM/yyyy}"));
        side.Children.Add(Line("Doanh thu", Ui.Money(now.inc) + " đ")); side.Children.Add(Line("Chi phí", Ui.Money(now.Item3) + " đ")); side.Children.Add(Line("Lợi nhuận", Ui.Money(now.inc - now.Item3) + " đ", true, now.inc < now.Item3));
        foreach (var c in Fx.Currencies.Skip(1))
        {
            long fx = new[] { "1112", "1122" }.Sum(a => new ForeignBooks(b).Balance(a, c, t).fx); if (fx != 0) side.Children.Add(Line($"Tiền {c}", Fx.Text(fx, c), bad: fx < 0));
        }
        var hand = new Stock(b).OnHand(t); var goods = b.Products().Where(p => p.Stocked).Select(p => (p, q: hand.Where(h => h.Key.product == p.Id).Sum(h => h.Value))).OrderByDescending(x => x.q).Take(4).ToList();
        if (goods.Count > 0)
        {
            side.Children.Add(new Border { Height = 1, Background = Ui.Brush("Line"), Margin = new(0, 8, 0, 10) }); side.Children.Add(Head("Tồn kho hiện tại"));
            foreach (var (p, q) in goods)
            {
                var u = Units.Parse(p).OrderByDescending(x => x.factor).First(); side.Children.Add(Line(p.Name, $"{(decimal)q / Units.Scale / u.factor:#,##0.##} {u.name}", bad: q < 0));
            }
        }

        var names = b.Partners().ToDictionary(x => x.Id, x => x.Name);
        var rows = new[] { Invoice.Sale, Invoice.Purchase }.SelectMany(k => b.OpenItems(k, t).items.Where(i => i is { Open: > 0, InvoiceId: not null } && i.Due <= t.AddDays(7))
            .Select(i => new DueRow(k == Invoice.Sale ? "Phải thu" : "Phải trả", i.Number, names[i.PartnerId], i.Due,
                i.Due < t ? $"Quá hạn {(t - i.Due).Days} ngày" : i.Due == t ? "Đến hạn hôm nay" : $"Còn {(i.Due - t).Days} ngày", i.Open, k, i.InvoiceId!.Value))).OrderBy(r => r.Due).ToList();
        due.ItemsSource = rows;
        due.Visibility = rows.Count > 0 ? Visibility.Visible : Visibility.Collapsed; none.Visibility = rows.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
    }
}
