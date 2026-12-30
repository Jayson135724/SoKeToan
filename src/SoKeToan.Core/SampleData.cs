namespace SoKeToan.Core;

/// <summary>Fictional company used for the trial mode, tests and screenshots.</summary>
public static class SampleData
{
    public static void Fill(Books b, DateTime today)
    {
        b.SaveCompany(new Company
        {
            Name = "Công ty TNHH Thương mại Mẫu Minh Họa", TaxCode = "0000000000", Address = "123 Đường Ví Dụ, TP. Hồ Chí Minh", Phone = "028 0000 0000",
            BankAccount = "000123456789", BankName = "Ngân hàng Mẫu", Director = "Trần Văn Mẫu", Accountant = "Lê Thị Ví Dụ", Cashier = "Phạm Thị Thử",
        });
        b.SavePartners(
        [
            new() { Code = "KH01", Name = "Công ty TNHH Hoa Sen Mẫu", TaxCode = "0000000001", Address = "12 Đường Số 1, Quận Mẫu", IsCustomer = true },
            new() { Code = "KH02", Name = "Cửa hàng Bình An Mẫu", Address = "45 Đường Số 2, Quận Mẫu", IsCustomer = true },
            new() { Code = "KH03", Name = "Công ty CP Xây dựng Thử Nghiệm", TaxCode = "0000000003", Address = "7 Đường Số 3, Quận Mẫu", IsCustomer = true },
            new() { Code = "NCC01", Name = "Công ty TNHH Giấy Ví Dụ", TaxCode = "0000000011", Address = "88 Khu công nghiệp Mẫu", IsSupplier = true },
            new() { Code = "NCC02", Name = "Điện lực Mẫu", TaxCode = "0000000012", IsSupplier = true },
            new() { Code = "NCC03", Name = "Văn phòng cho thuê Minh Họa", TaxCode = "0000000013", IsSupplier = true },
        ]);
        b.SaveProducts(
        [
            new() { Code = "GIAY-A4", Name = "Giấy in A4 70gsm", Unit = "Ream", SalePrice = 72_000, BuyPrice = 55_000 },
            new() { Code = "MUC-IN", Name = "Hộp mực in laser", Unit = "Hộp", SalePrice = 450_000, BuyPrice = 320_000 },
            new() { Code = "BUT-BI", Name = "Bút bi xanh (hộp 20 cây)", Unit = "Hộp", SalePrice = 85_000, BuyPrice = 60_000 },
            new() { Code = "DV-BT", Name = "Dịch vụ bảo trì máy in", Unit = "Lần", SalePrice = 600_000, RevenueAccount = "5113" },
        ]);
        b.SaveEmployees(
        [
            new() { Code = "NV01", Name = "Trần Văn Mẫu", Position = "Giám đốc", BaseSalary = 28_000_000, InsuredSalary = 15_000_000, ExemptAllowance = 730_000, Dependents = 1 },
            new() { Code = "NV02", Name = "Lê Thị Ví Dụ", Position = "Kế toán", BaseSalary = 16_000_000, InsuredSalary = 9_000_000, ExemptAllowance = 730_000 },
            new() { Code = "NV03", Name = "Nguyễn Văn Thử", Position = "Bán hàng", BaseSalary = 9_000_000, InsuredSalary = 7_000_000, TaxableAllowance = 1_000_000, ExemptAllowance = 730_000, CostAccount = "6421" },
        ]);
        var cust = b.Partners().Where(p => p.IsCustomer).OrderBy(p => p.Code).ToList();
        var sup = b.Partners().Where(p => p.IsSupplier).OrderBy(p => p.Code).ToList();
        var prod = b.Products().ToDictionary(p => p.Code);
        var m0 = new DateTime(today.Year, today.Month, 1).AddMonths(-2);

        b.SaveJournal(new Journal
        {
            Source = "OPEN", Date = m0.AddDays(-1), Description = "Số dư đầu kỳ",
            Lines = [new() { Account = "1111", Debit = 50_000_000 }, new() { Account = "1121", Debit = 400_000_000 }, new() { Account = "156", Debit = 150_000_000 }, new() { Account = "4111", Credit = 600_000_000 }],
        });

        InvoiceLine Line(string code, decimal qty, bool sale, DateTime date)
        {
            var p = prod[code];
            var l = new InvoiceLine { ProductId = p.Id, Description = p.Name, Unit = p.Unit, Qty = qty, Price = sale ? p.SalePrice : p.BuyPrice, VatRate = date <= new DateTime(2026, 12, 31) ? 8 : 10, Account = sale ? p.RevenueAccount : "156" };
            Books.ComputeLine(l); return l;
        }
        Invoice Doc(string kind, DateTime date, int due, Partner p, string e, params InvoiceLine[] lines)
        {
            var i = new Invoice { Kind = kind, Date = date, DueDate = date.AddDays(due), PartnerId = p.Id, EInvoiceNo = e, Lines = [.. lines] };
            b.SaveInvoice(i); return i;
        }
        void Pay(Invoice i, DateTime date, long amount, string account = "1121") => b.SaveCash(new CashVoucher
        {
            Kind = i.Kind == Invoice.Sale ? CashVoucher.Receipt : CashVoucher.Payment, Date = date, PartnerId = i.PartnerId, InvoiceId = i.Id, MoneyAccount = account,
            ContraAccount = i.Kind == Invoice.Sale ? "131" : "331", Amount = amount, Reason = "Thanh toán hóa đơn " + i.Number,
        });

        for (int m = 0; m < 3; m++)
        {
            var s = m0.AddMonths(m);
            // The last month is only filled up to today.
            DateTime D(int day) { var d = s.AddDays(day - 1); return d <= today ? d : today; }
            var p1 = Doc("P", D(3), 30, sup[0], $"1C26T-{310 + m}", Line("GIAY-A4", 1600, false, s), Line("MUC-IN", 300, false, s), Line("BUT-BI", 300, false, s));
            var rent = new InvoiceLine { Description = "Thuê văn phòng tháng " + s.ToString("MM/yyyy"), Unit = "Tháng", Qty = 1, Price = 8_000_000, VatRate = 10, Account = "6422" };
            var power = new InvoiceLine { Description = "Tiền điện tháng " + s.ToString("MM/yyyy"), Unit = "Kỳ", Qty = 1, Price = 2_350_000 + 120_000 * m, VatRate = 8, Account = "6422" };
            if (s > new DateTime(2026, 12, 31)) power.VatRate = 10;
            Books.ComputeLine(rent); Books.ComputeLine(power);
            var p2 = Doc("P", D(5), 5, sup[2], $"1C26T-{88 + m}", rent);
            Doc("P", D(12), 10, sup[1], $"1C26T-{9000 + m}", power);
            Pay(p2, D(8), p2.Total);
            if (m == 0) Pay(p1, D(28), p1.Total);
            var s1 = Doc("S", D(6), 30, cust[0], $"1C26M-{100 + 3 * m}", Line("GIAY-A4", 1200 + 60 * m, true, s), Line("MUC-IN", 200, true, s));
            var s2 = Doc("S", D(11), 15, cust[1], $"1C26M-{101 + 3 * m}", Line("BUT-BI", 300, true, s), Line("GIAY-A4", 400, true, s));
            Doc("S", D(18), 30, cust[2], $"1C26M-{102 + 3 * m}", Line("MUC-IN", 110 + 8 * m, true, s), Line("DV-BT", 6, true, s));
            if (m < 2) Pay(s1, D(27), s1.Total);
            Pay(s2, D(14), m == 0 ? s2.Total : 10_000_000, "1111");
            b.SaveJournal(new Journal { Date = D(28), Description = "Giá vốn hàng bán trong kỳ", Lines = [new() { Account = "632", Debit = 197_000_000 }, new() { Account = "156", Credit = 197_000_000 }] });
            if (m < 2)
            {
                var pr = b.GetPayroll(s.ToString("yyyy-MM"));
                b.SavePayroll(pr, true);
                b.SaveCash(new CashVoucher { Kind = "C", Date = s.AddMonths(1).AddDays(-1), MoneyAccount = "1121", ContraAccount = "334", Amount = pr.Lines.Sum(l => l.Net), Reason = "Trả lương tháng " + s.ToString("MM/yyyy") });
            }
        }
    }
}
