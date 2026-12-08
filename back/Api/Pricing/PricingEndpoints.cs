using back.Infrastructure.Persistence;
using back.Domain.Pricing.Entities;
using Microsoft.EntityFrameworkCore;
using back.TaxCore;
using back.Application.Pricing;
using back.Application.Pricing.DTOs;
using back.Domain.Pricing.Enums;
using back.Domain.Pricing.Services;

namespace back.Api.Pricing;

public static class PricingEndpoints
{
    public static IEndpointRouteBuilder MapPricingEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/pricing")
            .WithTags("Pricing");

        group.MapPost("/calculate", CalculateAsync)
            .WithName("CalculateProductPrice");

        group.MapPost("/simulate", CalculateAsync)
            .WithName("SimulateProductPrice");

        group.MapGet("/products/{productId:guid}/workspace", GetWorkspace)
            .WithName("GetProductPricingWorkspace");

        group.MapPost("/companies/{companyId:guid}/formations/{id:guid}/status", SetPriceStatus);
        group.MapPost("/companies/{companyId:guid}/channels", SaveChannel);
        group.MapPost("/companies/{companyId:guid}/policies", SavePolicy);
        group.MapGet("/companies/{companyId:guid}/table", async (Guid companyId, UniFlowDbContext db, CancellationToken ct) =>
        {
            var approved = await db.PriceFormations.AsNoTracking()
                .Where(row => row.CompanyId == companyId && row.Status == PriceFormationStatus.Approved)
                .OrderByDescending(row => row.CalculationDate).ToListAsync(ct);
            return Results.Ok(approved.DistinctBy(row => new { row.ProductId, row.SalesChannelId }));
        });
        group.MapPost("/batch", async (CalculatePriceRequest[] requests, CalculateProductPriceService service, UniFlowDbContext db, CancellationToken ct) =>
        {
            if (requests.Length is < 1 or > 100 || requests.Any(item => item is null))
                return Results.BadRequest(new { error = "Envie de uma a cem formações de preço." });
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            try
            {
                var results = new List<CalculatePriceResponse>();
                foreach (var request in requests)
                    results.Add(await service.CalculateAsync(request, ct));
                await transaction.CommitAsync(ct);
                return Results.Ok(results);
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
            {
                return Results.BadRequest(new { error = ex.Message });
            }
        });
        group.MapGet("/companies/{companyId:guid}/history", async (Guid companyId, UniFlowDbContext db, CancellationToken ct) =>
            await db.PriceHistory.AsNoTracking().Where(row => row.CompanyId == companyId)
                .OrderByDescending(row => row.ApprovedAt).Take(100).ToListAsync(ct));
        return endpoints;
    }

    private static async Task<IResult> GetWorkspace(Guid productId, Guid? companyId, UniFlowDbContext db, CancellationToken ct)
    {
        var row = await db.CatalogItems.AsNoTracking().SingleOrDefaultAsync(item => item.Id == productId, ct);
        if (row is null)
            return Results.NotFound();
        var item = row.Read();
        if (!item.Settings.ParticipatesInPricing)
            return Results.BadRequest(new { error = "O item não está habilitado para formação de preço." });
        var company = companyId ?? Guid.Empty;
        var channels = await db.SalesChannels.AsNoTracking().Where(channel => channel.TenantId == company)
            .OrderBy(channel => channel.Name).ToListAsync(ct);
        var approved = await db.PriceFormations.AsNoTracking().Where(formation => formation.ProductId == productId &&
            formation.CompanyId == company && formation.Status == PriceFormationStatus.Approved)
            .OrderByDescending(formation => formation.CalculationDate).ToListAsync(ct);
        var selected = channels.FirstOrDefault();
        var policy = await db.PricePolicies.AsNoTracking().FirstOrDefaultAsync(policy => policy.TenantId == company &&
            policy.Name == item.Settings.DefaultPricePolicy, ct);
        var date = DateOnly.FromDateTime(DateTime.UtcNow);
        return Results.Ok(new PricingWorkspaceResponse
        {
            Product = new() { Id = productId, Name = item.General.Description, Code = row.InternalCode,
                Status = item.General.Active ? "Ativo" : "Inativo", Ncm = item.Fiscal.Ncm, Brand = item.General.Brand, Category = item.General.Category },
            Scenario = new() { Company = company == Guid.Empty ? "Sem empresa" : company.ToString(), Branch = "—",
                SelectedChannel = selected?.Name ?? "", OperationDate = date },
            LastUpdate = new() { UpdatedAt = row.UpdatedAt.UtcDateTime, UpdatedBy = "Cadastro" },
            Channels = channels.Select(channel => new SalesChannelPricingResponse
            {
                Id = channel.Id, Name = channel.Name, Multiplier = 1,
                CurrentPrice = approved.FirstOrDefault(price => price.SalesChannelId == channel.Id)?.TargetPrice ?? 0,
                Expenses = ChannelExpenses(channel),
                Status = approved.Any(price => price.SalesChannelId == channel.Id) ? "Aprovado" : "Sem preço"
            }).ToArray(),
            CalculationRequest = new()
            {
                TenantId = company, CompanyId = company, ProductId = productId, SalesChannelId = selected?.Id, OperationDate = date,
                Ncm = item.Fiscal.Ncm, Classification = item.Fiscal.TaxClassification,
                Kind = item.General.ItemType == "Service" ? OperationKind.Servico : OperationKind.Mercadoria,
                ManualAcquisitionCost = item.Cost.CurrentCost, FreightCost = item.Cost.FreightCost,
                InsuranceCost = item.Cost.InsuranceCost, OtherCosts = item.Cost.OtherCosts,
                DesiredMargin = policy?.DesiredMargin ?? item.Settings.DesiredMargin, MinimumMargin = policy?.MinimumMargin ?? item.Settings.MinimumMargin,
                RoundingType = policy?.RoundingType ?? PriceRoundingType.TwoDecimals,
                Expenses = selected is null ? [] : ChannelExpenses(selected),
                CurrentPrice = approved.FirstOrDefault(price => price.SalesChannelId == selected?.Id)?.TargetPrice ?? 0
            }
        });
    }

