using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using SoKeToan.Core;

namespace SoKeToan.App;

/// <summary>Company details form, shared by the first-run window and the settings page.</summary>
public class CompanyForm : WrapPanel
{
    readonly Dictionary<string, TextBox> boxes = []; readonly ComboBox region = new() { Width = 330 };
    public CompanyForm()
    {
        foreach (var (p, l, w) in new[] { ("Name", "Tên đơn vị (bắt buộc)", 450.0), ("TaxCode", "Mã số thuế", 200), ("Address", "Địa chỉ", 450), ("Phone", "Điện thoại", 200), ("BankAccount", "Số tài khoản ngân hàng", 250), ("BankName", "Tên ngân hàng", 400),
            ("Director", "Giám đốc", 210), ("Accountant", "Kế toán trưởng", 210), ("Cashier", "Thủ quỹ", 210), ("NameEn", "Tên tiếng Anh (hóa đơn xuất khẩu)", 450), ("AddressEn", "Địa chỉ tiếng Anh", 450),
            ("FxBankAccount", "Tài khoản ngoại tệ", 250), ("FxBankName", "Ngân hàng (tên tiếng Anh)", 400), ("Swift", "Mã SWIFT", 160) })
            Children.Add(Ui.Field(l, boxes[p] = new TextBox { Width = w }));
        foreach (var r in new[] { "Vùng I (nội thành Hà Nội, TP.HCM...)", "Vùng II", "Vùng III", "Vùng IV" }) region.Items.Add(r);
        Children.Add(Ui.Field("Vùng lương tối thiểu (dùng tính trần BHTN)", region));
    }
    public void Load(Company c) { foreach (var (p, b) in boxes) b.Text = (string)typeof(Company).GetProperty(p)!.GetValue(c)!; region.SelectedIndex = c.WageRegion - 1; }
    public void Fill(Company c) { foreach (var (p, b) in boxes) typeof(Company).GetProperty(p)!.SetValue(c, b.Text.Trim()); c.WageRegion = region.SelectedIndex + 1; }
}

