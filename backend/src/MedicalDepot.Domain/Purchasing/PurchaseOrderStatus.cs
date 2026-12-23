namespace MedicalDepot.Domain.Purchasing;

public enum PurchaseOrderStatus
{
    Draft = 1,
    Ordered = 2,
    PartlyReceived = 3,
    Received = 4,
    Cancelled = 5,
}
