namespace back.TaxCore;

public sealed class TaxCalculationService(ITaxRuleSource source) : ITaxCalculationService
{
    private const string States = "|AC|AL|AP|AM|BA|CE|DF|ES|GO|MA|MT|MS|MG|PA|PB|PR|PE|PI|RJ|RN|RS|RO|RR|SC|SP|SE|TO|";

    public async Task<TaxCalculationResult> CalculateAsync(TaxCalculationContext context, CancellationToken ct)
    {
        Validate(context);
        var rules = await source.GetRulesAsync(context.CompanyId, context.OperationDate, context.OperationDate, ct);
        return Calculate(context, rules);
    }

    public static TaxCalculationResult Calculate(TaxCalculationContext context, IReadOnlyList<TaxRule> rules)
    {
        Validate(context);
        var lines = new List<TaxLine>();
        var warnings = new List<string>();
        var complete = true;
        var year = context.OperationDate.Year;
        var calendar = ReformCalendar.For(year);
        var reformBase = context.BaseComposition is { } composition
            ? composition.GrossAmount - composition.IbsAndCbs - composition.Ipi - composition.UnconditionalDiscount
                - composition.DocumentedReimbursements - composition.LegacyTaxes - composition.PublicLightingContribution
            : context.OperationValue;
        if (reformBase < 0)
            throw new FiscalInputException("As exclusões excedem o valor bruto informado.");

        if (context.Regime is FiscalRegime.Mei or FiscalRegime.SimplesNoDas or FiscalRegime.Especifico ||
            (year == 2026 && context.Regime == FiscalRegime.SimplesComOpcaoRegular))
        {
            return new() { OperationDate = context.OperationDate, Warnings = ["Operação fora do regime regular suportado para o período."] };
        }

        if (year >= 2026)
        {
            if (context.Treatment is null)
            {
                complete = false;
                warnings.Add("Confirme o tratamento tributário da operação antes de usar o resultado.");
            }

            Add(TaxCode.Cbs, year == 2026 ? 0.9m : null, sourceArticle: year == 2026 ? "Art. 346" : "Arts. 14 e 347");
            Add(TaxCode.IbsState, year switch { 2026 => 0.1m, 2027 or 2028 => 0.05m, _ => null }, sourceArticle: "Arts. 343, 344 e 349");
            Add(TaxCode.IbsCity, year switch { 2026 => 0m, 2027 or 2028 => 0.05m, _ => null }, sourceArticle: "Arts. 343, 344 e 349");
        }

        if (year >= 2027 && context.SelectiveApplicable != false)
            Add(TaxCode.Selective);
        if (calendar.LegacyShare > 0)
            Add(context.Kind == OperationKind.Mercadoria ? TaxCode.Icms : TaxCode.Iss, legacyFactor: calendar.LegacyShare);
        if (year <= 2026)
        {
            Add(TaxCode.Pis);
            Add(TaxCode.Cofins);
        }

        if (context.Kind == OperationKind.Mercadoria && (year <= 2026 || context.IpiZfmException != false))
            Add(TaxCode.Ipi);

        if (year == 2026 && context.AccessoryObligationsMet is null)
            warnings.Add("A dispensa de IBS e CBS em 2026 depende do cumprimento das obrigações acessórias. Informe a situação para calcular o valor sem compensações.");
        if (year == 2026 && context.AccessoryObligationsMet == false)
            warnings.Add("Valores de 2026 antes de eventual compensação com PIS/Cofins, conforme art. 348.");

        return new() { OperationDate = context.OperationDate, Lines = lines, Warnings = warnings, Complete = complete };

        void Add(TaxCode code, decimal? statutoryRate = null, decimal legacyFactor = 1, string? sourceArticle = null)
        {
            bool reformTax = code is TaxCode.Cbs or TaxCode.IbsState or TaxCode.IbsCity;
            var applicableRules = rules.Where(rule => rule.Code == code && Matches(rule, context)).ToArray();
            var mostSpecific = applicableRules.GroupBy(Specificity).OrderByDescending(group => group.Key).FirstOrDefault();
            if (statutoryRate != 0 && mostSpecific?.Count() > 1 && !context.Parameters.ContainsKey(code))
            {
                Missing($"Há regras conflitantes com a mesma especificidade para {code}.");
                return;
            }

            var rule = mostSpecific?.First();
            var scenario = context.Parameters.GetValueOrDefault(code);
            var rate = statutoryRate ?? scenario?.Rate ?? rule?.Rate;
            if (year >= 2029 && code == TaxCode.IbsCity && string.Equals(context.DestinationState, "DF", StringComparison.OrdinalIgnoreCase))
            {
                lines.Add(new(code, context.OperationValue, 0, 0, 0, 0, "IBS do DF informado no componente estadual (arts. 14 e 349 da LC 214/2025)", null, false, false));
                return;
            }
            if (rate is null || (reformTax && rate != 0 && context.Treatment == FiscalTreatment.Parametrizado && scenario is null && rule?.Classification is null))
            {
                Missing($"Informe uma alíquota aplicável para {code}, inclusive zero quando cabível.");
                return;
            }

            var reduction = rate == 0 ? 0 : scenario?.Reduction ?? rule?.Reduction ?? 0;
            if (code == TaxCode.Cbs && year is 2027 or 2028)
                rate = Math.Max(0, rate.Value - 0.1m);
            var effectiveRate = rate.Value * legacyFactor * (1 - reduction / 100m);
            var taxableBase = scenario?.Base ?? (reformTax ? reformBase : context.OperationValue);
            var value = Money(taxableBase * effectiveRate / 100m);
            decimal? payable = reformTax && year == 2026 && effectiveRate != 0
                ? context.AccessoryObligationsMet switch { true => 0m, false => value, null => null }
                : value;
            var reference = scenario is not null ? "Premissa informada na simulação" : rule?.LegalBasis
                ?? $"{sourceArticle} da LC 214/2025";
            if (statutoryRate is not null && (scenario is not null || rule is not null))
                reference += $"; alíquota nominal fixada pelos {sourceArticle} da LC 214/2025";
            var dispensed = reformTax && year == 2026 && context.AccessoryObligationsMet == true;
            lines.Add(new(code, taxableBase, effectiveRate, reduction, value, payable, reference,
                scenario is null ? rule?.Id : null, dispensed, scenario?.Base is not null || (reformTax && context.BaseComposition is not null)));
        }

        void Missing(string message)
        {
            complete = false;
            warnings.Add(message);
        }
    }

