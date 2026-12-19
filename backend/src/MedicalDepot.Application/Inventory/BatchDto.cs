namespace MedicalDepot.Application.Inventory;

public enum BatchStatus { Ok, ExpiringSoon, Expired }

public record BatchDto(Guid Id, string LotNumber, DateOnly? ExpiryDate, int Quantity, BatchStatus Status);

/// <summary>The editable parts of a batch.</summary>
public record BatchRequest(string? LotNumber, DateOnly? ExpiryDate);
