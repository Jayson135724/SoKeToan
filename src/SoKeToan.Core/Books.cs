using System.Data;
using Dapper;

namespace SoKeToan.Core;

/// <summary>An invoice or other charge still open on a customer or supplier account.</summary>
public class OpenItem
{
    public long PartnerId { get; set; }
    public long? InvoiceId { get; set; }
    public string Number { get; set; } = "";
    public DateTime Date { get; set; }
    public DateTime Due { get; set; }
    public long Amount { get; set; }
    public long Open { get; set; }
}

/// <summary>Every change to the books goes through here, so each document always has a balanced journal entry.</summary>
public class Books(Database db)
{
    public Database Db { get; } = db;
    IDbConnection C => Db.Conn;

    // ---------- Settings ----------

    public Company Company
    {
        get
        {
            var d = C.Query<(string k, string v)>("SELECT key, value FROM setting").ToDictionary(x => x.k, x => x.v);
            var c = new Company();
            foreach (var p in typeof(Company).GetProperties())
                if (d.TryGetValue(p.Name, out var v))
                    p.SetValue(c, p.PropertyType == typeof(int) ? int.Parse(v)
                        : p.PropertyType == typeof(string) ? v
                        : v == "" ? null : DateTime.ParseExact(v, "yyyy-MM-dd", null));
            return c;
        }
    }

    public void SaveCompany(Company c)
    {
        if (string.IsNullOrWhiteSpace(c.Name)) throw new UserError("Vui lòng nhập tên đơn vị.");
        if (c.WageRegion is < 1 or > 4) throw new UserError("Vùng lương tối thiểu phải từ 1 đến 4.");
        InTx(tx =>
        {
            foreach (var p in typeof(Company).GetProperties())
            {
                var v = p.GetValue(c);
                C.Execute("INSERT INTO setting VALUES(@k,@v) ON CONFLICT(key) DO UPDATE SET value=@v",
                    new { k = p.Name, v = v is DateTime t ? t.ToString("yyyy-MM-dd") : v?.ToString() ?? "" }, tx);
            }
            return 0;
        });
    }

    public List<PayrollParams> PayrollParams() => C.Query<PayrollParams>("SELECT * FROM payroll_params ORDER BY effective_from").AsList();
    public List<TaxBracket> TaxBrackets() => C.Query<TaxBracket>("SELECT * FROM tax_bracket ORDER BY up_to = 0, up_to").AsList();

    public void SavePayrollRules(List<PayrollParams> rules, List<TaxBracket> brackets)
    {
        if (rules.Count == 0) throw new UserError("Cần ít nhất một dòng tham số lương.");
        if (rules.GroupBy(r => r.EffectiveFrom.Date).Any(g => g.Count() > 1)) throw new UserError("Có hai dòng tham số trùng ngày áp dụng.");
        if (rules.Any(r => r.EffectiveFrom.Year < 2000)) throw new UserError("Vui lòng nhập ngày áp dụng cho mọi dòng tham số.");
        foreach (var r in rules)
        {
            if (new[] { r.ReferenceSalary, r.MinWage1, r.MinWage2, r.MinWage3, r.MinWage4, r.SelfDeduction, r.DependentDeduction }.Any(x => x < 0)
                || new[] { r.EmpBhxh, r.EmpBhyt, r.EmpBhtn, r.ErBhxh, r.ErBhyt, r.ErBhtn, r.ErKpcd }.Any(x => x is < 0 or > 100))
                throw new UserError("Tham số lương không hợp lệ: số tiền không được âm và tỷ lệ phải từ 0 đến 100.");
        }
        if (brackets.Count(b => b.UpTo == 0) != 1) throw new UserError("Biểu thuế phải có đúng một bậc cuối (ghi 0 ở cột \"Đến mức\").");
        if (brackets.GroupBy(b => b.UpTo).Any(g => g.Count() > 1) || brackets.Any(b => b.UpTo < 0 || b.Rate is < 0 or > 100))
            throw new UserError("Biểu thuế có bậc bị trùng hoặc thuế suất không hợp lệ.");
        InTx(tx =>
        {
            C.Execute("DELETE FROM payroll_params; DELETE FROM tax_bracket;", transaction: tx);
            C.Execute("""
                INSERT INTO payroll_params VALUES(@EffectiveFrom,@ReferenceSalary,@MinWage1,@MinWage2,@MinWage3,@MinWage4,
                @SelfDeduction,@DependentDeduction,@EmpBhxh,@EmpBhyt,@EmpBhtn,@ErBhxh,@ErBhyt,@ErBhtn,@ErKpcd)
                """, rules, tx);
            C.Execute("INSERT INTO tax_bracket VALUES(@UpTo,@Rate)", brackets, tx);
            return 0;
        });
    }

    // ---------- Lists ----------

    public List<Account> Accounts() => C.Query<Account>("SELECT * FROM account ORDER BY code").AsList();

    /// <summary>Accounts that can be posted to: those without sub-accounts.</summary>
    public List<Account> PostingAccounts() => C.Query<Account>(
        "SELECT * FROM account a WHERE NOT EXISTS(SELECT 1 FROM account b WHERE b.code LIKE a.code || '_%') ORDER BY code").AsList();

    public void SaveAccounts(List<Account> all)
    {
        Check(all, a => a.Code, a => a.Name, "tài khoản");
        foreach (var a in all)
            if (a.Code.Length is < 3 or > 8 || !a.Code.All(char.IsAsciiDigit) || a.Code[0] == '0')
                throw new UserError($"Số hiệu tài khoản \"{a.Code}\" phải gồm 3 đến 8 chữ số.");
        InTx(tx =>
        {
            foreach (var old in C.Query<string>("SELECT code FROM account", transaction: tx).Except(all.Select(a => a.Code)).ToList())
                Delete("account", "code", old, $"Tài khoản {old} đã có phát sinh hoặc đang được sử dụng nên không thể xóa.", tx);
            C.Execute("INSERT INTO account VALUES(@Code,@Name) ON CONFLICT(code) DO UPDATE SET name=@Name", all, tx);
            // A posted account may not become a parent: its own balance would vanish from the detail lists.
            var bad = C.QueryFirstOrDefault<string>("""
                SELECT a.code FROM account a WHERE EXISTS(SELECT 1 FROM account b WHERE b.code LIKE a.code || '_%')
                AND EXISTS(SELECT 1 FROM journal_line l WHERE l.account = a.code)
                """, transaction: tx);
            if (bad != null) throw new UserError($"Tài khoản {bad} đã có phát sinh nên không thể mở thêm tài khoản con.");
            foreach (var need in new[] { "1111", "1121", "131", "1331", "331", "33311", "3335", "334", "3382", "3383", "3384", "3385", "4212", "911", "413", "515", "635" })
                if (!C.ExecuteScalar<bool>("SELECT EXISTS(SELECT 1 FROM account WHERE code=@need) AND NOT EXISTS(SELECT 1 FROM account WHERE code LIKE @need || '_%')", new { need }, tx))
                    throw new UserError($"Tài khoản {need} được phần mềm dùng để hạch toán tự động, không thể xóa hoặc mở tài khoản con.");
            return 0;
        });
    }

    public List<Partner> Partners() => C.Query<Partner>("SELECT * FROM partner ORDER BY name").AsList();

