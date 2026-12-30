namespace SoKeToan.Core;

/// <summary>A row edited in a grid. Refresh tells the screen that computed values changed.</summary>
public abstract class GridRow : System.ComponentModel.INotifyPropertyChanged
{
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    public void Refresh() => PropertyChanged?.Invoke(this, new(""));
}

public class Account : GridRow
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Display => $"{Code} - {Name}";
}

public class Partner : GridRow
{
    public long Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string TaxCode { get; set; } = "";
    public string Address { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Email { get; set; } = "";
    public bool IsCustomer { get; set; }
    public bool IsSupplier { get; set; }
    public string Display => $"{Code} - {Name}";
}

public class Product : GridRow
{
    public long Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Unit { get; set; } = "";
    public decimal SalePrice { get; set; }
    public decimal BuyPrice { get; set; }
    public int VatRate { get; set; } = 10;
    /// <summary>Printed on English documents.</summary>
    public string NameEn { get; set; } = "";
    public string RevenueAccount { get; set; } = "5111";
    /// <summary>Quantities are followed per warehouse.</summary>
    public bool Stocked { get; set; }
    /// <summary>Other trading units, e.g. "Tấn=1000; Bao=50".</summary>
    public string Conversions { get; set; } = "";
    public string StockAccount { get; set; } = "156";
    public string Display => $"{Code} - {Name}";
}

public class Invoice
{
    public const string Sale = "S", Purchase = "P";
    public long Id { get; set; }
    public string Kind { get; set; } = Sale;
    public string Number { get; set; } = "";
    public string EInvoiceNo { get; set; } = "";
    public DateTime Date { get; set; } = DateTime.Today;
    public DateTime DueDate { get; set; } = DateTime.Today;
    public long PartnerId { get; set; }
    public string PartnerName { get; set; } = "";
    public string Note { get; set; } = "";
    public bool VatDeductible { get; set; } = true;
    public long Subtotal { get; set; }
    public long Vat { get; set; }
    public long Total { get; set; }
    public long JournalId { get; set; }
    public string Currency { get; set; } = Fx.Vnd;
    /// <summary>Đồng for one unit of the currency.</summary>
    public decimal Rate { get; set; } = 1;
    public long FxTotal { get; set; }
    // Export details, printed on the commercial invoice
    public string ContractNo { get; set; } = "";
    public string Incoterm { get; set; } = "";
    public string PortLoading { get; set; } = "";
    public string PortDischarge { get; set; } = "";
    public string PaymentTerms { get; set; } = "";
    public string Vessel { get; set; } = "";
    /// <summary>Deposit vouchers used by this invoice.</summary>
    public List<long> DepositIds { get; set; } = [];
    public bool IsForeign => Fx.Foreign(Currency);
    public long FxOutstanding { get; set; }
    public string FxText => IsForeign ? Fx.Text(FxTotal, Currency) : "";
    public List<InvoiceLine> Lines { get; set; } = [];
    // Filled by Books.Invoices
    public long Outstanding { get; set; }
    public string Status { get; set; } = "";
}

public class InvoiceLine : GridRow
{
    public long? ProductId { get; set; }
    public string Description { get; set; } = "";
    public string Unit { get; set; } = "";
    public decimal Qty { get; set; }
    public decimal Price { get; set; }
    public int VatRate { get; set; } = 10;
    public long Amount { get; set; }
    public long VatAmount { get; set; }
    /// <summary>Line amount and tax in cents of the invoice currency; 0 for đồng invoices.</summary>
    public long FxAmount { get; set; }
    public long FxVat { get; set; }
    /// <summary>Screen only: the amount in whole units.</summary>
    public decimal FxValue { get => FxAmount / 100m; set => FxAmount = Fx.Cents(value); }
    public long? WarehouseId { get; set; }
    /// <summary>Quantity in thousandths of the stock unit; 0 when the product is not stocked.</summary>
    public long BaseQty { get; set; }
    /// <summary>Screen only: quantity in the stock unit, and the unit factor in use.</summary>
    public string BaseText { get; set; } = "";
    public decimal Factor { get; set; } = 1;
    public string Account { get; set; } = "";
}

public class CashVoucher
{
    public const string Receipt = "T", Payment = "C";
    public long Id { get; set; }
    public string Kind { get; set; } = Receipt;
    public string Number { get; set; } = "";
    public DateTime Date { get; set; } = DateTime.Today;
    public string MoneyAccount { get; set; } = "1111";
    public string ContraAccount { get; set; } = "";
    public long? PartnerId { get; set; }
    public long? InvoiceId { get; set; }
    public string Person { get; set; } = "";
    public string Reason { get; set; } = "";
    /// <summary>Value in đồng at the voucher's own rate.</summary>
    public long Amount { get; set; }
    public string Currency { get; set; } = Fx.Vnd;
    public decimal Rate { get; set; } = 1;
    public long FxAmount { get; set; }
    /// <summary>A deposit set against the invoice, not a payment after it.</summary>
    public bool Prepaid { get; set; }
    public bool IsForeign => Fx.Foreign(Currency);
    public string FxText => IsForeign ? Fx.Text(FxAmount, Currency) : "";
    public long JournalId { get; set; }
    public string PartnerName { get; set; } = "";
    public string KindName => Kind == Receipt ? "Thu" : "Chi";
    public string MoneyName => MoneyAccount.StartsWith("111") ? "Tiền mặt" : "Ngân hàng";
}

public class Journal
{
    public long Id { get; set; }
    public string Number { get; set; } = "";
    public DateTime Date { get; set; } = DateTime.Today;
    public string Description { get; set; } = "";
    public string Source { get; set; } = "MANUAL";
    public long Total { get; set; }
    public List<JournalLine> Lines { get; set; } = [];
    public string SourceName => Source switch
    {
        "SALE" => "Bán hàng", "PURCHASE" => "Mua hàng", "CASH" => "Thu chi",
        "PAYROLL" => "Tiền lương", "COGS" => "Giá vốn", "FXREV" => "Đánh giá ngoại tệ", "CLOSE" => "Kết chuyển", "OPEN" => "Số dư đầu kỳ", _ => "Nhập tay",
    };
}

public class JournalLine : GridRow
{
    public string Account { get; set; } = "";
    public long? PartnerId { get; set; }
    public long Debit { get; set; }
    public long Credit { get; set; }
    /// <summary>Set on foreign-currency lines; Fx is in cents, positive for debit.</summary>
    public string Currency { get; set; } = "";
    public long Fx { get; set; }
    /// <summary>Screen only: amount without sign, which follows the debit or credit column.</summary>
    public decimal FxValue { get => Math.Abs(Fx) / 100m; set => Fx = Core.Fx.Cents(Math.Abs(value)); }
    public string Note { get; set; } = "";
}

public class Employee : GridRow
{
    public long Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Position { get; set; } = "";
    public string TaxCode { get; set; } = "";
    public string BankAccount { get; set; } = "";
    public long BaseSalary { get; set; }
    /// <summary>Salary used for social insurance; 0 means the employee is not insured.</summary>
    public long InsuredSalary { get; set; }
    public long TaxableAllowance { get; set; }
    public long ExemptAllowance { get; set; }
    public int Dependents { get; set; }
    /// <summary>LT = progressive table, 10 = flat 10 %, 0 = no tax withheld.</summary>
    public string TaxMode { get; set; } = "LT";
    public string CostAccount { get; set; } = "6422";
    public bool Active { get; set; } = true;
}

public class PayrollParams : GridRow
{
    public DateTime EffectiveFrom { get; set; }
    public long ReferenceSalary { get; set; }
    public long MinWage1 { get; set; }
    public long MinWage2 { get; set; }
    public long MinWage3 { get; set; }
    public long MinWage4 { get; set; }
    public long SelfDeduction { get; set; }
    public long DependentDeduction { get; set; }
    public decimal EmpBhxh { get; set; }
    public decimal EmpBhyt { get; set; }
    public decimal EmpBhtn { get; set; }
    public decimal ErBhxh { get; set; }
    public decimal ErBhyt { get; set; }
    public decimal ErBhtn { get; set; }
    public decimal ErKpcd { get; set; }
    public long MinWage(int region) => region switch { 1 => MinWage1, 2 => MinWage2, 3 => MinWage3, _ => MinWage4 };
}

public class TaxBracket : GridRow
{
    /// <summary>Upper bound of monthly taxable income; 0 for the last, open bracket.</summary>
    public long UpTo { get; set; }
    public decimal Rate { get; set; }
}

public class Payroll
{
    public long Id { get; set; }
    public string Month { get; set; } = ""; // yyyy-MM
    public decimal StandardDays { get; set; } = 26;
    public long? JournalId { get; set; }
    public List<PayrollLine> Lines { get; set; } = [];
}

public class PayrollLine : GridRow
{
    public long EmployeeId { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Position { get; set; } = "";
    public string BankAccount { get; set; } = "";
    public string TaxMode { get; set; } = "LT";
    public string CostAccount { get; set; } = "6422";
    public int Dependents { get; set; }
    public long BaseSalary { get; set; }
    public long InsuredSalary { get; set; }
    public decimal WorkDays { get; set; }
    public long TaxableAllowance { get; set; }
    public long ExemptAllowance { get; set; }
    public long Bonus { get; set; }
    public long OtherDeduction { get; set; }
    // Computed
    public long Gross { get; set; }
    public long EmpBhxh { get; set; }
    public long EmpBhyt { get; set; }
    public long EmpBhtn { get; set; }
    public long TaxableIncome { get; set; }
    public long Pit { get; set; }
    public long Net { get; set; }
    public long ErBhxh { get; set; }
    public long ErBhyt { get; set; }
    public long ErBhtn { get; set; }
    public long ErKpcd { get; set; }
    public long EmpInsurance => EmpBhxh + EmpBhyt + EmpBhtn;
    public long ErInsurance => ErBhxh + ErBhyt + ErBhtn + ErKpcd;
}

public class Company
{
    public string Name { get; set; } = "";
    public string TaxCode { get; set; } = "";
    public string Address { get; set; } = "";
    public string Phone { get; set; } = "";
    public string BankAccount { get; set; } = "";
    public string BankName { get; set; } = "";
    public string NameEn { get; set; } = "";
    public string AddressEn { get; set; } = "";
    public string FxBankAccount { get; set; } = "";
    public string FxBankName { get; set; } = "";
    public string Swift { get; set; } = "";
    public string Director { get; set; } = "";
    public string Accountant { get; set; } = "";
    public string Cashier { get; set; } = "";
    public int WageRegion { get; set; } = 1;
    public DateTime? LockDate { get; set; }
    public DateTime Vat8Until { get; set; } = new(2026, 12, 31);
    public string TextSize { get; set; } = "Vừa";
}
