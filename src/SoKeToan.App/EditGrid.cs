using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using SoKeToan.Core;

namespace SoKeToan.App;

/// <summary>Turns formulas and Vietnamese or English numbers into values, and back into readable text.</summary>
class NumberConverter(bool whole) : IValueConverter
{
    public object Convert(object v, Type t, object p, CultureInfo c) => v is IFormattable f ? f.ToString(whole ? "#,##0" : "#,##0.###", CultureInfo.CurrentCulture) : "";
    public object ConvertBack(object v, Type t, object p, CultureInfo c) => Parse((string)v, t, whole);
    public static object Parse(string s, Type t, bool whole)
    {
        if (!Formula.TryEval(s, whole, out var d)) return DependencyProperty.UnsetValue;
        if (whole) d = Formula.RoundMoney(d);
        return System.Convert.ChangeType(d, t, CultureInfo.InvariantCulture);
    }
}

class NumberRule(bool whole) : ValidationRule
{
    public override ValidationResult Validate(object v, CultureInfo c) =>
        Formula.TryEval(v as string, whole, out _) ? ValidationResult.ValidResult : new(false, "Không phải là số hoặc công thức hợp lệ. Bấm Esc để bỏ.");
}

/// <summary>Shows the chosen entry. Takes the value and its row, since rows on screen are reused for other items.</summary>
class PickConverter(Func<object, List<Pick>> items) : IMultiValueConverter
{
    public object Convert(object[] v, Type t, object p, CultureInfo c) => v[0] == DependencyProperty.UnsetValue ? "" : items(v[1]).FirstOrDefault(x => Equals(x.Value, v[0]))?.Text ?? v[0] switch { null or 0L => "", var x => x.ToString()! };
    public object[] ConvertBack(object v, Type[] t, object p, CultureInfo c) => throw new NotSupportedException();
}

/// <summary>Grid column whose editor is a searchable list.</summary>
class PickColumn : DataGridBoundColumn
{
    /// <summary>Choices for a row.</summary>
    public required Func<object, List<Pick>> Items { get; init; }
    public bool FreeText { get; init; }
    public required string Path { get; init; }

    protected override FrameworkElement GenerateElement(DataGridCell cell, object item)
    {
        var t = new TextBlock { Style = Ui.CellText(ColKind.Text) };
        t.SetBinding(TextBlock.TextProperty, new MultiBinding { Converter = new PickConverter(Items), Bindings = { new Binding(Path), new Binding() }, Mode = BindingMode.OneWay });
        return t;
    }
    protected override FrameworkElement GenerateEditingElement(DataGridCell cell, object item)
    {
        var s = new SearchBox(Items(item)) { FreeText = FreeText, MinHeight = 0, BorderThickness = new(0) };
        s.SetBinding(SearchBox.ValueProperty, new Binding(Path) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
        return s;
    }
    protected override object PrepareCellForEdit(FrameworkElement e, RoutedEventArgs a)
    {
        ((SearchBox)e).Begin((a as TextCompositionEventArgs)?.Text);
        return ((SearchBox)e).Value!;
    }
    protected override bool CommitCellEdit(FrameworkElement e) { ((SearchBox)e).Settle(); return true; }
}

/// <summary>
/// Spreadsheet-like grid: type to edit, formulas in number cells, copy and paste blocks to and from Excel,
/// Delete clears a cell, and an empty last row for new entries.
/// </summary>
public class EditGrid<T> : DataGrid where T : GridRow, new()
{
    enum Kind { Text, Money, Number, Pick, Check }
    record Info(string Path, Kind Kind, Func<object, List<Pick>>? Items, bool FreeText = false);
    readonly Dictionary<DataGridColumn, Info> info = [];
    object? editStart;

    public ObservableCollection<T> Rows { get; private set; } = [];
    /// <summary>Called after a cell changed, with the property name.</summary>
    public Action<T, string>? CellChanged;
    public Action<T>? NewRow;
    public event Action? Edited;

