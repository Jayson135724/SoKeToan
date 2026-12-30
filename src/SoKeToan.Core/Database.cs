using System.Data;
using System.Globalization;
using Dapper;
using Microsoft.Data.Sqlite;

namespace SoKeToan.Core;

/// <summary>Owns the SQLite file: schema, first-run data, backup and restore.</summary>
public sealed class Database : IDisposable
{
    const int Version = 3;
    public SqliteConnection Conn { get; }
    public string Path { get; }

    static Database()
    {
        SqlMapper.RemoveTypeMap(typeof(DateTime));
        SqlMapper.RemoveTypeMap(typeof(DateTime?));
        SqlMapper.RemoveTypeMap(typeof(decimal));
        SqlMapper.RemoveTypeMap(typeof(decimal?));
        SqlMapper.AddTypeHandler(new DateHandler());
        SqlMapper.AddTypeHandler(new DecimalHandler());
        DefaultTypeMap.MatchNamesWithUnderscores = true;
    }

    sealed class DateHandler : SqlMapper.TypeHandler<DateTime>
    {
        public override void SetValue(IDbDataParameter p, DateTime v) => p.Value = v.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        public override DateTime Parse(object v) => DateTime.ParseExact((string)v, "yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    sealed class DecimalHandler : SqlMapper.TypeHandler<decimal>
    {
        public override void SetValue(IDbDataParameter p, decimal v) => p.Value = v.ToString(CultureInfo.InvariantCulture);
        public override decimal Parse(object v) => Convert.ToDecimal(v, CultureInfo.InvariantCulture);
    }

    public Database(string path)
    {
        Path = path;
        var dir = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path))!;
        Directory.CreateDirectory(dir);
        Conn = Open(path, SqliteOpenMode.ReadWriteCreate);
        try
        {
            Conn.Execute("PRAGMA foreign_keys = ON; PRAGMA synchronous = FULL;");
            Migrate();
        }
        catch { Conn.Dispose(); throw; }
    }

