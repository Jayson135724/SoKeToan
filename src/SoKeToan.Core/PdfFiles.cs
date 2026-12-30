using System.Globalization;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;
using PdfSharp.Fonts;

namespace SoKeToan.Core;

public static class PdfFiles
{
    static readonly CultureInfo Vn = new("vi-VN");
    static readonly Color HeadFill = new(220, 230, 240), TotalFill = new(242, 245, 248), Line = new(120, 130, 140);

    static PdfFiles() => GlobalFontSettings.UseWindowsFontsUnderWindows = true;

    static (Document, Section) NewDoc(bool landscape, string title)
    {
        var d = new Document(); d.Info.Title = title;
        var n = d.Styles[StyleNames.Normal]!;
        n.Font.Name = "Arial"; n.Font.Size = 10;
        return (d, AddSection(d, landscape));
    }

    static Section AddSection(Document d, bool landscape)
    {
        var s = d.AddSection();
        s.PageSetup = d.DefaultPageSetup.Clone();
        s.PageSetup.PageWidth = Unit.FromCentimeter(landscape ? 29.7 : 21);
        s.PageSetup.PageHeight = Unit.FromCentimeter(landscape ? 21 : 29.7);
        s.PageSetup.LeftMargin = s.PageSetup.RightMargin = Unit.FromCentimeter(1.5);
        s.PageSetup.TopMargin = Unit.FromCentimeter(1.5);
        s.PageSetup.BottomMargin = Unit.FromCentimeter(1.7);
        var f = s.Footers.Primary.AddParagraph();
        f.Format.Alignment = ParagraphAlignment.Right; f.Format.Font.Size = 8;
        f.AddText("Trang "); f.AddPageField(); f.AddText("/"); f.AddSectionPagesField();
        return s;
    }

    static double Width(Section s) => s.PageSetup.PageWidth.Centimeter - 3;

    static void Save(Document d, string file)
    {
        var r = new PdfDocumentRenderer { Document = d };
        r.RenderDocument();
        r.PdfDocument.Save(file);
    }

    static Paragraph P(Section s, string text, double size = 10, bool bold = false, ParagraphAlignment al = ParagraphAlignment.Left, double after = 0)
    {
        var p = s.AddParagraph(text.Replace("    ", "\u00a0\u00a0\u00a0 "));
        p.Format.Font.Size = size; p.Format.Font.Bold = bold; p.Format.Alignment = al; p.Format.SpaceAfter = after;
        return p;
    }

    static void Header(Section s, Company co)
    {
        P(s, co.Name, 11, true);
        if (co.Address != "") P(s, "Địa chỉ: " + co.Address, 9);
        P(s, "Mã số thuế: " + co.TaxCode + (co.Phone != "" ? "    Điện thoại: " + co.Phone : ""), 9, after: 10);
    }

    static Table NewTable(Section s, params double[] weights)
    {
        var t = s.AddTable();
        t.Borders.Width = 0.5; t.Borders.Color = Line;
        t.TopPadding = t.BottomPadding = 2.5; t.LeftPadding = t.RightPadding = 3;
        double k = Width(s) / weights.Sum();
        foreach (var w in weights) t.AddColumn(Unit.FromCentimeter(w * k));
        return t;
    }

    static Row HeadRow(Table t, IEnumerable<string> names)
    {
        var h = t.AddRow();
        h.HeadingFormat = true; h.Format.Font.Bold = true; h.Shading.Color = HeadFill;
        h.VerticalAlignment = VerticalAlignment.Center; h.Format.Alignment = ParagraphAlignment.Center;
        int c = 0; foreach (var n in names) h.Cells[c++].AddParagraph(n);
        return h;
    }

