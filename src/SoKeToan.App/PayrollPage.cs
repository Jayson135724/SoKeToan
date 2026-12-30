using System.Windows;
using System.Windows.Controls;
using SoKeToan.Core;

namespace SoKeToan.App;

public class PayrollPage : PageBase
{
    readonly Books books; readonly ComboBox month = new() { Width = 90 }, year = new() { Width = 100 }; readonly NumBox days = new(false) { Width = 90 };
    readonly TextBlock state = new() { FontWeight = FontWeights.SemiBold, Margin = new(0, 32, 0, 0) }, sum = new() { FontWeight = FontWeights.SemiBold, Margin = new(0, 10, 0, 0), TextWrapping = TextWrapping.Wrap };
    readonly Button save, post, unpost, refresh;
    Payroll p = new(); bool dirty, busy; string shown = "";
    public EditGrid<PayrollLine> Lines { get; }

    public PayrollPage(Books books)
    {
        this.books = books;
        for (int m = 1; m <= 12; m++) month.Items.Add(m);
        for (int y = 2026; y <= DateTime.Today.Year + 1; y++) year.Items.Add(y);
        busy = true; month.SelectedItem = DateTime.Today.Month; year.SelectedItem = DateTime.Today.Year; busy = false;
        month.SelectionChanged += (_, _) => MonthPicked(); year.SelectionChanged += (_, _) => MonthPicked();
        Lines = new EditGrid<PayrollLine>(canAdd: false)
            .Text("Mã", "Code", 70, true).Text("Họ và tên", "Name", 170, true).Money("Lương cơ bản", "BaseSalary", 120, true).Number("Ngày công", "WorkDays", 80)
            .Money("Thưởng", "Bonus", 115).Money("Trừ khác", "OtherDeduction", 105).Money("Tổng thu nhập", "Gross", 125, true).Money("Bảo hiểm NLĐ", "EmpInsurance", 115, true)
            .Money("Thu nhập tính thuế", "TaxableIncome", 125, true).Money("Thuế TNCN", "Pit", 110, true).Money("Thực lĩnh", "Net", 125, true).Money("BH + KPCĐ công ty chịu", "ErInsurance", 135, true);
        Lines.FrozenColumnCount = 2;
        Lines.Edited += () => { dirty = true; Recompute(); };
        days.ValueEdited += () =>
        {
            if (days.Value <= 0) { days.Value = p.StandardDays; Dialogs.Error("Số ngày công chuẩn phải lớn hơn 0."); return; }
            // Staff on a full month stay on a full month.
            foreach (var l in p.Lines.Where(l => l.WorkDays == p.StandardDays)) l.WorkDays = days.Value;
            p.StandardDays = days.Value; dirty = true; Recompute();
        };
        save = Ui.Btn("Lưu tạm", () => Save(false)); post = Ui.Btn("Ghi sổ", () => Save(true), "Primary"); unpost = Ui.Btn("Bỏ ghi sổ để sửa", Unpost);
        refresh = Ui.Btn("Cập nhật từ danh sách nhân viên", () => { Lines.MustFinish(); books.RefreshFromEmployees(p); dirty = true; Show(); });
        var bar = Ui.Row(post, save, unpost, refresh, Ui.Btn("In bảng lương", () => { Ready(); Ui.OpenPdf("Bang luong " + p.Month, f => PdfFiles.Save(new Reports(books).PayrollTable(p), books.Company, f)); }),
            Ui.Btn("In phiếu lương", () => { Ready(); Ui.OpenPdf("Phieu luong " + p.Month, f => PdfFiles.SavePayslips(p, books.ParamsFor(p.Month), books.Company, f)); }),
            Ui.Btn("Xuất Excel", () => { Ready(); Ui.SaveExcel("Bang luong " + p.Month, f => ExcelFiles.Save(new Reports(books).PayrollTable(p), books.Company, f)); }));
        bar.Margin = new(0, 0, 0, 14);
        Content = Ui.Layout(Ui.Stack(Ui.Title("Tiền lương"), bar, Ui.Row(Ui.Field("Tháng", month), Ui.Field("Năm", year), Ui.Field("Công chuẩn", days), state)), Lines,
            Ui.Stack(sum, Ui.Hint("Chỉ nhập các cột nền trắng: ngày công, thưởng, trừ khác. Bảo hiểm và thuế được tính tự động theo tham số trong Cài đặt. Trả lương bằng phiếu chi, tài khoản đối ứng 334.")));
    }

