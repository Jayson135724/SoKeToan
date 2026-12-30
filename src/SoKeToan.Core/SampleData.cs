namespace SoKeToan.Core;

/// <summary>Fictional company used for the trial mode, tests and screenshots.</summary>
public static class SampleData
{
    public static void Fill(Books b, DateTime today)
    {
        b.SaveCompany(new Company
        {
            Name = "Công ty TNHH Thương mại Mẫu Minh Họa", TaxCode = "0000000000", Address = "123 Đường Ví Dụ, TP. Hồ Chí Minh", Phone = "028 0000 0000",
            BankAccount = "000123456789", BankName = "Ngân hàng Mẫu", NameEn = "SAMPLE RICE TRADING CO., LTD", AddressEn = "123 Vi Du Street, Ho Chi Minh City, Vietnam", FxBankAccount = "000987654321", FxBankName = "Sample Bank, Ho Chi Minh City Branch", Swift = "SAMPVNVX", Director = "Trần Văn Mẫu", Accountant = "Lê Thị Ví Dụ", Cashier = "Phạm Thị Thử",
        });
        b.SavePartners(
        [
            new() { Code = "KH01", Name = "Hoa Sen Rice Trading (Mẫu)", Address = "1 Sample Road, Singapore", IsCustomer = true },
            new() { Code = "KH02", Name = "Siêu thị Bình An Mẫu", Address = "45 Đường Số 2, Quận Mẫu", IsCustomer = true },
            new() { Code = "KH03", Name = "Công ty CP Thực phẩm Thử Nghiệm", TaxCode = "0000000003", Address = "7 Đường Số 3, Quận Mẫu", IsCustomer = true },
            new() { Code = "NCC01", Name = "HTX Lúa gạo Ví Dụ", TaxCode = "0000000011", Address = "88 Khu công nghiệp Mẫu", IsSupplier = true },
            new() { Code = "NCC02", Name = "Điện lực Mẫu", TaxCode = "0000000012", IsSupplier = true },
            new() { Code = "NCC03", Name = "Văn phòng cho thuê Minh Họa", TaxCode = "0000000013", IsSupplier = true },
        ]);
        b.SaveProducts(
        [
            new() { Code = "ST25", Name = "Gạo thơm ST25", NameEn = "Vietnamese ST25 Fragrant Rice", Unit = "kg", SalePrice = 27_000, BuyPrice = 22_000, VatRate = 5, Stocked = true, Conversions = "Tấn=1000; Bao=50" },
            new() { Code = "TAM5", Name = "Gạo trắng 5% tấm", NameEn = "Vietnamese Long Grain White Rice, 5% broken", Unit = "kg", SalePrice = 15_500, BuyPrice = 13_000, VatRate = 5, Stocked = true, Conversions = "Tấn=1000; Bao=50" },
            new() { Code = "JASMINE", Name = "Gạo Jasmine", NameEn = "Vietnamese Jasmine Rice", Unit = "kg", SalePrice = 19_000, BuyPrice = 15_000, VatRate = 5, Stocked = true, Conversions = "Tấn=1000; Bao=25" },
            new() { Code = "DV-VC", Name = "Dịch vụ vận chuyển", Unit = "Chuyến", SalePrice = 3_500_000, RevenueAccount = "5113" },
        ]);
        var stock = new Stock(b);
        stock.SaveWarehouses([new() { Code = "K1", Name = "Kho Cần Thơ", Address = "Khu công nghiệp Mẫu, Cần Thơ", Keeper = "Phạm Văn Kho" }, new() { Code = "K2", Name = "Kho Cảng TP.HCM", Address = "Cảng Mẫu, TP. Hồ Chí Minh", Keeper = "Ngô Thị Cảng" }]);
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
            Lines = [new() { Account = "1111", Debit = 80_000_000 }, new() { Account = "1121", Debit = 2_500_000_000 }, new() { Account = "156", Debit = 1_670_000_000 }, new() { Account = "4111", Credit = 4_250_000_000 }],
        });

        var ware = stock.Warehouses(); long canTho = ware[0].Id, port = ware[1].Id;
        stock.SaveDoc(new StockDoc
        {
            Kind = StockDoc.Opening, Date = m0.AddDays(-1), WarehouseId = canTho, Note = "Tồn kho khi bắt đầu dùng phần mềm",
            Lines = [new() { ProductId = prod["ST25"].Id, Unit = "Tấn", Qty = 20, Value = 430_000_000 }, new() { ProductId = prod["TAM5"].Id, Unit = "Tấn", Qty = 50, Value = 640_000_000 }, new() { ProductId = prod["JASMINE"].Id, Unit = "Tấn", Qty = 40, Value = 600_000_000 }],
        });
        InvoiceLine Line(string code, decimal tons, bool sale, long warehouse, int? vat = null)
        {
            var p = prod[code];
            var l = new InvoiceLine { ProductId = p.Id, Description = p.Name, Unit = "Tấn", Qty = tons, Price = (sale ? p.SalePrice : p.BuyPrice) * 1000, VatRate = vat ?? p.VatRate, WarehouseId = warehouse, Account = sale ? p.RevenueAccount : "156" };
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

        var deposit = new List<long>();
        for (int m = 0; m < 3; m++)
        {
            var s = m0.AddMonths(m);
            // The last month is only filled up to today.
            DateTime D(int day) { var d = s.AddDays(day - 1); return d <= today ? d : today; }
            var p1 = Doc("P", D(2), 30, sup[0], $"1C26T-{310 + m}", Line("ST25", 60, false, canTho), Line("TAM5", 120 + 5 * m, false, canTho));
            stock.SaveDoc(new StockDoc
            {
                Kind = StockDoc.Transfer, Date = D(4), WarehouseId = canTho, ToWarehouseId = port, Note = "Chuyển ra cảng chờ xuất khẩu",
                Lines = [new() { ProductId = prod["ST25"].Id, Unit = "Tấn", Qty = 50, Received = 49.9m }, new() { ProductId = prod["TAM5"].Id, Unit = "Tấn", Qty = 60, Received = 59.85m }],
            });
            var rent = new InvoiceLine { Description = "Thuê văn phòng tháng " + s.ToString("MM/yyyy"), Unit = "Tháng", Qty = 1, Price = 8_000_000, VatRate = 10, Account = "6422" };
            var power = new InvoiceLine { Description = "Tiền điện tháng " + s.ToString("MM/yyyy"), Unit = "Kỳ", Qty = 1, Price = 2_350_000 + 120_000 * m, VatRate = 8, Account = "6422" };
            if (s > new DateTime(2026, 12, 31)) power.VatRate = 10;
            Books.ComputeLine(rent); Books.ComputeLine(power);
            var p2 = Doc("P", D(5), 5, sup[2], $"1C26T-{88 + m}", rent);
            Doc("P", D(12), 10, sup[1], $"1C26T-{9000 + m}", power);
            Pay(p2, D(8), p2.Total);
            if (m == 0) Pay(p1, D(28), p1.Total);
            decimal rate = 26_250 + 65 * m;
            var s1 = new Invoice
            {
                Kind = "S", Date = D(6), DueDate = D(6).AddDays(30), PartnerId = cust[0].Id, EInvoiceNo = $"1C26M-{100 + 3 * m}", Currency = "USD", Rate = rate, DepositIds = [.. deposit],
                ContractNo = $"HS-{2026 + m:0000}/EX", Incoterm = "FOB", PortLoading = "Ho Chi Minh City Port, Vietnam", PortDischarge = "Singapore", Vessel = "SAMPLE STAR V.0" + (12 + m), PaymentTerms = "30% deposit by T/T, 70% against copy of B/L",
                Lines = [Line("ST25", 45, true, port, 0), Line("TAM5", 50, true, port, 0)],
            };
            (s1.Lines[0].Price, s1.Lines[1].Price) = (1_030, 590); foreach (var l in s1.Lines) Fx.ComputeLine(l, rate);
            b.SaveInvoice(s1); deposit.Clear();
            void Dollars(string kind, DateTime date, decimal usd, decimal at, long? invoice, string contra, string reason)
            {
                var v = new CashVoucher { Kind = kind, Date = date, Currency = "USD", Rate = at, FxAmount = Fx.Cents(usd), MoneyAccount = "1122", ContraAccount = contra, PartnerId = contra == "131" ? cust[0].Id : null, InvoiceId = invoice, Reason = reason };
                b.SaveCash(v); if (contra == "131" && invoice == null) deposit.Add(v.Id);
            }
            if (m < 2)
            {
                Dollars("T", D(25), 75_850 - (m == 0 ? 0 : 22_000), rate + 40, s1.Id, "131", "Thu tiền xuất khẩu hóa đơn " + s1.Number);
                Dollars("T", D(26), 22_000, rate + 30, null, "131", "Khách đặt cọc lô hàng tháng sau");
                Dollars("C", D(27), 80_000, rate + 55, null, "1121", "Bán ngoại tệ cho ngân hàng");
            }
            var truck = new InvoiceLine { ProductId = prod["DV-VC"].Id, Description = "Dịch vụ vận chuyển", Unit = "Chuyến", Qty = 2, Price = 3_500_000, VatRate = s <= new DateTime(2026, 12, 31) ? 8 : 10, Account = "5113" };
            Books.ComputeLine(truck);
            var s2 = Doc("S", D(11), 15, cust[1], $"1C26M-{101 + 3 * m}", Line("JASMINE", 8, true, canTho), truck);
            Doc("S", D(18), 30, cust[2], $"1C26M-{102 + 3 * m}", Line("TAM5", 40 + 2 * m, true, canTho));
            Pay(s2, D(14), m == 0 ? s2.Total : 10_000_000, "1111");
            if (m < 2)
            {
                var pr = b.GetPayroll(s.ToString("yyyy-MM"));
                b.SavePayroll(pr, true);
                b.SaveCash(new CashVoucher { Kind = "C", Date = s.AddMonths(1).AddDays(-1), MoneyAccount = "1121", ContraAccount = "334", Amount = pr.Lines.Sum(l => l.Net), Reason = "Trả lương tháng " + s.ToString("MM/yyyy") });
            }
        }
        stock.SaveDoc(new StockDoc { Kind = StockDoc.Adjust, Date = m0.AddMonths(1).AddDays(19), WarehouseId = canTho, Note = "Kiểm kê tháng: thiếu do ẩm", Lines = [new() { ProductId = prod["JASMINE"].Id, Unit = "kg", Qty = -120 }] });
        stock.PostCosts(today);
    }
}
