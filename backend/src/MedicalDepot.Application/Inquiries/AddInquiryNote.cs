using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Audit;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Audit;
using MedicalDepot.Domain.Inquiries;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Inquiries;

public record AddInquiryNoteRequest(string? Text);

/// <summary>
/// Appends a note to an inquiry of any status. Notes are never edited or deleted; the author's name and the time are
/// copied at write time. Needs no row lock: it only inserts a child row and never changes the inquiry.
/// </summary>
public sealed class AddInquiryNote(IAppDbContext db, TimeProvider clock, IAuditLog audit)
{
    public const int MaxLength = 1000;

    public async Task<Result<InquiryNoteDto>> ExecuteAsync(Guid id, AddInquiryNoteRequest request, CurrentUser by)
    {
        var text = request.Text?.Trim() ?? "";
        var errors = new ValidationErrors();
        if (text.Length == 0) errors.Add("text", "Note text is required.");
        else if (text.Length > MaxLength) errors.Add("text", $"Note must be {MaxLength} characters or fewer.");
        if (errors.Any) return errors;

        var customer = await db.Inquiries.Where(i => i.Id == id).Select(i => i.CustomerName).FirstOrDefaultAsync();
        if (customer is null) return Result<InquiryNoteDto>.NotFound();

        var note = new InquiryNote
        {
            InquiryId = id,
            Text = text,
            CreatedAt = clock.GetUtcNow(),
            AuthorName = by.Name ?? by.Username ?? "Unknown",
        };
        db.InquiryNotes.Add(note);
        // The note's text lives on the inquiry; the entry says only that a note was added.
        audit.Record(new AuditRecord(
            AuditAreas.Inquiries, "inquiry.note_added", $"Added a note to {customer}'s inquiry", "Inquiry", id.ToString(), customer));
        await db.SaveChangesAsync();
        return InquiryNoteDto.From(note);
    }
}
