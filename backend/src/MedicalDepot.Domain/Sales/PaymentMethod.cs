namespace MedicalDepot.Domain.Sales;

/// <summary>How a sale was paid, as staff recorded it. The app takes no payment itself.</summary>
public enum PaymentMethod { Cash = 1, GCash = 2, Maya = 3, Card = 4, BankTransfer = 5, Other = 6 }
