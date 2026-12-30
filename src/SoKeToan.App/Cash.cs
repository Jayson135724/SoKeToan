using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using SoKeToan.Core;

namespace SoKeToan.App;

public class CashPage : PageBase
{
    readonly Books books; readonly DataGrid list; readonly PeriodBar period = new(); readonly TextBox search = new() { Width = 260 };
    readonly TextBlock sum = new() { FontWeight = FontWeights.SemiBold, Margin = new(0, 10, 0, 0) };
    List<CashVoucher> all = [];

    public CashPage(Books books)
    {
        this.books = books;
        list = Ui.List(Edit, ("Ngày", "Date", 110, ColKind.Date), ("Số", "Number", 105, ColKind.Text), ("Loại", "KindName", 65, ColKind.Center), ("Hình thức", "MoneyName", 105, ColKind.Text),
            ("Đối tượng", "PartnerName", -1, ColKind.Text), ("Lý do", "Reason", -1.2, ColKind.Text), ("TK đối ứng", "ContraAccount", 100, ColKind.Center), ("Số tiền", "Amount", 145, ColKind.Money));
        period.Children.Add(Ui.Field("Tìm theo tên, lý do", search)); period.Changed += Reload; search.TextChanged += (_, _) => Show();
        void New(string kind) { if (new CashWindow(books, kind).ShowDialog() == true) Reload(); }
        var bar = Ui.Row(Ui.Btn("Lập phiếu thu", () => New(CashVoucher.Receipt), "Primary"), Ui.Btn("Lập phiếu chi", () => New(CashVoucher.Payment), "Primary"),
            Ui.Btn("Mở / Sửa", Edit), Ui.Btn("In phiếu", () => Output.Voucher(books, Selected())), Ui.Btn("Xóa", Delete, "DangerButton"));
        bar.Margin = new(0, 0, 0, 14);
        Content = Ui.Layout(Ui.Stack(Ui.Title("Thu chi tiền mặt và ngân hàng"), bar, period), list, sum);
    }

    CashVoucher Selected() => list.SelectedItem as CashVoucher ?? throw new UserError("Vui lòng chọn một phiếu trong danh sách trước.");
    void Edit() { if (new CashWindow(books, Selected().Kind, voucher: Selected()).ShowDialog() == true) Reload(); }
    void Delete()
    {
        var v = Selected();
        if (!Dialogs.Confirm($"Xóa phiếu {v.Number}, số tiền {Ui.Money(v.Amount)} đ?\n\nPhiếu đã xóa không thể khôi phục.", "Xóa phiếu")) return;
        books.DeleteCash(v.Id); Reload();
    }
    public override void Reload() { all = books.CashVouchers(period.From, period.To); Show(); }
    void Show()
    {
        var rows = all.Where(v => Ui.Match($"{v.Number} {v.PartnerName} {v.Person} {v.Reason} {v.MoneyName}", search.Text)).ToList(); list.ItemsSource = rows;
        long S(string k) => rows.Where(v => v.Kind == k).Sum(v => v.Amount);
        sum.Text = rows.Count == 0 ? "Chưa có phiếu nào trong kỳ này." : $"Tổng thu: {Ui.Money(S("T"))} đ     Tổng chi: {Ui.Money(S("C"))} đ     Tồn quỹ tiền mặt cuối kỳ: {Ui.Money(books.Balance("111", period.To))} đ     Ngân hàng: {Ui.Money(books.Balance("112", period.To))} đ";
    }
}

public class CashWindow : AppWindow
{
    readonly Books books; readonly CashVoucher v; readonly bool receipt; readonly List<Partner> partners;
    readonly DatePicker date = new(); readonly ComboBox money = new() { Width = 330 }; readonly SearchBox contra, partner, invoice;
    readonly TextBox person = new(), reason = new(); readonly TextBlock words = Ui.Hint("");
    public NumBox Amount { get; } = new() { Width = 240, FontSize = 18, FontWeight = FontWeights.SemiBold };
    public SearchBox PartnerBox => partner; public SearchBox InvoiceBox => invoice;
    List<Invoice> open = []; string saved = ""; bool done;

