using back.Application.Fiscal;
using back.TaxCore;
using Microsoft.EntityFrameworkCore;

namespace back.Infrastructure.Persistence;

public sealed class FiscalRuleSource(UniFlowDbContext db) : ITaxRuleSource
{
    public async Task<IReadOnlyList<TaxRule>> GetRulesAsync(Guid companyId, DateOnly startsOn, DateOnly endsOn, CancellationToken ct) =>
        await db.TaxRules.AsNoTracking()
            .Where(rule => rule.CompanyId == companyId && rule.StartsOn <= endsOn && rule.EndsOn >= startsOn)
            .ToListAsync(ct);
}