    static void Signatures(Section s, DateTime? date, params (string title, string name)[] who)
    {
        var dateFormat = P(s, date is { } d ? $"Ngày {d:dd} tháng {d:MM} năm {d:yyyy}" : "Ngày ...... tháng ...... năm .........", 10, al: ParagraphAlignment.Right).Format;
        dateFormat.SpaceBefore = 14; dateFormat.KeepWithNext = true;
        var t = s.AddTable();
        foreach (var _ in who) t.AddColumn(Unit.FromCentimeter(Width(s) / who.Length));
        var r = t.AddRow(); r.KeepWith = 1;
        var r2 = t.AddRow(); r2.Height = Unit.FromCentimeter(2.4); r2.VerticalAlignment = VerticalAlignment.Bottom;
        for (int i = 0; i < who.Length; i++)
        {
            var p = r.Cells[i].AddParagraph(who[i].title); p.Format.Alignment = ParagraphAlignment.Center; p.Format.Font.Bold = true;
            p = r.Cells[i].AddParagraph("(Ký, họ tên)"); p.Format.Alignment = ParagraphAlignment.Center; p.Format.Font.Italic = true; p.Format.Font.Size = 9;
            r2.Cells[i].AddParagraph(who[i].name).Format.Alignment = ParagraphAlignment.Center;
        }
    }

    public static string Text(object? v, ColKind kind) => v switch
    {
        null => "",
        DateTime d => d.ToString("dd/MM/yyyy", Vn),
        long n => n.ToString("#,##0", Vn),
        decimal n => n.ToString("#,##0.###", Vn),
        _ => v.ToString()!,
    };

    public static void Save(Report r, Company co, string file)
    {
        var (d, s) = NewDoc(r.Landscape, r.Title);
        Header(s, co);
        P(s, r.Title, 15, true, ParagraphAlignment.Center);
        P(s, r.Subtitle, 10, al: ParagraphAlignment.Center, after: 8);
        var t = NewTable(s, [.. r.Columns.Select(c => c.Width)]);
        double size = r.Columns.Count > 10 ? 7.5 : r.Landscape ? 9 : 10;
        t.Format.Font.Size = size;
        if (r.Columns.Count > 10) t.LeftPadding = t.RightPadding = 1.5;
        HeadRow(t, r.Columns.Select(c => c.Name));
        foreach (var row in r.Rows)
        {
            var x = t.AddRow();
            x.VerticalAlignment = VerticalAlignment.Center;
            if (row.Style != RowStyle.Normal) { x.Format.Font.Bold = true; x.Shading.Color = TotalFill; }
            if (row.Style == RowStyle.Section) x.Cells[0].MergeRight = r.Columns.Count - 1;
            for (int c = 0; c < r.Columns.Count; c++)
            {
                var kind = r.Columns[c].Kind;
                var p = x.Cells[c].AddParagraph(Text(row.Cells[c], kind));
                p.Format.Alignment = kind switch { ColKind.Money or ColKind.Number => ParagraphAlignment.Right, ColKind.Center or ColKind.Date => ParagraphAlignment.Center, _ => ParagraphAlignment.Left };
            }
        }
        if (r.Note != "") { var p = P(s, r.Note, 8.5); p.Format.Font.Italic = true; p.Format.SpaceBefore = 5; }
        Signatures(s, null, ("Người lập biểu", ""), ("Kế toán trưởng", co.Accountant), ("Giám đốc", co.Director));
        Save(d, file);
    }

