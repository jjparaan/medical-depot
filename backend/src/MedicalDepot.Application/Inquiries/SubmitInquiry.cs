using System.Net.Mail;
using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Inquiries;
using MedicalDepot.Domain.Settings;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Application.Inquiries;

public record InquiryItemRequest(Guid ProductId, int Quantity);

public record CreateInquiryRequest(
    string CustomerName, string Phone, string? Email, string? Message, List<InquiryItemRequest> Items);

public record InquiryCreatedDto(Guid Id, bool RequiresPrescription);

/// <summary>
/// A visitor asks about published products. Lines for the same product are merged; product names and prescription flags
/// are copied onto the inquiry so its history survives later product edits.
/// </summary>
public sealed class SubmitInquiry(IAppDbContext db, TimeProvider clock, ISystemSettings settings)
{
    public async Task<Result<InquiryCreatedDto>> ExecuteAsync(CreateInquiryRequest request)
    {
        var errors = new ValidationErrors();
        var maxQuantity = settings.GetInt(SettingNames.InquiryMaxQuantityPerLine);
        var quantityMessage = $"Quantity must be between 1 and {maxQuantity} for each product.";

        var name = request.CustomerName?.Trim() ?? "";
        if (name.Length == 0) errors.Add("customerName", "Name is required.");
        else if (name.Length > 120) errors.Add("customerName", "Name must be 120 characters or fewer.");

        var phone = request.Phone?.Trim() ?? "";
        if (phone.Length == 0) errors.Add("phone", "Phone number is required.");
        else if (phone.Length > 40) errors.Add("phone", "Phone number must be 40 characters or fewer.");

        var email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim();
        if (email is not null && (email.Length > 200 || !MailAddress.TryCreate(email, out _)))
            errors.Add("email", "Email address is not valid.");

        if (request.Message?.Length > 1000) errors.Add("message", "Message must be 1000 characters or fewer.");

        var rawItems = request.Items ?? [];
        if (rawItems.Count == 0) errors.Add("items", "Add at least one product.");
        else if (rawItems.Count > 50) errors.Add("items", "An inquiry can include at most 50 products.");
        else if (rawItems.Any(i => i is null)) errors.Add("items", "Each item must be a product with a quantity.");
        else if (rawItems.Any(i => i.Quantity < 1 || i.Quantity > maxQuantity)) errors.Add("items", quantityMessage);

        if (errors.Any) return errors;

        var lines = rawItems
            .GroupBy(i => i.ProductId)
            .Select(g => (ProductId: g.Key, Quantity: g.Sum(i => i.Quantity)))
            .ToList();
        if (lines.Any(l => l.Quantity > maxQuantity))
            return errors.Add("items", quantityMessage);

        var ids = lines.Select(l => l.ProductId).ToList();
        var products = await db.Products.AsNoTracking()
            .Where(p => ids.Contains(p.Id) && p.IsPublished)
            .ToDictionaryAsync(p => p.Id);
        if (products.Count != lines.Count)
            return errors.Add("items", "One or more products are not available.");

        var inquiry = new Inquiry
        {
            CustomerName = name,
            Phone = phone,
            Email = email,
            Message = string.IsNullOrWhiteSpace(request.Message) ? null : request.Message.Trim(),
            CreatedAt = clock.GetUtcNow(),
            Items = lines.Select(l => new InquiryItem
            {
                ProductId = l.ProductId,
                ProductName = products[l.ProductId].Name,
                Quantity = l.Quantity,
                IsPrescriptionOnly = products[l.ProductId].IsPrescriptionOnly,
            }).ToList(),
        };
        db.Inquiries.Add(inquiry);
        await db.SaveChangesAsync();

        return new InquiryCreatedDto(inquiry.Id, inquiry.Items.Any(i => i.IsPrescriptionOnly));
    }
}
