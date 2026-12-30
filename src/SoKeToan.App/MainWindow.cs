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
    readonly TextBlock company = new() { Foreground = Brushes.White, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new(20, 18, 14, 16) };
    readonly Dictionary<string, PageBase> pages = [];
    string current = "";

    public static readonly string[] PageNames = ["Tổng quan", "Bán hàng", "Mua hàng", "Thu chi", "Tiền lương", "Nhật ký chung", "Báo cáo", "Danh mục", "Cài đặt"];

    public MainWindow(Books books) : base("Sổ Kế Toán" + (App.Demo ? " - DỮ LIỆU MẪU ĐỂ DÙNG THỬ" : ""), 1360, 820)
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
            var b = new RadioButton { Content = name, GroupName = "nav", Style = (Style)Application.Current.FindResource("Nav") };
            b.Click += (_, _) => Ui.Try(() => Go(name));
            nav.Children.Add(b);
        }
        var help = Ui.Btn("Hướng dẫn sử dụng", () => new HelpWindow().ShowDialog());
        help.Margin = new(16, 10, 16, 16);
        var side = new DockPanel { Background = Ui.Brush("Accent"), Width = 214 };
        DockPanel.SetDock(company, Dock.Top); DockPanel.SetDock(help, Dock.Bottom);
        side.Children.Add(company); side.Children.Add(help);
        side.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = nav, Focusable = false });
        var g = new Grid();
        g.ColumnDefinitions.Add(new() { Width = GridLength.Auto }); g.ColumnDefinitions.Add(new());
        host.Margin = new(24, 18, 24, 18); Grid.SetColumn(host, 1);
        g.Children.Add(side); g.Children.Add(host);
        SetRoot(g);
    }

    public void Go(string name, Action<PageBase>? then = null)
    {
        if (Page is { } old && current != name && !old.CanLeave()) { Mark(); return; }
        if (!pages.TryGetValue(name, out var p))
            pages[name] = p = name switch
            {
                "Tổng quan" => new HomePage(this), "Bán hàng" => new InvoicesPage(Books, Invoice.Sale), "Mua hàng" => new InvoicesPage(Books, Invoice.Purchase),
                "Thu chi" => new CashPage(Books), "Tiền lương" => new PayrollPage(Books), "Nhật ký chung" => new JournalPage(Books),
                "Báo cáo" => new ReportsPage(Books), "Danh mục" => new ListsPage(Books), _ => new SettingsPage(this),
            };
        current = name; Mark();
        ShowCompany();
        host.Content = p; p.Reload(); then?.Invoke(p);
    }

    public void ShowCompany() => company.Text = Books.Company.Name;

    void Mark() { foreach (RadioButton b in nav.Children) b.IsChecked = (string)b.Content == current; }

    /// <summary>Rebuilds every page, after changing the text size or restoring a backup.</summary>
    public void Restart()
    {
        pages.Clear(); nav.Children.Clear(); host.Content = null;
        (company.Parent as Panel)?.Children.Remove(company); (host.Parent as Panel)?.Children.Remove(host);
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