    public static void SaveInvoice(Invoice i, Partner partner, Company co, string file)
    {
        bool sale = i.Kind == Invoice.Sale;
        var title = sale ? "PHIẾU BÁN HÀNG KIÊM ĐỀ NGHỊ THANH TOÁN" : "PHIẾU MUA HÀNG";
        var (d, s) = NewDoc(false, title + " " + i.Number);
        Header(s, co);
        P(s, title, 15, true, ParagraphAlignment.Center);
        P(s, $"Số: {i.Number}    Ngày: {i.Date:dd/MM/yyyy}" + (i.EInvoiceNo != "" ? $"    Hóa đơn điện tử số: {i.EInvoiceNo}" : ""), 10, al: ParagraphAlignment.Center, after: 10);
        P(s, (sale ? "Khách hàng: " : "Nhà cung cấp: ") + partner.Name, 10, true);
        P(s, "Mã số thuế: " + partner.TaxCode);
        P(s, "Địa chỉ: " + partner.Address);
        P(s, "Hạn thanh toán: " + i.DueDate.ToString("dd/MM/yyyy"), after: i.Note != "" ? 0 : 8);
        if (i.Note != "") P(s, "Ghi chú: " + i.Note, after: 8);
        var t = NewTable(s, 0.9, 6, 1.6, 1.7, 2.5, 1.4, 2.9);
        HeadRow(t, ["STT", "Tên hàng hóa, dịch vụ", "ĐVT", "Số lượng", "Đơn giá", "Thuế", "Thành tiền"]);
        int n = 0;
        foreach (var l in i.Lines)
            Fill(t.AddRow(), (++n).ToString(), l.Description, l.Unit, Text(l.Qty, ColKind.Number), Text(l.Price, ColKind.Number), Reports.VatName(l.VatRate), Text(l.Amount, ColKind.Money));
        void Sum(string label, long v, bool bold)
        {
            var r = t.AddRow(); r.Cells[0].MergeRight = 5; r.Format.Font.Bold = bold;
            r.Cells[0].AddParagraph(label).Format.Alignment = ParagraphAlignment.Right;
            r.Cells[6].AddParagraph(Text(v, ColKind.Money)).Format.Alignment = ParagraphAlignment.Right;
        }
        Sum("Cộng tiền hàng", i.Subtotal, false);
        foreach (var g in i.Lines.Where(l => l.VatRate > 0).GroupBy(l => l.VatRate).OrderBy(g => g.Key)) Sum($"Thuế GTGT {g.Key}%", g.Sum(l => l.VatAmount), false);
        Sum("TỔNG THANH TOÁN (đồng)", i.Total, true);
        P(s, "Bằng chữ: " + VietWords.Money(i.Total) + ".", after: 6).Format.SpaceBefore = 6;
        if (sale && co.BankAccount != "") P(s, $"Thanh toán chuyển khoản: {co.BankAccount} - {co.BankName} - {co.Name}. Nội dung: {i.Number}", 10, true);
        if (sale)
        {
            var p = P(s, "Phiếu này là chứng từ nội bộ, không thay thế hóa đơn điện tử theo quy định của cơ quan thuế.", 8.5);
            p.Format.Font.Italic = true; p.Format.SpaceBefore = 4;
        }
        Signatures(s, i.Date, sale ? ("Người mua hàng", "") : ("Người giao hàng", ""), ("Kế toán", co.Accountant), ("Giám đốc", co.Director));
        Save(d, file);
    }

