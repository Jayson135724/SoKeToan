using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using SoKeToan.Core;

namespace SoKeToan.App;

public class ReportsPage : PageBase
{
    public static readonly string[] Names =
    [
        "Kết quả hoạt động kinh doanh", "Tình hình tài chính", "Bảng cân đối tài khoản", "Công nợ phải thu", "Công nợ phải trả", "Chi tiết công nợ một đối tượng",
        "Bảng kê hóa đơn bán ra", "Bảng kê hóa đơn mua vào", "Tổng hợp thuế GTGT", "Sổ nhật ký chung", "Sổ chi tiết tài khoản",
        "Tồn kho theo từng kho", "Nhập - xuất - tồn", "Thẻ kho", "Công nợ ngoại tệ", "Sổ chi tiết ngoại tệ",
    ];
    readonly Books books; readonly Reports reports; readonly PeriodBar period = new(); public ListBox Menu { get; } = new() { Width = 250, FontSize = 15 };
    readonly DataGrid grid = new() { IsReadOnly = true, CanUserSortColumns = false }; readonly TextBlock title = new() { FontSize = 18, FontWeight = FontWeights.SemiBold }, sub = Ui.Hint(""), note = Ui.Hint("");
    readonly SearchBox account, partner, product, warehouse; readonly ComboBox currency = new() { Width = 100, ItemsSource = Fx.Currencies.Skip(1).ToList() }; readonly FrameworkElement currencyField, accountField, partnerField, productField, warehouseField;
    public Report? Current { get; private set; }

    public ReportsPage(Books books)
    {
        this.books = books; reports = new(books); account = new SearchBox([]); partner = new SearchBox([]); product = new SearchBox([]); warehouse = new SearchBox([]);
        productField = Ui.Field("Hàng hóa", product, 280); warehouseField = Ui.Field("Kho (để trống: tất cả)", warehouse, 230);
        accountField = Ui.Field("Tài khoản", account, 340); partnerField = Ui.Field("Khách hàng / Nhà cung cấp", partner, 340);
        currencyField = Ui.Field("Loại tiền", currency); currency.SelectedIndex = 0; currency.SelectionChanged += (_, _) => Ui.Try(Run);
        period.Children.Add(accountField); period.Children.Add(currencyField); period.Children.Add(partnerField); period.Children.Add(productField); period.Children.Add(warehouseField); product.Picked += () => Ui.Try(Run); warehouse.Picked += () => Ui.Try(Run);
        foreach (var n in Names) Menu.Items.Add(new ListBoxItem { Content = n, Padding = new(12, 9, 8, 9) });
        Menu.SelectedIndex = 0; Menu.SelectionChanged += (_, _) => Ui.Try(Run); period.Changed += () => Ui.Try(Run); account.Picked += () => Ui.Try(Run); partner.Picked += () => Ui.Try(Run);
        var bar = Ui.Row(Ui.Btn("In / Xem PDF", () => { var r = Need(); Ui.OpenPdf(FileName(r), f => PdfFiles.Save(r, books.Company, f)); }, "Primary"), Ui.Btn("Xuất Excel", () => { var r = Need(); Ui.SaveExcel(FileName(r), f => ExcelFiles.Save(r, books.Company, f)); }));
        bar.Margin = new(0, 0, 0, 14);
        var g = new Grid(); g.ColumnDefinitions.Add(new() { Width = GridLength.Auto }); g.ColumnDefinitions.Add(new());
        var right = Ui.Layout(Ui.Stack(title, sub), grid, note); right.Margin = new(18, 0, 0, 0); Grid.SetColumn(right, 1); g.Children.Add(Menu); g.Children.Add(right);
        
        Content = Ui.Page("Báo cáo", bar, period, g);
    }

    Report Need() => Current ?? throw new UserError("Vui lòng chọn đủ thông tin để xem báo cáo trước.");
    string FileName(Report r) => $"{Names[Menu.SelectedIndex]} {period.From:yyyyMMdd}-{period.To:yyyyMMdd}";

    public override void Reload()
    {
        account.SetItems(Pick.Accounts(books.Accounts())); partner.SetItems(Pick.Partners(books.Partners()));
        account.Value ??= "111"; var goods = books.Products().Where(p => p.Stocked).ToList(); product.SetItems(goods.Select(p => new Pick(p.Id, p.Display))); product.Value ??= goods.FirstOrDefault()?.Id;
        warehouse.SetItems(new Stock(books).Warehouses().Select(w => new Pick(w.Id, w.Name))); Run();
    }

    void Run()
    {
        int k = Menu.SelectedIndex; DateTime a = period.From, z = period.To;
        if (k == 15 && account.Value is string now && !(Fx.ForeignAccount(now) || Books.NeedsPartner(now))) account.Value = "1122";
        currencyField.Visibility = k == 15 ? Visibility.Visible : Visibility.Collapsed; accountField.Visibility = k is 10 or 15 ? Visibility.Visible : Visibility.Collapsed; partnerField.Visibility = k == 5 ? Visibility.Visible : Visibility.Collapsed; productField.Visibility = warehouseField.Visibility = k == 13 ? Visibility.Visible : Visibility.Collapsed;
        Current = a > z ? throw new UserError("Ngày bắt đầu phải trước ngày kết thúc.") : k switch
        {
            0 => reports.ProfitAndLoss(a, z), 1 => reports.BalanceSheet(a, z), 2 => reports.TrialBalance(a, z), 3 => reports.Aging("S", z), 4 => reports.Aging("P", z),
            5 => partner.Value is long id ? reports.PartnerStatement(id, a, z) : null, 6 => reports.VatList("S", a, z), 7 => reports.VatList("P", a, z), 8 => reports.VatSummary(a, z),
            9 => reports.GeneralJournal(a, z), 11 => reports.StockOnHand(z), 12 => reports.StockMovement(a, z), 13 => product.Value is long g ? reports.StockCard(g, warehouse.Value as long?, a, z) : null, 14 => reports.ForeignOpen(z), 15 => reports.ForeignLedger((string)account.Value!, (string)currency.SelectedItem, a, z), _ => account.Value is string acc ? reports.Ledger(acc, a, z) : null,
        };
        Ui.Fill(grid, Current); title.Text = Current?.Title ?? Names[k]; sub.Text = Current?.Subtitle ?? (k == 13 ? "Chưa có hàng hóa theo dõi kho." : "Vui lòng chọn khách hàng hoặc nhà cung cấp ở trên."); note.Text = Current?.Note ?? "";
    }
}