    public EditGrid(bool canAdd = true)
    {
        SetResourceReference(StyleProperty, typeof(DataGrid));
        SelectionUnit = DataGridSelectionUnit.Cell; SelectionMode = DataGridSelectionMode.Extended;
        CanUserAddRows = canAdd; CanUserDeleteRows = false; CanUserSortColumns = false;
        GridLinesVisibility = DataGridGridLinesVisibility.All; // cells look like a spreadsheet here
        CellStyle = FocusCell(false);
        ClipboardCopyMode = DataGridClipboardCopyMode.ExcludeHeader;
        InitializingNewItem += (_, e) => NewRow?.Invoke((T)e.NewItem);
        // Remember the value at the start: a list choice reaches the row before the cell is finished.
        PreparingCellForEdit += (_, e) => editStart = e.Row.Item is T row && info.TryGetValue(e.Column, out var i) ? Get(row, i.Path) : null;
        CellEditEnding += (_, e) =>
        {
            if (e.EditAction != DataGridEditAction.Commit || !info.TryGetValue(e.Column, out var i) || e.Row.Item is not T row) return;
            // WPF would hold typed values until the whole row is left; totals must follow each cell.
            if (e.EditingElement is SearchBox pick) pick.Settle();
            var b = e.EditingElement switch { TextBox t => t.GetBindingExpression(TextBox.TextProperty), CheckBox c => c.GetBindingExpression(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty), _ => null };
            b?.UpdateSource();
            if (b?.HasError == true) { e.Cancel = true; return; } // stay in the cell, red border
            if (!Equals(editStart, Get(row, i.Path))) Changed(row, i.Path);
        };
        CommandBindings.Add(new CommandBinding(ApplicationCommands.Paste, (_, _) => Ui.Try(() => PasteText(Clipboard.GetText()))));
        Load([]);
    }

    public void Load(IEnumerable<T> rows) { CancelEdit(DataGridEditingUnit.Row); Rows = new(rows); ItemsSource = Rows; }

    static object? Get(T row, string path) => typeof(T).GetProperty(path)!.GetValue(row);
    void Changed(T row, string path) { CellChanged?.Invoke(row, path); row.Refresh(); Edited?.Invoke(); }

    // ---------- Columns ----------

    EditGrid<T> Add(DataGridColumn c, Info i, bool readOnly)
    {
        c.IsReadOnly = readOnly;
        if (readOnly) c.CellStyle = FocusCell(true);
        info[c] = i; Columns.Add(c); return this;
    }
    static Style FocusCell(bool readOnly)
    {
        var s = new Style(typeof(DataGridCell), (Style)Application.Current.FindResource(typeof(DataGridCell)));
        if (readOnly) { s.Setters.Add(new Setter(BackgroundProperty, Ui.Brush("ReadOnly"))); s.Setters.Add(new Setter(BorderBrushProperty, Ui.Brush("ReadOnly"))); }
        var t = new Trigger { Property = IsKeyboardFocusWithinProperty, Value = true }; t.Setters.Add(new Setter(BorderBrushProperty, Ui.Brush("Accent"))); s.Triggers.Add(t);
        return s;
    }
    static Style Editor(TextAlignment a)
    {
        var s = new Style(typeof(TextBox), (Style)Application.Current.FindResource(typeof(TextBox)));
        s.Setters.Add(new Setter(MinHeightProperty, 0.0)); s.Setters.Add(new Setter(BorderThicknessProperty, new Thickness(0)));
        s.Setters.Add(new Setter(TextBox.TextAlignmentProperty, a)); return s;
    }
    public EditGrid<T> Text(string header, string path, double width, bool readOnly = false)
    {
        var c = Ui.Column(header, new Binding(path), width, ColKind.Text); c.EditingElementStyle = Editor(TextAlignment.Left);
        return Add(c, new(path, Kind.Text, null), readOnly);
    }
    public EditGrid<T> Money(string header, string path, double width, bool readOnly = false) => Num(header, path, width, true, readOnly);
    public EditGrid<T> Number(string header, string path, double width, bool readOnly = false) => Num(header, path, width, false, readOnly);
    EditGrid<T> Num(string header, string path, double width, bool whole, bool readOnly)
    {
        var b = new Binding(path) { Converter = new NumberConverter(whole), Mode = readOnly ? BindingMode.OneWay : BindingMode.TwoWay };
        if (!readOnly) b.ValidationRules.Add(new NumberRule(whole));
        var c = new DataGridTextColumn { Header = header, Binding = b, Width = Ui.Len(width), MinWidth = Ui.MinWidth(width), HeaderStyle = Ui.HeaderFor(ColKind.Money), ElementStyle = Ui.CellText(ColKind.Money), EditingElementStyle = Editor(TextAlignment.Right) };
        return Add(c, new(path, whole ? Kind.Money : Kind.Number, null), readOnly);
    }
    public EditGrid<T> Pick(string header, string path, double width, Func<List<Pick>> items) => Pick(header, path, width, _ => items());
    /// <param name="items">Choices, which may depend on the row.</param>
    public EditGrid<T> Pick(string header, string path, double width, Func<T, List<Pick>> items, bool freeText = false) =>
        AddPick(header, path, width, x => x is T t ? items(t) : [], freeText);
    EditGrid<T> AddPick(string header, string path, double width, Func<object, List<Pick>> items, bool freeText) =>
        Add(new PickColumn { Header = header, Path = path, Binding = new Binding(path), Items = items, FreeText = freeText, HeaderStyle = Ui.HeaderFor(ColKind.Text), Width = Ui.Len(width), MinWidth = Ui.MinWidth(width) }, new(path, Kind.Pick, items, freeText), false);
    public EditGrid<T> Check(string header, string path, double width)
    {
        var s = new Style(typeof(CheckBox), (Style)Application.Current.FindResource(typeof(CheckBox))); s.Setters.Add(new Setter(HorizontalAlignmentProperty, HorizontalAlignment.Center)); s.Setters.Add(new Setter(VerticalAlignmentProperty, VerticalAlignment.Center));
        var show = new Style(typeof(CheckBox), s); show.Setters.Add(new Setter(IsHitTestVisibleProperty, false));
        return Add(new DataGridCheckBoxColumn { Header = header, Binding = new Binding(path), Width = width, MinWidth = width, HeaderStyle = Ui.HeaderFor(ColKind.Center), ElementStyle = show, EditingElementStyle = s }, new(path, Kind.Check, null), false);
    }

