using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Application.Inquiries;
using MedicalDepot.Application.Inventory;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Inquiries;
using MedicalDepot.Domain.Notifications;
using MedicalDepot.Domain.Settings;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Notifications;

/// <summary>
/// What the bell is made of, shared by the list and the two read calls: the live notifications (derived from batches, stock and
/// inquiries with the same definitions as the dashboard and the Products filter) and the caller's read records.
/// </summary>
internal static class NotificationFeed
{
    /// <summary>The kinds the roles may see, in display order: the batch and stock kinds need products, the two inquiry kinds need inquiries.</summary>
    public static List<string> KindsFor(IPermissionStore permissions, IReadOnlyList<string> roles)
    {
        var kinds = new List<string>();
        var inquiries = permissions.Has(roles, Permissions.Inquiries);
        if (inquiries)
            kinds.Add(NotificationKinds.NewInquiry);
        if (permissions.Has(roles, Permissions.Products))
            kinds.AddRange([NotificationKinds.BatchExpired, NotificationKinds.BatchSoon, NotificationKinds.LowStock]);
        if (inquiries)
            kinds.Add(NotificationKinds.FollowUp);
        return kinds;
    }

    /// <summary>Every live notification of <paramref name="kinds"/>, unread, in display order: by kind, then each kind's own order.</summary>
    public static async Task<List<NotificationItem>> LiveAsync(IAppDbContext db, ISystemSettings settings, TimeProvider clock, IReadOnlyCollection<string> kinds)
    {
        var today = ExpiryRules.Today(clock);
        var items = new List<NotificationItem>();

        if (kinds.Contains(NotificationKinds.NewInquiry))
        {
            var fresh = await db.Inquiries.AsNoTracking().Where(i => i.Status == InquiryStatus.New)
                .OrderByDescending(i => i.CreatedAt).ThenByDescending(i => i.Id)
                .Select(i => new { i.Id, i.CustomerName })
                .ToListAsync();
            items.AddRange(fresh.Select(i => new NotificationItem(
                NotificationKinds.NewInquiry, i.Id, false, null, null, null, null, null, null, i.CustomerName)));
        }

        if (kinds.Contains(NotificationKinds.BatchExpired) || kinds.Contains(NotificationKinds.BatchSoon))
        {
            // Soonest expiry first, so each batch kind is already in its order.
            var flagged = await ExpiryRules.FlaggedAsync(db, today, settings.GetInt(SettingNames.ExpiryAlertDays));
            if (kinds.Contains(NotificationKinds.BatchExpired))
                items.AddRange(flagged.Where(f => f.ExpiryDate < today)
                    .Select(f => BatchItem(NotificationKinds.BatchExpired, f, today.DayNumber - f.ExpiryDate.DayNumber)));
            if (kinds.Contains(NotificationKinds.BatchSoon))
                items.AddRange(flagged.Where(f => f.ExpiryDate >= today)
                    .Select(f => BatchItem(NotificationKinds.BatchSoon, f, f.ExpiryDate.DayNumber - today.DayNumber)));
        }

        if (kinds.Contains(NotificationKinds.LowStock))
        {
            var low = await (
                from p in db.Products.AsNoTracking()
                let onHand = db.StockMovements.Where(m => m.ProductId == p.Id).Sum(m => (int?)m.QuantityChange) ?? 0
                where onHand <= p.ReorderLevel
                select new { p.Id, p.Name, OnHand = onHand, p.ReorderLevel })
                .ToListAsync();
            items.AddRange(low
                .OrderBy(p => p.OnHand).ThenBy(p => p.Name, StringComparer.Ordinal).ThenBy(p => p.Id)
                .Select(p => new NotificationItem(NotificationKinds.LowStock, p.Id, false, p.Id, p.Name, null, null, p.OnHand, p.ReorderLevel, null)));
        }

        if (kinds.Contains(NotificationKinds.FollowUp))
        {
            var due = await db.Inquiries.AsNoTracking().DueOn(today)
                .Select(i => new { i.Id, i.CustomerName, FollowUpOn = i.FollowUpOn!.Value })
                .ToListAsync();
            items.AddRange(due
                .OrderBy(i => i.FollowUpOn).ThenBy(i => i.CustomerName, StringComparer.Ordinal).ThenBy(i => i.Id)
                .Select(i => new NotificationItem(
                    NotificationKinds.FollowUp, i.Id, false, null, null, null, today.DayNumber - i.FollowUpOn.DayNumber, null, null, i.CustomerName)));
        }

        return items;
    }

