# Sổ Kế Toán

A Windows desktop accounting app for small Vietnamese businesses. It is offline, has no subscription, and is written entirely in Vietnamese for an accountant who knows Excel well but does not enjoy learning new software.

![Dashboard](docs/images/dashboard.png)

## What it does

- **Sales and purchase invoices** with VAT, payment tracking, overdue status and printable PDFs
- **Cash and bank vouchers** (phiếu thu, phiếu chi) with amounts spelled out in Vietnamese
- **Warehouse stock** across several warehouses, in kilograms, bags or tons, with loaded and received weight on transfers, stock counts, and monthly weighted-average cost posted automatically
- **Foreign currency**: invoices in USD, EUR and others, deposits, foreign bank accounts, automatic exchange gains and losses, year-end revaluation, and an English commercial invoice
- **Payroll** with social insurance, union fee and progressive personal income tax, plus payslips
- **Double-entry books** behind every document, on the Circular 133/2016 chart of accounts, with month-end templates and year-end closing
- **16 reports**, including income statement, balance sheet, trial balance, ledgers, receivables and payables by age, VAT and stock movement. Each exports to PDF and to Excel with live formulas
- **Automatic daily backup**, one-click restore, and period locking

## Designed for one kind of user

- Number cells accept formulas such as `=1500000*12` or `=SUM(100000;250000)`, and both `1.500.000` and `1,500,000`
- Blocks of cells paste straight in from Excel, and lists import and export as `.xlsx`
- Search ignores accents, so `hoa sen` finds `Công ty TNHH Hoa Sen`
- Large plain text, labelled buttons instead of icons, three text sizes, and error messages that say what to fix

![Invoice entry](docs/images/invoice.png)
![Warehouse stock](docs/images/stock.png)
![Trial balance](docs/images/trial-balance.png)
![Payroll](docs/images/payroll.png)

*Screenshots use the built-in fictional sample company.*

## Engineering notes

- **C# / .NET 10, WPF, SQLite.** `SoKeToan.Core` holds all rules and has no UI dependency; `SoKeToan.App` is the interface
- **The books cannot go out of balance.** Every change goes through one class, in one transaction, with a balanced journal entry or none
- **Rates are data, not code.** Minimum wage, reference salary, deductions and contribution rates carry an effective date and can be edited in the app, so a change in the law does not need a new version
- **Stock cannot drift from the documents.** Movements are a database view over invoices and stock slips, not a second copy, and tests check that stock value equals the ledger every month
- **Exchange differences are recomputed, not patched.** Correcting an old rate reposts every later voucher that depended on the moving average
- **Money is stored as whole đồng**, never floating point
- **Tests** cover hand-worked payroll and tax cases, randomized bookkeeping that must stay balanced in every report, Excel formulas recalculated and compared with the app, and window tests that type with real key events

## Install

Download `CaiDat-SoKeToan.exe` from [Releases](https://github.com/Jayson135724/SoKeToan/releases), double-click it and press the one button. It installs for the current user without administrator rights, adds a desktop icon and opens the app. Running a newer version the same way updates it and keeps the data. The file is not code-signed, so Windows may ask for confirmation the first time: choose **More info**, then **Run anyway**.

## Build it

Requires Windows 10 or 11 and the .NET 10 SDK.

```powershell
dotnet run --project src/SoKeToan.App -- --demo   # sample company, separate data
dotnet test tests/SoKeToan.Tests                  # all tests
./publish.ps1                                     # installer in dist/, no .NET needed on the target PC
```

## Limits

- Printed sales slips are internal documents. Legal e-invoices must still be issued through a licensed provider; the app records their number
- One exchange rate per document, typed by hand; a deposit is used whole on one invoice
- No packing list, certificate of origin or customs data
- Stock has no batches, milling or by-products; average cost is company-wide per product
- One company and one user at a time per computer
- Reports support management and checking. They are not the official tax-filing XML
- Rules were checked against secondary sources on 31 December 2026. An accountant should confirm them before filing

## Rules used

| Rule | Value in the app | Basis |
|---|---|---|
| VAT | 10%; the 8% rate triggers a warning after 31/12/2026 | Resolution 204/2025/QH15 |
| Personal income tax | 5, 10, 20, 30, 35%; deductions 15.5m and 6.2m đồng | Personal Income Tax Law 2025, Resolution 110/2025/UBTVQH15 |
| Reference salary | 2,340,000, then 2,530,000 from 01/07/2026 | Decree 161/2026/NĐ-CP |
| Regional minimum wage | Region I 5,310,000, then 5,700,000 from 01/01/2027 | Decrees 293/2025 and 399/2026/NĐ-CP |
| Exchange differences | Payments clear at the recorded rate, money leaves at the moving average, deposits keep their own rate and are not revalued | Circular 133/2016/TT-BTC, account 413 |
| Union fee | 2%, paid by the employer | Trade Union Law 2024 |

Third-party licences are listed in [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).