    // ---------- Keyboard and mouse ----------

    protected override void OnPreviewTextInput(TextCompositionEventArgs e)
    {
        // Text columns start editing by themselves; searchable lists need a push.
        if (CurrentCell.Column is PickColumn && !Editing() && e.Text.Length > 0 && !char.IsControl(e.Text[0])) { e.Handled = true; BeginEdit(e); }
        base.OnPreviewTextInput(e);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (!Editing())
        {
            if (e.Key == Key.Delete) { e.Handled = true; ClearCells(); }
            else if (e.Key == Key.Space && CurrentCell.Column is DataGridCheckBoxColumn && CurrentCell.Item is T r) { e.Handled = true; Toggle(r); }
        }
        base.OnPreviewKeyDown(e);
    }

    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseLeftButtonDown(e);
        // One click ticks a box, instead of the usual select, then edit, then tick.
        var d = e.OriginalSource as DependencyObject;
        while (d is Visual and not DataGridCell) d = VisualTreeHelper.GetParent(d);
        if (d is DataGridCell { Column: DataGridCheckBoxColumn, DataContext: T row } cell)
        {
            e.Handled = true; if (!CommitEdit(DataGridEditingUnit.Row, true)) return;
            cell.Focus(); CurrentCell = new(cell); Toggle(row);
        }
    }

    bool Editing() => CurrentCell.Column != null && CurrentCell.Item != null && CurrentCell.Column.GetCellContent(CurrentCell.Item)?.Parent is DataGridCell { IsEditing: true };

    void Toggle(T row)
    {
        var path = info[CurrentCell.Column].Path; var p = typeof(T).GetProperty(path)!;
        p.SetValue(row, !(bool)p.GetValue(row)!); Changed(row, path);
    }

    void ClearCells()
    {
        foreach (var c in SelectedCells.ToList())
            if (c.Item is T row && !c.Column.IsReadOnly && info[c.Column] is { Kind: not Kind.Check } i)
            {
                var p = typeof(T).GetProperty(i.Path)!;
                p.SetValue(row, p.PropertyType == typeof(string) ? "" : p.PropertyType.IsValueType ? Activator.CreateInstance(p.PropertyType) : null);
                Changed(row, i.Path);
            }
    }

    /// <summary>Finishes the cell being typed. False when its content is not valid yet.</summary>
    public bool Finish()
    {
        return CommitEdit(DataGridEditingUnit.Cell, true) && CommitEdit(DataGridEditingUnit.Row, true);
    }
    public void MustFinish() { if (!Finish()) throw new UserError("Có ô chưa nhập đúng (viền đỏ). Vui lòng sửa lại hoặc bấm Esc để bỏ."); }

