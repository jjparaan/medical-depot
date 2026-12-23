namespace MedicalDepot.Domain.Notifications;

/// <summary>
/// The kinds of bell notification, as sent on the wire and stored in <see cref="NotificationRead.Kind"/> (at most 20 characters).
/// A notification is a kind plus the id of its subject: a batch, a product or an inquiry.
/// </summary>
public static class NotificationKinds
{
    /// <summary>An inquiry whose status is still New. Subject: the inquiry.</summary>
    public const string NewInquiry = "new-inquiry";

    /// <summary>A batch with stock whose expiry date is before today. Subject: the batch.</summary>
    public const string BatchExpired = "batch-expired";

    /// <summary>A batch with stock that expires from today to today plus the alert days. Subject: the batch.</summary>
    public const string BatchSoon = "batch-soon";

    /// <summary>A product whose stock on hand is at or below its reorder level. Subject: the product.</summary>
    public const string LowStock = "low-stock";

    /// <summary>An inquiry due for a call back (follow-up date today or earlier, not Closed). Subject: the inquiry.</summary>
    public const string FollowUp = "follow-up";

    /// <summary>Every kind, in the bell's display order.</summary>
    public static readonly IReadOnlyList<string> All = [NewInquiry, BatchExpired, BatchSoon, LowStock, FollowUp];
}
