using System.Windows;
using System.Windows.Controls;

namespace SoKeToan.App;

/// <summary>The user guide, readable inside the app without any other program.</summary>
public class HelpWindow : AppWindow
{
    public HelpWindow() : base("Hướng dẫn sử dụng", 860, 720)
    {
        var s = new StackPanel { Margin = new(28, 20, 28, 24) };
        using var r = new StreamReader(typeof(HelpWindow).Assembly.GetManifestResourceStream("HuongDan.md")!);
        foreach (var line in r.ReadToEnd().Split('\n').Select(l => l.TrimEnd()))
        {
            if (line == "") continue;
            bool h1 = line.StartsWith("# "), h2 = line.StartsWith("## "), item = line.StartsWith("- ") || (line.Length > 2 && char.IsDigit(line[0]) && line[1] == '.');
            s.Children.Add(new TextBlock
            {
                Text = (h1 ? line[2..] : h2 ? line[3..] : line.StartsWith("- ") ? "•  " + line[2..] : line).Replace("**", "").Replace("`", ""), TextWrapping = TextWrapping.Wrap, LineHeight = h1 ? 34 : 25, FontSize = h1 ? 24 : h2 ? 19 : 16,
                FontWeight = h1 || h2 ? FontWeights.SemiBold : FontWeights.Normal, Margin = new(item ? 14 : 0, h2 ? 16 : 2, 0, 4),
            });
        }
        SetRoot(new ScrollViewer { Content = s, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
    }
}
