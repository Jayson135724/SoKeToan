namespace SoKeToan.Core;

public static class PayrollCalc
{
    public const int CapMultiple = 20;

    public static void Compute(PayrollLine l, decimal standardDays, PayrollParams p, IReadOnlyList<TaxBracket> brackets, int region)
    {
        if (standardDays <= 0) throw new UserError("Số ngày công chuẩn phải lớn hơn 0.");
        static long R(decimal v) => Formula.RoundMoney(v);

        l.Gross = R(l.BaseSalary * l.WorkDays / standardDays) + l.TaxableAllowance + l.ExemptAllowance + l.Bonus;

        // BHXH and BHYT are capped by the reference salary, BHTN by the regional minimum wage.
        long social = Math.Min(l.InsuredSalary, CapMultiple * p.ReferenceSalary);
        long unemployment = Math.Min(l.InsuredSalary, CapMultiple * p.MinWage(region));
        l.EmpBhxh = R(social * p.EmpBhxh / 100);
        l.EmpBhyt = R(social * p.EmpBhyt / 100);
        l.EmpBhtn = R(unemployment * p.EmpBhtn / 100);
        l.ErBhxh = R(social * p.ErBhxh / 100);
        l.ErBhyt = R(social * p.ErBhyt / 100);
        l.ErBhtn = R(unemployment * p.ErBhtn / 100);
        l.ErKpcd = R(social * p.ErKpcd / 100);

        long taxed = l.Gross - l.ExemptAllowance;
        (l.TaxableIncome, l.Pit) = l.TaxMode switch
        {
            "LT" => Progressive(taxed - l.EmpInsurance - p.SelfDeduction - l.Dependents * p.DependentDeduction, brackets),
            "10" => (Math.Max(0, taxed), R(Math.Max(0, taxed) * 0.10m)),
            _ => (0L, 0L),
        };
        l.Net = l.Gross - l.EmpInsurance - l.Pit - l.OtherDeduction;
    }

    static (long, long) Progressive(long income, IReadOnlyList<TaxBracket> brackets)
    {
        if (income <= 0) return (0, 0);
        decimal tax = 0, from = 0;
        foreach (var b in brackets.OrderBy(b => b.UpTo == 0 ? long.MaxValue : b.UpTo))
        {
            decimal to = b.UpTo == 0 ? income : Math.Min(income, b.UpTo);
            if (to > from) tax += (to - from) * b.Rate / 100;
            from = Math.Max(from, to);
        }
        return (income, Formula.RoundMoney(tax));
    }
}
