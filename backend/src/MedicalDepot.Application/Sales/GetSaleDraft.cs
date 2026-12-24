using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Application.Inventory;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Sales;

public record SaleDraftItemDto(Guid InquiryItemId, Guid ProductId, string ProductName, int Quantity, decimal UnitPrice, int OnHand, bool DiscountEligible);

public record SaleDraftDto(List<SaleDraftItemDto> Items);

/// <summary>The inquiry's lines with each product's current price and stock on hand, to prefill the "Mark as sold" dialog. Cost is never included.</summary>
public sealed class GetSaleDraft(IAppDbContext db)
{
    public async Task<Result<SaleDraftDto>> ExecuteAsync(Guid inquiryId)
    {
        var inquiry = await db.Inquiries.AsNoTracking().Include(i => i.Items).FirstOrDefaultAsync(i => i.Id == inquiryId);
        if (inquiry is null) return Result<SaleDraftDto>.NotFound();

        var items = new List<SaleDraftItemDto>();
        foreach (var item in inquiry.Items)
        {
            var product = await db.Products.Where(p => p.Id == item.ProductId)
                .Select(p => new { p.Price, p.SeniorPwdDiscount }).FirstAsync();
            items.Add(new SaleDraftItemDto(
                item.Id, item.ProductId, item.ProductName, item.Quantity, product.Price,
                await StockLedger.OnHandAsync(db, item.ProductId), product.SeniorPwdDiscount));
        }
        return new SaleDraftDto(items);
    }
}
