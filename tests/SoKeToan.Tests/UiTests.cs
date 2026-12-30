using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SoKeToan.App;
using SoKeToan.Core;

namespace SoKeToan.Tests;

/// <summary>One UI thread for all window tests, as WPF allows a single Application per process.</summary>
static class UiThread
{
    static readonly Dispatcher D = Start();
    static Dispatcher Start()
    {
        Dispatcher? d = null; using var ready = new ManualResetEventSlim();
        var t = new Thread(() =>
        {
            App.App.UseVietnamese(); // Not App itself: its startup would open the real books.
            var a = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; a.Resources.MergedDictionaries.Add(new() { Source = new Uri("/SoKeToan;component/Theme.xaml", UriKind.Relative) });
            Ui.HideDateHint(); d = Dispatcher.CurrentDispatcher; ready.Set(); Dispatcher.Run();
        }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.STA); t.Start(); ready.Wait(); return d!;
    }

    /// <summary>Runs a test with a sample company; messages shown to the person are collected.</summary>
    public static void Run(Action<Books, List<string>, Func<int, bool>> test, DateTime? sample = null) => D.Invoke(() =>
    {
        using var t = new TempBooks(sample ?? new DateTime(2026, 12, 31)); App.App.UserFolder = t.Dir;
        var said = new List<string>(); int answer = 0; Dialogs.Override = (m, _) => { said.Add(m); return answer; };
        try { test(t.B, said, n => { answer = n; return true; }); }
        finally { foreach (Window w in Application.Current.Windows.OfType<Window>().ToList()) { answer = 0; w.Close(); } }
    });

    public static void Settle() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    public static T Open<T>(T w) where T : Window { w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = -4000; w.Top = 0; w.ShowActivated = false; w.Show(); Settle(); return w; }

    public static void Type(string text)
    {
        TextCompositionManager.StartComposition(new TextComposition(InputManager.Current, Keyboard.FocusedElement, text)); Settle();
    }
    public static void Press(Key key)
    {
        var src = PresentationSource.FromDependencyObject((DependencyObject)Keyboard.FocusedElement);
        foreach (var ev in new[] { Keyboard.PreviewKeyDownEvent }) InputManager.Current.ProcessInput(new KeyEventArgs(Keyboard.PrimaryDevice, src, 0, key) { RoutedEvent = ev });
        Settle();
    }

    public static void Shot(Window w, string name)
    {
        Settle();
        if (Environment.GetEnvironmentVariable("SKT_SHOTS") is not { } dir) return;
        var root = (FrameworkElement)w.Content; var b = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        var v = new DrawingVisual();
        using (var c = v.RenderOpen()) { var r = new Rect(0, 0, root.ActualWidth, root.ActualHeight); c.DrawRectangle(w.Background, null, r); c.DrawRectangle(new VisualBrush(root) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top }, null, r); }
        b.Render(v); var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b)); Directory.CreateDirectory(dir); using var f = File.Create(Path.Combine(dir, name + ".png")); e.Save(f);
    }
}

public class UiTests
{
    [Fact]
    public void PagesOpen() => UiThread.Run((b, said, _) =>
    {
        var m = UiThread.Open(new MainWindow(b)); int n = 0;
        foreach (var p in MainWindow.PageNames) { m.Go(p); UiThread.Shot(m, $"p{++n}"); Assert.Empty(said); }
        m.Go("Tổng quan"); Assert.Empty(said);
    });

    [Fact]
    public void EveryReportAndTabOpens() => UiThread.Run((b, said, _) =>
    {
        var m = UiThread.Open(new MainWindow(b));
        m.Go("Báo cáo"); var r = (ReportsPage)m.Page!;
        for (int i = 0; i < ReportsPage.Names.Length; i++) { r.Menu.SelectedIndex = i; UiThread.Shot(m, $"r{i:00}"); if (i != 5) Assert.NotNull(r.Current); }
        m.Go("Danh mục"); var l = (ListsPage)m.Page!; for (int i = 1; i < 3; i++) { l.Tabs.SelectedIndex = i; UiThread.Shot(m, $"d{i}"); }
        m.Go("Cài đặt"); var s = (SettingsPage)m.Page!; for (int i = 1; i < 4; i++) { s.Tabs.SelectedIndex = i; UiThread.Shot(m, $"s{i}"); }
        m.Go("Tổng quan"); Assert.Empty(said); // looking around never leaves "unsaved changes" behind
    });

