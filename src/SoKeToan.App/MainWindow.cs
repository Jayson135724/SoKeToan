using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SoKeToan.Core;

namespace SoKeToan.App;

public abstract class PageBase : UserControl
{
    /// <summary>Called every time the page is shown, so figures are always current.</summary>
    public abstract void Reload();
    /// <summary>False keeps the person on this page, e.g. to save changes first.</summary>
    public virtual bool CanLeave() => true;
}

public class MainWindow : AppWindow
{
    public Books Books { get; }
    readonly ContentControl host = new() { Focusable = false };
    readonly StackPanel nav = new();
    readonly TextBlock company = new() { Foreground = Ui.Brush("Muted"), FontSize = 13.5, TextWrapping = TextWrapping.Wrap, MaxHeight = 40, TextTrimming = TextTrimming.CharacterEllipsis };
    readonly Dictionary<string, PageBase> pages = [];
    string current = ""; DockPanel brand = null!; StackPanel names = null!;

    public static readonly string[] PageNames = ["Tổng quan", "Bán hàng", "Mua hàng", "Kho hàng", "Thu chi", "Tiền lương", "Nhật ký chung", "Báo cáo", "Danh mục", "Cài đặt"];
    static readonly string[] PageIcons = ["\uE80F", "\uE7BF", "\uE719", "\uE7B8", "\uE8C7", "\uE716", "\uE82D", "\uE9D2", "\uE8FD", "\uE713"];

    public MainWindow(Books books) : base("Sổ Kế Toán" + (App.Demo ? " - DỮ LIỆU MẪU ĐỂ DÙNG THỬ" : ""), 1440, 880)
    {
        Books = books; ShowInTaskbar = true; MinWidth = 900; MinHeight = 560;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Build();
        Closing += (_, e) => { if (Page is { } p && !p.CanLeave()) e.Cancel = true; };
        Closed += (_, _) => { if (!App.Demo) Ui.Try(() => Backups.Daily(Books.Db)); Books.Db.Dispose(); };
        Go("Tổng quan");
    }

    public PageBase? Page => host.Content as PageBase;

    void Build()
    {
        foreach (var name in PageNames)
        {
            var b = new RadioButton { Content = Ui.WithIcon(PageIcons[Array.IndexOf(PageNames, name)], name, 13), Tag = name, GroupName = "nav", Style = (Style)Application.Current.FindResource("Nav") };
            System.Windows.Automation.AutomationProperties.SetName(b, name);
            b.Click += (_, _) => Ui.Try(() => Go(name));
            nav.Children.Add(b);
        }
        var help = Ui.Btn("Hướng dẫn sử dụng", () => new HelpWindow().ShowDialog());
        help.Margin = new(16, 10, 16, 16);
        var logo = new Border { Width = 38, Height = 38, CornerRadius = new(10), Background = Ui.Brush("Accent"), Margin = new(0, 0, 11, 0), VerticalAlignment = VerticalAlignment.Top, Child = Ui.Glyph("\uE82D", 19) };
        ((TextBlock)logo.Child).Foreground = Brushes.White; ((TextBlock)logo.Child).Margin = new(0); ((TextBlock)logo.Child).HorizontalAlignment = HorizontalAlignment.Center;
        brand = new DockPanel { Margin = new(18, 18, 14, 18) }; brand.Children.Add(logo); names = Ui.Stack(new TextBlock { Text = "Sổ Kế Toán", FontSize = 17, FontWeight = FontWeights.SemiBold }, company); brand.Children.Add(names);
        var side = new DockPanel { Background = Brushes.White, Width = 238 };
        DockPanel.SetDock(brand, Dock.Top); DockPanel.SetDock(help, Dock.Bottom);
        side.Children.Add(brand); side.Children.Add(help);
        side.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = nav, Focusable = false });
        var g = new Grid();
        g.ColumnDefinitions.Add(new() { Width = GridLength.Auto }); g.ColumnDefinitions.Add(new());
        host.Margin = new(24, 18, 24, 18); Grid.SetColumn(host, 1);
        g.Children.Add(new Border { Child = side, BorderBrush = Ui.Brush("Line"), BorderThickness = new(0, 0, 1, 0) }); g.Children.Add(host);
        SetRoot(g);
    }

    public void Go(string name, Action<PageBase>? then = null)
    {
        if (Page is { } old && current != name && !old.CanLeave()) { Mark(); return; }
        if (!pages.TryGetValue(name, out var p))
            pages[name] = p = name switch
            {
                "Tổng quan" => new HomePage(this), "Bán hàng" => new InvoicesPage(Books, Invoice.Sale), "Mua hàng" => new InvoicesPage(Books, Invoice.Purchase),
                "Kho hàng" => new StockPage(Books), "Thu chi" => new CashPage(Books), "Tiền lương" => new PayrollPage(Books), "Nhật ký chung" => new JournalPage(Books),
                "Báo cáo" => new ReportsPage(Books), "Danh mục" => new ListsPage(Books), _ => new SettingsPage(this),
            };
        current = name; Mark();
        ShowCompany();
        host.Content = p; p.Reload(); then?.Invoke(p);
    }

    public void ShowCompany() => company.Text = Books.Company.Name;

    void Mark() { foreach (RadioButton b in nav.Children) b.IsChecked = (string)b.Tag == current; }

    /// <summary>Rebuilds every page, after changing the text size or restoring a backup.</summary>
    public void Restart()
    {
        pages.Clear(); nav.Children.Clear(); host.Content = null;
        names.Children.Remove(company); (host.Parent as Panel)?.Children.Remove(host);
        Ui.SetTextSize(Books.Company.TextSize);
        Build(); Go("Tổng quan");
    }
}

public static class Backups
{
    const int Keep = 30;
    public static string Folder => Path.Combine(App.UserFolder, "Sao luu");

    /// <summary>One automatic backup per day, kept for the last 30 days of use.</summary>
    public static string Daily(Database db)
    {
        var file = Path.Combine(Folder, $"TuDong_{DateTime.Today:yyyy-MM-dd}.skt");
        db.BackupTo(file);
        foreach (var old in Directory.GetFiles(Folder, "TuDong_????-??-??.skt").OrderDescending().Skip(Keep)) File.Delete(old);
        return file;
    }
}