    static SqliteConnection Open(string path, SqliteOpenMode mode)
    {
        var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = mode, Pooling = false }.ToString());
        c.Open();
        return c;
    }

    void Migrate()
    {
        long v = Conn.ExecuteScalar<long>("PRAGMA user_version");
        if (v > Version) throw new UserError("Dữ liệu này được tạo bởi phiên bản mới hơn. Vui lòng cập nhật phần mềm.");
        if (v == 0)
        {
            using var tx = Conn.BeginTransaction();
            Conn.Execute(Schema, transaction: tx);
            foreach (var line in Chart.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var p = line.Split('|');
                Conn.Execute("INSERT INTO account(code,name) VALUES(@c,@n)", new { c = p[0], n = p[1] }, tx);
            }
            Conn.Execute("PRAGMA user_version = 1", transaction: tx);
            tx.Commit();
        }
        // Real books: keep a copy from before a change of format.
        if (v > 0 && v < Version) BackupTo($"{Path}.truoc-nang-cap-v{Version}.skt");
        foreach (var (to, sql) in new[] { (2, StockSchema), (3, CurrencySchema) })
        {
            if (v >= to) continue;
            using var tx = Conn.BeginTransaction();
            Conn.Execute($"{sql}\nPRAGMA user_version = {to};", transaction: tx);
            tx.Commit();
        }
    }

    public void BackupTo(string file)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(file))!);
        // Write to a temporary name first, so a failed backup never replaces a good one.
        var tmp = file + ".tmp";
        File.Delete(tmp);
        using (var dst = Open(tmp, SqliteOpenMode.ReadWriteCreate)) Conn.BackupDatabase(dst);
        File.Move(tmp, file, true);
    }

    public void RestoreFrom(string file)
    {
        try
        {
            using var src = Open(file, SqliteOpenMode.ReadOnly);
            bool ok = src.ExecuteScalar<string>("PRAGMA integrity_check") == "ok"
                && src.ExecuteScalar<long>("SELECT count(*) FROM sqlite_master WHERE name IN ('journal','journal_line','invoice','setting')") == 4;
            if (!ok) throw new UserError("Tệp này không phải là bản sao lưu hợp lệ của Sổ Kế Toán.");
            if (src.ExecuteScalar<long>("PRAGMA user_version") > Version)
                throw new UserError("Bản sao lưu được tạo bởi phiên bản mới hơn. Vui lòng cập nhật phần mềm trước.");
            src.BackupDatabase(Conn);
        }
        catch (SqliteException)
        {
            throw new UserError("Không đọc được tệp này. Vui lòng chọn đúng tệp sao lưu (.skt).");
        }
        Migrate();
    }

    public void Dispose() => Conn.Dispose();

    const string CurrencySchema = """
        ALTER TABLE product ADD COLUMN name_en TEXT NOT NULL DEFAULT '';
        ALTER TABLE invoice ADD COLUMN currency TEXT NOT NULL DEFAULT 'VND';
        ALTER TABLE invoice ADD COLUMN rate TEXT NOT NULL DEFAULT '1';
        ALTER TABLE invoice ADD COLUMN fx_total INTEGER NOT NULL DEFAULT 0;
        ALTER TABLE invoice ADD COLUMN contract_no TEXT NOT NULL DEFAULT '';
        ALTER TABLE invoice ADD COLUMN incoterm TEXT NOT NULL DEFAULT '';
        ALTER TABLE invoice ADD COLUMN port_loading TEXT NOT NULL DEFAULT '';
        ALTER TABLE invoice ADD COLUMN port_discharge TEXT NOT NULL DEFAULT '';
        ALTER TABLE invoice ADD COLUMN payment_terms TEXT NOT NULL DEFAULT '';
        ALTER TABLE invoice ADD COLUMN vessel TEXT NOT NULL DEFAULT '';
        ALTER TABLE invoice_line ADD COLUMN fx_amount INTEGER NOT NULL DEFAULT 0;
        ALTER TABLE invoice_line ADD COLUMN fx_vat INTEGER NOT NULL DEFAULT 0;
        ALTER TABLE cash ADD COLUMN currency TEXT NOT NULL DEFAULT 'VND';
        ALTER TABLE cash ADD COLUMN rate TEXT NOT NULL DEFAULT '1';
        ALTER TABLE cash ADD COLUMN fx_amount INTEGER NOT NULL DEFAULT 0;
        ALTER TABLE cash ADD COLUMN prepaid INTEGER NOT NULL DEFAULT 0;
        ALTER TABLE journal_line ADD COLUMN currency TEXT NOT NULL DEFAULT '';
        ALTER TABLE journal_line ADD COLUMN fx INTEGER NOT NULL DEFAULT 0;
        CREATE INDEX ix_cash_invoice ON cash(invoice_id);
        """;

    const string StockSchema = """
        CREATE TABLE warehouse(id INTEGER PRIMARY KEY, code TEXT NOT NULL UNIQUE COLLATE NOCASE, name TEXT NOT NULL,
            address TEXT NOT NULL DEFAULT '', keeper TEXT NOT NULL DEFAULT '');
        ALTER TABLE product ADD COLUMN stocked INTEGER NOT NULL DEFAULT 0;
        ALTER TABLE product ADD COLUMN conversions TEXT NOT NULL DEFAULT '';
        ALTER TABLE product ADD COLUMN stock_account TEXT NOT NULL DEFAULT '156';
        ALTER TABLE invoice_line ADD COLUMN warehouse_id INTEGER REFERENCES warehouse(id);
        ALTER TABLE invoice_line ADD COLUMN base_qty INTEGER NOT NULL DEFAULT 0;
        CREATE TABLE stock_doc(id INTEGER PRIMARY KEY, kind TEXT NOT NULL CHECK(kind IN ('CK','KK','TD')), number TEXT NOT NULL UNIQUE, date TEXT NOT NULL,
            warehouse_id INTEGER NOT NULL REFERENCES warehouse(id), to_warehouse_id INTEGER REFERENCES warehouse(id),
            account TEXT NOT NULL REFERENCES account(code), note TEXT NOT NULL DEFAULT '', CHECK((kind='CK') = (to_warehouse_id IS NOT NULL)));
        CREATE TABLE stock_line(id INTEGER PRIMARY KEY, doc_id INTEGER NOT NULL REFERENCES stock_doc(id) ON DELETE CASCADE, product_id INTEGER NOT NULL REFERENCES product(id),
            unit TEXT NOT NULL, qty TEXT NOT NULL, received TEXT NOT NULL DEFAULT '0', value INTEGER NOT NULL DEFAULT 0, note TEXT NOT NULL DEFAULT '',
            base_qty INTEGER NOT NULL, base_received INTEGER NOT NULL DEFAULT 0);
        CREATE INDEX ix_sl_doc ON stock_line(doc_id);
        CREATE INDEX ix_sl_product ON stock_line(product_id);
        CREATE INDEX ix_il_product ON invoice_line(product_id);
        -- Every quantity change in one place. Kinds: IN brings its own cost, SALE and ADJ leave at average cost.
        CREATE VIEW stock_move AS
            SELECT 'I' source, i.id doc_id, i.number, i.date, CASE i.kind WHEN 'P' THEN 'IN' ELSE 'SALE' END kind, l.product_id, l.warehouse_id,
                CASE i.kind WHEN 'P' THEN l.base_qty ELSE -l.base_qty END qty,
                CASE i.kind WHEN 'P' THEN l.amount + CASE WHEN i.vat_deductible THEN 0 ELSE l.vat_amount END ELSE 0 END value, NULL account
            FROM invoice_line l JOIN invoice i ON i.id=l.invoice_id WHERE l.warehouse_id IS NOT NULL
            UNION ALL SELECT 'S', d.id, d.number, d.date, CASE d.kind WHEN 'TD' THEN 'IN' ELSE 'ADJ' END, l.product_id, d.warehouse_id,
                CASE d.kind WHEN 'CK' THEN -l.base_qty ELSE l.base_qty END, l.value, d.account
            FROM stock_line l JOIN stock_doc d ON d.id=l.doc_id
            UNION ALL SELECT 'S', d.id, d.number, d.date, 'ADJ', l.product_id, d.to_warehouse_id, l.base_received, 0, d.account
            FROM stock_line l JOIN stock_doc d ON d.id=l.doc_id WHERE d.kind='CK';

        """;

    const string Schema = """
        CREATE TABLE setting(key TEXT PRIMARY KEY, value TEXT NOT NULL);
        CREATE TABLE account(code TEXT PRIMARY KEY, name TEXT NOT NULL);
        CREATE TABLE partner(
            id INTEGER PRIMARY KEY, code TEXT NOT NULL UNIQUE COLLATE NOCASE, name TEXT NOT NULL,
            tax_code TEXT NOT NULL DEFAULT '', address TEXT NOT NULL DEFAULT '', phone TEXT NOT NULL DEFAULT '',
            email TEXT NOT NULL DEFAULT '', is_customer INTEGER NOT NULL, is_supplier INTEGER NOT NULL);
        CREATE TABLE product(
            id INTEGER PRIMARY KEY, code TEXT NOT NULL UNIQUE COLLATE NOCASE, name TEXT NOT NULL, unit TEXT NOT NULL DEFAULT '',
            sale_price TEXT NOT NULL DEFAULT '0', buy_price TEXT NOT NULL DEFAULT '0', vat_rate INTEGER NOT NULL DEFAULT 10,
            revenue_account TEXT NOT NULL DEFAULT '5111' REFERENCES account(code));
        CREATE TABLE journal(
            id INTEGER PRIMARY KEY, number TEXT NOT NULL UNIQUE, date TEXT NOT NULL,
            description TEXT NOT NULL DEFAULT '', source TEXT NOT NULL);
        CREATE INDEX ix_journal_date ON journal(date);
        CREATE TABLE journal_line(
            id INTEGER PRIMARY KEY, journal_id INTEGER NOT NULL REFERENCES journal(id) ON DELETE CASCADE,
            account TEXT NOT NULL REFERENCES account(code), partner_id INTEGER REFERENCES partner(id),
            debit INTEGER NOT NULL DEFAULT 0 CHECK(debit >= 0), credit INTEGER NOT NULL DEFAULT 0 CHECK(credit >= 0),
            note TEXT NOT NULL DEFAULT '', CHECK((debit = 0) <> (credit = 0)));
        CREATE INDEX ix_jl_journal ON journal_line(journal_id);
        CREATE INDEX ix_jl_account ON journal_line(account);
        CREATE TABLE invoice(
            id INTEGER PRIMARY KEY, kind TEXT NOT NULL CHECK(kind IN ('S','P')), number TEXT NOT NULL UNIQUE,
            e_invoice_no TEXT NOT NULL DEFAULT '', date TEXT NOT NULL, due_date TEXT NOT NULL,
            partner_id INTEGER NOT NULL REFERENCES partner(id), note TEXT NOT NULL DEFAULT '',
            vat_deductible INTEGER NOT NULL DEFAULT 1, subtotal INTEGER NOT NULL, vat INTEGER NOT NULL, total INTEGER NOT NULL,
            journal_id INTEGER NOT NULL UNIQUE REFERENCES journal(id));
        CREATE TABLE invoice_line(
            id INTEGER PRIMARY KEY, invoice_id INTEGER NOT NULL REFERENCES invoice(id) ON DELETE CASCADE,
            product_id INTEGER REFERENCES product(id), description TEXT NOT NULL, unit TEXT NOT NULL DEFAULT '',
            qty TEXT NOT NULL, price TEXT NOT NULL, vat_rate INTEGER NOT NULL, amount INTEGER NOT NULL,
            vat_amount INTEGER NOT NULL, account TEXT NOT NULL REFERENCES account(code));
        CREATE INDEX ix_il_invoice ON invoice_line(invoice_id);
        CREATE TABLE cash(
            id INTEGER PRIMARY KEY, kind TEXT NOT NULL CHECK(kind IN ('T','C')), number TEXT NOT NULL UNIQUE, date TEXT NOT NULL,
            money_account TEXT NOT NULL REFERENCES account(code), contra_account TEXT NOT NULL REFERENCES account(code),
            partner_id INTEGER REFERENCES partner(id), invoice_id INTEGER REFERENCES invoice(id),
            person TEXT NOT NULL DEFAULT '', reason TEXT NOT NULL DEFAULT '', amount INTEGER NOT NULL CHECK(amount > 0),
            journal_id INTEGER NOT NULL UNIQUE REFERENCES journal(id));
        CREATE TABLE employee(
            id INTEGER PRIMARY KEY, code TEXT NOT NULL UNIQUE COLLATE NOCASE, name TEXT NOT NULL, position TEXT NOT NULL DEFAULT '',
            tax_code TEXT NOT NULL DEFAULT '', bank_account TEXT NOT NULL DEFAULT '', base_salary INTEGER NOT NULL DEFAULT 0,
            insured_salary INTEGER NOT NULL DEFAULT 0, taxable_allowance INTEGER NOT NULL DEFAULT 0,
            exempt_allowance INTEGER NOT NULL DEFAULT 0, dependents INTEGER NOT NULL DEFAULT 0, tax_mode TEXT NOT NULL DEFAULT 'LT',
            cost_account TEXT NOT NULL DEFAULT '6422' REFERENCES account(code), active INTEGER NOT NULL DEFAULT 1);
        CREATE TABLE payroll(
            id INTEGER PRIMARY KEY, month TEXT NOT NULL UNIQUE, standard_days TEXT NOT NULL,
            journal_id INTEGER REFERENCES journal(id));
        CREATE TABLE payroll_line(
            id INTEGER PRIMARY KEY, payroll_id INTEGER NOT NULL REFERENCES payroll(id) ON DELETE CASCADE,
            employee_id INTEGER NOT NULL REFERENCES employee(id), code TEXT NOT NULL, name TEXT NOT NULL, position TEXT NOT NULL,
            bank_account TEXT NOT NULL, tax_mode TEXT NOT NULL, cost_account TEXT NOT NULL REFERENCES account(code),
            dependents INTEGER NOT NULL, base_salary INTEGER NOT NULL, insured_salary INTEGER NOT NULL, work_days TEXT NOT NULL,
            taxable_allowance INTEGER NOT NULL, exempt_allowance INTEGER NOT NULL, bonus INTEGER NOT NULL, other_deduction INTEGER NOT NULL,
            gross INTEGER NOT NULL, emp_bhxh INTEGER NOT NULL, emp_bhyt INTEGER NOT NULL, emp_bhtn INTEGER NOT NULL,
            taxable_income INTEGER NOT NULL, pit INTEGER NOT NULL, net INTEGER NOT NULL,
            er_bhxh INTEGER NOT NULL, er_bhyt INTEGER NOT NULL, er_bhtn INTEGER NOT NULL, er_kpcd INTEGER NOT NULL);
        CREATE TABLE payroll_params(
            effective_from TEXT PRIMARY KEY, reference_salary INTEGER NOT NULL,
            min_wage1 INTEGER NOT NULL, min_wage2 INTEGER NOT NULL, min_wage3 INTEGER NOT NULL, min_wage4 INTEGER NOT NULL,
            self_deduction INTEGER NOT NULL, dependent_deduction INTEGER NOT NULL,
            emp_bhxh TEXT NOT NULL, emp_bhyt TEXT NOT NULL, emp_bhtn TEXT NOT NULL,
            er_bhxh TEXT NOT NULL, er_bhyt TEXT NOT NULL, er_bhtn TEXT NOT NULL, er_kpcd TEXT NOT NULL);
        INSERT INTO payroll_params VALUES
            ('2026-01-01',2340000,5310000,4730000,4140000,3700000,15500000,6200000,'8','1.5','1','17.5','3','1','2'),
            ('2026-07-01',2530000,5310000,4730000,4140000,3700000,15500000,6200000,'8','1.5','1','17.5','3','1','2'),
            ('2027-01-01',2530000,5700000,5080000,4450000,4040000,15500000,6200000,'8','1.5','1','17.5','3','1','2');
        CREATE TABLE tax_bracket(up_to INTEGER PRIMARY KEY, rate TEXT NOT NULL);
        INSERT INTO tax_bracket VALUES (10000000,'5'),(30000000,'10'),(60000000,'20'),(100000000,'30'),(0,'35');
        """;

    // Chart of accounts for small and medium enterprises, Circular 133/2016/TT-BTC.
    const string Chart = """
        111|Tiền mặt
        1111|Tiền Việt Nam
        1112|Ngoại tệ
        112|Tiền gửi ngân hàng
        1121|Tiền gửi Việt Nam đồng
        1122|Tiền gửi ngoại tệ
        121|Chứng khoán kinh doanh
        128|Đầu tư nắm giữ đến ngày đáo hạn
        1281|Tiền gửi có kỳ hạn
        1288|Đầu tư khác nắm giữ đến ngày đáo hạn
        131|Phải thu của khách hàng
        133|Thuế GTGT được khấu trừ
        1331|Thuế GTGT được khấu trừ của hàng hóa, dịch vụ
        1332|Thuế GTGT được khấu trừ của tài sản cố định
        136|Phải thu nội bộ
        1361|Vốn kinh doanh ở đơn vị trực thuộc
        1368|Phải thu nội bộ khác
        138|Phải thu khác
        1381|Tài sản thiếu chờ xử lý
        1386|Cầm cố, thế chấp, ký quỹ, ký cược
        1388|Phải thu khác
        141|Tạm ứng
        151|Hàng mua đang đi đường
        152|Nguyên liệu, vật liệu
        153|Công cụ, dụng cụ
        154|Chi phí sản xuất, kinh doanh dở dang
        155|Thành phẩm
        156|Hàng hóa
        157|Hàng gửi đi bán
        211|Tài sản cố định
        2111|Tài sản cố định hữu hình
        2112|Tài sản cố định thuê tài chính
        2113|Tài sản cố định vô hình
        214|Hao mòn tài sản cố định
        2141|Hao mòn tài sản cố định hữu hình
        2142|Hao mòn tài sản cố định thuê tài chính
        2143|Hao mòn tài sản cố định vô hình
        2147|Hao mòn bất động sản đầu tư
        217|Bất động sản đầu tư
        228|Đầu tư góp vốn vào đơn vị khác
        2281|Đầu tư vào công ty liên doanh, liên kết
        2288|Đầu tư khác
        229|Dự phòng tổn thất tài sản
        2291|Dự phòng giảm giá chứng khoán kinh doanh
        2292|Dự phòng tổn thất đầu tư vào đơn vị khác
        2293|Dự phòng phải thu khó đòi
        2294|Dự phòng giảm giá hàng tồn kho
        241|Xây dựng cơ bản dở dang
        2411|Mua sắm tài sản cố định
        2412|Xây dựng cơ bản
        2413|Sửa chữa lớn tài sản cố định
        242|Chi phí trả trước
        331|Phải trả cho người bán
        333|Thuế và các khoản phải nộp Nhà nước
        33311|Thuế GTGT đầu ra
        33312|Thuế GTGT hàng nhập khẩu
        3332|Thuế tiêu thụ đặc biệt
        3333|Thuế xuất, nhập khẩu
        3334|Thuế thu nhập doanh nghiệp
        3335|Thuế thu nhập cá nhân
        3336|Thuế tài nguyên
        3337|Thuế nhà đất, tiền thuê đất
        3338|Thuế bảo vệ môi trường và các loại thuế khác
        3339|Phí, lệ phí và các khoản phải nộp khác
        334|Phải trả người lao động
        335|Chi phí phải trả
        336|Phải trả nội bộ
        3361|Phải trả nội bộ về vốn kinh doanh
        3368|Phải trả nội bộ khác
        338|Phải trả, phải nộp khác
        3381|Tài sản thừa chờ giải quyết
        3382|Kinh phí công đoàn
        3383|Bảo hiểm xã hội
        3384|Bảo hiểm y tế
        3385|Bảo hiểm thất nghiệp
        3386|Nhận ký quỹ, ký cược
        3387|Doanh thu chưa thực hiện
        3388|Phải trả, phải nộp khác
        341|Vay và nợ thuê tài chính
        3411|Các khoản đi vay
        3412|Nợ thuê tài chính
        352|Dự phòng phải trả
        3521|Dự phòng bảo hành sản phẩm, hàng hóa
        3522|Dự phòng bảo hành công trình xây dựng
        3524|Dự phòng phải trả khác
        353|Quỹ khen thưởng, phúc lợi
        3531|Quỹ khen thưởng
        3532|Quỹ phúc lợi
        3533|Quỹ phúc lợi đã hình thành tài sản cố định
        3534|Quỹ thưởng ban quản lý điều hành công ty
        356|Quỹ phát triển khoa học và công nghệ
        3561|Quỹ phát triển khoa học và công nghệ
        3562|Quỹ phát triển KH&CN đã hình thành tài sản cố định
        411|Vốn đầu tư của chủ sở hữu
        4111|Vốn góp của chủ sở hữu
        4112|Thặng dư vốn cổ phần
        4118|Vốn khác
        413|Chênh lệch tỷ giá hối đoái
        418|Các quỹ thuộc vốn chủ sở hữu
        419|Cổ phiếu quỹ
        421|Lợi nhuận sau thuế chưa phân phối
        4211|Lợi nhuận sau thuế chưa phân phối năm trước
        4212|Lợi nhuận sau thuế chưa phân phối năm nay
        511|Doanh thu bán hàng và cung cấp dịch vụ
        5111|Doanh thu bán hàng hóa
        5112|Doanh thu bán thành phẩm
        5113|Doanh thu cung cấp dịch vụ
        5118|Doanh thu khác
        515|Doanh thu hoạt động tài chính
        611|Mua hàng
        631|Giá thành sản xuất
        632|Giá vốn hàng bán
        635|Chi phí tài chính
        642|Chi phí quản lý kinh doanh
        6421|Chi phí bán hàng
        6422|Chi phí quản lý doanh nghiệp
        711|Thu nhập khác
        811|Chi phí khác
        821|Chi phí thuế thu nhập doanh nghiệp
        911|Xác định kết quả kinh doanh
        """;
}
