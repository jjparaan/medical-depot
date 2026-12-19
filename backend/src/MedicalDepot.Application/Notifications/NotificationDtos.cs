namespace MedicalDepot.Application.Notifications;

/// <summary>
/// One bell notification. The server sends names and numbers, never a sentence; the front end writes the text. Days: for
/// batch-expired the days since expiry, for batch-soon the days left, for follow-up the days overdue (0 = due today).
/// Quantity: the lot's units for the batch kinds, units on hand for low-stock.
/// </summary>
public record NotificationItem(
    string Kind,
    Guid SubjectId,
    bool Read,
    Guid? ProductId,
    string? ProductName,
    string? LotNumber,
    int? Days,
    int? Quantity,
    int? ReorderLevel,
    string? CustomerName);

/// <summary>The bell: at most <see cref="GetNotifications.MaxItems"/> items, while both counts cover every shown item.</summary>
public record NotificationsDto(IReadOnlyList<NotificationItem> Items, int UnreadCount, int TotalCount);

public record NotificationKey(string? Kind, Guid SubjectId);

public record NotificationReadRequest(IReadOnlyList<NotificationKey>? Items);
