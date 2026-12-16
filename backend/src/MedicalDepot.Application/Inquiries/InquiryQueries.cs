using MedicalDepot.Domain.Inquiries;
using MedicalDepot.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Inquiries;

internal static class InquiryQueries
{
    /// <summary>
    /// Loads the lines, the notes and the completed sale (if any) with its lines. Not split into several queries: AsSplitQuery lives in
    /// EF Core Relational, which the Application layer must not reference; one inquiry has a handful of lines on each side.
    /// </summary>
    public static IQueryable<Inquiry> WithItemsAndSale(this IQueryable<Inquiry> query) => query
        .Include(i => i.Items)
        .Include(i => i.Notes)
        .Include(i => i.Sales.Where(s => s.Status == SaleStatus.Completed)).ThenInclude(s => s.Lines);
}
