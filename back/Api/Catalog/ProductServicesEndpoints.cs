using back.Application.Catalog;
using back.Application.Catalog.DTOs;
using back.Application.Fiscal;
using back.Infrastructure.Persistence;
using back.TaxCore;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace back.Api.Catalog;

public static class ProductServicesEndpoints
{
    public static IEndpointRouteBuilder MapProductServicesEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/product-services").WithTags("ProductServices");
        group.MapGet("", List);
        group.MapGet("/draft", () => new ProductServiceDraftResponse());
        group.MapGet("/{id:guid}", Get);
        group.MapPost("", Save);
        return endpoints;
    }

    private static async Task<IResult> List(UniFlowDbContext db, CancellationToken ct)
    {
        var items = await db.CatalogItems.AsNoTracking().OrderBy(x => x.InternalCode).ToListAsync(ct);
        return Results.Ok(items.Select(item =>
        {
            var data = item.Read();
            return new ProductServiceListItemDto
            {
                Id = item.Id, InternalCode = item.InternalCode, Description = data.General.Description,
                ItemType = data.General.ItemType == "Service" ? "Serviço" : "Produto",
                Category = data.General.Category, Ncm = data.Fiscal.Ncm, CurrentCost = Total(data.Cost),
                Status = data.General.Active ? "Ativo" : "Inativo", TaxCoreStatus = data.Fiscal.TaxCoreStatus
            };
        }));
    }

    private static async Task<IResult> Get(Guid id, UniFlowDbContext db, CancellationToken ct)
    {
        var row = await db.CatalogItems.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (row is null)
            return Results.NotFound();
        var data = row.Read();
        var costs = await db.CatalogCosts.AsNoTracking().Where(x => x.ItemId == id)
            .OrderByDescending(x => x.RecordedAt).Take(30).ToListAsync(ct);
        return Results.Ok(new ProductServiceDraftResponse
        {
            General = data.General, Fiscal = data.Fiscal, Cost = data.Cost, Settings = data.Settings,
            CostHistory = costs.Select((entry, i) => new CostHistoryDto
            {
                Date = DateOnly.FromDateTime(entry.RecordedAt.UtcDateTime), Cost = entry.Total,
                Variation = i + 1 < costs.Count && costs[i + 1].Total > 0
                    ? TaxCalculationService.Money((entry.Total / costs[i + 1].Total - 1) * 100) : null
            }).ToArray()
        });
    }

    private static async Task<IResult> Save(SaveProductServiceRequest request, UniFlowDbContext db, CancellationToken ct)
    {
        var general = request.General;
        var fiscal = request.Fiscal;
        var cost = request.Cost;
        var settings = request.Settings;
        if (general is null || fiscal is null || cost is null || settings is null ||
            string.IsNullOrWhiteSpace(general.InternalCode) || general.InternalCode.Length > 60 ||
            string.IsNullOrWhiteSpace(general.Description) || general.Description.Length > 500 ||
            general.ItemType is not ("Product" or "Service"))
            return Results.BadRequest(new { error = "Informe código, descrição e tipo do item." });

        fiscal.Ncm = TaxCalculationService.Digits(fiscal.Ncm);
        if ((general.ItemType == "Product" || fiscal.Ncm.Length != 0) && !FiscalXml.Code(fiscal.Ncm, 8) ||
            (!string.IsNullOrWhiteSpace(fiscal.TaxClassification) && !FiscalXml.Code(fiscal.TaxClassification, 6)) ||
            new[] { cost.CurrentCost, cost.FreightCost, cost.InsuranceCost, cost.OtherCosts }.Any(value => value is < 0 or > 1_000_000_000m) ||
            settings.MinimumMargin < 0 || settings.DesiredMargin >= 100 || settings.MinimumMargin > settings.DesiredMargin)
            return Results.BadRequest(new { error = "Verifique o NCM de 8 dígitos, o cClassTrib de 6 dígitos, os custos e as margens." });

        fiscal.TaxCoreStatus = "Formato conferido. Vigência e enquadramento sujeitos à revisão.";
        CatalogItem row;
        decimal? previousCost = null;
        if (general.Id is { } id)
        {
            var existing = await db.CatalogItems.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (existing is null)
                return Results.NotFound();
            row = existing;
            previousCost = Total(row.Read().Cost);
        }
        else
        {
            row = new CatalogItem { Id = Guid.NewGuid() };
            db.CatalogItems.Add(row);
        }

        general.Id = row.Id;
        general.InternalCode = general.InternalCode.Trim();
        general.Description = general.Description.Trim();
        row.InternalCode = general.InternalCode;
        row.UpdatedAt = DateTimeOffset.UtcNow;
        row.Write(request);
        var newCost = Total(cost);
        if (previousCost != newCost)
            db.CatalogCosts.Add(new() { Id = Guid.NewGuid(), ItemId = row.Id, RecordedAt = row.UpdatedAt, Total = newCost });

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return Results.Conflict(new { error = "O código interno já está cadastrado." });
        }
        return Results.Ok(new SaveProductServiceResponse
        {
            Id = row.Id, InternalCode = row.InternalCode, Description = general.Description,
            Status = general.Active ? "Ativo" : "Inativo", SavedAt = row.UpdatedAt.UtcDateTime
        });
    }

    private static decimal Total(ProductServiceCostDto cost) =>
        cost.CurrentCost + cost.FreightCost + cost.InsuranceCost + cost.OtherCosts;
}
