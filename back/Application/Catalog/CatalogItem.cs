using System.Text.Json;
using back.Application.Catalog.DTOs;

namespace back.Application.Catalog;

public sealed class CatalogItem
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public Guid Id { get; init; }
    public string InternalCode { get; set; } = "";
    public DateTimeOffset UpdatedAt { get; set; }
    public string Data { get; set; } = "";
    public SaveProductServiceRequest Read() => JsonSerializer.Deserialize<SaveProductServiceRequest>(Data, Json)!;
    public void Write(SaveProductServiceRequest request) => Data = JsonSerializer.Serialize(request, Json);
}

public sealed class CatalogCostEntry
{
    public Guid Id { get; init; }
    public Guid ItemId { get; init; }
    public DateTimeOffset RecordedAt { get; init; }
    public decimal Total { get; init; }
}
