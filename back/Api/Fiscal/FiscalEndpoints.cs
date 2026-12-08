using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml;
using back.Application.Fiscal;
using back.Infrastructure.Persistence;
using back.TaxCore;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace back.Api.Fiscal;

public static class FiscalEndpoints
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public static IEndpointRouteBuilder MapFiscalEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/fiscal/companies", async (UniFlowDbContext db, CancellationToken ct) =>
            await db.FiscalCompanies.AsNoTracking().OrderBy(row => row.Name).ToListAsync(ct)).WithTags("Fiscal");
        endpoints.MapPost("/api/fiscal/companies", RegisterCompany).WithTags("Fiscal");
        var group = endpoints.MapGroup("/api/fiscal/companies/{companyId:guid}").WithTags("Fiscal");
        group.AddEndpointFilter(async (context, next) =>
        {
            if (context.HttpContext.Request.RouteValues["companyId"]?.ToString() == Guid.Empty.ToString())
                return Results.BadRequest(new { error = "Informe a empresa." });
            try
            {
                return await next(context);
            }
            catch (FiscalInputException ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }
            catch (XmlException)
            {
                return Results.BadRequest(new { error = "XML inválido." });
            }
            catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                return Results.Conflict(new { error = "O registro já existe." });
            }
        });

        group.MapGet("/references", async (Guid companyId, UniFlowDbContext db, CancellationToken ct) =>
            await db.FiscalReferences.AsNoTracking().Where(row => row.CompanyId == companyId)
                .OrderBy(row => row.Kind).ThenBy(row => row.Code).ThenByDescending(row => row.StartsOn).ToListAsync(ct));
        group.MapPost("/references", AddReference);
        group.MapGet("/rules", async (Guid companyId, UniFlowDbContext db, CancellationToken ct) =>
            await db.TaxRules.AsNoTracking().Where(rule => rule.CompanyId == companyId)
                .OrderByDescending(rule => rule.RecordedAt).ToListAsync(ct));
        group.MapPost("/rules", AddRule);
        group.MapPost("/simulations", Simulate);
        group.MapGet("/simulations", async (Guid companyId, UniFlowDbContext db, CancellationToken ct) =>
            await db.FiscalSimulations.AsNoTracking().Where(row => row.CompanyId == companyId)
                .OrderByDescending(row => row.RecordedAt).Take(100)
                .Select(row => new { row.Id, row.RecordedAt, row.OperationDate, row.Direction, row.Base, row.Payable }).ToListAsync(ct));
        group.MapGet("/simulations/{id:guid}", async (Guid companyId, Guid id, UniFlowDbContext db, CancellationToken ct) =>
        {
            var row = await db.FiscalSimulations.AsNoTracking().SingleOrDefaultAsync(x => x.CompanyId == companyId && x.Id == id, ct);
            return row is null ? Results.NotFound() : Results.Ok(new { row.Id, row.RecordedAt,
                Input = JsonSerializer.Deserialize<JsonElement>(row.Input), Result = JsonSerializer.Deserialize<JsonElement>(row.Result) });
        });
        group.MapPost("/projection", Project);
        group.MapGet("/calendar", async (Guid companyId, UniFlowDbContext db, CancellationToken ct) =>
        {
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            var cutoff = today.AddDays(90);
            var expiring = await db.TaxRules.AsNoTracking().Where(rule => rule.CompanyId == companyId &&
                rule.EndsOn >= today && rule.EndsOn <= cutoff).OrderBy(rule => rule.EndsOn).ToListAsync(ct);
            return Results.Ok(new { Source = ReformCalendar.CalendarSource, Law = ReformCalendar.Law,
                Years = Enumerable.Range(2026, 8).Select(ReformCalendar.For), Expiring = expiring });
        });

        group.MapPost("/documents", Import);
        group.MapGet("/documents", async (Guid companyId, UniFlowDbContext db, CancellationToken ct) =>
            await db.FiscalDocuments.AsNoTracking().Where(row => row.CompanyId == companyId)
                .OrderByDescending(row => row.ImportedAt).Take(100)
                .Select(row => new { row.Id, row.AccessKey, row.IssuedOn, row.Direction, row.Total }).ToListAsync(ct));
        group.MapGet("/documents/{id:guid}", async (Guid companyId, Guid id, UniFlowDbContext db, CancellationToken ct) =>
        {
            var doc = await db.FiscalDocuments.AsNoTracking().SingleOrDefaultAsync(row => row.CompanyId == companyId && row.Id == id, ct);
            return doc is null ? Results.NotFound() : Results.Ok(JsonSerializer.Deserialize<JsonElement>(doc.Analysis));
        });
        group.MapGet("/audit", async (Guid companyId, UniFlowDbContext db, CancellationToken ct) =>
            await db.FiscalFindings.AsNoTracking().Where(row => row.CompanyId == companyId)
                .OrderBy(row => row.Status).ThenBy(row => row.DocumentId).ThenBy(row => row.Item).Take(200).ToListAsync(ct));
        group.MapPost("/audit/{id:guid}/resolve", Resolve);
        group.MapGet("/credits", async (Guid companyId, UniFlowDbContext db, CancellationToken ct) =>
            await db.FiscalCredits.AsNoTracking().Where(row => row.CompanyId == companyId)
                .OrderBy(row => row.Status).ThenBy(row => row.Id).Take(200).ToListAsync(ct));
        group.MapPost("/credits/{id:guid}/status", ChangeCredit);
        group.MapGet("/credits/projection", ProjectCredits);
        group.MapGet("/credits/{id:guid}/history", async (Guid companyId, Guid id, UniFlowDbContext db, CancellationToken ct) =>
            await db.FiscalCreditEvents.AsNoTracking().Where(row => row.CompanyId == companyId && row.CreditId == id)
                .OrderBy(row => row.RecordedAt).ToListAsync(ct));
        group.MapGet("/summary", Summary);
        group.MapGet("/assistant", (FiscalAssistant assistant) => new { assistant.Enabled });
        group.MapPost("/assistant", AskAssistant);
        return endpoints;
    }

    private static async Task<IResult> RegisterCompany(CompanyRequest input, UniFlowDbContext db, CancellationToken ct)
    {
        var taxId = FiscalXml.NormalizeTaxId(input.TaxId);
        if (!FiscalXml.ValidTaxId(taxId) || string.IsNullOrWhiteSpace(input.Name) || input.Name.Length > 180)
            return Results.BadRequest(new { error = "Informe o nome e o CNPJ de 14 caracteres." });
        var row = new FiscalCompany { Id = Guid.NewGuid(), Name = input.Name.Trim(), TaxId = taxId };
        db.FiscalCompanies.Add(row);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return Results.Conflict(new { error = "CNPJ já cadastrado." });
        }
        return Results.Ok(row);
    }

    private static async Task<IResult> AddReference(Guid companyId, FiscalReference input, UniFlowDbContext db, CancellationToken ct)
    {
        var code = Optional(input.Code);
        var digits = input.Kind switch
        {
            FiscalReferenceKind.Ncm => 8, FiscalReferenceKind.Cest => 7, FiscalReferenceKind.Cfop => 4,
            FiscalReferenceKind.Cst => 3, FiscalReferenceKind.Classificacao => 6, FiscalReferenceKind.Origem => 1,
            _ => 0
        };
        if (!Enum.IsDefined(input.Kind) || code is null || code.Length > 60 ||
            (digits > 0 && !FiscalXml.Code(code, digits)) ||
            string.IsNullOrWhiteSpace(input.Description) || input.Description.Length > 300 ||
            (input.Authority?.Length ?? 0) > 500 || input.StartsOn.Year < 1900 || input.EndsOn < input.StartsOn)
            throw new FiscalInputException("Verifique o tipo, código, descrição e vigência do cadastro.");
        var row = new FiscalReference
        {
            Id = Guid.NewGuid(), CompanyId = companyId, Kind = input.Kind, Code = code, Description = input.Description.Trim(),
            StartsOn = input.StartsOn, EndsOn = input.EndsOn, Authority = input.Authority?.Trim() ?? ""
        };
        db.FiscalReferences.Add(row);
        await db.SaveChangesAsync(ct);
        return Results.Ok(row);
    }

    private static async Task<IResult> AddRule(Guid companyId, TaxRule input, UniFlowDbContext db, CancellationToken ct)
    {
        var state = Optional(input.DestinationState)?.ToUpperInvariant();
        var ncm = Optional(input.Ncm);
        var classification = Optional(input.Classification);
        var cfop = Optional(input.Cfop);
        if (!Enum.IsDefined(input.Code) || input.StartsOn.Year < 2000 || input.EndsOn < input.StartsOn ||
            input.Rate is < 0 or > 100 || input.Reduction is < 0 or > 100 ||
            (state is not null && !TaxCalculationService.ValidState(state)) ||
            (input.DestinationCityCode is { } city && (city is < 1000000 or > 9999999 || state is null)) ||
            (ncm is not null && !FiscalXml.Code(ncm, 8)) ||
            (classification is not null && !FiscalXml.Code(classification, 6)) ||
            (cfop is not null && !FiscalXml.Code(cfop, 4)) ||
            string.IsNullOrWhiteSpace(input.LegalBasis) || input.LegalBasis.Length > 500)
            throw new FiscalInputException("Verifique a vigência, as alíquotas, os códigos fiscais e o fundamento legal.");

        var rule = new TaxRule
        {
            Id = Guid.NewGuid(), CompanyId = companyId, Code = input.Code, Rate = input.Rate, Reduction = input.Reduction,
            StartsOn = input.StartsOn, EndsOn = input.EndsOn, DestinationState = state, DestinationCityCode = input.DestinationCityCode,
            Ncm = ncm, Classification = classification, Cfop = cfop, LegalBasis = input.LegalBasis.Trim(), RecordedAt = DateTimeOffset.UtcNow
        };
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        var overlaps = await db.TaxRules.AnyAsync(row => row.CompanyId == companyId && row.Code == rule.Code &&
            row.StartsOn <= rule.EndsOn && row.EndsOn >= rule.StartsOn && row.DestinationState == state &&
            row.DestinationCityCode == rule.DestinationCityCode && row.Ncm == ncm && row.Classification == classification && row.Cfop == cfop, ct);
        if (overlaps)
            return Results.Conflict(new { error = "Já há regra para o mesmo tributo, condições e vigência." });
        db.TaxRules.Add(rule);
        try
        {
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.SerializationFailure })
        {
            return Results.Conflict(new { error = "Regras alteradas simultaneamente. Recarregue e confira as vigências." });
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.SerializationFailure)
        {
            return Results.Conflict(new { error = "Regras alteradas simultaneamente. Recarregue e confira as vigências." });
        }
        return Results.Created($"/api/fiscal/companies/{companyId}/rules", rule);
    }

    private static async Task<IResult> Simulate(Guid companyId, TaxCalculationContext input, ITaxCalculationService engine,
        UniFlowDbContext db, CancellationToken ct)
    {
        input.CompanyId = companyId;
        var calculation = await engine.CalculateAsync(input, ct);
        var row = new FiscalSimulation
        {
            Id = Guid.NewGuid(), CompanyId = companyId, RecordedAt = DateTimeOffset.UtcNow, OperationDate = input.OperationDate,
            Direction = input.Direction, Base = input.OperationValue, Payable = calculation.TotalPayable,
            Input = JsonSerializer.Serialize(input, Json), Result = JsonSerializer.Serialize(calculation, Json)
        };
        db.FiscalSimulations.Add(row);
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { row.Id, Calculation = calculation });
    }

    private static async Task<IResult> Project(Guid companyId, ProjectionRequest input, ITaxRuleSource source, CancellationToken ct)
    {
        if (input.Operation is null || input.Years is null || input.Operation.OperationDate.Year < 2000 ||
            input.EffectiveCost is < 0 or > 1_000_000_000_000m || input.TargetMargin is < 0 or >= 100 ||
            input.Years.Keys.Any(year => year is < 2026 or > 2033) || input.Years.Values.Any(value => value is null))
            throw new FiscalInputException("Verifique o cenário, os exercícios, o custo e a margem.");
        var operation = input.Operation;
        operation.CompanyId = companyId;
        var rules = await source.GetRulesAsync(companyId, new(2025, 1, 1), new(2033, 12, 31), ct);
        var baseParameters = operation.Parameters ?? throw new FiscalInputException("Informe as premissas.");
        var results = new List<object>();
        decimal? baseline = null;
        for (var year = 2025; year <= 2033; year++)
        {
            var originalDate = input.Operation.OperationDate;
            operation.OperationDate = new(year, originalDate.Month, Math.Min(originalDate.Day, DateTime.DaysInMonth(year, originalDate.Month)));
            operation.Parameters = new(baseParameters);
            if (input.Years.TryGetValue(year, out var overrides))
                foreach (var (tax, parameter) in overrides)
                    operation.Parameters[tax] = parameter;

            var result = TaxCalculationService.Calculate(operation, rules);
            var burden = result.TotalPayable;
            if (year == 2025)
                baseline = burden;
            var effectiveMargin = burden is { } taxAmount && input.EffectiveCost is { } cost && operation.OperationValue > 0
                ? TaxCalculationService.Money((operation.OperationValue - cost - taxAmount) / operation.OperationValue * 100) : (decimal?)null;
            decimal? suggestedPrice = null;
            if (input.EffectiveCost is { } projectedCost && input.TargetMargin is { } target && result.TotalPayable is not null &&
                result.Lines.All(line => line.Base == operation.OperationValue) &&
                100 - target - result.Lines.Where(line => line.Payable > 0).Sum(line => line.Rate) is var denominator && denominator > 0)
                suggestedPrice = TaxCalculationService.Money(projectedCost * 100 / denominator);
            results.Add(new { Year = year, Calendar = ReformCalendar.For(year), DeltaFromBaseline = burden - baseline,
                MarginAtOperationValue = effectiveMargin, SuggestedPrice = suggestedPrice, Calculation = result });
            operation.OperationDate = originalDate;
        }
        return Results.Ok(results);
    }

    private static async Task<IResult> Import(Guid companyId, ImportRequest input, UniFlowDbContext db, ITaxRuleSource source, CancellationToken ct)
    {
        var taxId = FiscalXml.NormalizeTaxId(input.CompanyTaxId);
        if (!FiscalXml.ValidTaxId(taxId))
            throw new FiscalInputException("Informe o CNPJ da empresa com 14 caracteres.");
        var company = await db.FiscalCompanies.AsNoTracking().SingleOrDefaultAsync(row => row.Id == companyId, ct);
        if (company is not null && company.TaxId != taxId)
            throw new FiscalInputException("O XML deve ser conciliado com o CNPJ da empresa selecionada.");
        var id = Guid.NewGuid();
        var parsed = FiscalXml.Parse(input.Xml, taxId, companyId, id);
        var existing = await db.FiscalDocuments.AsNoTracking().SingleOrDefaultAsync(row =>
            row.CompanyId == companyId && row.AccessKey == parsed.AccessKey, ct);
        if (existing is not null)
        {
            if (existing.CompanyTaxId != taxId || existing.Xml != input.Xml)
                return Results.Conflict(new { error = "Chave já importada com conteúdo ou CNPJ diferente." });
            return Results.Ok(new { existing.Id, Duplicate = true });
        }

        var rules = await source.GetRulesAsync(companyId, parsed.IssuedOn, parsed.IssuedOn, ct);
        var compared = FiscalXml.CompareRates(parsed, id, companyId, rules);
        var codes = parsed.Items.SelectMany(item => new[] { item.Ncm, item.Classification, item.Cfop }).Distinct().ToArray();
        var references = await db.FiscalReferences.AsNoTracking().Where(row => row.CompanyId == companyId &&
            (row.Kind == FiscalReferenceKind.Ncm || row.Kind == FiscalReferenceKind.Classificacao || row.Kind == FiscalReferenceKind.Cfop) &&
            codes.Contains(row.Code)).ToListAsync(ct);
        var expired = FiscalXml.CheckReferenceValidity(parsed, id, companyId, references);
        parsed = parsed with { Findings = [.. parsed.Findings, .. compared, .. expired] };
        db.FiscalDocuments.Add(new()
        {
            Id = id, CompanyId = companyId, CompanyTaxId = taxId, AccessKey = parsed.AccessKey, Direction = parsed.Direction,
            IssuedOn = parsed.IssuedOn, Total = parsed.Total, ImportedAt = DateTimeOffset.UtcNow,
            Xml = input.Xml, Analysis = JsonSerializer.Serialize(parsed, Json)
        });
        db.FiscalFindings.AddRange(parsed.Findings);
        if (parsed.Direction == FiscalDirection.Compra)
        {
            var candidates = parsed.Items.SelectMany(item => item.Taxes)
                .Where(tax => tax.Tax != TaxCode.Selective && tax.Amount > 0)
                .GroupBy(tax => tax.Tax);
            foreach (var candidate in candidates)
                db.FiscalCredits.Add(new()
                {
                    Id = Guid.NewGuid(), CompanyId = companyId, DocumentId = id, Tax = candidate.Key,
                    Amount = candidate.Sum(tax => tax.Amount!.Value), Status = CreditStatus.Pendente
                });
        }
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { Id = id, Duplicate = false, Document = parsed });
    }

    private static async Task<IResult> Resolve(Guid companyId, Guid id, ResolutionRequest input, UniFlowDbContext db, CancellationToken ct)
    {
        var evidence = Evidence(input.Evidence);
        var updated = await db.FiscalFindings.Where(row => row.CompanyId == companyId && row.Id == id && row.Status == AuditStatus.Pendente)
            .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.Status, AuditStatus.Resolvida)
                .SetProperty(row => row.Resolution, evidence).SetProperty(row => row.ResolvedAt, DateTimeOffset.UtcNow), ct);
        return updated == 1 ? Results.NoContent() : Results.Conflict(new { error = "Pendência inexistente ou já resolvida." });
    }

    private static async Task<IResult> ChangeCredit(Guid companyId, Guid id, CreditRequest input, UniFlowDbContext db, CancellationToken ct)
    {
        var evidence = Evidence(input.Evidence);
        var current = db.FiscalCredits.Where(row => row.CompanyId == companyId && row.Id == id);
        var credit = await current.AsNoTracking().SingleOrDefaultAsync(ct);
        if (credit is null)
            return Results.NotFound();

        var allowed = (credit.Status, input.Status) switch
        {
            (CreditStatus.Pendente, CreditStatus.Elegivel or CreditStatus.Inelegivel) => true,
            (CreditStatus.Elegivel, CreditStatus.Apropriado or CreditStatus.Inelegivel) => true,
            (CreditStatus.Apropriado, CreditStatus.Utilizado) => true,
            _ => false
        };
        if (!allowed)
            return Results.Conflict(new { error = "Transição de crédito inválida." });

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var updated = await current.Where(row => row.Status == credit.Status)
            .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.Status, input.Status), ct);
        if (updated != 1)
            return Results.Conflict(new { error = "Crédito atualizado em outra operação." });

        db.FiscalCreditEvents.Add(new()
        {
            Id = Guid.NewGuid(), CreditId = id, CompanyId = companyId,
            Status = input.Status, Evidence = evidence, RecordedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> AskAssistant(AssistantQuestion input, FiscalAssistant assistant, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(input.Question) || input.Question.Length > 1200)
            throw new FiscalInputException("Informe uma pergunta de até 1.200 caracteres.");
        if (!assistant.Enabled)
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);

        string? answer;
        try
        {
            answer = await assistant.AskAsync(input.Question.Trim(), ct);
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException ||
                                          (exception is OperationCanceledException && !ct.IsCancellationRequested))
        {
            return Results.StatusCode(StatusCodes.Status502BadGateway);
        }
        return string.IsNullOrWhiteSpace(answer)
            ? Results.StatusCode(StatusCodes.Status502BadGateway)
            : Results.Ok(new { Answer = answer, Sources = new[] { ReformCalendar.Law, ReformCalendar.CalendarSource } });
    }

    private static async Task<IResult> ProjectCredits(Guid companyId, TaxCode tax, decimal monthlyDebit, int months,
        UniFlowDbContext db, CancellationToken ct)
    {
        if (tax is not (TaxCode.Cbs or TaxCode.IbsState or TaxCode.IbsCity) ||
            monthlyDebit is < 0 or > 1_000_000_000m || months is < 1 or > 36)
            throw new FiscalInputException("Informe tributo de crédito, débito mensal e um prazo de até 36 meses.");
        var balance = await db.FiscalCredits.Where(row => row.CompanyId == companyId && row.Tax == tax &&
            row.Status == CreditStatus.Apropriado).SumAsync(row => row.Amount, ct);
        var monthly = TaxCalculationService.Money(monthlyDebit);
        var projection = Enumerable.Range(1, months).Select(month => new
        {
            Month = month,
            StartingBalance = Math.Max(0, balance - monthly * (month - 1)),
            EstimatedUse = Math.Min(monthly, Math.Max(0, balance - monthly * (month - 1))),
            RemainingBalance = Math.Max(0, balance - monthly * month)
        });
        return Results.Ok(projection);
    }

    private static async Task<IResult> Summary(Guid companyId, UniFlowDbContext db, CancellationToken ct)
    {
        var documents = await db.FiscalDocuments.CountAsync(row => row.CompanyId == companyId, ct);
        var audit = await db.FiscalFindings.CountAsync(row => row.CompanyId == companyId && row.Status == AuditStatus.Pendente, ct);
        var credit = await db.FiscalCredits.Where(row => row.CompanyId == companyId)
            .GroupBy(row => new { row.Status, row.Tax }).Select(group => new { group.Key.Status, group.Key.Tax,
                Amount = group.Sum(row => row.Amount) }).ToListAsync(ct);
        var sales = await db.FiscalSimulations.Where(row => row.CompanyId == companyId && row.Direction == FiscalDirection.Venda &&
                row.Payable != null && row.Base > 0)
            .GroupBy(row => row.OperationDate.Year).OrderBy(group => group.Key)
            .Select(group => new { Year = group.Key, Simulations = group.Count(), Base = group.Sum(row => row.Base),
                Payable = group.Sum(row => row.Payable!.Value) }).ToListAsync(ct);
        return Results.Ok(new { Documents = documents, PendingAudit = audit, Credits = credit, Sales = sales });
    }

    private static string Evidence(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 500
        ? value.Trim() : throw new FiscalInputException("Informe a evidência da revisão em até 500 caracteres.");
    private static string? Optional(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    public sealed record ProjectionRequest(TaxCalculationContext Operation, Dictionary<int, Dictionary<TaxCode, TaxParameter>> Years,
        decimal? EffectiveCost = null, decimal? TargetMargin = null);
    public sealed record AssistantQuestion(string Question);
    public sealed record CompanyRequest(string Name, string TaxId);
    public sealed record ImportRequest(string CompanyTaxId, string Xml);
    public sealed record ResolutionRequest(string Evidence);
    public sealed record CreditRequest(CreditStatus Status, string Evidence);
}
