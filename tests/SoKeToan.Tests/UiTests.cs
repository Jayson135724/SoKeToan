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
        m.Go("Danh mục"); var l = (ListsPage)m.Page!; for (int i = 1; i < 4; i++) { l.Tabs.SelectedIndex = i; UiThread.Shot(m, $"d{i}"); }
        m.Go("Kho hàng"); ((StockPage)m.Page!).Tabs.SelectedIndex = 1; UiThread.Shot(m, "h1"); m.Go("Cài đặt"); var s = (SettingsPage)m.Page!; for (int i = 1; i < 4; i++) { s.Tabs.SelectedIndex = i; UiThread.Shot(m, $"s{i}"); }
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
        w.Lines.CurrentCell = new(w.Lines.Items[0], w.Lines.Columns[2]);
        w.Lines.PasteText("Tư vấn\tGiờ\t10\t=500000*2\r\nIn ấn\tBộ\t2,5\t100.000\r\n"); UiThread.Settle();
        Assert.Equal([10_000_000L, 250_000L], w.Lines.Rows.Select(l => l.Amount)); Assert.Equal([1_000_000L, 25_000L], w.Lines.Rows.Select(l => l.VatAmount));
        w.Lines.CurrentCell = new(w.Lines.Rows[0], w.Lines.Columns[4]);
        Assert.Throws<UserError>(() => w.Lines.PasteText("12\tabc")); Assert.Equal(10, w.Lines.Rows[0].Qty); // refused as a whole
        w.Lines.CurrentCell = new(w.Lines.Rows[0], w.Lines.Columns[8]); w.Lines.PasteText("8%"); Assert.Equal(800_000, w.Lines.Rows[0].VatAmount);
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
        At(0, 0); UiThread.Type("tam"); UiThread.Press(Key.Enter);
        Assert.Equal(("Gạo trắng 5% tấm", 15_500L), (w.Lines.Rows[0].Description, w.Lines.Rows[0].Amount));
        At(0, 1); UiThread.Type("cang"); UiThread.Press(Key.Enter); Assert.Equal(new Stock(b).Warehouses()[1].Id, w.Lines.Rows[0].WarehouseId);
        At(0, 4); UiThread.Type("=10*2"); UiThread.Press(Key.Tab); Assert.Equal((20m, 310_000L, 15_500L), (w.Lines.Rows[0].Qty, w.Lines.Rows[0].Amount, w.Lines.Rows[0].VatAmount));
        UiThread.Type("16.000"); UiThread.Press(Key.Enter); Assert.Equal(320_000, w.Lines.Rows[0].Amount); // Tab had moved on to the price
        At(0, 5); UiThread.Type("abc"); UiThread.Press(Key.Enter); Assert.Throws<UserError>(() => w.Save(false)); // bad entry is refused, not dropped
        UiThread.Press(Key.Escape); UiThread.Press(Key.Escape); Assert.Equal(16_000, w.Lines.Rows[0].Price);
        At(0, 8); UiThread.Type("10"); UiThread.Press(Key.Enter); Assert.Equal((10, 32_000L), (w.Lines.Rows[0].VatRate, w.Lines.Rows[0].VatAmount));
        At(0, 3); UiThread.Type("tan"); UiThread.Press(Key.Enter); // unit without accents; the price follows the unit
        Assert.Equal(("Tấn", 16_000_000m, 320_000_000L, "20.000 kg (20 Tấn)"), (w.Lines.Rows[0].Unit, w.Lines.Rows[0].Price, w.Lines.Rows[0].Amount, w.Lines.Rows[0].BaseText));
        At(0, 4); UiThread.Type("2,5"); UiThread.Press(Key.Enter); UiThread.Shot(w, "k1");
        w.Save(false); Assert.Equal(44_000_000, b.Invoices("S", DateTime.Today, DateTime.Today)[0].Total); Assert.Empty(said);
    });

    [Fact]
    public void WarnsAboutDecimalSlipAndMissingStock() => UiThread.Run((b, said, answer) =>
    {
        int n = b.Invoices("S", new(2000, 1, 1), new(2100, 1, 1)).Count;
        var w = UiThread.Open(new InvoiceWindow(b, "S")); w.PartnerBox.Value = b.Partners().First(p => p.IsCustomer).Id;
        w.Lines.CurrentCell = new(w.Lines.Items[0], w.Lines.Columns[0]); w.Lines.PasteText("TAM5\tKho Cần Thơ\tGạo\tTấn\t25.500"); Assert.Equal("25.500.000 kg (25.500 Tấn)", w.Lines.Rows[0].BaseText);
        answer(1); w.Save(false); Assert.Contains("lớn bất thường", said.Single()); said.Clear();
        w.Lines.CurrentCell = new(w.Lines.Rows[0], w.Lines.Columns[4]); w.Lines.PasteText("600"); w.Save(false); Assert.Contains("Không đủ hàng", said.Single()); Assert.Equal(n, b.Invoices("S", new(2000, 1, 1), new(2100, 1, 1)).Count);
        w.Lines.PasteText("25,5"); said.Clear(); w.Save(false); Assert.Empty(said); Assert.Equal(25_500_000, b.GetInvoice(b.Invoices("S", DateTime.Today, DateTime.Today)[0].Id).Lines[0].BaseQty);
    });

    [Fact]
    public void ExportInvoiceAndCollectionInDollars() => UiThread.Run((b, said, answer) =>
    {
        var today = DateTime.Today; var c = b.Partners().Single(p => p.Code == "KH01"); var last = new ForeignBooks(b).LastRate("USD");
        var w = UiThread.Open(new InvoiceWindow(b, "S")); w.PartnerBox.Value = c.Id; w.Lines.CurrentCell = new(w.Lines.Items[0], w.Lines.Columns[0]); w.Lines.PasteText("TAM5\tKho Cần Thơ\tGạo\tTấn\t10");
        w.CurrencyBox.SelectedItem = "USD"; Assert.Equal((last, 0), (w.RateBox.Value, w.Lines.Rows[0].VatRate)); Assert.InRange(w.Lines.Rows[0].Price, 580, 600); // 15.500.000 đ a ton turned into dollars
        w.Lines.CurrentCell = new(w.Lines.Rows[0], w.Lines.Columns[5]); w.Lines.PasteText("600"); Assert.Equal((600_000L, Fx.ToVnd(600_000, last)), (w.Lines.Rows[0].FxAmount, w.Lines.Rows[0].Amount)); UiThread.Shot(w, "u1");
        w.RateBox.Value = 26.5m; answer(1); w.Save(false); Assert.Contains("Tỷ giá", said.Single()); said.Clear(); // 26,5 typed for 26.500
        w.RateBox.Text = "26.500"; w.Save(false); Assert.Empty(said); var i = b.Invoices("S", today, today).Single(x => x.IsForeign && x.FxTotal == 600_000); Assert.Equal((159_000_000L, 600_000L), (i.Total, i.FxOutstanding));
        var p = UiThread.Open(new CashWindow(b, "T", invoice: i)); Assert.Equal(("USD", 6_000m), (p.CurrencyBox.SelectedItem, p.Amount.Value)); p.RateBox.Text = "26.600"; p.RateBox.Read(); UiThread.Shot(p, "u2"); p.Save(false);
        Assert.Equal(0, b.Invoices("S", today, today).Single(x => x.Id == i.Id).Outstanding); Assert.Empty(said);
        var line = b.GetJournal(b.CashVouchers(today, today).Single(v => v.InvoiceId == i.Id).JournalId).Lines; Assert.Equal((600_000L, "515"), (line.Single(l => l.Account == "515").Credit, line[^1].Account)); // 6.000 x 100 đ
        UiThread.Shot(UiThread.Open(new ExportWindow(b.GetInvoice(b.Invoices("S", new(2026, 1, 1), new(2026, 12, 31)).First(x => x.ContractNo != "").Id), b.Company)), "u3");
        UiThread.Shot(UiThread.Open(new DepositWindow(b, new Invoice(), c.Id, "USD", today)), "u4"); var rv = UiThread.Open(new RevalueWindow(b)); UiThread.Shot(rv, "u5"); rv.Run(); Assert.Contains("đánh giá lại", said.Single());
    });

    [Fact]
    public void CountAndTransferThroughWindows() => UiThread.Run((b, said, _) =>
    {
        var st = new Stock(b); var today = DateTime.Today; var jas = b.Products().Single(p => p.Code == "JASMINE"); long k1 = st.Warehouses()[0].Id, k2 = st.Warehouses()[1].Id, had = st.OnHand(today)[(jas.Id, k1)];
        var c = UiThread.Open(new StockWindow(b, new StockDoc { Kind = StockDoc.Adjust })); c.From.Value = k1; c.Lines.CurrentCell = new(c.Lines.Items[0], c.Lines.Columns[0]); c.Lines.PasteText("JASMINE\tkg");
        var l = c.Lines.Rows.Single(); Assert.Equal(had / 1000m, l.Book); l.Counted = l.Book - 30; c.Lines.CellChanged!(l, "Counted"); UiThread.Shot(c, "q1"); Assert.Contains(Find<TextBlock>(c.Lines), x => x.Text == jas.Display); c.Save(); Assert.Equal(had - 30_000, st.OnHand(today)[(jas.Id, k1)]);
        var t = UiThread.Open(new StockWindow(b, new StockDoc())); t.From.Value = k1; t.To.Value = k2; t.Lines.CurrentCell = new(t.Lines.Items[0], t.Lines.Columns[0]); t.Lines.PasteText("JASMINE\tTấn\t2\t1,99"); UiThread.Shot(t, "q2"); t.Save();
        Assert.Equal(1_990_000, st.OnHand(today)[(jas.Id, k2)]); Assert.Empty(said);
        // Reopening the count shows the balance without its own correction, and changes nothing.
        var again = UiThread.Open(new StockWindow(b, st.GetDoc(st.Docs(today, today).Single(d => d.Kind == "KK").Id))); Assert.Equal((had - 2_000_000) / 1000m, again.Lines.Rows[0].Book); again.Close(); Assert.Empty(said);
    });

    [Fact]
    public void ProductFillsLine() => UiThread.Run((b, said, _) =>
    {
        var w = UiThread.Open(new InvoiceWindow(b, "S")); w.Lines.CurrentCell = new(w.Lines.Items[0], w.Lines.Columns[0]); w.Lines.PasteText("DV-VC");
        var l = w.Lines.Rows.Single(); Assert.Equal(("Dịch vụ vận chuyển", 3_500_000L, 10, "5113"), (l.Description, l.Amount, l.VatRate, l.Account));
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
