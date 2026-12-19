using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Audit;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Audit;
using MedicalDepot.Domain.Inquiries;
using MedicalDepot.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Inquiries;

public record UpdateInquiryStatusRequest(InquiryStatus Status);

/// <summary>Moves an inquiry to another status.</summary>
public sealed class UpdateInquiryStatus(IAppDbContext db, IAuditLog audit)
{
    public async Task<Result<InquiryDto>> ExecuteAsync(Guid id, UpdateInquiryStatusRequest request)
    {
        if (!Enum.IsDefined(request.Status))
            return new ValidationErrors().Add("status", "Status is invalid.");

        // Lock the row first (lock order: inquiry rows, then product rows), then read: a sale of this inquiry is either
        // committed and seen below, or waits for this change to commit and closes the inquiry afterwards.
        await using var transaction = await db.BeginTransactionAsync();
        await db.LockInquiryAsync(id);

        var inquiry = await db.Inquiries.WithItemsAndSale().FirstOrDefaultAsync(i => i.Id == id);
        if (inquiry is null) return Result<InquiryDto>.NotFound();

        if (request.Status != InquiryStatus.Closed && inquiry.Sales.Any(s => s.Status == SaleStatus.Completed))
            return Result<InquiryDto>.Conflict("Void the sale before reopening this inquiry.");

        var changes = new ChangeSet().Add("Status", inquiry.Status, request.Status);
        inquiry.Status = request.Status;
        if (request.Status == InquiryStatus.Closed) inquiry.FollowUpOn = null;
        // A request that leaves the status as it is changes nothing, so it records nothing. Closing also clears the follow-up;
        // the status entry covers that.
        if (changes.Any)
            audit.Record(new AuditRecord(
                AuditAreas.Inquiries, "inquiry.status_changed", $"Marked {inquiry.CustomerName}'s inquiry as {request.Status}",
                "Inquiry", inquiry.Id.ToString(), inquiry.CustomerName, changes.ToList()));
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return InquiryDto.From(inquiry, (await InquiryQueries.NotesFor(db, [id]))[id]);
    }
}
