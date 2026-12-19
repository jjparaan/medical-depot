using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Notifications;

namespace MedicalDepot.Application.Notifications;

/// <summary>
/// Marks the given notifications read for the signed-in user. Not audited (exempt in AuditGuardTests): it is personal screen
/// state. An item that is not live and permitted for this user right now is ignored, and an item already read keeps its first
/// ReadAt, so reading again never extends its retention.
/// </summary>
public sealed class MarkNotificationsRead(IAppDbContext db, ISystemSettings settings, TimeProvider clock, IPermissionStore permissions)
{
    public const int MaxItems = 100;

    public async Task<Result<bool>> ExecuteAsync(NotificationReadRequest request, CurrentUser user)
    {
        if (string.IsNullOrEmpty(user.Id)) return Result<bool>.Unauthorized("Sign in again.");
        var items = request.Items ?? [];
        var errors = new ValidationErrors();
        if (items.Count == 0) errors.Add("items", "Choose at least one notification.");
        else if (items.Count > MaxItems) errors.Add("items", $"Mark at most {MaxItems} notifications at a time.");
        else
            for (var i = 0; i < items.Count; i++)
                if (items[i]?.Kind is not { } kind || !NotificationKinds.All.Contains(kind))
                    errors.Add($"items[{i}].kind", "Unknown notification kind.");
        if (errors.Any) return errors;

        var kinds = NotificationFeed.KindsFor(permissions, user.Roles);
        var live = (await NotificationFeed.LiveAsync(db, settings, clock, kinds)).Select(i => (i.Kind, i.SubjectId)).ToHashSet();
        var read = (await NotificationFeed.ReadsAsync(db, user.Id, kinds)).Select(r => (r.Kind, r.SubjectId)).ToHashSet();
        var toAdd = items.Select(i => (Kind: i.Kind!, i.SubjectId)).Distinct().Where(k => live.Contains(k) && !read.Contains(k));
        await NotificationFeed.AddReadsAsync(db, user.Id, toAdd, clock.GetUtcNow());
        return true;
    }
}