    [Fact]
    public void WindowsOpen() => UiThread.Run((b, said, _) =>
    {
        var i = b.Invoices("S", new(2026, 1, 1), new(2026, 12, 31))[0];
        UiThread.Shot(UiThread.Open(new InvoiceWindow(b, "S", i.Id)), "w1"); UiThread.Shot(UiThread.Open(new InvoiceWindow(b, "P")), "w2");
        UiThread.Shot(UiThread.Open(new CashWindow(b, "T", invoice: i)), "w3"); UiThread.Shot(UiThread.Open(new JournalWindow(b, new Journal())), "w4");
        UiThread.Shot(UiThread.Open(new JournalWindow(b, b.OpeningBalance()!)), "w5"); UiThread.Shot(UiThread.Open(new PartnerWindow(b, true)), "w6");
        UiThread.Shot(UiThread.Open(new WelcomeWindow(b)), "w7"); UiThread.Shot(UiThread.Open(new HelpWindow()), "w8"); UiThread.Shot(UiThread.Open(new InstallWindow(Installer.ForTest(Path.Combine(Path.GetTempPath(), "none")), "")), "w9"); Assert.Empty(said);
    });

    [Theory]
    [InlineData("Vừa")] [InlineData("Lớn")] [InlineData("Rất lớn")]
    public void TextSizes(string size) => UiThread.Run((b, said, _) =>
    {
        try { Ui.SetTextSize(size); var m = UiThread.Open(new MainWindow(b)); m.Width = 1366; m.Height = 728; UiThread.Shot(m, "z" + Array.IndexOf(Ui.TextSizes, size)); m.Go("Mua hàng"); UiThread.Shot(m, "zb" + Array.IndexOf(Ui.TextSizes, size)); }
        finally { Ui.SetTextSize("Vừa"); }
    });

    [Fact]
    public void PasteInvoiceFromExcelAndTaxDateWarning() => UiThread.Run((b, said, answer) =>
    {
        var before = b.Invoices("S", new(2027, 1, 1), new(2027, 12, 31)).Count;
        var w = UiThread.Open(new InvoiceWindow(b, "S")); w.PartnerBox.Value = b.Partners().First(p => p.IsCustomer).Id;
        w.Lines.CurrentCell = new(w.Lines.Items[0], w.Lines.Columns[1]);
        w.Lines.PasteText("Tư vấn\tGiờ\t10\t=500000*2\r\nIn ấn\tBộ\t2,5\t100.000\r\n"); UiThread.Settle();
        Assert.Equal([10_000_000L, 250_000L], w.Lines.Rows.Select(l => l.Amount)); Assert.Equal([1_000_000L, 25_000L], w.Lines.Rows.Select(l => l.VatAmount));
        w.Lines.CurrentCell = new(w.Lines.Rows[0], w.Lines.Columns[3]);
        Assert.Throws<UserError>(() => w.Lines.PasteText("12\tabc")); Assert.Equal(10, w.Lines.Rows[0].Qty); // refused as a whole
        w.Lines.CurrentCell = new(w.Lines.Rows[0], w.Lines.Columns[6]); w.Lines.PasteText("8%"); Assert.Equal(800_000, w.Lines.Rows[0].VatAmount);
        var grid = (Panel)w.Content; foreach (var d in Find<DatePicker>(grid).Take(1)) d.SelectedDate = new DateTime(2027, 1, 5);
        answer(2); w.Save(false); Assert.Contains("8%", said.Single()); Assert.Equal(before, b.Invoices("S", new(2027, 1, 1), new(2027, 12, 31)).Count);
        answer(0); w.Save(false);
        var i = b.GetInvoice(b.Invoices("S", new(2027, 1, 1), new(2027, 12, 31)).Single().Id); Assert.All(i.Lines, l => Assert.Equal(10, l.VatRate)); Assert.Equal(11_275_000, i.Total);
        Assert.False(w.IsVisible);
    });

    [Fact]
    public void TypingLikeAPerson() => UiThread.Run((b, said, _) =>
    {
        var w = new InvoiceWindow(b, "S") { WindowStartupLocation = WindowStartupLocation.Manual, Left = -4000, Top = 0 }; w.Show(); UiThread.Settle();
        w.PartnerBox.Begin(null); UiThread.Type("hoa sen"); UiThread.Press(Key.Tab); // no accents, not the start of the name
        Assert.Equal(b.Partners().Single(p => p.Code == "KH01").Id, w.PartnerBox.Value);
        void At(int row, int col) { w.Lines.Focus(); w.Lines.CurrentCell = new(w.Lines.Items[row], w.Lines.Columns[col]); UiThread.Settle(); }
        At(0, 0); UiThread.Type("muc"); UiThread.Press(Key.Enter);
        Assert.Equal(("Hộp mực in laser", 450_000L), (w.Lines.Rows[0].Description, w.Lines.Rows[0].Amount));
        At(0, 3); UiThread.Type("=10*2"); UiThread.Press(Key.Tab); Assert.Equal((20m, 9_000_000L, 900_000L), (w.Lines.Rows[0].Qty, w.Lines.Rows[0].Amount, w.Lines.Rows[0].VatAmount));
        UiThread.Type("500.000"); UiThread.Press(Key.Enter); Assert.Equal(10_000_000, w.Lines.Rows[0].Amount); // Tab had moved on to the price
        At(0, 4); UiThread.Type("abc"); UiThread.Press(Key.Enter); Assert.Throws<UserError>(() => w.Save(false)); // bad entry is refused, not dropped
        UiThread.Press(Key.Escape); UiThread.Press(Key.Escape); Assert.Equal(500_000, w.Lines.Rows[0].Price);
        At(0, 6); UiThread.Type("5"); UiThread.Press(Key.Enter); Assert.Equal((5, 500_000L), (w.Lines.Rows[0].VatRate, w.Lines.Rows[0].VatAmount));
        UiThread.Shot(w, "k1"); w.Save(false); Assert.Equal(10_500_000, b.Invoices("S", DateTime.Today, DateTime.Today)[0].Total); Assert.Empty(said);
    });

