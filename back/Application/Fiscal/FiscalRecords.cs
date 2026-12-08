using back.TaxCore;

namespace back.Application.Fiscal;

public sealed class FiscalSimulation
{
    public Guid Id { get; init; }
    public Guid CompanyId { get; init; }
    public DateTimeOffset RecordedAt { get; init; }
    public DateOnly OperationDate { get; init; }
    public FiscalDirection Direction { get; init; }
    public decimal Base { get; init; }
    public decimal? Payable { get; init; }
    public string Input { get; init; } = "";
    public string Result { get; init; } = "";
}

public enum CreditStatus { Pendente, Elegivel, Apropriado, Utilizado, Inelegivel }
public enum AuditStatus { Pendente, Resolvida }

public sealed class FiscalDocument
{
    public Guid Id { get; init; }
    public Guid CompanyId { get; init; }
    public string AccessKey { get; init; } = "";
    public string CompanyTaxId { get; init; } = "";
    public DateOnly IssuedOn { get; init; }
    public FiscalDirection Direction { get; init; }
    public decimal Total { get; init; }
    public DateTimeOffset ImportedAt { get; init; }
    public string Xml { get; init; } = "";
    public string Analysis { get; init; } = "";
}

public sealed class FiscalFinding
{
    public Guid Id { get; init; }
    public Guid DocumentId { get; init; }
    public Guid CompanyId { get; init; }
    public int Item { get; init; }
    public string Severity { get; init; } = "";
    public string Message { get; init; } = "";
    public AuditStatus Status { get; set; }
    public string? Resolution { get; set; }
    public DateTimeOffset? ResolvedAt { get; set; }
}

public sealed class FiscalCredit
{
    public Guid Id { get; init; }
    public Guid DocumentId { get; init; }
    public Guid CompanyId { get; init; }
    public TaxCode Tax { get; init; }
    public decimal Amount { get; init; }
    public CreditStatus Status { get; set; }
}

public sealed class FiscalCreditEvent
{
    public Guid Id { get; init; }
    public Guid CreditId { get; init; }
    public Guid CompanyId { get; init; }
    public CreditStatus Status { get; init; }
    public string Evidence { get; init; } = "";
    public DateTimeOffset RecordedAt { get; init; }
}

public sealed class FiscalCompany
{
    public Guid Id { get; init; }
    public string Name { get; init; } = "";
    public string TaxId { get; init; } = "";
}

public enum FiscalReferenceKind { Estabelecimento, GrupoEconomico, Cliente, Fornecedor, Unidade, Ncm, Cest, Cfop, Cst, Classificacao, Origem, Operacao }

public sealed class FiscalReference
{
    public Guid Id { get; init; }
    public Guid CompanyId { get; init; }
    public FiscalReferenceKind Kind { get; init; }
    public string Code { get; init; } = "";
    public string Description { get; init; } = "";
    public DateOnly StartsOn { get; init; }
    public DateOnly? EndsOn { get; init; }
    public string Authority { get; init; } = "";
}