    public void ReadOnly(string header, bool on) { var c = Columns.First(c => (string)c.Header == header); c.IsReadOnly = on; c.CellStyle = FocusCell(on); }
    public void Show(string header, bool visible) => Columns.First(c => (string)c.Header == header).Visibility = visible ? Visibility.Visible : Visibility.Collapsed;

    public void AddRow()
    {
        MustFinish();
        var r = new T(); NewRow?.Invoke(r); Rows.Add(r);
        ScrollIntoView(r); CurrentCell = new(r, Columns.First(c => !c.IsReadOnly && c.Visibility == Visibility.Visible)); Focus(); Edited?.Invoke();
    }

    public void DeleteCurrentRow()
    {
        CancelEdit(DataGridEditingUnit.Cell); CancelEdit(DataGridEditingUnit.Row);
        if (CurrentCell.Item is not T r || !Rows.Contains(r)) throw new UserError("Vui lòng bấm vào một ô của dòng cần xóa trước.");
        Rows.Remove(r); Edited?.Invoke();
    }

    // ---------- Paste from Excel ----------

    public void PasteText(string text)
    {
        if (text == "") return;
        var lines = text.TrimEnd('\r', '\n').Split('\n').Select(l => l.TrimEnd('\r').Split('\t')).ToList();
        CancelEdit(DataGridEditingUnit.Cell); CommitEdit(DataGridEditingUnit.Row, true);
        int col = Math.Max(0, Columns.IndexOf(CurrentCell.Column)), row = CurrentCell.Item is T cur ? Rows.IndexOf(cur) : Rows.Count;
        if (row < 0) row = Rows.Count;
        // Read everything first so a bad value cannot leave a half-pasted table.
        var set = new List<(int row, string path, object? value)>();
        var cols = Columns.Skip(col).Where(c => c.Visibility == Visibility.Visible).ToList();
        for (int y = 0; y < lines.Count; y++)
            for (int x = 0; x < lines[y].Length && x < cols.Count; x++)
            {
                var c = cols[x]; if (c.IsReadOnly) continue;
                var i = info[c]; var s = lines[y][x].Trim(); var type = typeof(T).GetProperty(i.Path)!.PropertyType;
                object? v = i.Kind switch
                {
                    Kind.Money or Kind.Number => NumberConverter.Parse(s, type, i.Kind == Kind.Money),
                    Kind.Check => s.ToLowerInvariant() is "x" or "1" or "true" or "có",
                    Kind.Pick when i.FreeText => s,
                    Kind.Pick => FindPick(i.Items!(row + y < Rows.Count ? Rows[row + y] : new T()), s, type),
                    _ => s,
                };
                if (v == DependencyProperty.UnsetValue) throw new UserError($"Không dán được: dòng {y + 1}, cột \"{c.Header}\" có giá trị \"{s}\" không hợp lệ.");
                set.Add((row + y, i.Path, v));
            }
        if (set.Count == 0) return;
        if (!CanUserAddRows && set.Max(s => s.row) >= Rows.Count) throw new UserError("Vùng dán nhiều dòng hơn bảng này.");
        while (Rows.Count <= set.Max(s => s.row)) { var r = new T(); NewRow?.Invoke(r); Rows.Add(r); }
        foreach (var (r, path, v) in set) { typeof(T).GetProperty(path)!.SetValue(Rows[r], v); CellChanged?.Invoke(Rows[r], path); }
        foreach (var r in set.Select(s => s.row).Distinct()) Rows[r].Refresh();
        Edited?.Invoke();
    }

    static object? FindPick(List<Pick> items, string s, Type type)
    {
        if (s == "") return type == typeof(string) ? "" : Nullable.GetUnderlyingType(type) != null ? null : DependencyProperty.UnsetValue;
        var hit = items.FirstOrDefault(p => p.Text.Equals(s, StringComparison.CurrentCultureIgnoreCase) || p.Value?.ToString() == s)
            ?? items.FirstOrDefault(p => p.Text.StartsWith(s + " ", StringComparison.CurrentCultureIgnoreCase));
        return hit == null ? DependencyProperty.UnsetValue : hit.Value;
    }
}
