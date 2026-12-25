namespace MedicalDepot.Domain.Catalog;

/// <summary>A product's photo, apart from the product so that lists never load it.</summary>
public class ProductPhoto
{
    public Guid ProductId { get; set; }
    public byte[] Content { get; set; } = [];
    public string ContentType { get; set; } = "";
}
