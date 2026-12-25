namespace MedicalDepot.Domain.Catalog;

public enum ProductType
{
    Pharmacy = 1,
    MedicalEquipment = 2,
}

public class Product
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Sku { get; set; } = "";
    public string Name { get; set; } = "";
    public string Slug { get; set; } = "";
    public string? GenericName { get; set; }
    public string? Manufacturer { get; set; }
    public string? Description { get; set; }
    public Guid CategoryId { get; set; }
    public Category? Category { get; set; }
    public ProductType ProductType { get; set; }
    public decimal Price { get; set; }
    public decimal CostPrice { get; set; }
    public bool IsPrescriptionOnly { get; set; }
    public bool IsPublished { get; set; }
    public bool TracksExpiry { get; set; }

    /// <summary>Whether the senior citizen / PWD discount applies to this product.</summary>
    public bool SeniorPwdDiscount { get; set; }
    public string? ImageUrl { get; set; }

    /// <summary>When the uploaded photo was last set; null when there is none. It also versions the photo's address.</summary>
    public DateTimeOffset? PhotoUpdatedAt { get; set; }
    public int ReorderLevel { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
