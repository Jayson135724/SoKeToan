using System.Collections;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using SoKeToan.Core;

namespace SoKeToan.App;

/// <summary>Base window: readable font, chosen text size, and never larger than the screen.</summary>
public class AppWindow : Window
{
    public AppWindow(string title, double width, double height)
    {
        Title = title; FontFamily = new("Segoe UI"); FontSize = 15;
        Background = Ui.Brush("Page"); Foreground = Ui.Brush("Ink");
        UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        Width = Math.Min(width * Ui.Scale, SystemParameters.WorkArea.Width);
        Height = Math.Min(height * Ui.Scale, SystemParameters.WorkArea.Height);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Icon = System.Windows.Media.Imaging.BitmapFrame.Create(new Uri("pack://application:,,,/SoKeToan;component/app.ico"));
        if (Application.Current?.Windows.OfType<Window>().LastOrDefault(w => w.IsVisible && w != this) is { } o) Owner = o;
        else WindowStartupLocation = WindowStartupLocation.CenterScreen;
    }
    /// <summary>Closes the window and reports success to whoever opened it.</summary>
    protected void Done() { if (System.Windows.Interop.ComponentDispatcher.IsThreadModal) DialogResult = true; else Close(); }
    protected void SetRoot(FrameworkElement root) { root.LayoutTransform = new ScaleTransform(Ui.Scale, Ui.Scale); Content = root; }
}

public static class Ui
{
    public static double Scale { get; private set; } = 1;
    public static readonly string[] TextSizes = ["Vừa", "Lớn", "Rất lớn"];
    public static void SetTextSize(string s) => Scale = s switch { "Lớn" => 1.15, "Rất lớn" => 1.3, _ => 1 };

    public static Brush Brush(string key) => (Brush)Application.Current.FindResource(key);
    public static string Money(long v) => v.ToString("#,##0", CultureInfo.CurrentCulture);

    /// <summary>Runs a button's work and shows any problem as a message instead of closing the app.</summary>
    public static bool Try(Action work)
    {
        try { work(); return true; }
        catch (Exception x) { App.Report(x); return false; }
    }

    public static Button Btn(string text, Action click, string? style = null)
    {
        var b = new Button { Content = text };
        if (style != null) b.Style = (Style)Application.Current.FindResource(style);
        b.Click += (_, _) => Try(click);
        return b;
    }

    public static TextBlock Title(string t) => new() { Text = t, FontSize = 23, FontWeight = FontWeights.SemiBold, Margin = new(0, 0, 0, 14) };
    public static TextBlock Label(string t) => new() { Text = t, Margin = new(0, 0, 0, 4), Foreground = Brush("Muted") };
    public static TextBlock Hint(string t) => new() { Text = t, Foreground = Brush("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new(0, 6, 0, 6) };

    public static FrameworkElement Field(string label, FrameworkElement input, double width = double.NaN)
    {
        System.Windows.Automation.AutomationProperties.SetName(input, label);
        if (!double.IsNaN(input.Width)) input.HorizontalAlignment = HorizontalAlignment.Left;
        var s = new StackPanel { Margin = new(0, 0, 14, 12), Width = width };
        s.Children.Add(Label(label)); s.Children.Add(input);
        return s;
    }

    public static WrapPanel Row(params UIElement[] items)
    {
        var p = new WrapPanel(); foreach (var i in items) p.Children.Add(i); return p;
    }

    public static StackPanel Stack(params UIElement[] items)
    {
        var p = new StackPanel(); foreach (var i in items) p.Children.Add(i); return p;
    }

    public static Border Card(UIElement child) => new()
    { Background = Brushes.White, BorderBrush = Brush("Line"), BorderThickness = new(1), CornerRadius = new(5), Padding = new(16, 13, 16, 13), Child = child };

    /// <summary>Header and footer keep their size, the middle part fills the rest.</summary>
    public static Grid Layout(UIElement top, UIElement middle, UIElement? bottom = null)
    {
        var g = new Grid();
        g.RowDefinitions.Add(new() { Height = GridLength.Auto }); g.RowDefinitions.Add(new() { MinHeight = 60 }); g.RowDefinitions.Add(new() { Height = GridLength.Auto });
        Grid.SetRow(middle, 1); g.Children.Add(top); g.Children.Add(middle);
        if (bottom != null) { Grid.SetRow(bottom, 2); g.Children.Add(bottom); }
        return g;
    }

    public static DataGrid List(Action? open, params (string header, string path, double width, ColKind kind)[] cols)
    {
        var g = new DataGrid { IsReadOnly = true, SelectionMode = DataGridSelectionMode.Single };
        foreach (var (h, p, w, k) in cols) g.Columns.Add(Column(h, new Binding(p), w, k));
        if (open != null)
        {
            g.MouseDoubleClick += (_, e) => { if (ItemsControl.ContainerFromElement(g, (DependencyObject)e.OriginalSource) is DataGridRow) Try(open); };
            g.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter && g.SelectedItem != null) { e.Handled = true; Try(open); } };
        }
        return g;
    }

