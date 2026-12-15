using MedicalDepot.Application.Catalog;
using MedicalDepot.Application.Inquiries;
using MedicalDepot.Domain.Auth;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Api.Tests;

/// <summary>One product on an arranged inquiry: how many the customer asked for, the stock, and the product's price and cost.</summary>
internal sealed record SaleLineSpec(int Asked, int Stock, decimal Price = 5.50m, decimal Cost = 3.25m);

internal sealed record ArrangedLine(AdminProductDto Product, Guid ItemId);

internal static class SalesSupport
{
    /// <summary>Creates one product per spec (with stock), then a public inquiry asking for them; returns the inquiry and its item ids.</summary>
    public static async Task<(Guid InquiryId, List<ArrangedLine> Lines)> ArrangeAsync(ApiFactory factory, params SaleLineSpec[] specs)
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var category = await TestData.CreateCategoryAsync(staff);
        var products = new List<AdminProductDto>();
        for (var i = 0; i < specs.Length; i++)
        {
            var spec = specs[i];
            // A unique name per product, so a test can tell which product a message is about (names also feed the unique slug).
            var product = await TestData.CreateProductAsync(
                staff,
                TestData.Product(category.Id) with
                {
                    Name = $"Test product {i} {Guid.NewGuid():N}"[..40],
                    Price = spec.Price,
                    CostPrice = spec.Cost,
                });
            if (spec.Stock > 0) await TestData.AddStockAsync(factory, product.Id, spec.Stock);
            products.Add(product);
        }

        var request = new CreateInquiryRequest(
            "Maria Santos", "0917 123 4567", null, null,
            specs.Select((s, i) => new InquiryItemRequest(products[i].Id, s.Asked)).ToList());
        var response = await factory.CreateClient().PostJsonAsync("/api/inquiries", request);
        response.EnsureSuccessStatusCode();
        var created = await response.ReadAsAsync<InquiryCreatedDto>();

        var items = await factory.WithDbAsync(db =>
            db.Inquiries.Where(i => i.Id == created.Id).SelectMany(i => i.Items).ToListAsync());
        var lines = products.Select(p => new ArrangedLine(p, items.Single(x => x.ProductId == p.Id).Id)).ToList();
        return (created.Id, lines);
    }

    public static async Task<int> OnHandAsync(HttpClient staff, Guid productId) =>
        (await (await staff.GetAsync($"/api/admin/products/{productId}")).ReadAsAsync<AdminProductDto>()).StockOnHand;
}
