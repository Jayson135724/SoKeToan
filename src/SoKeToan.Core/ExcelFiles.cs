using ClosedXML.Excel;

namespace SoKeToan.Core;

public static class ExcelFiles
{
    const string MoneyFormat = "#,##0;[Red]-#,##0";

    public static void Save(Report r, Company co, string file)
    {
        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet("Báo cáo");
        ws.Style.Font.FontName = "Arial";
        ws.Style.Font.FontSize = 11;
        int cols = r.Columns.Count;
        ws.Cell(1, 1).Value = co.Name; ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(2, 1).Value = "Mã số thuế: " + co.TaxCode;
        ws.Cell(4, 1).Value = r.Title;
        ws.Range(4, 1, 4, cols).Merge().Style.Font.SetBold().Font.SetFontSize(15).Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
        ws.Cell(5, 1).Value = r.Subtitle;
        ws.Range(5, 1, 5, cols).Merge().Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center).Alignment.SetWrapText();
        ws.Row(5).Height = 16 * (r.Subtitle.Count(c => c == '\n') + 1);
        const int head = 7;
        for (int c = 0; c < cols; c++)
        {
            ws.Cell(head, c + 1).Value = r.Columns[c].Name;
            ws.Column(c + 1).Width = Math.Max(9, r.Columns[c].Width * 5.6);
        }
        ws.Range(head, 1, head, cols).Style.Font.SetBold().Fill.SetBackgroundColor(XLColor.FromHtml("#DCE6F0"))
            .Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center).Alignment.SetVertical(XLAlignmentVerticalValues.Center).Alignment.SetWrapText();

        var keyRow = new Dictionary<string, int>();
        for (int i = 0; i < r.Rows.Count; i++) if (r.Rows[i].Key is { } k) keyRow[k] = head + 1 + i;
        for (int i = 0; i < r.Rows.Count; i++)
        {
            var row = r.Rows[i]; int x = head + 1 + i;
            for (int c = 0; c < cols; c++)
            {
                var cell = ws.Cell(x, c + 1); var kind = r.Columns[c].Kind;
                cell.Value = row.Cells[c] switch
                {
                    null => Blank.Value, long v => v, int v => v, decimal v => v, DateTime v => v, var v => v.ToString(),
                };
                if (kind == ColKind.Money && row.Cells[c] is long)
                {
                    var col = ws.Column(c + 1).ColumnLetter();
                    // Live formulas, so the figures can be traced and adjusted in Excel.
                    if (row.Expr is { Length: > 0 } e) cell.FormulaA1 = string.Concat(e.Select(t => (t.sign > 0 ? "+" : "-") + col + keyRow[t.key])).TrimStart('+');
                    else if (row.SumColumns?.Contains(c) == true)
                    {
                        var ranges = NormalRanges(r, i).Select(g => $"{col}{head + 1 + g.a}:{col}{head + 1 + g.b}").ToList();
                        if (ranges.Count > 0) cell.FormulaA1 = $"SUM({string.Join(",", ranges)})";
                    }
                }
                cell.Style.NumberFormat.Format = kind switch { ColKind.Money => MoneyFormat, ColKind.Number => "#,##0.##", ColKind.Date => "dd/mm/yyyy", _ => "@" };
                if (kind is ColKind.Center or ColKind.Date) cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                if (kind == ColKind.Text) cell.Style.Alignment.WrapText = true;
            }
            if (row.Style != RowStyle.Normal) ws.Range(x, 1, x, cols).Style.Font.SetBold().Fill.SetBackgroundColor(XLColor.FromHtml("#F2F5F8"));
        }
        int last = head + r.Rows.Count;
        ws.Range(head, 1, last, cols).Style.Border.SetInsideBorder(XLBorderStyleValues.Thin).Border.SetOutsideBorder(XLBorderStyleValues.Thin);
        if (r.Note != "") { ws.Cell(last + 2, 1).Value = r.Note; ws.Cell(last + 2, 1).Style.Font.Italic = true; }
        ws.SheetView.FreezeRows(head);
        ws.PageSetup.PaperSize = XLPaperSize.A4Paper;
        ws.PageSetup.PageOrientation = r.Landscape ? XLPageOrientation.Landscape : XLPageOrientation.Portrait;
        ws.PageSetup.FitToPages(1, 0);
        ws.PageSetup.SetRowsToRepeatAtTop(head, head);
        wb.SaveAs(file);
    }

    static IEnumerable<(int a, int b)> NormalRanges(Report r, int before)
    {
        int? start = null;
        for (int i = 0; i <= before; i++)
        {
            bool normal = i < before && r.Rows[i].Style == RowStyle.Normal;
            if (normal) start ??= i;
            else if (start is { } s) { yield return (s, i - 1); start = null; }
        }
    }
}