    /// <summary>English commercial invoice for export sales. Numbers use the English style buyers and banks expect.</summary>
    public static void SaveCommercialInvoice(Invoice i, Partner buyer, IReadOnlyDictionary<long, Product> goods, Company co, string file)
    {
        var en = CultureInfo.GetCultureInfo("en-US"); string N(decimal v, string f) => v.ToString(f, en); string M(long cents) => N(cents / 100m, "#,##0.00");
        var (d, s) = NewDoc(false, "Commercial Invoice " + i.Number);
        P(s, co.NameEn != "" ? co.NameEn : co.Name, 13, true); P(s, "Address: " + (co.AddressEn != "" ? co.AddressEn : co.Address), 9); P(s, $"Tax code: {co.TaxCode}    Tel: {co.Phone}", 9, after: 12);
        P(s, "COMMERCIAL INVOICE", 18, true, ParagraphAlignment.Center); P(s, $"No.: {(i.EInvoiceNo != "" ? i.EInvoiceNo : i.Number)}    Date: {i.Date.ToString("dd MMM yyyy", en)}", 10.5, al: ParagraphAlignment.Center, after: 10);
        var h = NewTable(s, 3.2, 6, 3.2, 5.6); h.Borders.Width = 0;
        void Pair(string a, string b, string c, string e) { var r = h.AddRow(); r.Cells[0].AddParagraph(a).Format.Font.Bold = true; r.Cells[1].AddParagraph(b); r.Cells[2].AddParagraph(c).Format.Font.Bold = true; r.Cells[3].AddParagraph(e); }
        Pair("Buyer:", buyer.Name, "Contract No.:", i.ContractNo); Pair("Address:", buyer.Address, "Incoterms:", $"{i.Incoterm} {(i.Incoterm is "CIF" or "CFR" or "DAP" ? i.PortDischarge : i.PortLoading)}".Trim());
        Pair("Port of loading:", i.PortLoading, "Vessel / Voyage:", i.Vessel); Pair("Destination:", i.PortDischarge, "Payment terms:", i.PaymentTerms);
        P(s, "", 4);
        var t = NewTable(s, 0.9, 6.6, 1.9, 2.3, 2.7, 3.2); HeadRow(t, ["No.", "Description of goods", "Unit", "Quantity", $"Unit price ({i.Currency})", $"Amount ({i.Currency})"]);
        int n = 0;
        foreach (var l in i.Lines)
        {
            var name = l.ProductId is { } id && goods.TryGetValue(id, out var g) && g.NameEn != "" ? g.NameEn : l.Description; var r = t.AddRow(); int c = 0;
            foreach (var v in new[] { (++n).ToString(), name, UnitEn(l.Unit), N(l.Qty, "#,##0.###"), N(l.Price, "#,##0.00##"), M(l.FxAmount) }) r.Cells[c].AddParagraph(v).Format.Alignment = c++ switch { 0 or 2 => ParagraphAlignment.Center, 1 => ParagraphAlignment.Left, _ => ParagraphAlignment.Right };
        }
        void Sum(string label, string v, bool bold) { var r = t.AddRow(); r.Cells[0].MergeRight = 4; r.Format.Font.Bold = bold; r.Cells[0].AddParagraph(label).Format.Alignment = ParagraphAlignment.Right; r.Cells[5].AddParagraph(v).Format.Alignment = ParagraphAlignment.Right; }
        long vat = i.Lines.Sum(l => l.FxVat); if (vat > 0) Sum("VAT", M(vat), false); Sum($"TOTAL ({i.Currency})", M(i.FxTotal), true);
        P(s, "Say: " + EnglishWords.Money(i.FxTotal, i.Currency) + ".", 10, true, after: 8).Format.SpaceBefore = 7;
        if (co.FxBankAccount != "") { P(s, "Payment to:", 10, true); P(s, "Beneficiary: " + (co.NameEn != "" ? co.NameEn : co.Name)); P(s, "Account No.: " + co.FxBankAccount); P(s, "Bank: " + co.FxBankName); P(s, "SWIFT: " + co.Swift); }
        var sign = P(s, "For and on behalf of the Seller", 10, true, ParagraphAlignment.Right); sign.Format.SpaceBefore = 22; sign.Format.KeepWithNext = true; var who = P(s, co.Director, 10, al: ParagraphAlignment.Right); who.Format.SpaceBefore = 62;
        Save(d, file);
    }

    static string UnitEn(string u) => u.Trim().ToLowerInvariant() switch { "tấn" or "tan" => "MT", "bao" => "Bag", "kg" => "KG", "thùng" => "Carton", "container" => "Container", _ => u };

    static void Fill(Row r, params string[] v)
    {
        r.VerticalAlignment = VerticalAlignment.Center;
        for (int c = 0; c < v.Length; c++)
            r.Cells[c].AddParagraph(v[c]).Format.Alignment = c is 1 ? ParagraphAlignment.Left : c is 0 or 2 or 5 ? ParagraphAlignment.Center : ParagraphAlignment.Right;
    }

