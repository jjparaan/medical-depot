using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Inquiries;
using MedicalDepot.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Inquiries;

public record UpdateInquiryStatusRequest(InquiryStatus Status);

/// <summary>Moves an inquiry to another status.</summary>
public sealed class UpdateInquiryStatus(IAppDbContext db)
{
    public async Task<Result<InquiryDto>> ExecuteAsync(Guid id, UpdateInquiryStatusRequest request)
    {
        if (!Enum.IsDefined(request.Status))
            return new ValidationErrors().Add("status", "Status is invalid.");

        var inquiry = await db.Inquiries.WithItemsAndSale().FirstOrDefaultAsync(i => i.Id == id);
        if (inquiry is null) return Result<InquiryDto>.NotFound();

        if (request.Status != InquiryStatus.Closed && inquiry.Sales.Any(s => s.Status == SaleStatus.Completed))
            return Result<InquiryDto>.Conflict("Void the sale before reopening this inquiry.");

        inquiry.Status = request.Status;
        await db.SaveChangesAsync();
        return InquiryDto.From(inquiry);
    }
}
