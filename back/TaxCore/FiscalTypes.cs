namespace back.TaxCore;

public enum TaxCode { Cbs, IbsState, IbsCity, Selective, Icms, Iss, Pis, Cofins, Ipi }
public enum FiscalRegime { Regular, SimplesComOpcaoRegular, SimplesNoDas, Mei, Especifico }
public enum FiscalDirection { Venda, Compra }
public enum FiscalTreatment { Padrao, Parametrizado }
public enum OperationKind { Mercadoria, Servico }

public sealed record TaxParameter(decimal Rate, decimal Reduction = 0, decimal? Base = null);
public sealed record TaxLine(TaxCode Code, decimal Base, decimal Rate, decimal Reduction,
    decimal Value, decimal? Payable, string Source, Guid? RuleId, bool Dispensed, bool FixedBase);
public sealed record TaxBaseComposition(decimal GrossAmount, decimal IbsAndCbs, decimal Ipi, decimal UnconditionalDiscount,
    decimal DocumentedReimbursements, decimal LegacyTaxes, decimal PublicLightingContribution);
public sealed record TransitionYear(int Year, decimal LegacyShare, decimal IbsTransitionShare, string Description);

public sealed class TaxRule
{
    public Guid Id { get; init; }
    public Guid CompanyId { get; init; }
    public TaxCode Code { get; init; }
    public DateOnly StartsOn { get; init; }
    public DateOnly EndsOn { get; init; }
    public string? DestinationState { get; init; }
    public int? DestinationCityCode { get; init; }
    public string? Ncm { get; init; }
    public string? Classification { get; init; }
    public string? Cfop { get; init; }
    public decimal Rate { get; init; }
    public decimal Reduction { get; init; }
    public string LegalBasis { get; init; } = "";
    public DateTimeOffset RecordedAt { get; init; }
}

public interface ITaxRuleSource
{
    Task<IReadOnlyList<TaxRule>> GetRulesAsync(Guid companyId, DateOnly startsOn, DateOnly endsOn, CancellationToken cancellationToken);
}

public sealed class FiscalInputException(string message) : ArgumentException(message);
