using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using back.TaxCore;

namespace back.Application.Fiscal;

public sealed record ImportedDocument(string AccessKey, DateOnly IssuedOn, FiscalDirection Direction, decimal Total,
    bool NormalIssuer, string OriginState, string DestinationState, int DestinationCityCode,
    IReadOnlyList<ImportedItem> Items, IReadOnlyList<FiscalFinding> Findings);
public sealed record ImportedItem(int Number, string Code, string Ncm, string Cfop, string Classification, string Cst,
    decimal? Base, bool SpecialAdjustment, IReadOnlyList<DeclaredTax> Taxes);
public sealed record DeclaredTax(TaxCode Tax, decimal? Rate, decimal? EffectiveRate, decimal? Amount);

public static class FiscalXml
{
    private static readonly XNamespace Nfe = "http://www.portalfiscal.inf.br/nfe";

    public static ImportedDocument Parse(string xml, string companyTaxId, Guid companyId, Guid documentId)
    {
        if (string.IsNullOrWhiteSpace(xml) || xml.Length > 2_000_000)
            throw new FiscalInputException("Informe um XML de até 2 milhões de caracteres.");

        using var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = 2_000_000
        });
        var root = XDocument.Load(reader).Root;
        var invoice = root?.Name == Nfe + "NFe" ? root : root?.Name == Nfe + "nfeProc" ? root.Element(Nfe + "NFe") : null;
        var info = invoice?.Element(Nfe + "infNFe") ?? throw new FiscalInputException("XML de NF-e/NFC-e inválido.");
        var id = (string?)info.Attribute("Id");
        var identification = info.Element(Nfe + "ide");
        var date = Value(identification, "dhEmi");
        var operation = Value(identification, "tpNF");
        if (id is null || !id.StartsWith("NFe", StringComparison.Ordinal) || !ValidAccessKey(id[3..]) ||
            date.Length < 10 || !DateOnly.TryParseExact(date[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var issued) ||
            operation is not ("0" or "1") || Value(identification, "mod") is not ("55" or "65"))
            throw new FiscalInputException("A chave, a data, o modelo ou o tipo de operação do XML é inválido.");

        var issuerInfo = info.Element(Nfe + "emit");
        var issuer = NormalizeTaxId(Value(issuerInfo, "CNPJ"));
        var recipientInfo = info.Element(Nfe + "dest");
        var recipient = NormalizeTaxId(Value(recipientInfo, "CNPJ"));
        if (companyTaxId != issuer && companyTaxId != recipient)
            throw new FiscalInputException("O CNPJ informado não consta como emitente ou destinatário.");
        var purchase = companyTaxId == issuer ? operation == "0" : operation == "1";
        var total = Number(info.Element(Nfe + "total")?.Element(Nfe + "ICMSTot"), "vNF")
            ?? throw new FiscalInputException("Total da NF-e ausente.");

        var origin = Value(issuerInfo?.Element(Nfe + "enderEmit"), "UF");
        var delivery = info.Element(Nfe + "entrega") ?? recipientInfo?.Element(Nfe + "enderDest");
        var destination = Value(delivery, "UF");
        var city = int.TryParse(Value(delivery, "cMun"), out var municipality) ? municipality : 0;
        var normalIssuer = Value(issuerInfo, "CRT") == "3" && Value(identification, "finNFe") == "1" && operation == "1";

        var items = new List<ImportedItem>();
        var numbers = new HashSet<int>();
        var findings = new List<FiscalFinding>();
        foreach (var detail in info.Elements(Nfe + "det"))
        {
            if (!int.TryParse((string?)detail.Attribute("nItem"), out var number) || number <= 0 || !numbers.Add(number))
                throw new FiscalInputException("Numeração de itens inválida ou repetida.");

            var product = detail.Element(Nfe + "prod");
            var taxes = detail.Element(Nfe + "imposto");
            var group = taxes?.Element(Nfe + "IBSCBS");
            var regular = group?.Element(Nfe + "gIBSCBS");
            var ncm = Value(product, "NCM");
            var cfop = Value(product, "CFOP");
            var classification = Value(group, "cClassTrib");
            var cst = Value(group, "CST");
            var taxableBase = Number(regular, "vBC");

            if (!Code(ncm, 8) && ncm != "00")
                Finding("Alta", "Formato de NCM inválido ou ausente.");
            if (!Code(cfop, 4))
                Finding("Alta", "Formato de CFOP inválido ou ausente.");
            if (group is not null && (!Code(cst, 3) || !Code(classification, 6) || !classification.StartsWith(cst, StringComparison.Ordinal)))
                Finding("Alta", "CST e cClassTrib ausentes ou com prefixos incompatíveis.");
            if (regular is not null && taxableBase is null)
                Finding("Alta", "Grupo regular de IBS/CBS sem base declarada.");

            var declared = new List<DeclaredTax>();
            Read(TaxCode.IbsState, regular?.Element(Nfe + "gIBSUF"), "pIBSUF", "vIBSUF");
            Read(TaxCode.IbsCity, regular?.Element(Nfe + "gIBSMun"), "pIBSMun", "vIBSMun");
            Read(TaxCode.Cbs, regular?.Element(Nfe + "gCBS"), "pCBS", "vCBS");
            Read(TaxCode.Selective, taxes?.Element(Nfe + "IS"), "pIS", "vIS");

            var specialAdjustment = regular?.Descendants().Any(node =>
                node.Name == Nfe + "gDif" || node.Name == Nfe + "gDevTrib" || node.Name == Nfe + "gTribRegular") == true;
            items.Add(new(number, Value(product, "cProd"), ncm, cfop, classification, cst, taxableBase, specialAdjustment, declared));

            void Read(TaxCode tax, XElement? node, string rateElement, string amountElement)
            {
                if (node is null)
                    return;
                var nominal = Number(node, rateElement);
                var reduced = Number(node.Element(Nfe + "gRed"), "pAliqEfet");
                var amount = Number(node, amountElement);
                declared.Add(new(tax, nominal, reduced ?? nominal, amount));
                if (tax != TaxCode.Selective && taxableBase is { } basis && (reduced ?? nominal) is { } rate && amount is { } value &&
                    node.Element(Nfe + "gDif") is null && node.Element(Nfe + "gDevTrib") is null &&
                    Math.Abs(TaxCalculationService.Money(basis * rate / 100) - value) > 0.01m)
                    Finding("Alta", $"Valor de {tax} diverge da base e da alíquota declaradas.");
            }

            void Finding(string severity, string message) => findings.Add(new()
            {
                Id = Guid.NewGuid(), DocumentId = documentId, CompanyId = companyId, Item = number,
                Severity = severity, Message = message
            });
        }

        if (items.Count == 0)
            throw new FiscalInputException("O documento não contém itens.");
        return new(id[3..], issued, purchase ? FiscalDirection.Compra : FiscalDirection.Venda, total, normalIssuer, origin, destination, city, items, findings);
    }

    public static IEnumerable<FiscalFinding> CheckReferenceValidity(ImportedDocument document, Guid documentId,
        Guid companyId, IReadOnlyList<FiscalReference> references)
    {
        var index = references.ToLookup(row => (row.Kind, row.Code));
        foreach (var item in document.Items)
        {
            foreach (var (kind, code) in new[] { (FiscalReferenceKind.Ncm, item.Ncm),
                         (FiscalReferenceKind.Classificacao, item.Classification), (FiscalReferenceKind.Cfop, item.Cfop) })
            {
                if (!index.Contains((kind, code)) ||
                    index[(kind, code)].Any(row => row.StartsOn <= document.IssuedOn && (row.EndsOn is null || row.EndsOn >= document.IssuedOn)))
                    continue;
                yield return new()
                {
                    Id = Guid.NewGuid(), CompanyId = companyId, DocumentId = documentId, Item = item.Number,
                    Severity = "Revisão", Message = $"O cadastro de {kind} {code} não tem vigência na data do documento."
                };
            }
        }
    }

    public static IReadOnlyList<FiscalFinding> CompareRates(ImportedDocument document, Guid documentId, Guid companyId, IReadOnlyList<TaxRule> rules)
    {
        var findings = new List<FiscalFinding>();
        if (!document.NormalIssuer || document.IssuedOn.Year < 2026 ||
            !TaxCalculationService.ValidState(document.OriginState) || !TaxCalculationService.ValidState(document.DestinationState) ||
            (document.DestinationCityCode != 0 && document.DestinationCityCode is < 1000000 or > 9999999))
            return findings;

        foreach (var item in document.Items)
        {
            if (!Code(item.Classification, 6) || !Code(item.Cfop, 4) ||
                !Code(item.Ncm, 8) || item.Base is not { } taxableBase || item.SpecialAdjustment)
                continue;

            var result = TaxCalculationService.Calculate(new()
            {
                CompanyId = companyId, OperationDate = document.IssuedOn, OperationValue = taxableBase, Ncm = item.Ncm,
                Cfop = item.Cfop, Classification = item.Classification, OriginState = document.OriginState,
                DestinationState = document.DestinationState, DestinationCityCode = document.DestinationCityCode,
                Treatment = item.Cst == "000" ? FiscalTreatment.Padrao : FiscalTreatment.Parametrizado
            }, rules);
            foreach (var line in result.Lines.Where(line => line.Code is TaxCode.Cbs or TaxCode.IbsState or TaxCode.IbsCity))
            {
                if (line.RuleId is null && (item.Cst != "000" || document.IssuedOn.Year > (line.Code == TaxCode.Cbs ? 2026 : 2028)))
                    continue;
                var declared = item.Taxes.SingleOrDefault(tax => tax.Tax == line.Code);
                if (declared?.EffectiveRate is { } effectiveRate && Math.Abs(effectiveRate - line.Rate) > 0.0001m)
                    findings.Add(new()
                    {
                        Id = Guid.NewGuid(), CompanyId = companyId, DocumentId = documentId, Item = item.Number,
                        Severity = "Revisão", Message = $"Alíquota efetiva de {line.Code} diverge da regra aplicável. Fundamento: {line.Source}"
                    });
            }
        }
        return findings;
    }

    public static string NormalizeTaxId(string? input) => string.Concat((input ?? "").Trim()
        .Where(character => character is not ('.' or '/' or '-'))).ToUpperInvariant();

    public static bool ValidTaxId(string taxId) => taxId.Length == 14 &&
        taxId[..12].All(character => char.IsAsciiDigit(character) || char.IsAsciiLetterUpper(character)) &&
        Code(taxId[12..], 2);

    private static bool ValidAccessKey(string key) => key.Length == 44 &&
        Code(key[..6], 6) && ValidTaxId(key.Substring(6, 14)) && Code(key[20..], 24);

    public static bool Code(string value, int length) => value.Length == length && value.All(char.IsAsciiDigit);
    private static string Value(XElement? element, string name) => element?.Element(Nfe + name)?.Value ?? "";
    private static decimal? Number(XElement? element, string name)
    {
        var value = Value(element, name);
        if (value.Length == 0)
            return null;
        if (!decimal.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount) || amount > 1_000_000_000_000m)
            throw new FiscalInputException($"Valor inválido no campo {name}.");
        return amount;
    }
}
