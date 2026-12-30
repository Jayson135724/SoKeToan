using System.Windows;
using System.Windows.Controls;
using SoKeToan.Core;

namespace SoKeToan.App;

public static class RateCheck
{
    /// <summary>Questions a rate that is far from the last one, usually a slipped decimal mark.</summary>
    public static bool Ask(Books books, string currency, decimal rate)
    {
        if (!Fx.Foreign(currency) || rate <= 0) return true;
        decimal last = new ForeignBooks(books).LastRate(currency); bool odd = last > 0 ? Math.Abs(rate / last - 1) > 0.05m : currency is "USD" or "EUR" or "GBP" or "SGD" && rate < 5000;
        return !odd || Dialogs.Confirm($"Tỷ giá 1 {currency} = {rate:#,##0.##} đ có đúng không?" + (last > 0 ? $"\n\nLần gần nhất là {last:#,##0.##} đ." : ""), "Đúng, lưu", "Quay lại");
    }
}

/// <summary>Shipping details printed on the commercial invoice.</summary>
public class ExportWindow : AppWindow
{
    public ExportWindow(Invoice i, Company co) : base("Thông tin xuất khẩu", 720, 560)
    {
        TextBox contract = new() { Text = i.ContractNo }, load = new() { Text = i.PortLoading }, dest = new() { Text = i.PortDischarge }, vessel = new() { Text = i.Vessel };
        SearchBox Box(string value, params string[] list) => new(list.Select(x => new Pick(x, x))) { FreeText = true, Value = value };
        var term = Box(i.Incoterm, "FOB", "CIF", "CFR", "EXW", "FCA", "DAP"); var pay = Box(i.PaymentTerms, "T/T 100% before shipment", "30% deposit by T/T, 70% against copy of B/L", "Irrevocable L/C at sight", "T/T 30 days after B/L date");
        void Save()
        {
            term.Settle(); pay.Settle();
            (i.ContractNo, i.Incoterm, i.PortLoading, i.PortDischarge, i.Vessel, i.PaymentTerms) = (contract.Text.Trim(), term.Value as string ?? "", load.Text.Trim(), dest.Text.Trim(), vessel.Text.Trim(), pay.Value as string ?? ""); Done();
        }
        var s = Ui.Stack(Ui.Hint("Các ô này in trên hóa đơn thương mại tiếng Anh, nên ghi bằng tiếng Anh."), Ui.Row(Ui.Field("Số hợp đồng", contract, 300), Ui.Field("Điều kiện giao hàng (Incoterms)", term, 300)),
            Ui.Row(Ui.Field("Cảng xếp hàng", load, 300), Ui.Field("Cảng dỡ hàng", dest, 300)), Ui.Field("Tên tàu, số chuyến", vessel, 614), Ui.Field("Điều kiện thanh toán", pay, 614),
            string.IsNullOrEmpty(co.NameEn) ? Ui.Hint("Chưa có tên công ty tiếng Anh. Bổ sung trong Cài đặt, thẻ Thông tin đơn vị.") : new Grid(), Ui.Row(Ui.Btn("Lưu", Save, "Primary"), Ui.Btn("Đóng", Close)));
        s.Margin = new(24, 18, 10, 18); SetRoot(new ScrollViewer { Content = s, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
    }
}

/// <summary>Chooses which deposits a foreign invoice uses up.</summary>
public class DepositWindow : AppWindow
{
    public DepositWindow(Books books, Invoice i, long partner, string currency, DateTime date) : base("Tiền cọc đã nhận", 640, 460)
    {
        var free = new ForeignBooks(books).Deposits(i.Kind, partner, currency, date, i.Id); var boxes = free.ToDictionary(v => v.Id, v => new CheckBox { IsChecked = i.DepositIds.Contains(v.Id), Margin = new(0, 9, 0, 9), Content = $"{v.Number} - ngày {v.Date:dd/MM/yyyy} - {v.FxText} - tỷ giá {v.Rate:#,##0.##}" });
        var list = new StackPanel(); foreach (var b in boxes.Values) list.Children.Add(b);
        if (free.Count == 0) list.Children.Add(Ui.Hint($"Không có khoản cọc {currency} nào chưa dùng của đối tượng này đến ngày {date:dd/MM/yyyy}.\n\nLập phiếu {(i.Kind == "S" ? "thu" : "chi")} bằng {currency}, để trống ô hóa đơn, thì khoản đó sẽ hiện ở đây."));
        void Save() { i.DepositIds = boxes.Where(b => b.Value.IsChecked == true).Select(b => b.Key).ToList(); Done(); }
        var root = Ui.Layout(Ui.Hint("Đánh dấu khoản cọc dùng cho hóa đơn này. Phần hàng đã cọc được ghi theo tỷ giá ngày nhận cọc, phần còn lại theo tỷ giá hóa đơn."), new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false },
            Ui.Row(Ui.Btn("Lưu", Save, "Primary"), Ui.Btn("Đóng", Close)));
        root.Margin = new(24, 16, 20, 18); SetRoot(root);
    }
}

public class RevalueWindow : AppWindow
{
    public Dictionary<string, NumBox> Rates { get; } = []; readonly DatePicker date = new(); readonly StackPanel list = new(); readonly Books books;
    public RevalueWindow(Books books) : base("Đánh giá lại ngoại tệ cuối kỳ", 760, 600)
    {
        this.books = books; var t = DateTime.Today; date.SelectedDate = t.Month == 12 ? new DateTime(t.Year, 12, 31) : new DateTime(t.Year - 1, 12, 31);
        date.SelectedDateChanged += (_, _) => Ui.Try(Show);
        var root = Ui.Layout(Ui.Stack(Ui.Hint("Thường làm vào ngày 31/12, trước khi kết chuyển cuối năm. Dùng tỷ giá chuyển khoản trung bình cuối kỳ của ngân hàng công ty hay giao dịch. Tiền cọc của khách và tiền cọc cho nhà cung cấp không đánh giá lại."), Ui.Field("Đến hết ngày", date)),
            new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false },
            Ui.Stack(Ui.Hint("Phần mềm lập bút toán qua tài khoản 413 sang 515 hoặc 635, và tự hoàn nhập vào ngày hôm sau. Làm lại thì bút toán cũ được thay thế."), Ui.Row(Ui.Btn("Đánh giá lại", Run, "Primary"), Ui.Btn("Đóng", Close))));
        root.Margin = new(24, 16, 20, 18); SetRoot(root); Show();
    }
    void Show()
    {
        list.Children.Clear(); Rates.Clear(); var fb = new ForeignBooks(books); var items = fb.Monetary(date.SelectedDate ?? DateTime.Today);
        if (items.Count == 0) { list.Children.Add(Ui.Hint("Không có số dư ngoại tệ đến ngày này.")); return; }
        foreach (var g in items.GroupBy(i => i.Currency))
        {
            string Sum(string acc) => Fx.Text(g.Where(i => i.Account.StartsWith(acc)).Sum(i => Math.Abs(i.FxAmount)), g.Key);
            var n = Rates[g.Key] = new NumBox(false) { Width = 170, Value = fb.LastRate(g.Key) };
            var info = Ui.Hint($"Tiền: {Sum("11")}     Phải thu: {Sum("131")}     Phải trả: {Sum("331")}"); info.Margin = new(0, 30, 0, 0);
            list.Children.Add(Ui.Row(Ui.Field($"Tỷ giá 1 {g.Key}", n), info));
        }
    }
    public void Run()
    {
        var d = date.SelectedDate ?? throw new UserError("Vui lòng nhập ngày."); foreach (var n in Rates.Values) n.Read();
        long net = new ForeignBooks(books).Revalue(d, Rates.ToDictionary(r => r.Key, r => r.Value.Value));
        Dialogs.Info(net == 0 ? "Không có chênh lệch tỷ giá." : $"Đã đánh giá lại đến ngày {d:dd/MM/yyyy}. {(net > 0 ? "Lãi" : "Lỗ")} chênh lệch tỷ giá: {Ui.Money(Math.Abs(net))} đ."); Done();
    }
}
