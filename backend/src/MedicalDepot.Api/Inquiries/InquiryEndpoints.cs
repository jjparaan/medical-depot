using System.Net.Mail;
using MedicalDepot.Api.Auth;
using MedicalDepot.Api.Common;
using MedicalDepot.Api.Data;
using MedicalDepot.Api.Settings;
using Microsoft.EntityFrameworkCore;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Inquiries;
using MedicalDepot.Domain.Settings;

namespace MedicalDepot.Api.Inquiries;

public record InquiryItemRequest(Guid ProductId, int Quantity);

public record CreateInquiryRequest(
    string CustomerName, string Phone, string? Email, string? Message, List<InquiryItemRequest> Items);

public record InquiryCreatedDto(Guid Id, bool RequiresPrescription);

public record InquiryLineDto(Guid ProductId, string ProductName, int Quantity, bool IsPrescriptionOnly);

public record InquiryDto(
    Guid Id, string CustomerName, string Phone, string? Email, string? Message,
    InquiryStatus Status, DateTimeOffset CreatedAt, List<InquiryLineDto> Items)
{
    public static InquiryDto From(Inquiry i) => new(
        i.Id, i.CustomerName, i.Phone, i.Email, i.Message, i.Status, i.CreatedAt,
        i.Items.Select(x => new InquiryLineDto(x.ProductId, x.ProductName, x.Quantity, x.IsPrescriptionOnly)).ToList());
}

public record UpdateInquiryStatusRequest(InquiryStatus Status);

public static class InquiryEndpoints
{
    public const string RateLimitPolicy = "inquiries";

    public static IEndpointRouteBuilder MapInquiries(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/inquiries", Create).AllowAnonymous().RequireRateLimiting(RateLimitPolicy);

        var admin = app.MapGroup("/api/admin/inquiries").RequirePermission(Permissions.Inquiries);
        admin.MapGet("/", List);
        admin.MapPut("/{id:guid}/status", UpdateStatus);
        return app;
    }

    private static async Task<IResult> Create(
        CreateInquiryRequest request, AppDbContext db, TimeProvider clock, SystemSettingsCache settings)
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

        if (errors.Any) return errors.ToResult();

        var lines = rawItems
            .GroupBy(i => i.ProductId)
            .Select(g => (ProductId: g.Key, Quantity: g.Sum(i => i.Quantity)))
            .ToList();
        if (lines.Any(l => l.Quantity > maxQuantity))
            return errors.Add("items", quantityMessage).ToResult();

        var ids = lines.Select(l => l.ProductId).ToList();
        var products = await db.Products.AsNoTracking()
            .Where(p => ids.Contains(p.Id) && p.IsPublished)
            .ToDictionaryAsync(p => p.Id);
        if (products.Count != lines.Count)
            return errors.Add("items", "One or more products are not available.").ToResult();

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

        return Results.Json(
            new InquiryCreatedDto(inquiry.Id, inquiry.Items.Any(i => i.IsPrescriptionOnly)),
            statusCode: StatusCodes.Status201Created);
    }

    private static async Task<IResult> List(AppDbContext db, InquiryStatus? status, int page = 1, int pageSize = 20)
    {
        (page, pageSize) = Paging.Normalize(page, pageSize);

        var query = db.Inquiries.AsNoTracking().AsQueryable();
        if (status is { } s) query = query.Where(i => i.Status == s);

        var total = await query.CountAsync();
        var rows = await query
            .OrderByDescending(i => i.CreatedAt).ThenByDescending(i => i.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Include(i => i.Items)
            .ToListAsync();
        return Results.Ok(new PagedResult<InquiryDto>(rows.Select(InquiryDto.From).ToList(), total, page, pageSize));
    }

    private static async Task<IResult> UpdateStatus(Guid id, UpdateInquiryStatusRequest request, AppDbContext db)
    {
        if (!Enum.IsDefined(request.Status))
            return new ValidationErrors().Add("status", "Status is invalid.").ToResult();

        var inquiry = await db.Inquiries.Include(i => i.Items).FirstOrDefaultAsync(i => i.Id == id);
        if (inquiry is null) return Results.NotFound();

        inquiry.Status = request.Status;
        await db.SaveChangesAsync();
        return Results.Ok(InquiryDto.From(inquiry));
    }
}
