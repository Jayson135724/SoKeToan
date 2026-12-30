using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Microsoft.Win32;
using SoKeToan.Core;

namespace SoKeToan.App;

/// <summary>One editable list with save, search and Excel import/export.</summary>
public class ListEditor<T> : UserControl where T : GridRow, new()
{
    readonly Func<List<T>> load; readonly Action<List<T>> save; readonly TextBox search = new() { Width = 260 };
    public EditGrid<T> Grid { get; }
    public bool Dirty { get; private set; }

    public ListEditor(EditGrid<T> grid, Func<List<T>> load, Action<List<T>> save, Func<T, string> text, ExcelList<T>? excel, string file, string hint)
    {
        Grid = grid; this.load = load; this.save = save; grid.Edited += () => Dirty = true;
        search.TextChanged += (_, _) =>
        {
            if (!grid.Finish()) return;
            var v = CollectionViewSource.GetDefaultView(grid.Rows); var q = search.Text; v.Filter = q == "" ? null : x => x is not T t || Ui.Match(text(t), q);
        };
        var bar = Ui.Row(Ui.Btn("Lưu", Save, "Primary"), Ui.Btn("Thêm dòng", () => { search.Text = ""; grid.AddRow(); }), Ui.Btn("Xóa dòng đang chọn", grid.DeleteCurrentRow));
        if (excel != null)
        {
            bar.Children.Add(Ui.Btn("Nhập từ Excel", () =>
            {
                grid.MustFinish(); var d = new OpenFileDialog { Filter = "Tệp Excel (*.xlsx)|*.xlsx" }; if (d.ShowDialog() != true) return;
                var rows = grid.Rows.ToList(); var (a, u) = excel.Import(d.FileName, rows); grid.Load(rows); Dirty = true;
                Dialogs.Info($"Đã đọc {a} dòng mới, cập nhật {u} dòng. Vui lòng kiểm tra rồi bấm Lưu.");
            }));
            bar.Children.Add(Ui.Btn("Xuất Excel", () => { grid.MustFinish(); Ui.SaveExcel(file, f => excel.Export(grid.Rows, f)); }));
        }
        var find = Ui.Field("Tìm", search); bar.Margin = new(0, 14, 0, 12);
        Content = Ui.Layout(Ui.Stack(bar, find), grid, Ui.Hint(hint));
    }

    public void Reload() { search.Text = ""; Grid.Load(load()); Dirty = false; }
    public void Save()
    {
        Grid.MustFinish(); save(Grid.Rows.ToList()); Dirty = false; Reload();
    }

    public bool CanLeave()
    {
        if (!Grid.Finish()) { Dialogs.Error("Có ô chưa nhập đúng. Vui lòng sửa lại hoặc bấm Esc để bỏ."); return false; }
        if (!Dirty) return true;
        int c = Dialogs.Choose("Danh sách có thay đổi chưa lưu.", "Lưu", "Không lưu", "Quay lại");
        if (c == 2) return false;
        if (c == 0) return Ui.Try(Save);
        Reload(); return true;
    }
}

public class ListsPage : PageBase
{
    public ListEditor<Partner> Partners { get; } public ListEditor<Product> Products { get; } public ListEditor<Employee> Employees { get; } public ListEditor<Warehouse> Warehouses { get; }
    public TabControl Tabs { get; } = new();
    int shown;