    /// <param name="width">Fixed width, or a negative number for a share of the free space.</param>
    public static DataGridTextColumn Column(string header, Binding b, double width, ColKind kind)
    {
        b.ConverterCulture = CultureInfo.CurrentCulture; // otherwise WPF formats numbers the English way
        if (kind == ColKind.Money) b.StringFormat = "#,##0"; else if (kind == ColKind.Number) b.StringFormat = "#,##0.###"; else if (kind == ColKind.Date) b.StringFormat = "dd/MM/yyyy";
        return new DataGridTextColumn { Header = header, Binding = b, Width = Len(width), MinWidth = MinWidth(width), ElementStyle = CellText(kind) };
    }

    /// <summary>Fixed columns never shrink: a cut-off amount is worse than a scroll bar.</summary>
    public static double MinWidth(double width) => width < 0 ? 200 : width;

    public static DataGridLength Len(double w) => w < 0 ? new(-w, DataGridLengthUnitType.Star) : new(w);

    public static Style CellText(ColKind kind)
    {
        var s = new Style(typeof(TextBlock));
        s.Setters.Add(new Setter(TextBlock.PaddingProperty, new Thickness(7, 0, 7, 0)));
        s.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis));
        s.Setters.Add(new Setter(TextBlock.TextAlignmentProperty, kind switch { ColKind.Money or ColKind.Number => TextAlignment.Right, ColKind.Center or ColKind.Date => TextAlignment.Center, _ => TextAlignment.Left }));
        // Long names are cut off in the cell, so the full text shows on hover.
        if (kind == ColKind.Text) s.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, new Binding("Text") { RelativeSource = RelativeSource.Self }));
        return s;
    }

    public static string NoAccent(string s)
    {
        var d = s.ToLowerInvariant().Replace('đ', 'd').Normalize(System.Text.NormalizationForm.FormD);
        return string.Concat(d.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark));
    }

    /// <summary>Search that ignores accents and word order: "hoa sen", "sen hoa" and "Hoa Sen" all match.</summary>
    public static bool Match(string text, string query)
    {
        var t = NoAccent(text); return NoAccent(query).Split(' ', StringSplitOptions.RemoveEmptyEntries).All(t.Contains);
    }

    /// <summary>Hides the "Select a date" text, which Windows only offers in English here.</summary>
    public static void HideDateHint()
    {
        EventManager.RegisterClassHandler(typeof(System.Windows.Controls.Primitives.DatePickerTextBox), FrameworkElement.LoadedEvent, new RoutedEventHandler((s, _) =>
        {
            var t = (Control)s; t.ApplyTemplate();
            if (t.Template?.FindName("PART_Watermark", t) is UIElement w) w.Visibility = Visibility.Collapsed;
        }));
    }

    // ---------- Files ----------

    static string SafeName(string s) => string.Concat(s.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '-' : c));

    /// <summary>Writes a PDF into the user's folder and opens it, ready to print.</summary>
    public static void OpenPdf(string name, Action<string> write)
    {
        var dir = Path.Combine(App.UserFolder, "PDF"); Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, SafeName(name) + ".pdf");
        try { write(file); }
        catch (IOException) // still open in the PDF reader
        {
            file = Path.Combine(dir, $"{SafeName(name)} {DateTime.Now:HHmmss}.pdf"); write(file);
        }
        Open(file);
    }

    public static void SaveExcel(string name, Action<string> write)
    {
        var d = new SaveFileDialog { FileName = SafeName(name) + ".xlsx", Filter = "Tệp Excel (*.xlsx)|*.xlsx" };
        if (d.ShowDialog() != true) return;
        write(d.FileName); Open(d.FileName);
    }

    public static void Open(string file)
    {
        try { Process.Start(new ProcessStartInfo(file) { UseShellExecute = true }); }
        catch (System.ComponentModel.Win32Exception) { Dialogs.Info("Đã lưu tệp nhưng máy chưa có chương trình để mở. Tệp nằm tại:\n" + file); }
    }
}

/// <summary>Message boxes with Vietnamese buttons, whatever language Windows uses.</summary>
public static class Dialogs
{
    /// <summary>Replaced by tests so they never wait for a click.</summary>
    public static Func<string, string[], int>? Override;

