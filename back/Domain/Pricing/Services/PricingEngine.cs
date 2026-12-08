using back.TaxCore;
using back.Domain.Pricing.Entities;
using back.Domain.Pricing.Enums;

namespace back.Domain.Pricing.Services;

public sealed class PricingEngine : IPricingEngine
{
    public PricingResult Calculate(PricingContext context)
    {
        Validate(context);

        var effectiveCost = context.AcquisitionCost
            + context.FreightCost
            + context.InsuranceCost
            + context.OtherCosts
            - context.TaxCredits;

        var fixedExpenses = context.Expenses.Where(expense => expense.Percentage is null).Sum(expense => expense.Value);
        var percentageExpensesRate = context.Expenses
            .Where(expense => expense.Percentage is not null)
            .Sum(expense => expense.Percentage!.Value) / 100m;

        var variableTaxes = context.Taxes.Lines.Where(line => !context.FixedTaxBase && !line.FixedBase && !line.Dispensed).ToArray();
        var fixedTaxes = context.Taxes.Lines.Except(variableTaxes).Sum(line => line.Payable ?? line.Value);
        var reformRate = variableTaxes.Where(line => IsReform(line.Code)).Sum(line => line.Rate) / 100m;
        var excludedRates = variableTaxes.Where(line => ExcludedFromReform(line.Code, context.Taxes.OperationDate.Year))
            .Sum(line => line.Rate) / 100m;
        var excludedFixed = context.Taxes.Lines.Except(variableTaxes)
            .Where(line => IsReform(line.Code) || ExcludedFromReform(line.Code, context.Taxes.OperationDate.Year))
            .Sum(line => line.Payable ?? line.Value);
        var taxableFraction = (1 - excludedRates) / (1 + reformRate);
        var reformOffset = excludedFixed / (1 + reformRate);
        var otherTaxRate = variableTaxes.Where(line => !IsReform(line.Code)).Sum(line => line.Rate) / 100m;
        var variableRate = percentageExpensesRate + otherTaxRate + reformRate * taxableFraction;
        var knownCost = effectiveCost + fixedTaxes + fixedExpenses;
        var adjustedCost = knownCost - reformRate * reformOffset;
        var suggestedPrice = PriceFor(context.DesiredMargin);
        var minimumPrice = PriceFor(context.MinimumMargin);
        var targetPrice = ApplyRounding(suggestedPrice, context.RoundingType);

        var reformBase = Math.Max(0, targetPrice * taxableFraction - reformOffset);
        decimal TaxValue(TaxLine line) => variableTaxes.Contains(line)
            ? (IsReform(line.Code) ? reformBase : targetPrice) * line.Rate / 100m
            : line.Payable ?? line.Value;
        var components = BuildComponents(context, TaxValue);
        AddPercentageExpenses(components, context, targetPrice);
        var totalCostAtTargetPrice = effectiveCost + fixedExpenses + targetPrice * percentageExpensesRate
            + context.Taxes.Lines.Sum(TaxValue);

        decimal PriceFor(decimal margin)
        {
            var candidate = CalculatePrice(adjustedCost, margin / 100m, variableRate);
            return candidate * taxableFraction >= reformOffset
                ? candidate
                : CalculatePrice(knownCost, margin / 100m, percentageExpensesRate + otherTaxRate);
        }

        var margin = MarginCalculator.CalculateMarginPercentage(targetPrice, totalCostAtTargetPrice);
        var markup = MarginCalculator.CalculateMarkupPercentage(targetPrice, effectiveCost);

        return new PricingResult(
            RoundMoney(effectiveCost),
            ApplyRounding(minimumPrice, context.RoundingType),
            RoundMoney(suggestedPrice),
            targetPrice,
            margin,
            markup,
            components);
    }

    private static bool IsReform(TaxCode code) => code is TaxCode.Cbs or TaxCode.IbsState or TaxCode.IbsCity;

    private static bool ExcludedFromReform(TaxCode code, int year) =>
        code == TaxCode.Ipi || (year <= 2032 && code is TaxCode.Icms or TaxCode.Iss or TaxCode.Pis or TaxCode.Cofins);

