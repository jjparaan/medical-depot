using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;

namespace MedicalDepot.Application.Notifications;

/// <summary>
/// Marks every unread notification of the signed-in user read: all of them, not only the first 50 the list returns, because the
/// badge counts them all. Not audited (exempt in AuditGuardTests): it is personal screen state.
/// </summary>
public sealed class MarkAllNotificationsRead(IAppDbContext db, ISystemSettings settings, TimeProvider clock, IPermissionStore permissions)
{
    public async Task<Result<bool>> ExecuteAsync(CurrentUser user)
    {
        if (string.IsNullOrEmpty(user.Id)) return Result<bool>.Unauthorized("Sign in again.");
        var kinds = NotificationFeed.KindsFor(permissions, user.Roles);
        if (kinds.Count == 0) return true;

        var live = await NotificationFeed.LiveAsync(db, settings, clock, kinds);
        var read = (await NotificationFeed.ReadsAsync(db, user.Id, kinds)).Select(r => (r.Kind, r.SubjectId)).ToHashSet();
        var unread = live.Select(i => (i.Kind, i.SubjectId)).Where(k => !read.Contains(k));
        await NotificationFeed.AddReadsAsync(db, user.Id, unread, clock.GetUtcNow());
        return true;
    }
}
