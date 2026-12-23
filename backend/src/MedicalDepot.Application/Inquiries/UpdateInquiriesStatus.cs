using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Audit;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Audit;
using MedicalDepot.Domain.Inquiries;
using MedicalDepot.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Inquiries;

public record UpdateInquiriesStatusRequest(List<Guid> Ids, InquiryStatus Status);

public record UpdateInquiriesStatusResult(int Updated);

/// <summary>Moves several inquiries to one status in a single save (for example everything a customer asked, once contacted).</summary>
public sealed class UpdateInquiriesStatus(IAppDbContext db, IAuditLog audit)
{
    public const int MaxIds = 200;
    private const int NamesListed = 10;

    public async Task<Result<UpdateInquiriesStatusResult>> ExecuteAsync(UpdateInquiriesStatusRequest request)
    {
        var errors = new ValidationErrors();
        if (!Enum.IsDefined(request.Status)) errors.Add("status", "Status is invalid.");
        var ids = request.Ids?.Distinct().ToList() ?? [];
        if (ids.Count == 0) errors.Add("ids", "Select at least one inquiry.");
        else if (ids.Count > MaxIds) errors.Add("ids", $"Select at most {MaxIds} inquiries at a time.");
        if (errors.Any) return errors;

        // Lock every inquiry first, in ascending id order (inquiry rows before product rows, everywhere), then check and write.
        await using var transaction = await db.BeginTransactionAsync();
        foreach (var id in ids.Order()) await db.LockInquiryAsync(id);

        var inquiries = await db.Inquiries.Where(i => ids.Contains(i.Id)).ToListAsync();
        if (request.Status != InquiryStatus.Closed)
        {
            var sold = await db.Sales
                .Where(s => s.InquiryId != null && ids.Contains(s.InquiryId.Value) && s.Status == SaleStatus.Completed)
                .Select(s => s.InquiryId).Distinct().CountAsync();
            if (sold > 0)
                return Result<UpdateInquiriesStatusResult>.Conflict($"{sold} of the selected inquiries are sold. Void their sales before reopening.");
        }

        // Only the inquiries whose status really changes are reported; if none do, nothing is recorded.
        var changed = inquiries.Where(i => i.Status != request.Status).ToList();
        foreach (var inquiry in inquiries)
        {
            inquiry.Status = request.Status;
            if (request.Status == InquiryStatus.Closed) inquiry.FollowUpOn = null;
        }
        if (changed.Count > 0) audit.Record(BulkEntry(changed, request.Status));
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return new UpdateInquiriesStatusResult(inquiries.Count);
    }

    /// <summary>One entry for the whole bulk: how many, the new status, and the customers (oldest inquiry first, each name once).</summary>
    private static AuditRecord BulkEntry(List<Inquiry> changed, InquiryStatus status)
    {
        var names = changed.OrderBy(i => i.CreatedAt).ThenBy(i => i.CustomerName, StringComparer.Ordinal).ThenBy(i => i.Id)
            .Select(i => i.CustomerName).Distinct().ToList();
        var listed = string.Join(", ", names.Take(NamesListed));
        var more = names.Count > NamesListed ? $" and {names.Count - NamesListed} more" : "";
        var count = changed.Count == 1 ? "1 inquiry" : $"{changed.Count} inquiries";
        return new AuditRecord(
            AuditAreas.Inquiries, "inquiry.status_changed", $"Marked {count} as {status}: {listed}{more}");
    }
}