    private static List<PriceComponent> BuildComponents(PricingContext context, Func<TaxLine, decimal> taxValue)
    {
        var components = new List<PriceComponent>
        {
            CreateComponent(PriceComponentType.ProductCost, "Custo de aquisiÃ§Ã£o", null, context.AcquisitionCost),
            CreateComponent(PriceComponentType.Freight, "Frete", null, context.FreightCost),
            CreateComponent(PriceComponentType.Insurance, "Seguro", null, context.InsuranceCost),
            CreateComponent(PriceComponentType.OtherCost, "Outros custos", null, context.OtherCosts),
            CreateComponent(PriceComponentType.TaxCredit, "Créditos tributários", null, -context.TaxCredits)
        };

        components.AddRange(context.Taxes.Lines.Select(line =>
        {
            var (type, name) = line.Code switch
            {
                TaxCode.Cbs => (PriceComponentType.Cbs, "CBS"),
                TaxCode.IbsState => (PriceComponentType.Ibs, "IBS estadual"),
                TaxCode.IbsCity => (PriceComponentType.Ibs, "IBS municipal"),
                TaxCode.Selective => (PriceComponentType.SelectiveTax, "Imposto Seletivo"),
                _ => (PriceComponentType.LegacyTax, line.Code.ToString().ToUpperInvariant())
            };
            return CreateComponent(type, name, line.Rate, taxValue(line));
        }));

        components.AddRange(context.Expenses
            .Where(expense => expense.Percentage is null)
            .Select(expense => CreateComponent(expense.Type, expense.Description, null, expense.Value)));

        return components.Where(component => component.Value != 0 || component.Percentage is not null).ToList();
    }

    private static void AddPercentageExpenses(List<PriceComponent> components, PricingContext context, decimal targetPrice)
    {
        foreach (var expense in context.Expenses.Where(expense => expense.Percentage is not null))
        {
            var value = RoundMoney(targetPrice * (expense.Percentage!.Value / 100m));
            components.Add(CreateComponent(expense.Type, expense.Description, expense.Percentage, value));
        }
    }

    private static PriceComponent CreateComponent(PriceComponentType type, string description, decimal? percentage, decimal value)
    {
        return new PriceComponent
        {
            Type = type,
            Description = description,
            Percentage = percentage,
            Value = RoundMoney(value)
        };
    }

    private static decimal CalculatePrice(decimal knownCost, decimal marginRate, decimal percentageExpensesRate)
    {
        var denominator = 1m - marginRate - percentageExpensesRate;
        if (denominator <= 0)
        {
            throw new InvalidOperationException("The sum of desired margin and percentage expenses must be lower than 100%.");
        }

        return Math.Ceiling(knownCost / denominator * 100) / 100;
    }

    private static decimal ApplyRounding(decimal price, PriceRoundingType roundingType)
    {
        return roundingType switch
        {
            PriceRoundingType.None => price,
            PriceRoundingType.NearestFiveCents => Math.Ceiling(price / 0.05m) * 0.05m,
            PriceRoundingType.EndsWithNinety => Math.Max(0.90m, Math.Ceiling(price + 0.10m) - 0.10m),
            _ => RoundMoney(price)
        };
    }

    private static decimal RoundMoney(decimal value)
    {
        return Math.Round(value, 2, MidpointRounding.AwayFromZero);
    }

    private static void Validate(PricingContext context)
    {
        if (context.AcquisitionCost < 0 || context.FreightCost < 0 || context.InsuranceCost < 0 || context.OtherCosts < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(context), "Costs cannot be negative.");
        }

        if (context.TaxCredits < 0 || context.TaxCredits > context.AcquisitionCost + context.FreightCost + context.InsuranceCost + context.OtherCosts)
        {
            throw new ArgumentOutOfRangeException(nameof(context), "Os créditos de compra devem estar entre zero e o custo bruto.");
        }

        if (context.DesiredMargin < 0 || context.DesiredMargin >= 100 || context.MinimumMargin < 0 || context.MinimumMargin > context.DesiredMargin)
        {
            throw new ArgumentOutOfRangeException(nameof(context), "Margins must be greater than or equal to 0 and lower than 100.");
        }
    }
}