    [Fact]
    public void ProductFillsLine() => UiThread.Run((b, said, _) =>
    {
        var w = UiThread.Open(new InvoiceWindow(b, "S")); w.Lines.CurrentCell = new(w.Lines.Items[0], w.Lines.Columns[0]); w.Lines.PasteText("GIAY-A4");
        var l = w.Lines.Rows.Single(); Assert.Equal(("Giấy in A4 70gsm", 72_000L, 10, "5111"), (l.Description, l.Amount, l.VatRate, l.Account));
    });

    [Fact]
    public void PayrollPosts() => UiThread.Run((b, said, _) =>
    {
        var m = UiThread.Open(new MainWindow(b)); m.Go("Tiền lương"); var p = (PayrollPage)m.Page!;
        var l = p.Lines.Rows[0]; long net = l.Net; l.Bonus = 1_000_000; p.Lines.CellChanged?.Invoke(l, "Bonus"); p.Save(true); UiThread.Settle();
        Assert.True(b.GetPayroll(DateTime.Today.ToString("yyyy-MM")).JournalId != null && l.Net > net && p.Lines.IsReadOnly); UiThread.Shot(m, "l1");
    });

    [Fact]
    public void ListsSaveAndAskBeforeLeaving() => UiThread.Run((b, said, answer) =>
    {
        var m = UiThread.Open(new MainWindow(b)); m.Go("Danh mục"); var e = ((ListsPage)m.Page!).Partners;
        e.Grid.CurrentCell = new(e.Grid.Items[^1], e.Grid.Columns[0]); e.Grid.PasteText("KH90\tKhách dán\t0312345678\nKH91\tKhách dán 2\t0312345679"); Assert.True(e.Dirty);
        answer(2); m.Go("Tổng quan"); Assert.IsType<ListsPage>(m.Page); // "Quay lại"
        answer(0); m.Go("Tổng quan"); Assert.IsType<HomePage>(m.Page); // "Lưu"
        Assert.Equal("0312345678", b.Partners().Single(p => p.Code == "KH90").TaxCode); Assert.Equal(8, b.Partners().Count);
    });

    [Fact]
    public void RestoreRebuildsPages() => UiThread.Run((b, said, _) =>
    {
        var file = Backups.Daily(b.Db); int n = b.Partners().Count; var m = UiThread.Open(new MainWindow(b));
        b.SavePartners([.. b.Partners(), new() { Code = "Z", Name = "Z", IsCustomer = true }]); m.Go("Cài đặt");
        ((SettingsPage)m.Page!).RestoreFile(file); UiThread.Settle(); Assert.Equal(n, b.Partners().Count); Assert.IsType<HomePage>(m.Page); m.Go("Báo cáo");
    });

    [Fact]
    public void SavingCompanyKeepsUnsavedPayrollRules() => UiThread.Run((b, said, answer) =>
    {
        var m = UiThread.Open(new MainWindow(b)); m.Go("Cài đặt"); var s = (SettingsPage)m.Page!; s.Tabs.SelectedIndex = 2; UiThread.Settle();
        s.Rules.CurrentCell = new(s.Rules.Rows[2], s.Rules.Columns[1]); s.Rules.PasteText("2.600.000"); s.SaveCompany();
        Assert.Equal(2_600_000, s.Rules.Rows[2].ReferenceSalary); Assert.Equal(2_530_000, b.PayrollParams()[2].ReferenceSalary);
        answer(1); Assert.False(s.CanLeave()); // still asks about them
    });

    static IEnumerable<T> Find<T>(DependencyObject o) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++) { var c = VisualTreeHelper.GetChild(o, i); if (c is T t) yield return t; foreach (var x in Find<T>(c)) yield return x; }
    }
}