/// <summary>Reads and writes a simple list (customers, products, staff) as an Excel sheet with Vietnamese headings.</summary>
public class ExcelList<T>(string title, Func<T, string> code, params ExcelList<T>.Field[] fields) where T : new()
{
    public record Field(string Header, Func<T, object?> Get, Action<T, string> Set, bool Required = false);

    public void Export(IEnumerable<T> items, string file)
    {
        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet(title);
        for (int c = 0; c < fields.Length; c++)
        {
            ws.Cell(1, c + 1).Value = fields[c].Header;
            ws.Cell(1, c + 1).Style.Font.SetBold().Fill.SetBackgroundColor(XLColor.FromHtml("#DCE6F0"));
            ws.Column(c + 1).Width = Math.Max(14, fields[c].Header.Length + 4);
        }
        int r = 2;
        foreach (var x in items)
        {
            for (int c = 0; c < fields.Length; c++)
            {
                var cell = ws.Cell(r, c + 1);
                switch (fields[c].Get(x))
                {
                    case long v: cell.Value = v; cell.Style.NumberFormat.Format = "#,##0"; break;
                    case int v: cell.Value = v; break;
                    case decimal v: cell.Value = v; cell.Style.NumberFormat.Format = "#,##0.##"; break;
                    // Text format keeps leading zeros in phone numbers and tax codes.
                    case var v: cell.Style.NumberFormat.Format = "@"; cell.Value = v?.ToString() ?? ""; break;
                }
            }
            r++;
        }
        ws.SheetView.FreezeRows(1);
        wb.SaveAs(file);
    }

    /// <summary>Adds the rows of a workbook to the list. Rows whose code already exists update that entry.</summary>
    public (int added, int updated) Import(string file, List<T> into)
    {
        XLWorkbook wb;
        try { wb = new XLWorkbook(file); }
        catch (IOException) { throw new UserError("Không mở được tệp. Nếu tệp đang mở trong Excel, vui lòng đóng lại rồi thử tiếp."); }
        catch (Exception) { throw new UserError("Tệp này không phải là tệp Excel .xlsx hợp lệ."); }
        using (wb)
        {
            var ws = wb.Worksheets.First();
            var head = ws.FirstRowUsed() ?? throw new UserError("Tệp Excel không có dữ liệu.");
            var map = new Dictionary<int, Field>();
            foreach (var cell in head.CellsUsed())
                if (fields.FirstOrDefault(f => string.Equals(f.Header, cell.GetString().Trim(), StringComparison.OrdinalIgnoreCase)) is { } f)
                    map[cell.Address.ColumnNumber] = f;
            var missing = fields.Where(f => f.Required && !map.ContainsValue(f)).Select(f => $"\"{f.Header}\"").ToList();
            if (missing.Count > 0) throw new UserError($"Dòng đầu của tệp Excel thiếu cột {string.Join(", ", missing)}. Hãy bấm \"Xuất Excel\" để lấy mẫu.");

            // Collect everything first: one bad row must not leave the list half imported.
            var read = new List<Action<T>>(); var codes = new List<string>();
            foreach (var row in ws.RowsUsed().Where(r => r.RowNumber() > head.RowNumber()))
            {
                var probe = new T(); var sets = new List<Action<T>>();
                foreach (var (col, f) in map)
                {
                    var cell = row.Cell(col);
                    var text = cell.Value.IsNumber ? ((decimal)cell.Value.GetNumber()).ToString(new System.Globalization.CultureInfo("vi-VN")) : cell.GetFormattedString().Trim();
                    try { f.Set(probe, text); }
                    catch (UserError e) { throw new UserError($"Dòng {row.RowNumber()}, cột \"{f.Header}\": {e.Message}"); }
                    sets.Add(x => f.Set(x, text));
                }
                if (code(probe).Trim() == "") continue;
                codes.Add(code(probe).Trim());
                read.Add(x => sets.ForEach(s => s(x)));
            }
            int added = 0, updated = 0;
            for (int i = 0; i < read.Count; i++)
            {
                var found = into.FirstOrDefault(x => string.Equals(code(x).Trim(), codes[i], StringComparison.OrdinalIgnoreCase));
                if (found == null) { found = new T(); into.Add(found); added++; } else updated++;
                read[i](found);
            }
            return (added, updated);
        }
    }
}