    public void SavePartners(List<Partner> all)
    {
        Check(all, a => a.Code, a => a.Name, "đối tượng");
        if (all.FirstOrDefault(p => !p.IsCustomer && !p.IsSupplier) is { } none)
            throw new UserError($"\"{none.Name}\" cần được đánh dấu là Khách hàng hoặc Nhà cung cấp.");
        SaveList("partner", all, p => p.Id, (p, id) => p.Id = id, p => p.Name,
            "code=@Code,name=@Name,tax_code=@TaxCode,address=@Address,phone=@Phone,email=@Email,is_customer=@IsCustomer,is_supplier=@IsSupplier",
            "INSERT INTO partner(code,name,tax_code,address,phone,email,is_customer,is_supplier) VALUES(@Code,@Name,@TaxCode,@Address,@Phone,@Email,@IsCustomer,@IsSupplier)");
    }

    public List<Product> Products() => C.Query<Product>("SELECT * FROM product ORDER BY code").AsList();

    public void SaveProducts(List<Product> all)
    {
        Check(all, a => a.Code, a => a.Name, "hàng hóa, dịch vụ");
        foreach (var p in all)
        {
            if (p.SalePrice < 0 || p.BuyPrice < 0) throw new UserError($"Đơn giá của \"{p.Name}\" không được âm.");
            Posting(p.RevenueAccount, "tài khoản doanh thu của " + p.Name);
            Units.Parse(p);
            if (p.Stocked && p.Unit.Trim() == "") throw new UserError($"\"{p.Name}\" theo dõi kho nên cần có đơn vị tính (ví dụ kg).");
            Posting(p.StockAccount, "tài khoản kho của " + p.Name);
            if (p.StockAccount[..2] != "15") throw new UserError($"Tài khoản kho của \"{p.Name}\" phải thuộc nhóm 15 (ví dụ 156).");
        }
        // Quantities on file were converted with the old settings, so these may not change once used.
        foreach (var old in Products())
            if (all.FirstOrDefault(p => p.Id == old.Id) is { } now && (now.Stocked != old.Stocked || now.StockAccount != old.StockAccount || !Units.Same(now.Unit, old.Unit))
                && C.ExecuteScalar<bool>("SELECT EXISTS(SELECT 1 FROM stock_move WHERE product_id=@Id)", old))
                throw new UserError($"\"{old.Name}\" đã có phát sinh kho nên không thể đổi đơn vị tính, tài khoản kho hoặc bỏ theo dõi kho.");
        SaveList("product", all, p => p.Id, (p, id) => p.Id = id, p => p.Name,
            "code=@Code,name=@Name,unit=@Unit,sale_price=@SalePrice,buy_price=@BuyPrice,vat_rate=@VatRate,revenue_account=@RevenueAccount,stocked=@Stocked,conversions=@Conversions,stock_account=@StockAccount,name_en=@NameEn",
            "INSERT INTO product(code,name,unit,sale_price,buy_price,vat_rate,revenue_account,stocked,conversions,stock_account,name_en) VALUES(@Code,@Name,@Unit,@SalePrice,@BuyPrice,@VatRate,@RevenueAccount,@Stocked,@Conversions,@StockAccount,@NameEn)");
    }

    public List<Employee> Employees() => C.Query<Employee>("SELECT * FROM employee ORDER BY code").AsList();

    public void SaveEmployees(List<Employee> all)
    {
        Check(all, a => a.Code, a => a.Name, "nhân viên");
        foreach (var e in all)
        {
            if (new[] { e.BaseSalary, e.InsuredSalary, e.TaxableAllowance, e.ExemptAllowance, e.Dependents }.Any(x => x < 0))
                throw new UserError($"Số liệu lương của {e.Name} không được âm.");
            Posting(e.CostAccount, "tài khoản chi phí của " + e.Name);
        }
        SaveList("employee", all, p => p.Id, (p, id) => p.Id = id, p => p.Name,
            "code=@Code,name=@Name,position=@Position,tax_code=@TaxCode,bank_account=@BankAccount,base_salary=@BaseSalary,insured_salary=@InsuredSalary,taxable_allowance=@TaxableAllowance,exempt_allowance=@ExemptAllowance,dependents=@Dependents,tax_mode=@TaxMode,cost_account=@CostAccount,active=@Active",
            "INSERT INTO employee(code,name,position,tax_code,bank_account,base_salary,insured_salary,taxable_allowance,exempt_allowance,dependents,tax_mode,cost_account,active) VALUES(@Code,@Name,@Position,@TaxCode,@BankAccount,@BaseSalary,@InsuredSalary,@TaxableAllowance,@ExemptAllowance,@Dependents,@TaxMode,@CostAccount,@Active)");
    }

    internal static void Check<T>(List<T> all, Func<T, string> code, Func<T, string> name, string what)
    {
        if (all.Any(x => string.IsNullOrWhiteSpace(code(x)) || string.IsNullOrWhiteSpace(name(x))))
            throw new UserError($"Mỗi {what} phải có đủ mã và tên.");
        if (all.GroupBy(x => code(x).Trim().ToLowerInvariant()).FirstOrDefault(g => g.Count() > 1) is { } dup)
            throw new UserError($"Mã {what} \"{code(dup.First())}\" bị trùng.");
    }

    internal void SaveList<T>(string table, List<T> all, Func<T, long> id, Action<T, long> setId, Func<T, string> name, string update, string insert)
    {
        var added = new List<(T, long)>();
        InTx(tx =>
        {
            foreach (var old in C.Query<long>($"SELECT id FROM {table}", transaction: tx).Except(all.Select(id)).ToList())
            {
                var n = C.ExecuteScalar<string>($"SELECT name FROM {table} WHERE id=@old", new { old }, tx);
                Delete(table, "id", old, $"\"{n}\" đã có chứng từ liên quan nên không thể xóa.", tx);
            }
            // Free the codes first, so two rows can swap codes without a false duplicate.
            C.Execute($"UPDATE {table} SET code = '#' || id || '#'", transaction: tx);
            foreach (var x in all.Where(x => id(x) != 0)) C.Execute($"UPDATE {table} SET {update} WHERE id=@Id", x, tx);
            foreach (var x in all.Where(x => id(x) == 0))
                added.Add((x, C.ExecuteScalar<long>(insert + " RETURNING id", x, tx)));
            return 0;
        });
        foreach (var (x, newId) in added) setId(x, newId);
    }

    void Delete(string table, string key, object value, string inUse, IDbTransaction tx)
    {
        try { C.Execute($"DELETE FROM {table} WHERE {key}=@value", new { value }, tx); }
        catch (Microsoft.Data.Sqlite.SqliteException e) when (e.SqliteErrorCode == 19) { throw new UserError(inUse); }
    }

    // ---------- Invoices ----------

    public string NextNumber(string prefix, IDbTransaction? tx = null)
    {
        long max = C.ExecuteScalar<long>(
            "SELECT COALESCE(MAX(CAST(substr(number, length(@prefix)+1) AS INTEGER)),0) FROM journal WHERE number LIKE @prefix || '%' AND substr(number, length(@prefix)+1) NOT GLOB '*[^0-9]*'",
            new { prefix }, tx);
        return $"{prefix}{max + 1:00000}";
    }

