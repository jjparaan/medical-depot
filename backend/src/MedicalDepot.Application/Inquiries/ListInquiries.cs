using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Inquiries;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Inquiries;

public record InquiryQuery(InquiryStatus? Status, int Page, int PageSize, string? Search = null);

/// <summary>One page of inquiries, newest first, optionally only those with a given status or whose name, phone or email contains the search text.</summary>
public sealed class ListInquiries(IAppDbContext db, ITextSearch search)
{
    public async Task<Result<PagedResult<InquiryDto>>> ExecuteAsync(InquiryQuery request)
    {
        var (page, pageSize) = Paging.Normalize(request.Page, request.PageSize);

        var query = db.Inquiries.AsNoTracking().AsQueryable();
        if (request.Status is { } s) query = query.Where(i => i.Status == s);

        if (!string.IsNullOrWhiteSpace(request.Search))
            query = search.WhereAnyContains(query, request.Search.Trim(), i => i.CustomerName, i => i.Phone, i => i.Email);

        var total = await query.CountAsync();
        var rows = await query
            .OrderByDescending(i => i.CreatedAt).ThenByDescending(i => i.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Include(i => i.Items)
            .ToListAsync();
        return new PagedResult<InquiryDto>(rows.Select(InquiryDto.From).ToList(), total, page, pageSize);
    }
}