    private static NotificationItem BatchItem(string kind, FlaggedBatch batch, int days) =>
        new(kind, batch.BatchId, false, batch.ProductId, batch.ProductName, batch.LotNumber, days, batch.Quantity, null, null);

    /// <summary>The user's read records of <paramref name="kinds"/>, not tracked.</summary>
    public static Task<List<NotificationRead>> ReadsAsync(IAppDbContext db, string userId, IReadOnlyCollection<string> kinds) =>
        db.NotificationReads.AsNoTracking().Where(r => r.UserId == userId && kinds.Contains(r.Kind)).ToListAsync();

    /// <summary>
    /// Every person's records of <paramref name="kinds"/> whose problem is not in <paramref name="live"/> any more, tracked for
    /// deletion. The live set is global (the same for everyone), so a cleared problem is cleared for all; kinds the caller did not
    /// compute are not touched, because their problems are unknown here. Matching is per kind: a batch that moved from soon to
    /// expired clears its batch-soon record while the batch is still live as batch-expired.
    /// </summary>
    public static async Task<List<NotificationRead>> ClearedAsync(IAppDbContext db, IReadOnlyCollection<string> kinds, IReadOnlyCollection<NotificationItem> live)
    {
        var cleared = new List<NotificationRead>();
        foreach (var kind in kinds)
        {
            // One array parameter per kind: the live set is small, so there is no need to batch it.
            var liveIds = live.Where(i => i.Kind == kind).Select(i => i.SubjectId).ToList();
            cleared.AddRange(await db.NotificationReads.Where(r => r.Kind == kind && !liveIds.Contains(r.SubjectId)).ToListAsync());
        }
        return cleared;
    }

    /// <summary>
    /// Deletes records whose problem has cleared, so the notification disappears and a recurrence is unread. Best effort: the rows
    /// go in one save, so if a concurrent list request already deleted any one of them the whole batch rolls back and the rest
    /// wait for the next request, which retries whatever is left.
    /// </summary>
    public static async Task ForgetClearedAsync(IAppDbContext db, IEnumerable<NotificationRead> cleared)
    {
        var rows = cleared.ToList();
        if (rows.Count == 0) return;
        db.NotificationReads.RemoveRange(rows);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another request deleted at least one of them first; the save rolled back and the next request retries.
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }

    /// <summary>
    /// Stores a read record dated <paramref name="now"/> for each key. A key another request stored first (a second tab) is a
    /// unique-key clash: that notification is already read and its first ReadAt stands.
    /// </summary>
    public static async Task AddReadsAsync(IAppDbContext db, string userId, IEnumerable<(string Kind, Guid SubjectId)> keys, DateTimeOffset now)
    {
        var reads = keys.Select(k => new NotificationRead { UserId = userId, Kind = k.Kind, SubjectId = k.SubjectId, ReadAt = now }).ToList();
        if (reads.Count == 0) return;
        db.NotificationReads.AddRange(reads);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex))
        {
            // The save was rolled back as a whole: store the rows one at a time so only the clashing ones are skipped.
            db.ChangeTracker.Clear();
            foreach (var read in reads)
            {
                db.NotificationReads.Add(read);
                try
                {
                    await db.SaveChangesAsync();
                }
                catch (DbUpdateException one) when (DbErrors.IsUniqueViolation(one))
                {
                    // Already read.
                }
                db.ChangeTracker.Clear();
            }
        }
    }
}