    public static void ComputeLine(InvoiceLine l)
    {
        l.Amount = Formula.RoundMoney(l.Qty * l.Price);
        ComputeVat(l);
    }

    public static void ComputeVat(InvoiceLine l) => l.VatAmount = l.VatRate <= 0 ? 0 : Formula.RoundMoney(l.Amount * l.VatRate / 100m);

    public List<Invoice> Invoices(string kind, DateTime from, DateTime to, DateTime? today = null)
    {
        var list = C.Query<Invoice>("""
            SELECT i.*, p.name partner_name FROM invoice i JOIN partner p ON p.id=i.partner_id
            WHERE i.kind=@kind AND i.date BETWEEN @from AND @to ORDER BY i.date DESC, i.id DESC
            """, new { kind, from, to }).AsList();
        var now = today ?? DateTime.Today;
        var open = OpenItems(kind, DateTime.MaxValue.Date).items.Where(o => o.InvoiceId != null).ToDictionary(o => o.InvoiceId!.Value, o => o.Open);
        var fxPaid = C.Query<(long i, long fx)>("SELECT invoice_id,SUM(fx_amount) FROM cash WHERE invoice_id IS NOT NULL AND currency<>'VND' GROUP BY invoice_id").ToDictionary(x => x.i, x => x.fx);
        foreach (var i in list)
        {
            i.FxOutstanding = i.FxTotal - fxPaid.GetValueOrDefault(i.Id);
            i.Outstanding = open.GetValueOrDefault(i.Id);
            i.Status = i.Outstanding <= 0 ? "Đã thanh toán" : i.DueDate < now ? "Quá hạn"
                : i.Outstanding < i.Total ? "Trả một phần" : "Chưa thanh toán";
        }
        return list;
    }

    public Invoice GetInvoice(long id)
    {
        var i = C.QuerySingle<Invoice>("SELECT i.*, p.name partner_name FROM invoice i JOIN partner p ON p.id=i.partner_id WHERE i.id=@id", new { id });
        i.Lines = C.Query<InvoiceLine>("SELECT * FROM invoice_line WHERE invoice_id=@id ORDER BY id", new { id }).AsList();
        i.DepositIds = C.Query<long>("SELECT id FROM cash WHERE invoice_id=@id AND prepaid=1", new { id }).AsList();
        return i;
    }

