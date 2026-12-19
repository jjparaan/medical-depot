using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Settings;

namespace MedicalDepot.Application.Notifications;

/// <summary>
/// The admin bell: one notification per live problem the caller may open, each unread, read (inside the retention hours) or
/// hidden (read longer ago; it stays hidden while the problem lasts). It also deletes everyone's records of problems that
/// cleared (limited to the kinds the caller may see, which are the ones whose live set was computed), which is housekeeping of
/// personal screen state, not a business change, so the "Get" (read) name is right for the audit guard.
/// </summary>
public sealed class GetNotifications(IAppDbContext db, ISystemSettings settings, TimeProvider clock, IPermissionStore permissions)
{
    public const int MaxItems = 50;

    public async Task<Result<NotificationsDto>> ExecuteAsync(CurrentUser user)
    {
        if (string.IsNullOrEmpty(user.Id)) return Result<NotificationsDto>.Unauthorized("Sign in again.");
        var kinds = NotificationFeed.KindsFor(permissions, user.Roles);
        if (kinds.Count == 0) return new NotificationsDto([], 0, 0);

        var live = await NotificationFeed.LiveAsync(db, settings, clock, kinds);
        var reads = await NotificationFeed.ReadsAsync(db, user.Id, kinds);
        // Housekeeping for everyone, not only the caller: the live set is global, so a fixed problem's records are cleared for all
        // users whenever anyone with the permission loads the bell, and its recurrence is new for each of them.
        await NotificationFeed.ForgetClearedAsync(db, await NotificationFeed.ClearedAsync(db, kinds, live));

        var readAt = reads.ToDictionary(r => (r.Kind, r.SubjectId), r => r.ReadAt);
        var cutoff = clock.GetUtcNow().AddHours(-settings.GetInt(SettingNames.NotificationReadRetentionHours));
        var shown = live
            .Where(i => !readAt.TryGetValue((i.Kind, i.SubjectId), out var at) || at > cutoff)
            .Select(i => i with { Read = readAt.ContainsKey((i.Kind, i.SubjectId)) })
            .OrderBy(i => i.Read) // a stable sort: each half keeps the feed's kind order
            .ToList();
        return new NotificationsDto(shown.Take(MaxItems).ToList(), shown.Count(i => !i.Read), shown.Count);
    }
}
