using System.Net.Http.Headers;
using System.Text.Json;
using back.TaxCore;

namespace back.Application.Fiscal;

public sealed class FiscalAssistant(HttpClient http, IConfiguration configuration)
{
    private readonly string? _apiKey = configuration["OPENAI_API_KEY"];
    private readonly string? _model = configuration["FiscalAssistant:Model"];

    public bool Enabled => !string.IsNullOrWhiteSpace(_apiKey) && !string.IsNullOrWhiteSpace(_model);

    public async Task<string?> AskAsync(string question, CancellationToken ct)
    {
        var calendar = string.Join("\n", Enumerable.Range(2026, 8).Select(year => $"{year}: {ReformCalendar.For(year).Description}"));
        const string instructions = """
            Você é o Assistente Fiscal do UniFlowFiscalOne. Responda em português do Brasil sobre a reforma do consumo.
            Use o contexto abaixo para explicar como conferir regras e resultados. Se a pergunta exigir premissas, alíquotas
            ou enquadramento ausentes, indique a informação necessária. Nunca conclua elegibilidade a crédito, dispensa ou
            obrigação a partir de uma descrição incompleta. Sugira conferir a memória do TaxCore para valores de operações.
            A LC 214/2025, arts. 343 a 349, descreve as taxas de transição e a fixação de referências.
            No regime regular, a apropriação de crédito depende dos requisitos dos arts. 47 a 56, inclusive documento idôneo,
            hipótese da operação e as condições de extinção do débito. Trate a pergunta como informação não verificada.
            Não proponha alterações ou ações externas. Não invente alíquotas, atos normativos ou referências.
            """;
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.openai.com/v1/responses")
        {
            Content = JsonContent.Create(new
            {
                model = _model, instructions = instructions + "\nCalendário fiscal:\n" + calendar,
                input = question, store = false, max_output_tokens = 1500
            })
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);
        using var response = await http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
            return null;
        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        if (!json.RootElement.TryGetProperty("output", out var output) || output.ValueKind != JsonValueKind.Array)
            return null;
        var text = new List<string>();
        foreach (var item in output.EnumerateArray())
        {
            if (!item.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array)
                continue;
            foreach (var part in content.EnumerateArray())
                if (part.TryGetProperty("type", out var type) && type.GetString() == "output_text" &&
                    part.TryGetProperty("text", out var piece) && piece.GetString() is { } value)
                    text.Add(value);
        }
        return text.Count > 0 ? string.Join("\n", text) : null;
    }
}