    public void SaveInvoice(Invoice i)
    {
        bool sale = i.Kind == Invoice.Sale;
        i.Number = i.Number.Trim();
        if (i.PartnerId == 0) throw new UserError(sale ? "Vui lòng chọn khách hàng." : "Vui lòng chọn nhà cung cấp.");
        if (i.Lines.Count == 0) throw new UserError("Hóa đơn cần ít nhất một dòng hàng hóa, dịch vụ.");
        if (i.DueDate < i.Date) throw new UserError("Hạn thanh toán không được trước ngày hóa đơn.");
        if (!Fx.Currencies.Contains(i.Currency)) throw new UserError($"Loại tiền {i.Currency} chưa được hỗ trợ.");
        var deposits = new List<CashVoucher>();
        if (i.IsForeign)
        {
            if (i.Rate <= 0) throw new UserError($"Vui lòng nhập tỷ giá {i.Currency}.");
            foreach (var l in i.Lines) Fx.ComputeFromAmount(l, i.Rate);
            i.FxTotal = i.Lines.Sum(l => l.FxAmount + l.FxVat);
            if (i.FxTotal <= 0) throw new UserError("Tổng tiền hóa đơn phải lớn hơn 0.");
            if (i.DepositIds.Count > 0) deposits = new ForeignBooks(this).Deposits(i.Kind, i.PartnerId, i.Currency, i.Date, i.Id).Where(d => i.DepositIds.Contains(d.Id)).ToList();
            if (deposits.Count != i.DepositIds.Count) throw new UserError("Tiền cọc đã chọn không khớp khách hàng, loại tiền hoặc ngày hóa đơn. Vui lòng chọn lại.");
            long dep = deposits.Sum(d => d.FxAmount);
            if (dep > i.FxTotal) throw new UserError($"Tiền cọc {Fx.Text(dep, i.Currency)} lớn hơn hóa đơn {Fx.Text(i.FxTotal, i.Currency)}. Hãy tách phiếu cọc thành hai phiếu.");
            // The part covered by deposits is recorded at the rate of the day each deposit came in, the rest at the invoice rate.
            long total = deposits.Sum(d => d.Amount) + Fx.ToVnd(i.FxTotal - dep, i.Rate), done = 0;
            foreach (var l in i.Lines)
            {
                l.Amount = Fx.Share(total, done + l.FxAmount, done, i.FxTotal); done += l.FxAmount;
                l.VatAmount = Fx.Share(total, done + l.FxVat, done, i.FxTotal); done += l.FxVat;
            }
        }
        else
        {
            (i.Rate, i.FxTotal) = (1, 0); i.DepositIds = [];
            foreach (var l in i.Lines) l.FxAmount = l.FxVat = 0;
        }
        int n = 0; var products = Products().ToDictionary(p => p.Id);
        foreach (var l in i.Lines)
        {
            n++;
            if (string.IsNullOrWhiteSpace(l.Description)) throw new UserError($"Dòng {n}: chưa nhập tên hàng hóa, dịch vụ.");
            if (l.VatRate is not (-1 or 0 or 5 or 8 or 10)) throw new UserError($"Dòng {n}: thuế suất {l.VatRate}% không hợp lệ.");
            if (l.VatRate <= 0 && l.VatAmount != 0) throw new UserError($"Dòng {n}: thuế suất 0% hoặc không chịu thuế thì tiền thuế phải bằng 0.");
            if (l.ProductId is { } pid && products.TryGetValue(pid, out var p) && p.Stocked)
            {
                if (l.WarehouseId == null) throw new UserError($"Dòng {n}: chọn kho cho {p.Name}.");
                l.BaseQty = Units.ToStock(p, l.Unit, l.Qty);
                if (l.BaseQty == 0) throw new UserError($"Dòng {n}: chưa nhập số lượng.");
                if (!sale) l.Account = p.StockAccount; // stock value and ledger must move together
            }
            else (l.WarehouseId, l.BaseQty) = (null, 0);
            Posting(l.Account, $"dòng {n}");
        }
        i.Subtotal = i.Lines.Sum(l => l.Amount);
        i.Vat = i.Lines.Sum(l => l.VatAmount);
        i.Total = i.Subtotal + i.Vat;
        if (i.Total <= 0 || i.Vat < 0) throw new UserError("Tổng tiền hóa đơn phải lớn hơn 0.");

        (i.Id, i.JournalId, i.Number) = InTx(tx =>
        {
            var old = i.Id == 0 ? null : C.QuerySingle<Invoice>("SELECT * FROM invoice WHERE id=@Id", i, tx);
            CheckOpen(i.Date, tx); if (old != null) CheckOpen(old.Date, tx);
            if (old != null)
            {
                long paid = C.ExecuteScalar<long>("SELECT COALESCE(SUM(amount),0) FROM cash WHERE invoice_id=@Id", i, tx);
                if (paid > 0 && old.Currency != i.Currency) throw new UserError("Hóa đơn đã có phiếu thu/chi nên không thể đổi loại tiền.");
                long paidFx = C.ExecuteScalar<long>("SELECT COALESCE(SUM(fx_amount),0) FROM cash WHERE invoice_id=@Id AND prepaid=0", i, tx) + deposits.Sum(d => d.FxAmount);
                if (i.IsForeign && paidFx > i.FxTotal) throw new UserError($"Hóa đơn đã thanh toán {Fx.Text(paidFx, i.Currency)}, tổng tiền mới không được nhỏ hơn số này.");
                if (i.IsForeign) paid = Math.Min(paid, i.Total); // checked in the invoice currency above
                if (paid > 0 && old.PartnerId != i.PartnerId) throw new UserError("Hóa đơn đã có phiếu thu/chi nên không thể đổi khách hàng/nhà cung cấp.");
                if (paid > i.Total) throw new UserError($"Hóa đơn đã thanh toán {paid:#,##0} đ, tổng tiền mới không được nhỏ hơn số này.");
            }
            var j = new Journal
            {
                Id = old?.JournalId ?? 0, Number = i.Number != "" ? i.Number : NextNumber(sale ? "BH" : "MH", tx), Date = i.Date,
                Source = sale ? "SALE" : "PURCHASE",
                Description = i.Note != "" ? i.Note : (sale ? "Bán hàng cho " : "Mua hàng của ") + C.ExecuteScalar<string>("SELECT name FROM partner WHERE id=@PartnerId", i, tx),
            };
            // Signed amounts: positive is debit.
            var post = new List<(string acc, long? partner, long amount)> { (sale ? "131" : "331", i.PartnerId, sale ? i.Total : -i.Total) };
            bool deduct = sale || i.VatDeductible;
            foreach (var g in i.Lines.GroupBy(l => l.Account))
                post.Add((g.Key, null, (sale ? -1 : 1) * g.Sum(l => l.Amount + (deduct ? 0 : l.VatAmount))));
            if (deduct && i.Vat != 0)
            {
                // VAT on fixed assets has its own account.
                long fixedAsset = sale ? 0 : i.Lines.Where(l => l.Account.StartsWith("211")).Sum(l => l.VatAmount);
                post.Add((sale ? "33311" : "1331", null, sale ? -i.Vat : i.Vat - fixedAsset));
                if (fixedAsset != 0) post.Add(("1332", null, fixedAsset));
            }
            j.Lines = post.Where(p => p.amount != 0).Select(p => new JournalLine
            {
                Account = p.acc, PartnerId = p.partner, Debit = Math.Max(p.amount, 0), Credit = Math.Max(-p.amount, 0),
                Currency = i.IsForeign && p.partner != null ? i.Currency : "", Fx = p.partner != null ? Math.Sign(p.amount) * i.FxTotal : 0,
            }).ToList();
            long jid = WriteJournal(j, tx);

            var row = new { i.Id, i.Kind, j.Number, i.EInvoiceNo, i.Date, i.DueDate, i.PartnerId, i.Note, i.VatDeductible, i.Subtotal, i.Vat, i.Total, JournalId = jid, i.Currency, i.Rate, i.FxTotal, i.ContractNo, i.Incoterm, i.PortLoading, i.PortDischarge, i.PaymentTerms, i.Vessel };
            long id = i.Id;
            if (id == 0)
                id = C.ExecuteScalar<long>("""
                    INSERT INTO invoice(kind,number,e_invoice_no,date,due_date,partner_id,note,vat_deductible,subtotal,vat,total,journal_id,
                    currency,rate,fx_total,contract_no,incoterm,port_loading,port_discharge,payment_terms,vessel)
                    VALUES(@Kind,@Number,@EInvoiceNo,@Date,@DueDate,@PartnerId,@Note,@VatDeductible,@Subtotal,@Vat,@Total,@JournalId,
                    @Currency,@Rate,@FxTotal,@ContractNo,@Incoterm,@PortLoading,@PortDischarge,@PaymentTerms,@Vessel) RETURNING id
                    """, row, tx);
            else
                C.Execute("""
                    UPDATE invoice SET number=@Number,e_invoice_no=@EInvoiceNo,date=@Date,due_date=@DueDate,partner_id=@PartnerId,note=@Note,
                    vat_deductible=@VatDeductible,subtotal=@Subtotal,vat=@Vat,total=@Total,
                    currency=@Currency,rate=@Rate,fx_total=@FxTotal,contract_no=@ContractNo,incoterm=@Incoterm,port_loading=@PortLoading,port_discharge=@PortDischarge,
                    payment_terms=@PaymentTerms,vessel=@Vessel WHERE id=@Id; DELETE FROM invoice_line WHERE invoice_id=@Id;
                    """, row, tx);
            foreach (var l in i.Lines)
                C.Execute("""
                    INSERT INTO invoice_line(invoice_id,product_id,description,unit,qty,price,vat_rate,amount,vat_amount,account,warehouse_id,base_qty,fx_amount,fx_vat)
                    VALUES(@id,@ProductId,@Description,@Unit,@Qty,@Price,@VatRate,@Amount,@VatAmount,@Account,@WarehouseId,@BaseQty,@FxAmount,@FxVat)
                    """, new { id, l.ProductId, l.Description, l.Unit, l.Qty, l.Price, l.VatRate, l.Amount, l.VatAmount, l.Account, l.WarehouseId, l.BaseQty, l.FxAmount, l.FxVat }, tx);
            if (i.IsForeign || old?.IsForeign == true)
            {
                C.Execute("UPDATE cash SET invoice_id=NULL,prepaid=0 WHERE invoice_id=@id AND prepaid=1", new { id }, tx);
                C.Execute("UPDATE cash SET invoice_id=@id,prepaid=1 WHERE id=@d", deposits.Select(d => new { id, d = d.Id }), tx);
                if (C.ExecuteScalar<string>("SELECT MIN(date) FROM cash WHERE invoice_id=@id AND prepaid=0", new { id }, tx) is { } first)
                    new ForeignBooks(this).Reflow(DateTime.ParseExact(first, "yyyy-MM-dd", null), tx); // the rate at which payments clear may have changed
            }
            return (id, jid, j.Number);
        });
    }

    public void DeleteInvoice(long id) => InTx(tx =>
    {
        var i = C.QuerySingle<Invoice>("SELECT * FROM invoice WHERE id=@id", new { id }, tx);
        CheckOpen(i.Date, tx);
        if (C.QueryFirstOrDefault<string>("SELECT number FROM cash WHERE invoice_id=@id AND prepaid=0", new { id }, tx) is { } v)
            throw new UserError($"Hóa đơn này đã có phiếu thu/chi {v}. Vui lòng xóa phiếu đó trước.");
        C.Execute("UPDATE cash SET invoice_id=NULL,prepaid=0 WHERE invoice_id=@id", new { id }, tx); // deposits become available again
        C.Execute("DELETE FROM invoice WHERE id=@Id; DELETE FROM journal WHERE id=@JournalId;", i, tx);
        return 0;
    });

    // ---------- Cash and bank ----------

    public List<CashVoucher> CashVouchers(DateTime from, DateTime to) => C.Query<CashVoucher>("""
        SELECT c.*, COALESCE(p.name,'') partner_name FROM cash c LEFT JOIN partner p ON p.id=c.partner_id
        WHERE c.date BETWEEN @from AND @to ORDER BY c.date DESC, c.id DESC
        """, new { from, to }).AsList();