public class WelcomeWindow : AppWindow
{
    public CompanyForm Form { get; } = new();
    public WelcomeWindow(Books books) : base("Chào mừng đến với Sổ Kế Toán", 740, 640)
    {
        ShowInTaskbar = true; Form.Load(new Company());
        var s = Ui.Stack(Ui.Title("Thông tin đơn vị"), Ui.Hint("Thông tin này được in trên phiếu và báo cáo. Có thể sửa lại sau trong mục Cài đặt."), Form,
            Ui.Row(Ui.Btn("Bắt đầu sử dụng", () => { var c = books.Company; Form.Fill(c); books.SaveCompany(c); Done(); }, "Primary"), Ui.Btn("Xem thử với dữ liệu mẫu", Demo.Start)));
        s.Margin = new(24, 20, 10, 20); SetRoot(new ScrollViewer { Content = s, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
    }
}

static class Demo
{
    public static void Start() => Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--demo") { UseShellExecute = true });
}

public class SettingsPage : PageBase
{
    readonly MainWindow main; readonly Books b; readonly CompanyForm form = new(); readonly ComboBox size = new() { Width = 160 };
    readonly DatePicker lockDate = new(), vat8 = new(); readonly EditGrid<PayrollParams> rules; public EditGrid<PayrollParams> Rules => rules; readonly EditGrid<TaxBracket> brackets; readonly DatePicker newRule = new();
    readonly ListEditor<Account> accounts; bool rulesDirty; readonly TabControl tabs = new(); string companySaved = "";
    public TabControl Tabs => tabs;

    public SettingsPage(MainWindow main)
    {
        this.main = main; b = main.Books;
        foreach (var t in Ui.TextSizes) size.Items.Add(t);
        var company = Ui.Stack(form, Ui.Row(Ui.Field("Cỡ chữ trên màn hình", size), Ui.Field("Thuế GTGT 8% áp dụng đến hết ngày", vat8)), Ui.Row(Ui.Btn("Lưu", SaveCompany, "Primary")));

        rules = new EditGrid<PayrollParams>(false).Text("Áp dụng từ", "EffectiveFrom", 110, true).Money("Mức tham chiếu (lương cơ sở)", "ReferenceSalary", 130).Money("Lương tối thiểu vùng I", "MinWage1", 125).Money("Vùng II", "MinWage2", 110).Money("Vùng III", "MinWage3", 110).Money("Vùng IV", "MinWage4", 110)
            .Money("Giảm trừ bản thân", "SelfDeduction", 125).Money("Giảm trừ phụ thuộc", "DependentDeduction", 125).Number("NLĐ BHXH %", "EmpBhxh", 80).Number("NLĐ BHYT %", "EmpBhyt", 80).Number("NLĐ BHTN %", "EmpBhtn", 80).Number("Cty BHXH %", "ErBhxh", 80).Number("Cty BHYT %", "ErBhyt", 80).Number("Cty BHTN %", "ErBhtn", 80).Number("KPCĐ %", "ErKpcd", 75);
        ((System.Windows.Data.Binding)((DataGridTextColumn)rules.Columns[0]).Binding).StringFormat = "dd/MM/yyyy";
        rules.Height = 200; rules.FrozenColumnCount = 1; rules.Edited += () => rulesDirty = true;
        brackets = new EditGrid<TaxBracket>().Money("Đến mức (thu nhập tính thuế/tháng)", "UpTo", 300).Number("Thuế suất %", "Rate", 130); brackets.Height = 260; brackets.Width = 450; brackets.HorizontalAlignment = HorizontalAlignment.Left; brackets.Edited += () => rulesDirty = true;
        var addRule = Ui.Btn("Thêm mức mới từ ngày này", AddRule); addRule.VerticalAlignment = VerticalAlignment.Top; addRule.Margin = new(0, 24, 8, 0);
        var pay = Ui.Stack(Ui.Hint("Khi Nhà nước đổi lương cơ sở, lương tối thiểu vùng hoặc mức giảm trừ: chọn ngày áp dụng, thêm mức mới, rồi sửa số trên dòng vừa thêm. Các tháng cũ vẫn giữ mức cũ."), Ui.Row(Ui.Field("Ngày áp dụng", newRule), addRule), rules,
            new TextBlock { Text = "Biểu thuế thu nhập cá nhân lũy tiến (bậc cuối ghi 0 ở cột \"Đến mức\")", FontWeight = FontWeights.SemiBold, Margin = new(0, 16, 0, 8) }, brackets,
            Ui.Row(Ui.Btn("Lưu tham số lương", SaveRules, "Primary"), Ui.Btn("Xóa dòng tham số đang chọn", rules.DeleteCurrentRow)));
        ((FrameworkElement)pay.Children[^1]).Margin = new(0, 14, 0, 0);

        accounts = new(new EditGrid<Account>().Text("Số hiệu", "Code", 130).Text("Tên tài khoản", "Name", -1), b.Accounts, b.SaveAccounts, a => a.Display, null, "", "Hệ thống tài khoản theo Thông tư 133/2016/TT-BTC. Có thể mở thêm tài khoản con khi tài khoản cha chưa có phát sinh.");

        var data = Ui.Stack(Head("Sao lưu dữ liệu"), Ui.Hint("Phần mềm tự sao lưu mỗi khi đóng, giữ 30 ngày gần nhất. Nên chép thêm một bản ra USB mỗi tuần, phòng khi hỏng máy."),
            Ui.Row(Ui.Btn("Sao lưu ngay", Backup, "Primary"), Ui.Btn("Mở thư mục sao lưu", () => { Directory.CreateDirectory(Backups.Folder); Ui.Open(Backups.Folder); }), Ui.Btn("Khôi phục từ bản sao lưu", Restore, "DangerButton")),
            Head("Khóa sổ"), Ui.Hint("Sau khi nộp báo cáo, khóa sổ để không sửa nhầm chứng từ cũ. Chứng từ đến hết ngày khóa sẽ không sửa, xóa hay thêm được."),
            Ui.Row(Ui.Field("Khóa sổ đến hết ngày", lockDate)), Ui.Row(Ui.Btn("Khóa sổ", LockBooks, "Primary"), Ui.Btn("Mở khóa", Unlock)),
            Head("Dùng thử"), Ui.Hint("Mở một cửa sổ riêng với công ty mẫu để tập làm quen. Không ảnh hưởng đến dữ liệu thật."), Ui.Row(Ui.Btn("Mở dữ liệu mẫu", Demo.Start)));
        void Tab(string h, UIElement c, bool scroll = true) => tabs.Items.Add(new TabItem { Header = h, Content = scroll ? new ScrollViewer { Content = new Border { Padding = new(2, 16, 14, 8), Child = c }, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false } : new Border { Child = c } });
        Tab("Thông tin đơn vị", company); Tab("Sao lưu, khóa sổ", data); Tab("Tham số lương, thuế", pay); Tab("Hệ thống tài khoản", accounts, false);
        Content = Ui.Page("Cài đặt", new WrapPanel(), null, tabs);
    }

    static TextBlock Head(string t) => new() { Text = t, FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new(0, 14, 0, 2) };

    public override void Reload()
    {
        var c = b.Company; form.Load(c); size.SelectedItem = c.TextSize; vat8.SelectedDate = c.Vat8Until; lockDate.SelectedDate = c.LockDate; companySaved = CompanyText();
        rules.Load(b.PayrollParams()); brackets.Load(b.TaxBrackets()); rulesDirty = false; accounts.Reload(); newRule.SelectedDate = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).AddMonths(1);
    }

    string CompanyText() { var c = new Company(); form.Fill(c); c.TextSize = (string)size.SelectedItem; c.Vat8Until = vat8.SelectedDate ?? default; return System.Text.Json.JsonSerializer.Serialize(c); }

    public void SaveCompany()
    {
        var c = b.Company; var old = c.TextSize; form.Fill(c); c.TextSize = (string)size.SelectedItem; c.Vat8Until = vat8.SelectedDate ?? throw new UserError("Vui lòng nhập ngày hết hạn mức thuế 8%.");
        b.SaveCompany(c); companySaved = CompanyText();
        if (old != c.TextSize) { if (CanLeave()) main.Restart(); } else { main.ShowCompany(); Dialogs.Info("Đã lưu thông tin đơn vị."); }
    }

    void AddRule()
    {
        rules.MustFinish(); var d = newRule.SelectedDate ?? throw new UserError("Vui lòng chọn ngày áp dụng.");
        if (rules.Rows.Any(r => r.EffectiveFrom == d)) throw new UserError("Đã có mức áp dụng từ ngày này. Vui lòng sửa trực tiếp trên dòng đó.");
        var from = rules.Rows.Where(r => r.EffectiveFrom < d).MaxBy(r => r.EffectiveFrom) ?? rules.Rows.First(); var n = new PayrollParams();
        foreach (var p in typeof(PayrollParams).GetProperties()) p.SetValue(n, p.GetValue(from));
        n.EffectiveFrom = d; rules.Rows.Insert(rules.Rows.Count(r => r.EffectiveFrom < d), n); rulesDirty = true;
    }

    void SaveRules()
    {
        rules.MustFinish(); brackets.MustFinish(); b.SavePayrollRules([.. rules.Rows], [.. brackets.Rows.Where(x => x.UpTo != 0 || x.Rate != 0)]); rulesDirty = false; Dialogs.Info("Đã lưu tham số lương và thuế.");
    }

    void Backup()
    {
        var d = new SaveFileDialog { FileName = $"SoKeToan_{DateTime.Now:yyyy-MM-dd_HHmm}.skt", Filter = "Bản sao lưu Sổ Kế Toán (*.skt)|*.skt" }; if (d.ShowDialog() != true) return;
        b.Db.BackupTo(d.FileName); Dialogs.Info("Đã sao lưu vào:\n" + d.FileName);
    }

    void Restore()
    {
        var d = new OpenFileDialog { Filter = "Bản sao lưu Sổ Kế Toán (*.skt)|*.skt", InitialDirectory = Directory.Exists(Backups.Folder) ? Backups.Folder : "" }; if (d.ShowDialog() != true) return;
        if (!Dialogs.Confirm($"Thay toàn bộ dữ liệu hiện tại bằng bản sao lưu:\n{Path.GetFileName(d.FileName)}\n\nDữ liệu hiện tại sẽ được sao lưu lại trước, phòng khi chọn nhầm.", "Khôi phục", "Quay lại")) return;
        RestoreFile(d.FileName);
    }

    public void RestoreFile(string file)
    {
        var safety = Path.Combine(Backups.Folder, $"TruocKhoiPhuc_{DateTime.Now:yyyy-MM-dd_HHmmss}.skt");
        b.Db.BackupTo(safety); b.Db.RestoreFrom(file); rulesDirty = false; Reload(); main.Restart();
        Dialogs.Info("Đã khôi phục dữ liệu. Bản trước khi khôi phục được giữ tại:\n" + safety);
    }

    void LockBooks()
    {
        var c = b.Company; c.LockDate = lockDate.SelectedDate ?? throw new UserError("Vui lòng chọn ngày khóa sổ."); b.SaveCompany(c); Dialogs.Info($"Đã khóa sổ đến hết ngày {c.LockDate:dd/MM/yyyy}.");
    }
    void Unlock()
    {
        var c = b.Company; if (c.LockDate == null) throw new UserError("Sổ hiện không khóa.");
        if (!Dialogs.Confirm($"Mở khóa sổ (đang khóa đến {c.LockDate:dd/MM/yyyy})?", "Mở khóa")) return;
        c.LockDate = null; b.SaveCompany(c); lockDate.SelectedDate = null;
    }

    public override bool CanLeave()
    {
        if (!accounts.CanLeave()) return false;
        if (!rules.Finish() || !brackets.Finish()) { Dialogs.Error("Có ô chưa nhập đúng. Vui lòng sửa lại hoặc bấm Esc để bỏ."); return false; }
        if (!rulesDirty && CompanyText() == companySaved) return true;
        return Dialogs.Confirm("Cài đặt có thay đổi chưa lưu. Rời trang mà không lưu?", "Rời trang, không lưu", "Quay lại");
    }
}