    public static void Info(string text) => Show("Thông báo", text, "Đóng");
    public static void Error(string text) => Show("Cần kiểm tra lại", text, "Đóng");
    public static bool Confirm(string text, string yes = "Đồng ý", string no = "Không") => Show("Xác nhận", text, yes, no) == 0;
    /// <summary>Returns the index of the chosen button; closing the window chooses the last one.</summary>
    public static int Choose(string text, params string[] buttons) => Show("Xác nhận", text, buttons);

    static int Show(string title, string text, params string[] buttons)
    {
        if (Override != null) return Override(text, buttons);
        int result = buttons.Length - 1;
        var w = new AppWindow(title, 520, 300) { SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize };
        w.ClearValue(FrameworkElement.HeightProperty);
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0, 20, 0, 0) };
        for (int i = 0; i < buttons.Length; i++)
        {
            int n = i;
            var b = Ui.Btn(buttons[i], () => { result = n; w.Close(); }, i == 0 ? "Primary" : null);
            b.MinWidth = 100; b.IsDefault = i == 0; b.IsCancel = i == buttons.Length - 1;
            row.Children.Add(b);
        }
        var s = Ui.Stack(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 16, LineHeight = 23 }, row);
        s.Margin = new(24, 22, 16, 20); s.LayoutTransform = new ScaleTransform(Ui.Scale, Ui.Scale);
        w.Content = s; w.ShowDialog();
        return result;
    }
}

public record Pick(object? Value, string Text)
{
    public override string ToString() => Text;
    public static List<Pick> Accounts(IEnumerable<Account> a) => a.Select(x => new Pick(x.Code, x.Display)).ToList();
    public static List<Pick> Partners(IEnumerable<Partner> a) => a.Select(x => new Pick(x.Id, x.Display)).ToList();
    public static readonly List<Pick> Vat = [new(10, "10%"), new(8, "8%"), new(5, "5%"), new(0, "0%"), new(-1, "KCT (không chịu thuế)")];
}

/// <summary>Drop-down list you can type into: it narrows to entries containing the typed words.</summary>
public class SearchBox : ComboBox
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(object), typeof(SearchBox),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, _) => ((SearchBox)d).ShowValue()));
    public object? Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public event Action? Picked;

    List<Pick> items = [];
    bool busy;
    TextBox? box;

    public SearchBox(IEnumerable<Pick> picks)
    {
        IsEditable = true; IsTextSearchEnabled = false; StaysOpenOnEdit = true;
        // Without this the control would keep the default look: styles are looked up by exact type.
        SetResourceReference(StyleProperty, typeof(ComboBox));
        SetItems(picks);
        SelectionChanged += (_, _) => { if (!busy && SelectedItem is Pick p) Commit(p); };
    }

    public void SetItems(IEnumerable<Pick> picks) { items = picks.ToList(); ShowValue(); }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        box = GetTemplateChild("PART_EditableTextBox") as TextBox;
        if (box != null) box.TextChanged += (_, _) => { if (!busy && box.IsKeyboardFocused && box.Text != (SelectedItem as Pick)?.Text) Filter(); };
        ShowValue();
    }

    void ShowValue()
    {
        busy = true;
        ItemsSource = items;
        SelectedItem = items.FirstOrDefault(p => Equals(p.Value, Value));
        Text = (SelectedItem as Pick)?.Text ?? "";
        busy = false;
    }

    void Filter()
    {
        busy = true;
        string text = box!.Text; int caret = box.CaretIndex;
        SelectedItem = null;
        ItemsSource = items.Where(p => Ui.Match(p.Text, text)).ToList();
        IsDropDownOpen = Items.Count > 0;
        box.Text = text; box.CaretIndex = caret; box.SelectionLength = 0;
        busy = false;
    }

    void Commit(Pick p)
    {
        bool changed = !Equals(Value, p.Value);
        Value = p.Value;
        if (changed) Picked?.Invoke();
    }

    /// <summary>Starts typing, used when a grid cell goes into edit mode.</summary>
    public void Begin(string? typed)
    {
        ApplyTemplate(); Focus(); box?.Focus();
        if (box == null) return;
        if (typed != null) { box.Text = typed; box.CaretIndex = typed.Length; Filter(); } else box.SelectAll();
    }

    /// <summary>Settles what was typed: the best match, or back to the previous value.</summary>
    public void Settle()
    {
        var typed = box?.Text ?? "";
        if (typed != (items.FirstOrDefault(p => Equals(p.Value, Value))?.Text ?? ""))
        {
            if (typed.Trim() == "") { if (Value != null) { Value = null; Picked?.Invoke(); } }
            else if ((SelectedItem as Pick ?? Items.OfType<Pick>().FirstOrDefault()) is { } best && Ui.Match(best.Text, typed)) Commit(best);
        }
        ShowValue();
        IsDropDownOpen = false;
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Tab) Settle();
        base.OnPreviewKeyDown(e);
    }

    protected override void OnIsKeyboardFocusWithinChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnIsKeyboardFocusWithinChanged(e);
        if (!IsKeyboardFocusWithin && !IsDropDownOpen) Settle();
    }
}

