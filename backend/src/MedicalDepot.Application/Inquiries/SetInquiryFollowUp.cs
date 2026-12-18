using System.Globalization;
using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Audit;
using MedicalDepot.Application.Common;
using MedicalDepot.Application.Reports;
using MedicalDepot.Domain.Audit;
using MedicalDepot.Domain.Inquiries;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Inquiries;

/// <param name="FollowUpOn">A <c>yyyy-MM-dd</c> date, or <c>null</c> (or absent) to clear the follow-up.</param>
public record SetInquiryFollowUpRequest(string? FollowUpOn);

/// <summary>
/// Sets, replaces or clears the day to call an inquiry's customer back (a Philippine calendar day, from today up to a year
/// ahead). A closed inquiry has no follow-up: it can be cleared but not set.
/// </summary>
public sealed class SetInquiryFollowUp(IAppDbContext db, TimeProvider clock, IAuditLog audit)
{
    public const int MaxDaysAhead = 365;

    public async Task<Result<InquiryDto>> ExecuteAsync(Guid id, SetInquiryFollowUpRequest request)
    {
        DateOnly? date = null;
        if (request.FollowUpOn is not null)
        {
            if (!DateOnly.TryParseExact(request.FollowUpOn, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
                return new ValidationErrors().Add("followUpOn", "Date is invalid.");

            var today = PhilippineTime.DateOf(clock.GetUtcNow());
            if (parsed < today) return new ValidationErrors().Add("followUpOn", "Pick today or a later date.");
            if (parsed > today.AddDays(MaxDaysAhead)) return new ValidationErrors().Add("followUpOn", "Pick a date within a year.");
            date = parsed;
        }

        // Lock the row first, then read: a close or sale of this inquiry is either committed and seen below (so a date is
        // refused), or waits for this change to commit and clears it afterwards. Same lock order as a status change.
        await using var transaction = await db.BeginTransactionAsync();
        await db.LockInquiryAsync(id);

        var inquiry = await db.Inquiries.WithItemsAndSale().FirstOrDefaultAsync(i => i.Id == id);
        if (inquiry is null) return Result<InquiryDto>.NotFound();

        if (date is not null && inquiry.Status == InquiryStatus.Closed)
            return Result<InquiryDto>.Conflict("A closed inquiry has no follow-up.");

        var previous = inquiry.FollowUpOn;
        inquiry.FollowUpOn = date;
        // Setting the date it already has, or clearing a date that was never set, changes nothing and records nothing.
        var changes = new ChangeSet().Add("Follow-up date", previous is { } p ? AuditText.Iso(p) : null, date is { } d ? AuditText.Iso(d) : null);
        if (changes.Any)
            audit.Record(new AuditRecord(
                AuditAreas.Inquiries,
                date is not null ? "inquiry.followup_set" : "inquiry.followup_cleared",
                date is { } on ? $"Set a follow-up for {inquiry.CustomerName} on {AuditText.Day(on)}" : $"Cleared the follow-up for {inquiry.CustomerName}",
                "Inquiry", inquiry.Id.ToString(), inquiry.CustomerName, changes.ToList()));
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return InquiryDto.From(inquiry, (await InquiryQueries.NotesFor(db, [id]))[id]);
    }
}