    public ListsPage(Books b)
    {
        List<Pick> rev = [], cost = [], store = []; var st = new Stock(b); List<Pick> tax = [new("LT", "Lũy tiến"), new("10", "Khấu trừ 10%"), new("0", "Không khấu trừ")];
        void Accounts() { var a = b.PostingAccounts(); rev = Pick.Accounts(a.Where(x => x.Code[0] is '5' or '7' or '3')); cost = Pick.Accounts(a.Where(x => x.Code[0] is '6' or '1' or '2')); store = Pick.Accounts(a.Where(x => x.Code.StartsWith("15"))); }
        Accounts();
        var pg = new EditGrid<Partner>().Text("Mã", "Code", 90).Text("Tên", "Name", -2).Text("Mã số thuế", "TaxCode", 130).Text("Địa chỉ", "Address", -2).Text("Điện thoại", "Phone", 120).Text("Email", "Email", 150).Check("Khách hàng", "IsCustomer", 85).Check("Nhà cung cấp", "IsSupplier", 85);
        pg.NewRow = p => p.IsCustomer = true;
        var gg = new EditGrid<Product>().Text("Mã", "Code", 120).Text("Tên hàng hóa, dịch vụ", "Name", 230).Text("Tên tiếng Anh", "NameEn", 190).Text("Đơn vị gốc", "Unit", 95).Number("Giá bán", "SalePrice", 130).Number("Giá mua", "BuyPrice", 130).Pick("Thuế suất", "VatRate", 130, () => Pick.Vat).Pick("TK doanh thu", "RevenueAccount", 200, () => rev).Check("Theo dõi kho", "Stocked", 85).Text("Quy đổi", "Conversions", 190).Pick("TK kho", "StockAccount", 150, () => store); gg.FrozenColumnCount = 2;
        var eg = new EditGrid<Employee>().Text("Mã", "Code", 75).Text("Họ và tên", "Name", 180).Text("Chức vụ", "Position", 120).Money("Lương cơ bản", "BaseSalary", 120).Money("Lương đóng BH", "InsuredSalary", 120).Money("Phụ cấp chịu thuế", "TaxableAllowance", 115).Money("Phụ cấp miễn thuế", "ExemptAllowance", 115)
            .Money("Người phụ thuộc", "Dependents", 85).Pick("Cách tính thuế", "TaxMode", 135, () => tax).Pick("TK chi phí", "CostAccount", 200, () => cost).Text("Mã số thuế", "TaxCode", 125).Text("Số tài khoản", "BankAccount", 150).Check("Đang làm việc", "Active", 85);
        eg.FrozenColumnCount = 2;
        Partners = new(pg, b.Partners, b.SavePartners, p => $"{p.Code} {p.Name} {p.TaxCode} {p.Phone}", ExcelLists.Partners, "Khach hang - Nha cung cap", "Có thể sao chép nhiều dòng từ Excel rồi bấm Ctrl+V để dán. Nhớ bấm Lưu khi xong.");
        Products = new(gg, b.Products, b.SaveProducts, p => $"{p.Code} {p.Name}", ExcelLists.Products, "Hang hoa - Dich vu", "Giá tính theo đơn vị gốc và được điền sẵn khi lập hóa đơn. Hàng để trong kho: đánh dấu Theo dõi kho, đơn vị gốc nên là kg, cột Quy đổi ghi Tấn=1000; Bao=50.");
        Employees = new(eg, b.Employees, b.SaveEmployees, p => $"{p.Code} {p.Name} {p.Position}", ExcelLists.Employees, "Nhan vien", "Lương đóng BH bằng 0 nghĩa là không tham gia bảo hiểm. Nhân viên nghỉ việc: bỏ dấu ở cột Đang làm việc.");
        var wg = new EditGrid<Warehouse>().Text("Mã", "Code", 110).Text("Tên kho", "Name", -1).Text("Địa chỉ", "Address", -1).Text("Thủ kho", "Keeper", 200);
        Warehouses = new(wg, st.Warehouses, st.SaveWarehouses, w => $"{w.Code} {w.Name}", ExcelLists.Warehouses, "Kho", "Mỗi kho một dòng. Kho đã có phát sinh thì không xóa được.");
        Tabs.Items.Add(new TabItem { Header = "Khách hàng, nhà cung cấp", Content = Pad(Partners) }); Tabs.Items.Add(new TabItem { Header = "Hàng hóa, dịch vụ", Content = Pad(Products) }); Tabs.Items.Add(new TabItem { Header = "Nhân viên", Content = Pad(Employees) }); Tabs.Items.Add(new TabItem { Header = "Kho", Content = Pad(Warehouses) });
        Tabs.SelectionChanged += (_, e) =>
        {
            if (e.OriginalSource != Tabs || Tabs.SelectedIndex == shown) return;
            // Check the tab being left; going back to it re-raises this event, which then matches "shown".
            if (!Leave(shown)) { Dispatcher.BeginInvoke(() => Tabs.SelectedIndex = shown); return; }
            shown = Tabs.SelectedIndex;
        };
        reload = () => { Accounts(); Partners.Reload(); Products.Reload(); Employees.Reload(); Warehouses.Reload(); };
        Content = Ui.Page("Danh mục", new WrapPanel(), null, Tabs);
    }
    readonly Action reload;
    static UIElement Pad(FrameworkElement e) { e.Margin = new(0, 0, 0, 0); return e; }
    bool Leave(int tab) => tab switch { 0 => Partners.CanLeave(), 1 => Products.CanLeave(), 2 => Employees.CanLeave(), _ => Warehouses.CanLeave() };
    public override void Reload() => reload();
    public override bool CanLeave() => Leave(shown);
}
