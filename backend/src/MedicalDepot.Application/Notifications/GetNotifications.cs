using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Application.Inquiries;
using MedicalDepot.Application.Inventory;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Settings;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Notifications;

/// <summary>A group is null when the caller's permissions do not cover it (the bell hides it); 0 hides its row.</summary>
public record NotificationsDto(int? Expired, int? ExpiringSoon, int? LowStock, int? FollowUpsDue, int ExpiryAlertDays);

/// <summary>The "needs attention" counts for the admin bell, derived live and limited to what the caller may open.</summary>
public sealed class GetNotifications(IAppDbContext db, ISystemSettings settings, TimeProvider clock, IPermissionStore permissions)
{
    public async Task<Result<NotificationsDto>> ExecuteAsync(IReadOnlyList<string> roles)
    {
        var days = settings.GetInt(SettingNames.ExpiryAlertDays);
        var today = ExpiryRules.Today(clock);
        int? expired = null, soon = null, low = null, followUps = null;

        if (permissions.Has(roles, Permissions.Products))
        {
            var flagged = await ExpiryRules.FlaggedAsync(db, today, days);
            expired = flagged.Count(f => f.ExpiryDate < today);
            soon = flagged.Count(f => f.ExpiryDate >= today);
            low = await db.Products.AsNoTracking().CountAsync(p =>
                (db.StockMovements.Where(m => m.ProductId == p.Id).Sum(m => (int?)m.QuantityChange) ?? 0) <= p.ReorderLevel);
        }
        if (permissions.Has(roles, Permissions.Inquiries))
            followUps = await db.Inquiries.DueOn(today).CountAsync();

        return new NotificationsDto(expired, soon, low, followUps, days);
    }
}
