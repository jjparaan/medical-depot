namespace MedicalDepot.Domain.Purchasing;

/// <summary>Someone the shop buys from. Never deleted, only deactivated, so past orders keep their supplier.</summary>
public class Supplier
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";

    /// <summary>The name trimmed and upper-cased: two suppliers may not share it.</summary>
    public string NameKey { get; set; } = "";
    public string? ContactPerson { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Notes { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
}