    public void SaveCash(CashVoucher v)
    {
        bool receipt = v.Kind == CashVoucher.Receipt;
        if (!Fx.Currencies.Contains(v.Currency)) throw new UserError($"Loại tiền {v.Currency} chưa được hỗ trợ.");
        if (v.IsForeign)
        {
            if (v.Rate <= 0) throw new UserError($"Vui lòng nhập tỷ giá {v.Currency}.");
            if (v.FxAmount <= 0) throw new UserError("Số tiền phải lớn hơn 0.");
            v.Amount = Fx.ToVnd(v.FxAmount, v.Rate);
        }
        else
        {
            (v.Rate, v.FxAmount) = (1, 0);
            if (Fx.ForeignAccount(v.MoneyAccount) || Fx.ForeignAccount(v.ContraAccount)) throw new UserError("Tài khoản ngoại tệ (1112, 1122) cần chọn loại tiền, ví dụ USD.");
        }
        if (v.Amount <= 0) throw new UserError("Số tiền phải lớn hơn 0.");
        if (!v.MoneyAccount.StartsWith("11")) throw new UserError("Vui lòng chọn tài khoản tiền mặt hoặc ngân hàng.");
        Posting(v.MoneyAccount, "tài khoản tiền");
        Posting(v.ContraAccount, "tài khoản đối ứng");
        if (v.MoneyAccount == v.ContraAccount) throw new UserError("Tài khoản đối ứng phải khác tài khoản tiền.");
        if (NeedsPartner(v.ContraAccount) && v.PartnerId == null) throw new UserError("Vui lòng chọn khách hàng hoặc nhà cung cấp.");
        (v.Id, v.JournalId, v.Number) = InTx(tx =>
        {
            var old = v.Id == 0 ? null : C.QuerySingle<CashVoucher>("SELECT * FROM cash WHERE id=@Id", v, tx);
            CheckOpen(v.Date, tx); if (old != null) CheckOpen(old.Date, tx);
            if (old?.Prepaid == true) throw new UserError($"Phiếu này là tiền cọc của hóa đơn {C.ExecuteScalar<string>("SELECT number FROM invoice WHERE id=@InvoiceId", old, tx)}. Mở hóa đơn đó và bỏ chọn tiền cọc trước khi sửa.");
            if (v.InvoiceId != null)
            {
                var i = C.QuerySingle<Invoice>("SELECT * FROM invoice WHERE id=@InvoiceId", v, tx);
                if ((i.Kind == Invoice.Sale) != receipt || v.ContraAccount != (receipt ? "131" : "331") || i.PartnerId != v.PartnerId)
                    throw new UserError("Phiếu không khớp với hóa đơn đã chọn (sai đối tượng hoặc tài khoản đối ứng).");
                if (i.Currency != v.Currency) throw new UserError($"Hóa đơn {i.Number} lập bằng {i.Currency}, vui lòng chọn cùng loại tiền trên phiếu.");
                if (i.IsForeign)
                {
                    long leftFx = i.FxTotal - C.ExecuteScalar<long>("SELECT COALESCE(SUM(fx_amount),0) FROM cash WHERE invoice_id=@InvoiceId AND id<>@Id", v, tx);
                    if (v.FxAmount > leftFx) throw new UserError($"Hóa đơn {i.Number} chỉ còn {Fx.Text(leftFx, i.Currency)}. Phần trả dư xin lập phiếu riêng không gắn hóa đơn.");
                }
                long left = i.IsForeign ? long.MaxValue : i.Total - C.ExecuteScalar<long>("SELECT COALESCE(SUM(amount),0) FROM cash WHERE invoice_id=@InvoiceId AND id<>@Id", v, tx);
                if (v.Amount > left) throw new UserError($"Hóa đơn {i.Number} chỉ còn {left:#,##0} đ. Phần trả dư xin lập phiếu riêng không gắn hóa đơn.");
            }
            var j = new Journal
            {
                Id = old?.JournalId ?? 0, Number = v.Number != "" ? v.Number : NextNumber(receipt ? "PT" : "PC", tx),
                Date = v.Date, Source = "CASH", Description = v.Reason != "" ? v.Reason : receipt ? "Thu tiền" : "Chi tiền",
                Lines =
                [
                    new() { Account = v.MoneyAccount, Debit = receipt ? v.Amount : 0, Credit = receipt ? 0 : v.Amount },
                    new() { Account = v.ContraAccount, PartnerId = v.PartnerId, Debit = receipt ? 0 : v.Amount, Credit = receipt ? v.Amount : 0 },
                ],
            };
            if (receipt == false) j.Lines.Reverse(); // debit first
            long jid = WriteJournal(j, tx);
            var row = new { v.Id, v.Kind, j.Number, v.Date, v.MoneyAccount, v.ContraAccount, v.PartnerId, v.InvoiceId, v.Person, v.Reason, v.Amount, JournalId = jid, v.Currency, v.Rate, v.FxAmount };
            long id = v.Id;
            if (id == 0)
                id = C.ExecuteScalar<long>("""
                    INSERT INTO cash(kind,number,date,money_account,contra_account,partner_id,invoice_id,person,reason,amount,journal_id,currency,rate,fx_amount)
                    VALUES(@Kind,@Number,@Date,@MoneyAccount,@ContraAccount,@PartnerId,@InvoiceId,@Person,@Reason,@Amount,@JournalId,@Currency,@Rate,@FxAmount) RETURNING id
                    """, row, tx);
            else
                C.Execute("""
                    UPDATE cash SET number=@Number,date=@Date,money_account=@MoneyAccount,contra_account=@ContraAccount,partner_id=@PartnerId,
                    invoice_id=@InvoiceId,person=@Person,reason=@Reason,amount=@Amount,currency=@Currency,rate=@Rate,fx_amount=@FxAmount WHERE id=@Id
                    """, row, tx);
            if (v.IsForeign || old?.IsForeign == true) new ForeignBooks(this).Reflow(old != null && old.Date < v.Date ? old.Date : v.Date, tx);
            return (id, jid, j.Number);
        });
    }

    public void DeleteCash(long id) => InTx(tx =>
    {
        var v = C.QuerySingle<CashVoucher>("SELECT * FROM cash WHERE id=@id", new { id }, tx);
        CheckOpen(v.Date, tx);
        if (v.Prepaid) throw new UserError("Phiếu này là tiền cọc của một hóa đơn. Mở hóa đơn đó và bỏ chọn tiền cọc trước khi xóa.");
        C.Execute("DELETE FROM cash WHERE id=@Id; DELETE FROM journal WHERE id=@JournalId;", v, tx);
        if (v.IsForeign) new ForeignBooks(this).Reflow(v.Date, tx);
        return 0;
    });

    // ---------- Journal ----------

    public List<Journal> Journals(DateTime from, DateTime to) => C.Query<Journal>("""
        SELECT j.*, (SELECT SUM(debit) FROM journal_line WHERE journal_id=j.id) total FROM journal j
        WHERE j.date BETWEEN @from AND @to ORDER BY j.date DESC, j.id DESC
        """, new { from, to }).AsList();

    public Journal GetJournal(long id)
    {
        var j = C.QuerySingle<Journal>("SELECT * FROM journal WHERE id=@id", new { id });
        j.Lines = C.Query<JournalLine>("SELECT * FROM journal_line WHERE journal_id=@id ORDER BY id", new { id }).AsList();
        return j;
    }

