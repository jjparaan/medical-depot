using System.Net;
using MedicalDepot.Application.Catalog;
using MedicalDepot.Application.Inquiries;
using MedicalDepot.Application.Inventory;
using MedicalDepot.Application.Reports;
using MedicalDepot.Application.Sales;
using MedicalDepot.Domain.Inventory;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Api.Tests;

/// <summary>Arranging tracked products, batches and sales through the public API, for the batch and expiry tests.</summary>
internal static class BatchSupport
{
    public static DateOnly Today => PhilippineTime.DateOf(DateTimeOffset.UtcNow);

    public static string StockUrl(Guid productId) => $"/api/admin/products/{productId}/stock-movements";
    public static string BatchesUrl(Guid productId) => $"/api/admin/products/{productId}/batches";

    /// <summary>A published product (price 5.50, cost 3.25) that tracks expiry, with no stock.</summary>
    public static async Task<AdminProductDto> TrackedProductAsync(HttpClient staff, bool tracks = true)
    {
        var category = await TestData.CreateCategoryAsync(staff);
        return await TestData.CreateProductAsync(staff, TestData.Product(category.Id) with
        {
            Name = $"Tracked {Guid.NewGuid():N}"[..30],
            TracksExpiry = tracks,
        });
    }

    public static Task<HttpResponseMessage> ReceiveAsync(HttpClient staff, Guid productId, int quantity, string lot, DateOnly expiry) =>
        staff.PostJsonAsync(StockUrl(productId), new StockMovementRequest(quantity, StockReason.Received, null, LotNumber: lot, ExpiryDate: expiry));

    public static async Task<List<BatchDto>> BatchesAsync(HttpClient staff, Guid productId) =>
        await (await staff.GetAsync(BatchesUrl(productId))).ReadAsAsync<List<BatchDto>>();

    /// <summary>Gives a batch a (possibly past) expiry date through the edit endpoint, which allows past dates.</summary>
    public static async Task SetExpiryAsync(HttpClient staff, Guid productId, BatchDto batch, DateOnly expiry)
    {
        var response = await staff.PutJsonAsync($"{BatchesUrl(productId)}/{batch.Id}", new BatchRequest(batch.LotNumber, expiry));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    /// <summary>A public inquiry asking for <paramref name="asked"/> of an existing product; returns the inquiry and item ids.</summary>
    public static async Task<(Guid InquiryId, Guid ItemId)> InquiryForAsync(ApiFactory factory, Guid productId, int asked)
    {
        var response = await factory.CreateClient().PostJsonAsync("/api/inquiries",
            new CreateInquiryRequest("Maria Santos", "0917 123 4567", null, null, [new InquiryItemRequest(productId, asked)]));
        response.EnsureSuccessStatusCode();
        var created = await response.ReadAsAsync<InquiryCreatedDto>();
        var item = await factory.WithDbAsync(db => db.Inquiries.Where(i => i.Id == created.Id).SelectMany(i => i.Items).SingleAsync());
        return (created.Id, item.Id);
    }

    public static Task<HttpResponseMessage> SellAsync(HttpClient staff, Guid inquiryId, Guid itemId, int quantity) =>
        staff.PostJsonAsync($"/api/admin/inquiries/{inquiryId}/sale",
            new RecordSaleRequest([new SaleLineRequest(itemId, quantity, 6.00m)], PaymentMethod: "Cash"));

    /// <summary>Each batch's balance straight from the ledger, by lot number.</summary>
    public static Task<Dictionary<string, int>> BalancesAsync(ApiFactory factory, Guid productId) =>
        factory.WithDbAsync(async db =>
        {
            var batches = await db.StockBatches.Where(b => b.ProductId == productId).ToListAsync();
            var result = new Dictionary<string, int>();
            foreach (var batch in batches)
                result[batch.LotNumber] = await db.StockMovements.Where(m => m.BatchId == batch.Id).SumAsync(m => (int?)m.QuantityChange) ?? 0;
            return result;
        });

    /// <summary>
    /// Gives an inquiry a follow-up date straight in the database: the API refuses a past date, and an overdue follow-up is what
    /// the notification tests need.
    /// </summary>
    public static Task SetFollowUpAsync(ApiFactory factory, Guid inquiryId, DateOnly date) =>
        factory.WithDbAsync(db => db.Inquiries.Where(i => i.Id == inquiryId)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.FollowUpOn, (DateOnly?)date)));
}
