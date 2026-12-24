using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Sales;

namespace MedicalDepot.Application.Inquiries;

/// <summary>
/// An inquiry carries its sale, of whatever day. Without the Sales module the ID number on a senior/PWD discount is shown
/// only for a sale made today, as on the sales screens.
/// </summary>
public sealed class SaleIdVisibility(IPermissionStore permissions, TimeProvider clock)
{
    public InquiryDto Apply(InquiryDto inquiry, CurrentUser user)
    {
        if (inquiry.Sale?.DiscountIdNumber is null || SaleQueries.SeesEveryDay(permissions, user)
            || inquiry.Sale.SoldAt >= SalesPeriodRules.From(SalesPeriod.Today, clock.GetUtcNow()))
            return inquiry;
        return inquiry with { Sale = inquiry.Sale with { DiscountIdNumber = null } };
    }
}
