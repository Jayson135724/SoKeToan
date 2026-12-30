using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SoKeToan.Core;

namespace SoKeToan.App;

/// <summary>Two bars per month on one scale. Exact figures show on hover and are in the income statement.</summary>
public class BarChart : Grid
{
    const double PlotHeight = 204;

    public void Show(string first, string second, IReadOnlyList<(string label, long a, long b)> data)
    {
        Children.Clear(); RowDefinitions.Clear(); ColumnDefinitions.Clear();
        double top = Nice(data.SelectMany(d => new[] { d.a, d.b }).DefaultIfEmpty(0).Max());
        RowDefinitions.Add(new() { Height = GridLength.Auto }); RowDefinitions.Add(new() { Height = new(PlotHeight) }); RowDefinitions.Add(new() { Height = GridLength.Auto });
        ColumnDefinitions.Add(new() { Width = GridLength.Auto }); foreach (var _ in data) ColumnDefinitions.Add(new());

        var legend = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, 0, 0, 12) }; SetColumnSpan(legend, data.Count + 1);
        foreach (var (name, brush) in new[] { (first, "Series1"), (second, "Series2") })
        {
            legend.Children.Add(new Border { Width = 12, Height = 12, CornerRadius = new(3), Background = Ui.Brush(brush), VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 1, 7, 0) });
            legend.Children.Add(new TextBlock { Text = name, Margin = new(0, 0, 18, 0), Foreground = Ui.Brush("Muted") });
        }
        Children.Add(legend);

        for (int k = 0; k <= 2; k++)
        {
            double y = PlotHeight * k / 2;
            var line = new Border { Height = 1, Background = Ui.Brush(k == 0 ? "InputLine" : "Line"), VerticalAlignment = VerticalAlignment.Bottom, Margin = new(0, 0, 0, y == PlotHeight ? y - 1 : y), IsHitTestVisible = false };
            SetZIndex(line, -1); SetRow(line, 1); SetColumn(line, 1); SetColumnSpan(line, Math.Max(1, data.Count)); Children.Add(line);
            var tick = new TextBlock { Text = Short(top * k / 2), FontSize = 13, Foreground = Ui.Brush("Muted"), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(0, 0, 10, Math.Max(0, Math.Min(y - 9, PlotHeight - 14))) };
            SetRow(tick, 1); Children.Add(tick);
        }
        for (int i = 0; i < data.Count; i++)
        {
            var d = data[i];
            var bars = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom };
            foreach (var (v, brush) in new[] { (d.a, "Series1"), (d.b, "Series2") })
                bars.Children.Add(new Border { Width = 20, Height = v <= 0 ? 0 : Math.Max(2, PlotHeight * v / top), Background = Ui.Brush(brush), CornerRadius = new(4, 4, 0, 0), Margin = new(1, 0, 1, 0), VerticalAlignment = VerticalAlignment.Bottom });
            // The whole month column reacts to the mouse, not just the thin bars.
            var hit = new Border { Background = Brushes.Transparent, Child = bars, ToolTip = $"{d.label}\n{first}: {Ui.Money(d.a)} đ\n{second}: {Ui.Money(d.b)} đ\nLợi nhuận: {Ui.Money(d.a - d.b)} đ" };
            ToolTipService.SetInitialShowDelay(hit, 100); hit.MouseEnter += (_, _) => hit.Background = Ui.Brush("Hover"); hit.MouseLeave += (_, _) => hit.Background = Brushes.Transparent;
            SetRow(hit, 1); SetColumn(hit, i + 1); Children.Add(hit);
            var name = new TextBlock { Text = d.label, FontSize = 13.5, Foreground = Ui.Brush("Muted"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new(0, 6, 0, 0) }; SetRow(name, 2); SetColumn(name, i + 1); Children.Add(name);
        }
    }

    static double Nice(long max)
    {
        if (max <= 0) return 1_000_000;
        double p = Math.Pow(10, Math.Floor(Math.Log10(max)));
        return new[] { 1, 2, 4, 6, 8, 10 }.Select(m => m * p).First(v => v >= max);
    }
    static string Short(double v) => v == 0 ? "0" : v >= 1e9 ? $"{v / 1e9:0.#} tỷ" : v >= 1e6 ? $"{v / 1e6:0.#} triệu" : $"{v / 1e3:0.#} nghìn";
}