    public static string Digits(string? value) => string.Concat((value ?? "").Where(char.IsAsciiDigit));
    public static bool ValidState(string? state) => state is { Length: 2 } && States.Contains($"|{state.ToUpperInvariant()}|", StringComparison.Ordinal);
    public static decimal Money(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    private static bool Matches(TaxRule rule, TaxCalculationContext context) =>
        rule.CompanyId == context.CompanyId && context.OperationDate >= rule.StartsOn && context.OperationDate <= rule.EndsOn &&
        (rule.DestinationState is null || rule.DestinationState.Equals(context.DestinationState, StringComparison.OrdinalIgnoreCase)) &&
        (rule.DestinationCityCode is null || rule.DestinationCityCode == context.DestinationCityCode) &&
        (rule.Ncm is null || rule.Ncm == Digits(context.Ncm)) &&
        (rule.Classification is null || rule.Classification == context.Classification) &&
        (rule.Cfop is null || rule.Cfop == context.Cfop);

    private static int Specificity(TaxRule rule) =>
        (rule.DestinationCityCode is null ? 0 : 1) + (rule.DestinationState is null ? 0 : 1) +
        (rule.Ncm is null ? 0 : 1) + (rule.Classification is null ? 0 : 1) + (rule.Cfop is null ? 0 : 1);

    private static void Validate(TaxCalculationContext context)
    {
        if (context.OperationDate.Year < 2000 || context.OperationValue is < 0 or > 1_000_000_000_000m ||
            !Enum.IsDefined(context.Kind) || !Enum.IsDefined(context.Direction) || !Enum.IsDefined(context.Regime) ||
            (context.Treatment is { } treatment && !Enum.IsDefined(treatment)) ||
            context.Parameters is null || context.Parameters.Any(pair => !Enum.IsDefined(pair.Key) ||
                pair.Value is null || pair.Value.Rate is < 0 or > 100m || pair.Value.Reduction is < 0 or > 100m ||
                pair.Value.Base is < 0 or > 1_000_000_000_000m))
            throw new FiscalInputException("Verifique a data, os valores e os percentuais informados.");

        if (context.BaseComposition is { } composition &&
            (context.OperationDate.Year < 2026 || (context.OperationDate.Year > 2032 && composition.LegacyTaxes != 0) ||
             new[] { composition.GrossAmount, composition.IbsAndCbs, composition.Ipi, composition.UnconditionalDiscount,
                composition.DocumentedReimbursements, composition.LegacyTaxes, composition.PublicLightingContribution }
             .Any(value => value is < 0 or > 1_000_000_000_000m)))
            throw new FiscalInputException("Verifique as parcelas da base de IBS/CBS e suas vigências.");

        if ((!string.IsNullOrWhiteSpace(context.Classification) &&
             (context.Classification.Length != 6 || !context.Classification.All(char.IsAsciiDigit))) ||
            (!string.IsNullOrWhiteSpace(context.Cfop) &&
             (context.Cfop.Length != 4 || !context.Cfop.All(char.IsAsciiDigit))))
            throw new FiscalInputException("Verifique o cClassTrib de seis dígitos e o CFOP de quatro dígitos.");

        if ((!string.IsNullOrEmpty(context.OriginState) && !ValidState(context.OriginState)) ||
            (!string.IsNullOrEmpty(context.DestinationState) && !ValidState(context.DestinationState)) ||
            (context.DestinationCityCode != 0 && context.DestinationCityCode is < 1000000 or > 9999999))
            throw new FiscalInputException("Verifique a UF e o código IBGE do município.");
    }
}
