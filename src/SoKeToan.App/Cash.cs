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
        list = Ui.List(Edit, ("Ngày", "Date", 110, ColKind.Date), ("Số", "Number", 105, ColKind.Text), ("Hình thức", "MoneyName", 105, ColKind.Text),
            ("Đối tượng", "PartnerName", -1, ColKind.Text), ("Lý do", "Reason", -1.2, ColKind.Text), ("TK đối ứng", "ContraAccount", 100, ColKind.Center), ("Số tiền", "Amount", 145, ColKind.Money));
        list.Columns.Insert(2, Ui.Badge("Loại", "KindName", 70));
        period.Children.Add(Ui.Field("Tìm theo tên, lý do", search)); period.Changed += Reload; search.TextChanged += (_, _) => Show();
        void New(string kind) { if (new CashWindow(books, kind).ShowDialog() == true) Reload(); }
        var bar = Ui.Row(Ui.Btn("Lập phiếu thu", () => New(CashVoucher.Receipt), "Primary"), Ui.Btn("Lập phiếu chi", () => New(CashVoucher.Payment), "Primary"),
            Ui.Btn("Mở / Sửa", Edit), Ui.Btn("In phiếu", () => Output.Voucher(books, Selected())), Ui.Btn("Đánh giá lại ngoại tệ", () => { if (new RevalueWindow(books).ShowDialog() == true) Reload(); }), Ui.Btn("Xóa", Delete, "DangerButton"));
        list.Columns.Insert(list.Columns.Count - 1, Ui.Column("Nguyên tệ", new System.Windows.Data.Binding("FxText"), 145, ColKind.Money));
        bar.Margin = new(0, 0, 0, 14);
        Content = Ui.Page("Thu chi", bar, period, list, sum);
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
        var rows = all.Where(v => Ui.Match($"{v.Number} {v.PartnerName} {v.Person} {v.Reason} {v.MoneyName}", search.Text)).ToList(); list.ItemsSource = rows; list.Columns[^2].Visibility = all.Any(v => v.IsForeign) ? Visibility.Visible : Visibility.Collapsed;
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
    readonly ComboBox currency = new() { Width = 90, ItemsSource = Fx.Currencies }; readonly NumBox rate = new(false) { Width = 120 }; readonly FrameworkElement rateField; readonly TextBlock amountLabel;
    public ComboBox CurrencyBox => currency; public NumBox RateBox => rate; string Cur => (string)currency.SelectedItem; bool Foreign => Fx.Foreign(Cur);
    List<Invoice> open = []; string saved = ""; bool done;

    public CashWindow(Books books, string kind, CashVoucher? voucher = null, Invoice? invoice = null) : base("", 780, 800)
    {
        this.books = books; receipt = kind == CashVoucher.Receipt; v = voucher ?? new CashVoucher { Kind = kind, ContraAccount = receipt ? "131" : "331" };
        Title = v.Id == 0 ? (receipt ? "Lập phiếu thu" : "Lập phiếu chi") : (receipt ? "Phiếu thu " : "Phiếu chi ") + v.Number;
        var acc = books.PostingAccounts(); partners = books.Partners();
        foreach (var a in acc.Where(a => a.Code.StartsWith("11"))) money.Items.Add(new Pick(a.Code, (a.Code.StartsWith("111") ? "Tiền mặt: " : "Ngân hàng: ") + a.Display));
        contra = new SearchBox(Pick.Accounts(acc)); partner = new SearchBox(Pick.Partners(partners)); this.invoice = new SearchBox([]);

        date.SelectedDate = v.Date; money.SelectedItem = money.Items.OfType<Pick>().FirstOrDefault(p => Equals(p.Value, v.MoneyAccount));
        contra.Value = v.ContraAccount; partner.Value = v.PartnerId; LoadInvoices(); this.invoice.Value = v.InvoiceId;
        currency.SelectedItem = v.Currency; rate.Value = v.Rate; Amount.Whole = !v.IsForeign; Amount.Value = v.IsForeign ? v.FxAmount / 100m : v.Amount;
        rateField = Ui.Field("Tỷ giá (đồng)", rate); var amountField = (StackPanel)Ui.Field("Số tiền (đồng)", Amount); amountLabel = (TextBlock)amountField.Children[0];
        person.Text = v.Person; reason.Text = v.Reason; ShowWords();
        contra.Picked += () => { if (contra.Value as string != (receipt ? "131" : "331")) this.invoice.Value = null; };
        partner.Picked += () => { this.invoice.Value = null; LoadInvoices(); };
        this.invoice.Picked += PickInvoice; Amount.ValueEdited += ShowWords; rate.ValueEdited += ShowWords;
        currency.SelectionChanged += (_, _) => { this.invoice.Value = open.Any(i => Equals(i.Id, this.invoice.Value) && i.Currency == Cur) ? this.invoice.Value : null; if (Foreign) { rate.Value = new ForeignBooks(books).LastRate(Cur); SetMoney("1122"); } else SetMoney("1121"); ShowCurrency(); };
        if (invoice != null) { partner.Value = invoice.PartnerId; LoadInvoices(); this.invoice.Value = invoice.Id; PickInvoice(); }

        var s = Ui.Stack(Ui.Row(Ui.Field("Ngày", date), Ui.Field(receipt ? "Thu vào" : "Chi từ", money)),
            Ui.Field(receipt ? "Khách hàng / đối tượng (gõ tên để tìm)" : "Nhà cung cấp / đối tượng (gõ tên để tìm)", partner),
            Ui.Field("Thanh toán cho hóa đơn (để trống nếu không theo hóa đơn)", this.invoice),
            Ui.Field(receipt ? "Tài khoản đối ứng (thu tiền khách hàng là 131)" : "Tài khoản đối ứng (trả nhà cung cấp là 331, trả lương là 334)", contra),
            Ui.Row(Ui.Field("Loại tiền", currency), rateField, amountField), words, Ui.Field(receipt ? "Người nộp tiền" : "Người nhận tiền", person), Ui.Field("Lý do", reason),
            Ui.Row(Ui.Btn("Lưu", () => Save(false), "Primary"), Ui.Btn("Lưu và in", () => Save(true)), Ui.Btn("Đóng", Close)));
        Amount.HorizontalAlignment = HorizontalAlignment.Left; words.Margin = new(0, -6, 0, 12);
        s.Margin = new(22, 16, 8, 16);
        SetRoot(new ScrollViewer { Content = s, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
        ShowCurrency(); saved = Snapshot();
        Closing += (_, e) => { if (!done && Snapshot() != saved && !Dialogs.Confirm("Phiếu có thay đổi chưa lưu. Đóng mà không lưu?", "Đóng, không lưu", "Quay lại")) e.Cancel = true; };
    }

    string Snapshot() => JsonSerializer.Serialize(new object?[] { date.SelectedDate, (money.SelectedItem as Pick)?.Value, contra.Value, partner.Value, invoice.Value, Cur, rate.Text, Amount.Text, person.Text, reason.Text });
    void SetMoney(string code) => money.SelectedItem = money.Items.OfType<Pick>().FirstOrDefault(p => Equals(p.Value, code)) ?? money.SelectedItem;
    void ShowCurrency() { rateField.Visibility = Foreign ? Visibility.Visible : Visibility.Collapsed; amountLabel.Text = Foreign ? $"Số tiền ({Cur})" : "Số tiền (đồng)"; Amount.Whole = !Foreign; ShowWords(); }

    void ShowWords()
    {
        if (Amount.Value == 0) { words.Text = ""; return; }
        if (!Foreign) { words.Text = "Bằng chữ: " + VietWords.Money(Formula.RoundMoney(Amount.Value)); return; }
        long vnd = Fx.ToVnd(Fx.Cents(Amount.Value), rate.Value); words.Text = $"Tương đương {Ui.Money(vnd)} đ.";
        if (open.FirstOrDefault(i => Equals(i.Id, invoice.Value)) is { } i && rate.Value > 0)
        {
            long gain = (receipt ? 1 : -1) * (vnd - Fx.ToVnd(Fx.Cents(Amount.Value), i.Rate));
            words.Text += gain == 0 ? "" : $" So với tỷ giá hóa đơn {i.Rate:#,##0.##}: {(gain > 0 ? "lãi" : "lỗ")} tỷ giá khoảng {Ui.Money(Math.Abs(gain))} đ, tự ghi vào tài khoản {(gain > 0 ? "515" : "635")}.";
        }
    }

    void LoadInvoices()
    {
        open = partner.Value is long id ? books.Invoices(receipt ? Invoice.Sale : Invoice.Purchase, new(2000, 1, 1), new(2100, 1, 1)).Where(i => i.PartnerId == id && (i.Outstanding > 0 || i.Id == v.InvoiceId)).OrderBy(i => i.DueDate).ToList() : [];
        invoice.SetItems(open.Select(i => new Pick(i.Id, $"{i.Number} - ngày {i.Date:dd/MM/yyyy} - còn nợ {(i.IsForeign ? Fx.Text(i.FxOutstanding, i.Currency) : Ui.Money(i.Outstanding) + " đ")}")));
    }

    void PickInvoice()
    {
        if (open.FirstOrDefault(i => Equals(i.Id, invoice.Value)) is not { } i) return;
        contra.Value = receipt ? "131" : "331"; var keep = invoice.Value; if (Cur != i.Currency) { currency.SelectedItem = i.Currency; invoice.Value = keep; }
        Amount.Value = i.IsForeign ? (i.FxOutstanding + (i.Id == v.InvoiceId ? v.FxAmount : 0)) / 100m : i.Outstanding + (i.Id == v.InvoiceId ? v.Amount : 0); ShowWords();
        if (reason.Text == "" || reason.Text.StartsWith("Thanh toán hóa đơn ")) reason.Text = "Thanh toán hóa đơn " + (i.EInvoiceNo != "" ? i.EInvoiceNo : i.Number);
    }

    public void Save(bool print)
    {
        if (Foreign) { rate.Read(); Amount.Read(); }
        // Work on a copy so a refused save leaves the list untouched.
        var n = new CashVoucher
        {
            Id = v.Id, JournalId = v.JournalId, Number = v.Number, Kind = v.Kind, Date = date.SelectedDate ?? throw new UserError("Vui lòng nhập ngày."), MoneyAccount = (money.SelectedItem as Pick)?.Value as string ?? "",
            ContraAccount = contra.Value as string ?? "", PartnerId = partner.Value as long?, InvoiceId = invoice.Value as long?, Amount = Foreign ? 0 : Amount.Money, Currency = Cur, Rate = Foreign ? rate.Value : 1, FxAmount = Foreign ? Fx.Cents(Amount.Value) : 0, Prepaid = v.Prepaid, Person = person.Text.Trim(), Reason = reason.Text.Trim(),
        };
        if (!RateCheck.Ask(books, n.Currency, n.Rate)) return;
        if (!receipt && Fx.ForeignAccount(n.MoneyAccount))
        {
            long left = new ForeignBooks(books).Balance(n.MoneyAccount, n.Currency, n.Date, n.JournalId).fx - n.FxAmount;
            if (left < 0 && !Dialogs.Confirm($"Sau phiếu chi này, tài khoản {n.MoneyAccount} sẽ âm {Fx.Text(-left, n.Currency)}. Vẫn lưu?", "Vẫn lưu", "Quay lại")) return;
        }
        else if (!receipt)
        {
            if (n.IsForeign) n.Amount = Fx.ToVnd(n.FxAmount, n.Rate);
            long left = books.Balance(n.MoneyAccount, n.Date) - n.Amount + (v.Id != 0 && v.MoneyAccount == n.MoneyAccount && v.Date <= n.Date ? v.Amount : 0);
            if (left < 0 && !Dialogs.Confirm($"Sau phiếu chi này, tài khoản {n.MoneyAccount} sẽ âm {Ui.Money(-left)} đ. Vẫn lưu?", "Vẫn lưu", "Quay lại")) return;
        }
        books.SaveCash(n);
        if (print) Output.Voucher(books, n);
        done = true; Done();
    }
}