/// <summary>Money or number input. Accepts formulas such as =1500000*12 and shows the result.</summary>
public class NumBox : TextBox
{
    readonly bool whole;
    decimal value;
    public event Action? ValueEdited;
    public NumBox(bool whole = true)
    {
        this.whole = whole; TextAlignment = TextAlignment.Right; SetResourceReference(StyleProperty, typeof(TextBox));
        ToolTip = "Có thể nhập công thức, ví dụ: =1500000*12"; Value = 0;
    }
    public decimal Value { get => value; set { this.value = value; Text = value.ToString(whole ? "#,##0" : "#,##0.###", CultureInfo.CurrentCulture); } }
    public long Money { get { Read(); return Formula.RoundMoney(value); } set => Value = value; }

    /// <summary>Takes over the typed text; an unreadable entry is reported rather than silently dropped.</summary>
    public void Read()
    {
        if (!Formula.TryEval(Text, whole, out var v)) throw new UserError($"\"{Text}\" không phải là số hoặc công thức hợp lệ.");
        if (whole) v = Formula.RoundMoney(v);
        if (v != value) { Value = v; ValueEdited?.Invoke(); } else Value = v;
    }
    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        try { Read(); BorderBrush = Ui.Brush("Line"); } catch (UserError) { BorderBrush = Ui.Brush("Danger"); }
    }
    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e) { base.OnGotKeyboardFocus(e); SelectAll(); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Text.TrimStart().StartsWith('=')) { e.Handled = true; Ui.Try(Read); SelectAll(); }
        base.OnKeyDown(e);
    }
}

/// <summary>Period chooser used above every list and report.</summary>
public class PeriodBar : WrapPanel
{
    readonly ComboBox preset = new() { Width = 150 };
    readonly DatePicker from = new(), to = new();
    bool busy;
    public event Action? Changed;
    public DateTime From => from.SelectedDate ?? DateTime.Today;
    public DateTime To => to.SelectedDate ?? DateTime.Today;

    public PeriodBar(string start = "Tháng này")
    {
        foreach (var p in new[] { "Tháng này", "Tháng trước", "Quý này", "Quý trước", "Năm nay", "Năm trước", "Tự chọn" }) preset.Items.Add(p);
        Children.Add(Ui.Field("Kỳ", preset)); Children.Add(Ui.Field("Từ ngày", from)); Children.Add(Ui.Field("Đến ngày", to));
        preset.SelectionChanged += (_, _) => { if (!busy) Apply((string)preset.SelectedItem); };
        from.SelectedDateChanged += Dates; to.SelectedDateChanged += Dates;
        busy = true; preset.SelectedItem = start; busy = false; Apply(start);
    }

    void Dates(object? s, SelectionChangedEventArgs e)
    {
        if (busy) return;
        busy = true; preset.SelectedItem = "Tự chọn"; busy = false;
        Changed?.Invoke();
    }

    void Apply(string name)
    {
        var t = DateTime.Today; var m = new DateTime(t.Year, t.Month, 1); var q = new DateTime(t.Year, (t.Month - 1) / 3 * 3 + 1, 1);
        (DateTime a, DateTime b)? r = name switch
        {
            "Tháng này" => (m, m.AddMonths(1).AddDays(-1)), "Tháng trước" => (m.AddMonths(-1), m.AddDays(-1)),
            "Quý này" => (q, q.AddMonths(3).AddDays(-1)), "Quý trước" => (q.AddMonths(-3), q.AddDays(-1)),
            "Năm nay" => (new(t.Year, 1, 1), new(t.Year, 12, 31)), "Năm trước" => (new(t.Year - 1, 1, 1), new(t.Year - 1, 12, 31)), _ => null,
        };
        if (r is not { } p) return;
        Set(p.a, p.b); Changed?.Invoke();
    }

    void Set(DateTime a, DateTime b) { busy = true; from.SelectedDate = a; to.SelectedDate = b; busy = false; }
}
