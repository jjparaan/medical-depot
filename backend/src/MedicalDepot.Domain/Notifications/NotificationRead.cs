namespace MedicalDepot.Domain.Notifications;

/// <summary>
/// One person has read one notification. Notifications themselves are derived live and never stored; this record is the only
/// state. It is removed when the notification's problem clears, so a recurrence shows as unread again. No foreign keys: the
/// user id is an identity string (users are deactivated, never deleted) and the subject may be a batch, a product or an inquiry.
/// </summary>
public class NotificationRead
{
    public string UserId { get; set; } = "";
    public string Kind { get; set; } = "";
    public Guid SubjectId { get; set; }

    /// <summary>When it was first read; reading it again never moves it, so its retention is not extended.</summary>
    public DateTimeOffset ReadAt { get; set; }
}
