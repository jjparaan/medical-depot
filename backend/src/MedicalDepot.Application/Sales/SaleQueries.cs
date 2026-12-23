using MedicalDepot.Application.Abstractions;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Sales;

internal static class SaleQueries
{
    /// <summary>Only a caller with the Sales module sees sales of earlier days; everyone else sees today's (Philippine day).</summary>
    public static bool SeesEveryDay(IPermissionStore permissions, CurrentUser user) => permissions.Has(user.Roles, Permissions.Sales);

    /// <summary>One sale as staff see it, or null when there is none (or it was sold before <paramref name="soldFrom"/>).</summary>
    public static async Task<SaleDto?> FindAsync(IAppDbContext db, Guid id, DateTimeOffset? soldFrom = null)
    {
        var sale = await db.Sales.AsNoTracking().Include(s => s.Lines).FirstOrDefaultAsync(s => s.Id == id);
        if (sale is null || sale.SoldAt < soldFrom) return null;
        return SaleDto.From(sale, await InquiryCustomerAsync(db, sale));
    }

    /// <summary>The customer name on the sale's inquiry; null when it has no inquiry.</summary>
    public static async Task<string?> InquiryCustomerAsync(IAppDbContext db, Sale sale) =>
        sale.InquiryId is { } inquiryId
            ? await db.Inquiries.Where(i => i.Id == inquiryId).Select(i => i.CustomerName).FirstOrDefaultAsync()
            : null;
}
