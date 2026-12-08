namespace back.TaxCore;

public sealed class TaxCalculationContext
{
    public Guid CompanyId { get; set; }
    public Guid EstablishmentId { get; set; }
    public Guid ProductId { get; set; }
    public DateOnly OperationDate { get; set; }
    public string OriginState { get; set; } = "";
    public string DestinationState { get; set; } = "";
    public int DestinationCityCode { get; set; }
    public string Ncm { get; set; } = "";
    public string? Classification { get; set; }
    public string? Cfop { get; set; }
    public OperationKind Kind { get; set; }
    public FiscalDirection Direction { get; set; }
    public FiscalRegime Regime { get; set; }
    public FiscalTreatment? Treatment { get; set; }
    public TaxBaseComposition? BaseComposition { get; set; }
    public decimal OperationValue { get; set; }
    public bool? AccessoryObligationsMet { get; set; }
    public bool? IpiZfmException { get; set; }
    public bool? SelectiveApplicable { get; set; }
    public Dictionary<TaxCode, TaxParameter> Parameters { get; set; } = [];
}