    public Journal? OpeningBalance() =>
        C.QueryFirstOrDefault<long?>("SELECT id FROM journal WHERE source='OPEN'") is { } id ? GetJournal(id) : null;

    public void SaveJournal(Journal j)
    {
        if (j.Source is not ("MANUAL" or "OPEN" or "CLOSE")) throw new UserError("Bút toán tự động phải được sửa từ chứng từ gốc.");
        if (j.Source == "MANUAL" && string.IsNullOrWhiteSpace(j.Description)) throw new UserError("Vui lòng nhập diễn giải.");
        (j.Id, j.Number) = InTx(tx =>
        {
            CheckOpen(j.Date, tx); var from = j.Date; bool foreign = j.Lines.Any(l => l.Currency != "");
            if (j.Id != 0)
            {
                foreign |= C.ExecuteScalar<bool>("SELECT EXISTS(SELECT 1 FROM journal_line WHERE journal_id=@Id AND currency<>'')", j, tx);
                var was = C.ExecuteScalar<DateTime>("SELECT date FROM journal WHERE id=@Id", j, tx); if (was < from) from = was;
            }
            int k = 0;
            foreach (var l in j.Lines)
            {
                k++; l.Currency ??= ""; if (l.Currency == Fx.Vnd) l.Currency = "";
                if (l.Currency == "" && Fx.ForeignAccount(l.Account)) throw new UserError($"Dòng {k}: tài khoản {l.Account} cần chọn loại tiền và nhập số ngoại tệ.");
                if (l.Currency != "" && !Fx.ForeignAccount(l.Account) && !NeedsPartner(l.Account)) throw new UserError($"Dòng {k}: chỉ tài khoản 1112, 1122, 131, 331 mới ghi ngoại tệ.");
                if (l.Currency != "" && l.Fx == 0) throw new UserError($"Dòng {k}: chưa nhập số ngoại tệ.");
                l.Fx = l.Currency == "" ? 0 : l.Debit > 0 ? Math.Abs(l.Fx) : -Math.Abs(l.Fx);
            }
            if (j.Id != 0) CheckOpen(C.ExecuteScalar<DateTime>("SELECT date FROM journal WHERE id=@Id", j, tx), tx);
            var copy = new Journal
            {
                Id = j.Id, Date = j.Date, Description = j.Description, Source = j.Source, Lines = j.Lines,
                Number = j.Number != "" ? j.Number : j.Source == "OPEN" ? "SDDK" : NextNumber("CT", tx),
            };
            long id = WriteJournal(copy, tx);
            if (foreign) new ForeignBooks(this).Reflow(from, tx);
            return (id, copy.Number);
        });
    }

    public void DeleteJournal(long id) => InTx(tx =>
    {
        var j = C.QuerySingle<Journal>("SELECT * FROM journal WHERE id=@id", new { id }, tx);
        if (j.Source is not ("MANUAL" or "OPEN" or "CLOSE" or "COGS" or "FXREV")) throw new UserError("Bút toán này sinh từ chứng từ khác. Vui lòng xóa chứng từ gốc.");
        CheckOpen(j.Date, tx);
        if (j.Source == "FXREV")
        {   // The entry and its reversal belong together.
            var day = DateTime.ParseExact(j.Number[^8..], "yyyyMMdd", null); CheckOpen(day, tx); new ForeignBooks(this).Remove(day, tx); return 0;
        }
        bool foreign = C.ExecuteScalar<bool>("SELECT EXISTS(SELECT 1 FROM journal_line WHERE journal_id=@id AND currency<>'')", new { id }, tx);
        C.Execute("DELETE FROM journal WHERE id=@id", new { id }, tx);
        if (foreign) new ForeignBooks(this).Reflow(j.Date, tx);
        return 0;
    });

    internal long WriteJournal(Journal j, IDbTransaction tx)
    {
        if (j.Lines.Count < 2) throw new UserError("Bút toán cần ít nhất hai dòng.");
        int n = 0;
        foreach (var l in j.Lines)
        {
            n++;
            Posting(l.Account, $"dòng {n}", tx);
            if (l.Debit < 0 || l.Credit < 0) throw new UserError($"Dòng {n}: số tiền không được âm.");
            if (l.Debit != 0 == (l.Credit != 0)) throw new UserError($"Dòng {n}: nhập số tiền ở cột Nợ hoặc cột Có (chỉ một cột).");
            if (NeedsPartner(l.Account) && l.PartnerId == null) throw new UserError($"Dòng {n}: tài khoản {l.Account} cần chọn đối tượng (khách hàng/nhà cung cấp).");
        }
        long dr = j.Lines.Sum(l => l.Debit), cr = j.Lines.Sum(l => l.Credit);
        if (dr != cr) throw new UserError($"Tổng Nợ ({dr:#,##0}) và tổng Có ({cr:#,##0}) chưa cân, lệch {Math.Abs(dr - cr):#,##0} đ.");
        if (C.ExecuteScalar<bool>("SELECT EXISTS(SELECT 1 FROM journal WHERE number=@Number AND id<>@Id)", j, tx))
            throw new UserError($"Số chứng từ {j.Number} đã được sử dụng.");
        long id = j.Id;
        if (id == 0)
            id = C.ExecuteScalar<long>("INSERT INTO journal(number,date,description,source) VALUES(@Number,@Date,@Description,@Source) RETURNING id", j, tx);
        else
            C.Execute("UPDATE journal SET number=@Number,date=@Date,description=@Description WHERE id=@Id; DELETE FROM journal_line WHERE journal_id=@Id;", j, tx);
        foreach (var l in j.Lines)
            C.Execute("INSERT INTO journal_line(journal_id,account,partner_id,debit,credit,note,currency,fx) VALUES(@id,@Account,@PartnerId,@Debit,@Credit,@Note,@Currency,@Fx)",
                new { id, l.Account, l.PartnerId, l.Debit, l.Credit, l.Note, Currency = l.Currency ?? "", l.Fx }, tx);
        return id;
    }

    public static bool NeedsPartner(string account) => account.StartsWith("131") || account.StartsWith("331");

    internal void Posting(string code, string where, IDbTransaction? tx = null)
    {
        if (string.IsNullOrWhiteSpace(code)) throw new UserError($"Chưa chọn tài khoản ({where}).");
        if (!C.ExecuteScalar<bool>("SELECT EXISTS(SELECT 1 FROM account WHERE code=@code)", new { code }, tx))
            throw new UserError($"Không có tài khoản {code} ({where}).");
        if (C.ExecuteScalar<bool>("SELECT EXISTS(SELECT 1 FROM account WHERE code LIKE @code || '_%')", new { code }, tx))
            throw new UserError($"Tài khoản {code} có tài khoản con, vui lòng chọn tài khoản chi tiết ({where}).");
    }

    /// <summary>Balance as debit minus credit for an account and its sub-accounts.</summary>
    public long Balance(string account, DateTime asOf) => C.ExecuteScalar<long>(
        "SELECT COALESCE(SUM(l.debit-l.credit),0) FROM journal_line l JOIN journal j ON j.id=l.journal_id WHERE l.account LIKE @account || '%' AND j.date<=@asOf",
        new { account, asOf });