    string Wanted => $"{year.SelectedItem}-{month.SelectedItem:00}";
    void Ready() { Lines.MustFinish(); if (p.Lines.Count == 0) throw new UserError("Chưa có nhân viên. Vui lòng thêm nhân viên trong mục Danh mục."); }

    void MonthPicked()
    {
        if (busy) return;
        if (!CanLeave()) { busy = true; year.SelectedItem = int.Parse(shown[..4]); month.SelectedItem = int.Parse(shown[5..]); busy = false; return; }
        Reload();
    }

    public override void Reload()
    {
        if (!Ui.Try(() => p = books.GetPayroll(Wanted))) return;
        shown = Wanted; dirty = false; Show();
    }

    void Show()
    {
        bool posted = p.JournalId != null;
        days.Value = p.StandardDays; days.IsEnabled = !posted; Lines.Load(p.Lines); Lines.IsReadOnly = posted;
        save.Visibility = post.Visibility = refresh.Visibility = posted ? Visibility.Collapsed : Visibility.Visible; unpost.Visibility = posted ? Visibility.Visible : Visibility.Collapsed;
        state.Text = posted ? "Đã ghi sổ" : p.Id != 0 ? "Đã lưu tạm, chưa ghi sổ" : p.Lines.Count == 0 ? "Chưa có nhân viên. Thêm nhân viên trong mục Danh mục." : "Chưa lưu";
        Totals();
    }

    void Recompute() { if (!Ui.Try(() => books.Recompute(p))) return; foreach (var l in p.Lines) l.Refresh(); Totals(); }
    void Totals() => sum.Text = $"Tổng thu nhập: {Ui.Money(p.Lines.Sum(l => l.Gross))} đ     Thực lĩnh: {Ui.Money(p.Lines.Sum(l => l.Net))} đ     Thuế TNCN: {Ui.Money(p.Lines.Sum(l => l.Pit))} đ     Tổng chi phí công ty: {Ui.Money(p.Lines.Sum(l => l.Gross + l.ErInsurance))} đ";

    public void Save(bool toBooks)
    {
        Ready(); days.Read();
        if (toBooks && !Dialogs.Confirm($"Ghi sổ bảng lương tháng {p.Month[5..]}/{p.Month[..4]}?\n\nPhần mềm sẽ tự lập bút toán lương, bảo hiểm và thuế TNCN.", "Ghi sổ")) return;
        books.SavePayroll(p, toBooks); dirty = false; Show();
    }

    void Unpost()
    {
        if (!Dialogs.Confirm("Bỏ ghi sổ sẽ xóa bút toán lương của tháng này để sửa lại bảng lương. Tiếp tục?", "Bỏ ghi sổ")) return;
        books.UnpostPayroll(p.Month); Reload();
    }

    public override bool CanLeave()
    {
        if (!Lines.Finish()) { Dialogs.Error("Có ô chưa nhập đúng. Vui lòng sửa lại hoặc bấm Esc để bỏ."); return false; }
        if (!dirty) return true;
        int c = Dialogs.Choose("Bảng lương có thay đổi chưa lưu.", "Lưu tạm", "Không lưu", "Quay lại");
        if (c == 2) return false;
        if (c == 0) return Ui.Try(() => Save(false));
        dirty = false; return true;
    }
}