    public static void SaveVoucher(CashVoucher v, string address, Company co, string file)
    {
        bool rc = v.Kind == CashVoucher.Receipt;
        bool bank = !v.MoneyAccount.StartsWith("111");
        var title = bank ? (rc ? "PHIẾU THU TIỀN GỬI NGÂN HÀNG" : "PHIẾU CHI TIỀN GỬI NGÂN HÀNG") : rc ? "PHIẾU THU" : "PHIẾU CHI";
        var (d, s) = NewDoc(false, title + " " + v.Number);
        Header(s, co);
        P(s, title, 16, true, ParagraphAlignment.Center);
        P(s, $"Ngày {v.Date:dd} tháng {v.Date:MM} năm {v.Date:yyyy}", 10, al: ParagraphAlignment.Center);
        P(s, $"Số: {v.Number}      Nợ: {(rc ? v.MoneyAccount : v.ContraAccount)}      Có: {(rc ? v.ContraAccount : v.MoneyAccount)}", 10, al: ParagraphAlignment.Center, after: 12);
        P(s, (rc ? "Họ và tên người nộp tiền: " : "Họ và tên người nhận tiền: ") + v.Person, 11, after: 5);
        P(s, "Đơn vị: " + v.PartnerName, 11, after: 5);
        P(s, "Địa chỉ: " + address, 11, after: 5);
        P(s, (rc ? "Lý do nộp: " : "Lý do chi: ") + v.Reason, 11, after: 5);
        if (v.IsForeign) P(s, $"Số tiền: {Fx.Text(v.FxAmount, v.Currency)}    Tỷ giá: {Text(v.Rate, ColKind.Number)}", 11, true, after: 5);
        P(s, (v.IsForeign ? "Quy đổi: " : "Số tiền: ") + Text(v.Amount, ColKind.Money) + " đồng", 11, true, after: 5);
        P(s, "Bằng chữ: " + VietWords.Money(v.Amount) + ".", 11, after: 5);
        P(s, "Kèm theo: ............ chứng từ gốc.", 11);
        Signatures(s, v.Date, ("Giám đốc", co.Director), ("Kế toán trưởng", co.Accountant), (rc ? "Người nộp tiền" : "Người nhận tiền", v.Person), ("Thủ quỹ", co.Cashier));
        Save(d, file);
    }

    public static void SavePayslips(Payroll p, PayrollParams rules, Company co, string file)
    {
        var d = new Document(); d.Info.Title = "Phiếu lương " + p.Month;
        var n = d.Styles[StyleNames.Normal]!; n.Font.Name = "Arial"; n.Font.Size = 10.5;
        foreach (var l in p.Lines)
        {
            var s = AddSection(d, false);
            Header(s, co);
            P(s, "PHIẾU LƯƠNG", 16, true, ParagraphAlignment.Center);
            P(s, $"Tháng {p.Month[5..]}/{p.Month[..4]}", 11, al: ParagraphAlignment.Center, after: 10);
            P(s, $"Họ và tên: {l.Name} ({l.Code})", 11, true, after: 3);
            P(s, "Chức vụ: " + l.Position, after: 3);
            P(s, "Số tài khoản: " + l.BankAccount, after: 8);
            var t = NewTable(s, 11, 5);
            void Add(string label, string value, bool bold = false)
            {
                var r = t.AddRow(); r.Format.Font.Bold = bold; if (bold) r.Shading.Color = TotalFill;
                r.Cells[0].AddParagraph(label); r.Cells[1].AddParagraph(value).Format.Alignment = ParagraphAlignment.Right;
            }
            string M(long v) => Text(v, ColKind.Money);
            Add("Lương cơ bản", M(l.BaseSalary));
            Add("Ngày công thực tế / công chuẩn", $"{Text(l.WorkDays, ColKind.Number)} / {Text(p.StandardDays, ColKind.Number)}");
            Add("Lương theo ngày công", M(l.Gross - l.TaxableAllowance - l.ExemptAllowance - l.Bonus));
            Add("Phụ cấp chịu thuế", M(l.TaxableAllowance)); Add("Phụ cấp miễn thuế", M(l.ExemptAllowance)); Add("Thưởng", M(l.Bonus));
            Add("Tổng thu nhập", M(l.Gross), true);
            Add($"BHXH ({Text(rules.EmpBhxh, ColKind.Number)}%)", M(l.EmpBhxh)); Add($"BHYT ({Text(rules.EmpBhyt, ColKind.Number)}%)", M(l.EmpBhyt)); Add($"BHTN ({Text(rules.EmpBhtn, ColKind.Number)}%)", M(l.EmpBhtn));
            Add("Thu nhập tính thuế", M(l.TaxableIncome)); Add("Thuế thu nhập cá nhân", M(l.Pit)); Add("Khấu trừ khác", M(l.OtherDeduction));
            Add("THỰC LĨNH", M(l.Net), true);
            P(s, "Bằng chữ: " + VietWords.Money(l.Net) + ".").Format.SpaceBefore = 6;
            Signatures(s, null, ("Người nhận", l.Name), ("Kế toán", co.Accountant));
        }
        Save(d, file);
    }
}
