namespace back.TaxCore;

public sealed class TaxCalculationResult
{
    public static TaxCalculationResult Empty => new();

    public DateOnly OperationDate { get; init; }
    public IReadOnlyList<TaxLine> Lines { get; init; } = [];
    public IReadOnlyList<string> Warnings { get; init; } = [];
    public bool Complete { get; init; }
    public decimal CbsRate => Rate(TaxCode.Cbs);
    public decimal CbsValue => Value(TaxCode.Cbs);
    public decimal IbsRate => Rate(TaxCode.IbsState) + Rate(TaxCode.IbsCity);
    public decimal IbsValue => Value(TaxCode.IbsState) + Value(TaxCode.IbsCity);
    public decimal IsRate => Rate(TaxCode.Selective);
    public decimal IsValue => Value(TaxCode.Selective);
    public decimal TotalTaxes => Lines.Sum(line => line.Value);
    public decimal? TotalPayable => Complete && Lines.All(line => line.Payable.HasValue)
        ? Lines.Sum(line => line.Payable!.Value)
        : null;
    public decimal TaxCredits => 0m;

    private decimal Rate(TaxCode code) => Lines.Where(line => line.Code == code).Sum(line => line.Rate);
    private decimal Value(TaxCode code) => Lines.Where(line => line.Code == code).Sum(line => line.Value);
}
