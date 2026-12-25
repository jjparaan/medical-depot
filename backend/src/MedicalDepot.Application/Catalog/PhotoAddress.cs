namespace MedicalDepot.Application.Catalog;

public static class PhotoAddress
{
    /// <summary>What a DTO's <c>imageUrl</c> is: the uploaded photo, else the old link, else nothing.</summary>
    public static string? For(Guid productId, DateTimeOffset? photoUpdatedAt, string? link) =>
        photoUpdatedAt is { } at ? $"/api/catalog/products/{productId}/photo?v={at.UtcTicks}" : link;
}