    /// <summary>Moves the year's income and costs through 911 into 4212. Running it again replaces the earlier entry.</summary>
    public long CloseYear(int year) => InTx(tx =>
    {
        var date = new DateTime(year, 12, 31);
        CheckOpen(date, tx);
        C.Execute("DELETE FROM journal WHERE source='CLOSE' AND date=@date", new { date }, tx);
        var bal = C.Query<(string acc, long net)>($"""
            SELECT l.account, SUM(l.debit-l.credit) net FROM journal_line l JOIN journal j ON j.id=l.journal_id
            WHERE j.date BETWEEN @from AND @date AND substr(l.account,1,1) IN ('5','6','7','8') AND {NotClosing}
            GROUP BY l.account HAVING net <> 0 ORDER BY l.account
            """, new { from = new DateTime(year, 1, 1), date }, tx).AsList();
        if (bal.Count == 0) throw new UserError($"Năm {year} chưa có doanh thu, chi phí để kết chuyển.");
        long income = -bal.Where(b => b.net < 0).Sum(b => b.net), cost = bal.Where(b => b.net > 0).Sum(b => b.net), profit = income - cost;
        var j = new Journal { Number = $"KC{year}", Date = date, Source = "CLOSE", Description = $"Kết chuyển xác định kết quả kinh doanh năm {year}" };
        foreach (var b in bal.Where(b => b.net < 0)) j.Lines.Add(new() { Account = b.acc, Debit = -b.net });
        if (income > 0) j.Lines.Add(new() { Account = "911", Credit = income });
        if (cost > 0) j.Lines.Add(new() { Account = "911", Debit = cost });
        foreach (var b in bal.Where(b => b.net > 0)) j.Lines.Add(new() { Account = b.acc, Credit = b.net });
        if (profit != 0)
        {
            j.Lines.Add(new() { Account = "911", Debit = Math.Max(profit, 0), Credit = Math.Max(-profit, 0) });
            j.Lines.Add(new() { Account = "4212", Debit = Math.Max(-profit, 0), Credit = Math.Max(profit, 0) });
        }
        WriteJournal(j, tx);
        return profit;
    });

    /// <summary>SQL condition that leaves out entries passing through 911, whether made here or typed by hand.</summary>
    internal const string NotClosing = "NOT EXISTS(SELECT 1 FROM journal_line x WHERE x.journal_id=j.id AND x.account LIKE '911%')";

    // ---------- Receivables and payables ----------

    /// <summary>
    /// Matches payments to charges per partner: a payment tied to an invoice settles that invoice first,
    /// everything else settles the oldest due charge. Returns the open items and any unused advance.
    /// </summary>
    public (List<OpenItem> items, Dictionary<long, long> advances) OpenItems(string kind, DateTime asOf)
    {
        int sign = kind == Invoice.Sale ? 1 : -1;
        var rows = C.Query<(long partner, DateTime date, string number, long net, long? invoiceId, DateTime? due, long? pays, string? currency)>("""
            SELECT l.partner_id, j.date, j.number, l.debit-l.credit, i.id, i.due_date, c.invoice_id, c.currency
            FROM journal_line l JOIN journal j ON j.id=l.journal_id
            LEFT JOIN invoice i ON i.journal_id=j.id LEFT JOIN cash c ON c.journal_id=j.id
            WHERE l.account LIKE @acc || '%' AND l.partner_id IS NOT NULL AND j.source<>'FXREV' AND j.date<=@asOf ORDER BY j.date, j.id
            """, new { acc = kind == Invoice.Sale ? "131" : "331", asOf }).AsList();
        var items = rows.Where(r => r.net * sign > 0).Select(r => new OpenItem
        {
            PartnerId = r.partner, InvoiceId = r.invoiceId, Number = r.number, Date = r.date, Due = r.due ?? r.date,
            Amount = r.net * sign, Open = r.net * sign,
        }).OrderBy(i => i.Due).ThenBy(i => i.Date).ToList();
        var byInvoice = items.Where(i => i.InvoiceId != null).ToDictionary(i => i.InvoiceId!.Value);
        var pool = new Dictionary<long, long>(); var deposits = new Dictionary<long, long>();
        foreach (var r in rows.Where(r => r.net * sign < 0))
        {
            long pay = -r.net * sign;
            if (r.pays is { } id && byInvoice.TryGetValue(id, out var target))
            {
                long used = Math.Min(pay, target.Open);
                target.Open -= used; pay -= used;
            }
            // A foreign deposit belongs to a coming shipment; it must not pay off older invoices by itself.
            var to = Fx.Foreign(r.currency) ? deposits : pool;
            if (pay > 0) to[r.partner] = to.GetValueOrDefault(r.partner) + pay;
        }
        foreach (var i in items)
        {
            long used = Math.Min(pool.GetValueOrDefault(i.PartnerId), i.Open);
            if (used > 0) { i.Open -= used; pool[i.PartnerId] -= used; }
        }
        foreach (var (p, v) in deposits) pool[p] = pool.GetValueOrDefault(p) + v;
        return (items, pool.Where(p => p.Value > 0).ToDictionary());
    }

    // ---------- Payroll ----------

    static DateTime MonthEnd(string month) => DateTime.ParseExact(month + "-01", "yyyy-MM-dd", null).AddMonths(1).AddDays(-1);

    /// <summary>Loads the saved payroll for a month, or prepares a new one from the active employees.</summary>
    public Payroll GetPayroll(string month)
    {
        var p = C.QueryFirstOrDefault<Payroll>("SELECT * FROM payroll WHERE month=@month", new { month });
        if (p != null)
        {
            p.Lines = C.Query<PayrollLine>("SELECT * FROM payroll_line WHERE payroll_id=@Id ORDER BY code", p).AsList();
            return p;
        }
        p = new Payroll { Month = month };
        p.Lines = Employees().Where(e => e.Active).Select(e => FromEmployee(e, p.StandardDays)).ToList();
        Recompute(p);
        return p;
    }

    /// <summary>Brings salary details from the employee list into an unposted payroll, keeping typed days and bonuses.</summary>
    public void RefreshFromEmployees(Payroll p)
    {
        if (p.JournalId != null) throw new UserError("Bảng lương đã ghi sổ. Vui lòng bỏ ghi sổ trước khi cập nhật.");
        var typed = p.Lines.ToDictionary(l => l.EmployeeId);
        p.Lines = Employees().Where(e => e.Active).Select(e =>
        {
            var l = FromEmployee(e, p.StandardDays);
            if (typed.TryGetValue(e.Id, out var t)) (l.WorkDays, l.Bonus, l.OtherDeduction) = (t.WorkDays, t.Bonus, t.OtherDeduction);
            return l;
        }).ToList();
        Recompute(p);
    }

    static PayrollLine FromEmployee(Employee e, decimal days) => new()
    {
        EmployeeId = e.Id, Code = e.Code, Name = e.Name, Position = e.Position, BankAccount = e.BankAccount, TaxMode = e.TaxMode,
        CostAccount = e.CostAccount, Dependents = e.Dependents, BaseSalary = e.BaseSalary, InsuredSalary = e.InsuredSalary,
        WorkDays = days, TaxableAllowance = e.TaxableAllowance, ExemptAllowance = e.ExemptAllowance,
    };