    private static PricingExpense[] ChannelExpenses(SalesChannel channel) =>
    [
        new() { Type = PriceComponentType.Commission, Description = "Comissão", Percentage = channel.CommissionRate },
        new() { Type = PriceComponentType.FinancialFee, Description = "Taxa financeira", Percentage = channel.FinancialFeeRate },
        new() { Type = PriceComponentType.MarketplaceFee, Description = "Taxa de marketplace", Percentage = channel.MarketplaceFeeRate }
    ];

    private static async Task<IResult> SaveChannel(Guid companyId, SalesChannel input, UniFlowDbContext db, CancellationToken ct)
    {
        if (companyId == Guid.Empty || string.IsNullOrWhiteSpace(input.Name) || input.Name.Length > 120 ||
            input.CommissionRate < 0 || input.FinancialFeeRate < 0 || input.MarketplaceFeeRate < 0 ||
            input.CommissionRate + input.FinancialFeeRate + input.MarketplaceFeeRate >= 100)
            return Results.BadRequest(new { error = "Informe um canal e taxas somadas abaixo de 100%." });
        var name = input.Name.Trim();
        if (await db.SalesChannels.AnyAsync(item => item.TenantId == companyId && item.Name == name, ct))
            return Results.Conflict(new { error = "Já existe um canal com esse nome." });
        var channel = new SalesChannel { TenantId = companyId, Name = name, CommissionRate = input.CommissionRate,
            FinancialFeeRate = input.FinancialFeeRate, MarketplaceFeeRate = input.MarketplaceFeeRate };
        db.SalesChannels.Add(channel);
        await db.SaveChangesAsync(ct);
        return Results.Ok(channel);
    }

    private static async Task<IResult> SavePolicy(Guid companyId, PricePolicy input, UniFlowDbContext db, CancellationToken ct)
    {
        if (companyId == Guid.Empty || string.IsNullOrWhiteSpace(input.Name) || input.Name.Length > 120 ||
            input.MinimumMargin < 0 || input.DesiredMargin >= 100 || input.MinimumMargin > input.DesiredMargin ||
            input.MaximumDiscount is < 0 or > 100 || !Enum.IsDefined(input.RoundingType))
            return Results.BadRequest(new { error = "Informe uma política e margens válidas." });
        var name = input.Name.Trim();
        if (await db.PricePolicies.AnyAsync(item => item.TenantId == companyId && item.Name == name, ct))
            return Results.Conflict(new { error = "Já existe uma política com esse nome." });
        var policy = new PricePolicy { TenantId = companyId, Name = name, DesiredMargin = input.DesiredMargin,
            MinimumMargin = input.MinimumMargin, MaximumDiscount = input.MaximumDiscount, RoundingType = input.RoundingType };
        db.PricePolicies.Add(policy);
        await db.SaveChangesAsync(ct);
        return Results.Ok(policy);
    }

    private static async Task<IResult> SetPriceStatus(Guid companyId, Guid id, PriceStatusRequest input, UniFlowDbContext db, CancellationToken ct)
    {
        if (companyId == Guid.Empty || string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length > 300 ||
            string.IsNullOrWhiteSpace(input.Reviewer) || input.Reviewer.Length > 160 ||
            input.Status is not (PriceFormationStatus.PendingApproval or PriceFormationStatus.Approved))
            return Results.BadRequest(new { error = "Informe empresa, responsável, justificativa e uma etapa válida." });
        var expected = input.Status == PriceFormationStatus.PendingApproval ? PriceFormationStatus.Calculated : PriceFormationStatus.PendingApproval;
        var query = db.PriceFormations.Where(row => row.CompanyId == companyId && row.Id == id && row.Status == expected);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var previous = await query.AsNoTracking().SingleOrDefaultAsync(ct);
        if (previous is null || await query.ExecuteUpdateAsync(update => update.SetProperty(row => row.Status, input.Status), ct) != 1)
            return Results.Conflict(new { error = "A formação não está disponível para essa etapa." });
        db.PriceHistory.Add(new()
        {
            Id = Guid.NewGuid(), TenantId = previous.TenantId, CompanyId = companyId, PriceFormationId = id,
            ProductId = previous.ProductId, SalesChannelId = previous.SalesChannelId,
            PreviousPrice = previous.CurrentPrice, NewPrice = previous.TargetPrice,
            NewMargin = previous.CalculatedMargin, Reason = input.Reason, ApprovedBy = input.Reviewer
        });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Results.NoContent();
    }

    public sealed record PriceStatusRequest(PriceFormationStatus Status, string Reviewer, string Reason);

    private static async Task<IResult> CalculateAsync(
        CalculatePriceRequest request,
        CalculateProductPriceService service,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await service.CalculateAsync(request, cancellationToken);
            return Results.Ok(result);
        }
        catch (ArgumentException exception)
        {
            return Results.BadRequest(new { error = exception.Message });
        }
        catch (InvalidOperationException exception)
        {
            return Results.BadRequest(new { error = exception.Message });
        }
    }
}