    public CashWindow(Books books, string kind, CashVoucher? voucher = null, Invoice? invoice = null) : base("", 760, 720)
    {
        this.books = books; receipt = kind == CashVoucher.Receipt; v = voucher ?? new CashVoucher { Kind = kind, ContraAccount = receipt ? "131" : "331" };
        Title = v.Id == 0 ? (receipt ? "Lập phiếu thu" : "Lập phiếu chi") : (receipt ? "Phiếu thu " : "Phiếu chi ") + v.Number;
        var acc = books.PostingAccounts(); partners = books.Partners();
        foreach (var a in acc.Where(a => a.Code.StartsWith("11"))) money.Items.Add(new Pick(a.Code, (a.Code.StartsWith("111") ? "Tiền mặt: " : "Ngân hàng: ") + a.Display));
        contra = new SearchBox(Pick.Accounts(acc)); partner = new SearchBox(Pick.Partners(partners)); this.invoice = new SearchBox([]);

        date.SelectedDate = v.Date; money.SelectedItem = money.Items.OfType<Pick>().FirstOrDefault(p => Equals(p.Value, v.MoneyAccount));
        contra.Value = v.ContraAccount; partner.Value = v.PartnerId; LoadInvoices(); this.invoice.Value = v.InvoiceId;
        Amount.Money = v.Amount; person.Text = v.Person; reason.Text = v.Reason; ShowWords();
        contra.Picked += () => { if (contra.Value as string != (receipt ? "131" : "331")) this.invoice.Value = null; };
        partner.Picked += () => { this.invoice.Value = null; LoadInvoices(); };
        this.invoice.Picked += PickInvoice; Amount.ValueEdited += ShowWords;
        if (invoice != null) { partner.Value = invoice.PartnerId; LoadInvoices(); this.invoice.Value = invoice.Id; PickInvoice(); }

        var s = Ui.Stack(Ui.Row(Ui.Field("Ngày", date), Ui.Field(receipt ? "Thu vào" : "Chi từ", money)),
            Ui.Field(receipt ? "Khách hàng / đối tượng (gõ tên để tìm)" : "Nhà cung cấp / đối tượng (gõ tên để tìm)", partner),
            Ui.Field("Thanh toán cho hóa đơn (để trống nếu không theo hóa đơn)", this.invoice),
            Ui.Field(receipt ? "Tài khoản đối ứng (thu tiền khách hàng là 131)" : "Tài khoản đối ứng (trả nhà cung cấp là 331, trả lương là 334)", contra),
            Ui.Field("Số tiền (đồng)", Amount), words, Ui.Field(receipt ? "Người nộp tiền" : "Người nhận tiền", person), Ui.Field("Lý do", reason),
            Ui.Row(Ui.Btn("Lưu", () => Save(false), "Primary"), Ui.Btn("Lưu và in", () => Save(true)), Ui.Btn("Đóng", Close)));
        Amount.HorizontalAlignment = HorizontalAlignment.Left; words.Margin = new(0, -6, 0, 12);
        s.Margin = new(22, 16, 8, 16);
        SetRoot(new ScrollViewer { Content = s, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
        saved = Snapshot();
        Closing += (_, e) => { if (!done && Snapshot() != saved && !Dialogs.Confirm("Phiếu có thay đổi chưa lưu. Đóng mà không lưu?", "Đóng, không lưu", "Quay lại")) e.Cancel = true; };
    }

    string Snapshot() => JsonSerializer.Serialize(new object?[] { date.SelectedDate, (money.SelectedItem as Pick)?.Value, contra.Value, partner.Value, invoice.Value, Amount.Text, person.Text, reason.Text });
    void ShowWords() => words.Text = Amount.Value == 0 ? "" : "Bằng chữ: " + VietWords.Money(Formula.RoundMoney(Amount.Value));

    void LoadInvoices()
    {
        open = partner.Value is long id ? books.Invoices(receipt ? Invoice.Sale : Invoice.Purchase, new(2000, 1, 1), new(2100, 1, 1)).Where(i => i.PartnerId == id && (i.Outstanding > 0 || i.Id == v.InvoiceId)).OrderBy(i => i.DueDate).ToList() : [];
        invoice.SetItems(open.Select(i => new Pick(i.Id, $"{i.Number} - ngày {i.Date:dd/MM/yyyy} - còn nợ {Ui.Money(i.Outstanding)} đ")));
    }

    void PickInvoice()
    {
        if (open.FirstOrDefault(i => Equals(i.Id, invoice.Value)) is not { } i) return;
        contra.Value = receipt ? "131" : "331"; Amount.Money = i.Outstanding + (i.Id == v.InvoiceId ? v.Amount : 0); ShowWords();
        if (reason.Text == "" || reason.Text.StartsWith("Thanh toán hóa đơn ")) reason.Text = "Thanh toán hóa đơn " + (i.EInvoiceNo != "" ? i.EInvoiceNo : i.Number);
    }

    public void Save(bool print)
    {
        // Work on a copy so a refused save leaves the list untouched.
        var n = new CashVoucher
        {
            Id = v.Id, JournalId = v.JournalId, Number = v.Number, Kind = v.Kind, Date = date.SelectedDate ?? throw new UserError("Vui lòng nhập ngày."), MoneyAccount = (money.SelectedItem as Pick)?.Value as string ?? "",
            ContraAccount = contra.Value as string ?? "", PartnerId = partner.Value as long?, InvoiceId = invoice.Value as long?, Amount = Amount.Money, Person = person.Text.Trim(), Reason = reason.Text.Trim(),
        };
        if (!receipt)
        {
            long left = books.Balance(n.MoneyAccount, n.Date) - n.Amount + (v.Id != 0 && v.MoneyAccount == n.MoneyAccount && v.Date <= n.Date ? v.Amount : 0);
            if (left < 0 && !Dialogs.Confirm($"Sau phiếu chi này, tài khoản {n.MoneyAccount} sẽ âm {Ui.Money(-left)} đ. Vẫn lưu?", "Vẫn lưu", "Quay lại")) return;
        }
        books.SaveCash(n);
        if (print) Output.Voucher(books, n);
        done = true; Done();
    }
}
