using MedicalDepot.Application.Abstractions;
using MedicalDepot.Domain.Inquiries;
using MedicalDepot.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Inquiries;

internal static class InquiryQueries
{
    /// <summary>
    /// Loads the lines and the completed sale (if any) with its lines. Not split into several queries: AsSplitQuery lives in
    /// EF Core Relational, which the Application layer must not reference; one inquiry has a handful of lines on each side.
    /// Notes are not included: they would multiply every row by the number of notes, so they come from <see cref="NotesFor"/>.
    /// </summary>
    public static IQueryable<Inquiry> WithItemsAndSale(this IQueryable<Inquiry> query) => query
        .Include(i => i.Items)
        .Include(i => i.Sales.Where(s => s.Status == SaleStatus.Completed)).ThenInclude(s => s.Lines);

    /// <summary>The notes of the given inquiries in one query of their own, grouped by inquiry. Pass them to <see cref="InquiryDto.From"/>.</summary>
    public static async Task<ILookup<Guid, InquiryNote>> NotesFor(IAppDbContext db, IReadOnlyCollection<Guid> inquiryIds, CancellationToken ct = default) =>
        (await db.InquiryNotes.AsNoTracking().Where(n => inquiryIds.Contains(n.InquiryId)).ToListAsync(ct))
        .ToLookup(n => n.InquiryId);

    /// <summary>
    /// Inquiries to call back: a follow-up date on or before <paramref name="today"/> (Philippine time) and not Closed. Every due
    /// query goes through here, so the definition lives once.
    /// </summary>
    public static IQueryable<Inquiry> DueOn(this IQueryable<Inquiry> query, DateOnly today) => query
        .Where(i => i.FollowUpOn != null && i.FollowUpOn <= today && i.Status != InquiryStatus.Closed);
}