    public PayrollParams ParamsFor(string month) =>
        PayrollParams().LastOrDefault(r => r.EffectiveFrom <= MonthEnd(month))
        ?? throw new UserError($"Chưa có tham số lương áp dụng cho tháng {month[5..]}/{month[..4]}. Vui lòng bổ sung trong Cài đặt.");

    public void Recompute(Payroll p)
    {
        var rules = ParamsFor(p.Month); var brackets = TaxBrackets(); int region = Company.WageRegion;
        foreach (var l in p.Lines) PayrollCalc.Compute(l, p.StandardDays, rules, brackets, region);
    }

    public void SavePayroll(Payroll p, bool post)
    {
        if (p.Lines.Count == 0) throw new UserError("Chưa có nhân viên nào trong bảng lương.");
        Recompute(p);
        foreach (var l in p.Lines)
        {
            if (l.WorkDays < 0 || l.Bonus < 0 || l.OtherDeduction < 0) throw new UserError($"{l.Name}: ngày công, thưởng và khấu trừ không được âm.");
            if (l.Net < 0) throw new UserError($"{l.Name}: các khoản khấu trừ lớn hơn thu nhập, thực lĩnh bị âm.");
        }
        (p.Id, p.JournalId) = InTx<(long, long?)>(tx =>
        {
            var date = MonthEnd(p.Month);
            if (C.ExecuteScalar<bool>("SELECT EXISTS(SELECT 1 FROM payroll WHERE month=@Month AND journal_id IS NOT NULL)", p, tx))
                throw new UserError("Bảng lương tháng này đã ghi sổ. Vui lòng bỏ ghi sổ trước khi sửa.");
            long? jid = null;
            if (post)
            {
                CheckOpen(date, tx);
                jid = WriteJournal(PayrollJournal(p, date), tx);
            }
            C.Execute("DELETE FROM payroll WHERE month=@Month", p, tx);
            long id = C.ExecuteScalar<long>("INSERT INTO payroll(month,standard_days,journal_id) VALUES(@Month,@StandardDays,@jid) RETURNING id",
                new { p.Month, p.StandardDays, jid }, tx);
            foreach (var l in p.Lines)
            {
                var a = new DynamicParameters(l); a.Add("pid", id);
                C.Execute("""
                    INSERT INTO payroll_line(payroll_id,employee_id,code,name,position,bank_account,tax_mode,cost_account,dependents,base_salary,
                    insured_salary,work_days,taxable_allowance,exempt_allowance,bonus,other_deduction,gross,emp_bhxh,emp_bhyt,emp_bhtn,taxable_income,
                    pit,net,er_bhxh,er_bhyt,er_bhtn,er_kpcd) VALUES(@pid,@EmployeeId,@Code,@Name,@Position,@BankAccount,@TaxMode,@CostAccount,@Dependents,@BaseSalary,
                    @InsuredSalary,@WorkDays,@TaxableAllowance,@ExemptAllowance,@Bonus,@OtherDeduction,@Gross,@EmpBhxh,@EmpBhyt,@EmpBhtn,@TaxableIncome,
                    @Pit,@Net,@ErBhxh,@ErBhyt,@ErBhtn,@ErKpcd)
                    """, a, tx);
            }
            return (id, jid);
        });
    }

    static Journal PayrollJournal(Payroll p, DateTime date)
    {
        var j = new Journal { Number = "BL" + p.Month.Replace("-", ""), Date = date, Source = "PAYROLL", Description = $"Lương và bảo hiểm tháng {date:MM/yyyy}" };
        void Add(string acc, long dr, long cr, string note) { if (dr != 0 || cr != 0) j.Lines.Add(new() { Account = acc, Debit = dr, Credit = cr, Note = note }); }
        foreach (var g in p.Lines.GroupBy(l => l.CostAccount).OrderBy(g => g.Key))
        {
            Add(g.Key, g.Sum(l => l.Gross), 0, "Lương phải trả");
            Add(g.Key, g.Sum(l => l.ErInsurance), 0, "Bảo hiểm, KPCĐ doanh nghiệp chịu");
        }
        long other = p.Lines.Sum(l => l.OtherDeduction);
        Add("334", 0, p.Lines.Sum(l => l.Gross), "Lương phải trả");
        Add("334", p.Lines.Sum(l => l.EmpInsurance + l.Pit) + other, 0, "Các khoản trừ vào lương");
        Add("3383", 0, p.Lines.Sum(l => l.EmpBhxh + l.ErBhxh), "BHXH");
        Add("3384", 0, p.Lines.Sum(l => l.EmpBhyt + l.ErBhyt), "BHYT");
        Add("3385", 0, p.Lines.Sum(l => l.EmpBhtn + l.ErBhtn), "BHTN");
        Add("3382", 0, p.Lines.Sum(l => l.ErKpcd), "Kinh phí công đoàn");
        Add("3335", 0, p.Lines.Sum(l => l.Pit), "Thuế TNCN");
        Add("1388", 0, other, "Khấu trừ khác");
        return j;
    }

    public void UnpostPayroll(string month) => InTx(tx =>
    {
        CheckOpen(MonthEnd(month), tx);
        var jid = C.ExecuteScalar<long?>("SELECT journal_id FROM payroll WHERE month=@month", new { month }, tx);
        C.Execute("UPDATE payroll SET journal_id=NULL WHERE month=@month; DELETE FROM journal WHERE id=@jid;", new { month, jid }, tx);
        return 0;
    });

    // ---------- Shared ----------

    internal void CheckOpen(DateTime date, IDbTransaction tx)
    {
        if (date.Year is < 2000 or > 2100) throw new UserError("Ngày chứng từ không hợp lệ.");
        var v = C.ExecuteScalar<string>("SELECT value FROM setting WHERE key='LockDate'", transaction: tx);
        if (!string.IsNullOrEmpty(v) && DateTime.ParseExact(v, "yyyy-MM-dd", null) is var locked && date <= locked)
            throw new UserError($"Sổ đã khóa đến ngày {locked:dd/MM/yyyy}. Muốn sửa, hãy mở khóa trong Cài đặt.");
    }

    internal T InTx<T>(Func<IDbTransaction, T> work)
    {
        using var tx = Db.Conn.BeginTransaction();
        var r = work(tx);
        tx.Commit();
        return r;
    }
}

public record JournalTemplate(string Name, string Description, string[] Debit, string[] Credit)
{
    /// <summary>Common month-end entries, offered as ready-made accounts.</summary>
    public static readonly JournalTemplate[] All =
    [
        new("Giá vốn (hàng không theo dõi kho)", "Giá vốn hàng bán trong kỳ", ["632"], ["156"]),
        new("Khấu hao tài sản cố định", "Trích khấu hao tài sản cố định", ["6422"], ["2141"]),
        new("Phân bổ chi phí trả trước", "Phân bổ chi phí trả trước", ["6422"], ["242"]),
        new("Khấu trừ thuế GTGT", "Khấu trừ thuế GTGT đầu vào với đầu ra", ["33311"], ["1331"]),
        new("Thuế TNDN phải nộp", "Chi phí thuế thu nhập doanh nghiệp", ["821"], ["3334"]),
        new("Chuyển lợi nhuận sang năm trước", "Kết chuyển lợi nhuận năm nay thành năm trước", ["4212"], ["4211"]),
    ];
}