public static class ExcelLists
{
    static long Money(string s) => Formula.RoundMoney(Dec(s, true));
    static decimal Dec(string s, bool whole = false) => Formula.TryEval(s, whole, out var v) ? v : throw new UserError($"\"{s}\" không phải là số.");
    static bool Yes(string s) => s.Trim().ToLowerInvariant() is "x" or "có" or "co" or "1" or "true" or "yes";
    static string X(bool b) => b ? "x" : "";
    static int Rate(string s)
    {
        s = s.Trim();
        if (s.Equals("KCT", StringComparison.OrdinalIgnoreCase)) return -1;
        var v = Dec(s.TrimEnd('%'));
        if (v is > 0 and < 1) v *= 100; // Excel stores 10% as 0.1
        return v is 0 or 5 or 8 or 10 ? (int)v : throw new UserError("Thuế suất phải là 0, 5, 8, 10 hoặc KCT.");
    }

    public static readonly ExcelList<Partner> Partners = new("Khách hàng - NCC", p => p.Code,
        new("Mã", p => p.Code, (p, s) => p.Code = s, true), new("Tên", p => p.Name, (p, s) => p.Name = s, true),
        new("Mã số thuế", p => p.TaxCode, (p, s) => p.TaxCode = s), new("Địa chỉ", p => p.Address, (p, s) => p.Address = s),
        new("Điện thoại", p => p.Phone, (p, s) => p.Phone = s), new("Email", p => p.Email, (p, s) => p.Email = s),
        new("Khách hàng", p => X(p.IsCustomer), (p, s) => p.IsCustomer = Yes(s)), new("Nhà cung cấp", p => X(p.IsSupplier), (p, s) => p.IsSupplier = Yes(s)));

    public static readonly ExcelList<Product> Products = new("Hàng hóa - Dịch vụ", p => p.Code,
        new("Mã", p => p.Code, (p, s) => p.Code = s, true), new("Tên", p => p.Name, (p, s) => p.Name = s, true), new("Tên tiếng Anh", p => p.NameEn, (p, s) => p.NameEn = s),
        new("Đơn vị tính", p => p.Unit, (p, s) => p.Unit = s), new("Giá bán", p => p.SalePrice, (p, s) => p.SalePrice = Dec(s)),
        new("Giá mua", p => p.BuyPrice, (p, s) => p.BuyPrice = Dec(s)), new("Thuế suất", p => Reports.VatName(p.VatRate), (p, s) => p.VatRate = Rate(s)),
        new("TK doanh thu", p => p.RevenueAccount, (p, s) => p.RevenueAccount = s == "" ? "5111" : s),
        new("Theo dõi kho", p => X(p.Stocked), (p, s) => p.Stocked = Yes(s)), new("Quy đổi", p => p.Conversions, (p, s) => p.Conversions = s), new("TK kho", p => p.StockAccount, (p, s) => p.StockAccount = s == "" ? "156" : s));

    public static readonly ExcelList<Warehouse> Warehouses = new("Kho", p => p.Code,
        new("Mã", p => p.Code, (p, s) => p.Code = s, true), new("Tên kho", p => p.Name, (p, s) => p.Name = s, true), new("Địa chỉ", p => p.Address, (p, s) => p.Address = s), new("Thủ kho", p => p.Keeper, (p, s) => p.Keeper = s));

    public static readonly ExcelList<Employee> Employees = new("Nhân viên", p => p.Code,
        new("Mã", p => p.Code, (p, s) => p.Code = s, true), new("Họ và tên", p => p.Name, (p, s) => p.Name = s, true),
        new("Chức vụ", p => p.Position, (p, s) => p.Position = s), new("Mã số thuế", p => p.TaxCode, (p, s) => p.TaxCode = s),
        new("Số tài khoản", p => p.BankAccount, (p, s) => p.BankAccount = s), new("Lương cơ bản", p => p.BaseSalary, (p, s) => p.BaseSalary = Money(s)),
        new("Lương đóng BH", p => p.InsuredSalary, (p, s) => p.InsuredSalary = Money(s)),
        new("Phụ cấp chịu thuế", p => p.TaxableAllowance, (p, s) => p.TaxableAllowance = Money(s)),
        new("Phụ cấp miễn thuế", p => p.ExemptAllowance, (p, s) => p.ExemptAllowance = Money(s)),
        new("Người phụ thuộc", p => p.Dependents, (p, s) => p.Dependents = (int)Dec(s)));
}
