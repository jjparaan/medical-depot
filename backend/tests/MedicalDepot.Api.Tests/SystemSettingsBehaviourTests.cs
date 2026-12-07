using System.Net;
using MedicalDepot.Api.Auth;
using MedicalDepot.Api.Catalog;
using MedicalDepot.Api.Common;
using MedicalDepot.Api.Dashboard;
using MedicalDepot.Api.Inquiries;
using MedicalDepot.Api.Inventory;
using MedicalDepot.Api.Settings;

namespace MedicalDepot.Api.Tests;

/// <summary>
/// One test per wired setting, each proving that changing the setting through the API changes real behaviour.
/// Every test puts the setting back (the class shares one host and database).
/// </summary>
public class SystemSettingsBehaviourTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private async Task<(HttpClient Owner, HttpClient Staff, CategoryDto Category)> ArrangeAsync()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var staff = await factory.ClientAsync(Roles.Staff);
        return (owner, staff, await TestData.CreateCategoryAsync(staff));
    }

    private static CreateInquiryRequest Inquiry(Guid productId, int quantity) => new(
        "Maria Santos", "0917 123 4567", null, null, [new InquiryItemRequest(productId, quantity)]);

    // ---- Inquiry.MaxQuantityPerLine ----

    [Fact]
    public async Task Inquiry_MaxQuantityPerLine_limits_the_quantity_of_one_product()
    {
        var (owner, staff, category) = await ArrangeAsync();
        var product = await TestData.CreateProductAsync(staff, TestData.Product(category.Id));
        await using var _ = await SettingsApi.OverrideAsync(owner, SettingNames.InquiryMaxQuantityPerLine, "5");
        var visitor = factory.CreateClient();

        var tooMany = await visitor.PostJsonAsync("/api/inquiries", Inquiry(product.Id, 6));
        var atLimit = await visitor.PostJsonAsync("/api/inquiries", Inquiry(product.Id, 5));
        var mergedOverLimit = await visitor.PostJsonAsync("/api/inquiries", new CreateInquiryRequest(
            "Maria Santos", "0917", null, null, [new InquiryItemRequest(product.Id, 3), new InquiryItemRequest(product.Id, 3)]));

        var errors = await SettingsApi.ErrorsAsync(tooMany);
        Assert.Equal("Quantity must be between 1 and 5 for each product.", errors["items"][0]);
        Assert.Equal(HttpStatusCode.Created, atLimit.StatusCode);
        Assert.Contains("items", (await SettingsApi.ErrorsAsync(mergedOverLimit)).Keys);
    }

    [Fact]
    public async Task Inquiry_MaxQuantityPerLine_can_be_raised_back_to_the_default()
    {
        var (owner, staff, category) = await ArrangeAsync();
        var product = await TestData.CreateProductAsync(staff, TestData.Product(category.Id));
        await using (await SettingsApi.OverrideAsync(owner, SettingNames.InquiryMaxQuantityPerLine, "2"))
            Assert.Equal(HttpStatusCode.BadRequest, (await factory.CreateClient().PostJsonAsync("/api/inquiries", Inquiry(product.Id, 3))).StatusCode);

        var after = await factory.CreateClient().PostJsonAsync("/api/inquiries", Inquiry(product.Id, 999));

        Assert.Equal(HttpStatusCode.Created, after.StatusCode);
    }

    // ---- Inquiry.MaxPerMinutePerVisitor ----

    [Fact]
    public async Task Inquiry_MaxPerMinutePerVisitor_limits_inquiries_per_client_ip()
    {
        var (owner, staff, category) = await ArrangeAsync();
        var product = await TestData.CreateProductAsync(staff, TestData.Product(category.Id));
        // Limiter partitions are created on a client's first request, so use addresses nobody has used yet.
        await using var _ = await SettingsApi.OverrideAsync(owner, SettingNames.InquiryMaxPerMinutePerVisitor, "2");

        async Task<HttpStatusCode> SubmitAsync(string ip)
        {
            var client = factory.CreateClient();
            client.DefaultRequestHeaders.Add(TestClientIpStartupFilter.Header, ip);
            return (await client.PostJsonAsync("/api/inquiries", Inquiry(product.Id, 1))).StatusCode;
        }

        var sameIp = new[] { await SubmitAsync("10.20.0.1"), await SubmitAsync("10.20.0.1"), await SubmitAsync("10.20.0.1") };
        var otherIp = await SubmitAsync("10.20.0.2");

        Assert.Equal(new[] { HttpStatusCode.Created, HttpStatusCode.Created, HttpStatusCode.TooManyRequests }, sameIp);
        Assert.Equal(HttpStatusCode.Created, otherIp);
    }

    [Fact]
    public async Task Inquiry_MaxPerMinutePerVisitor_of_one_allows_exactly_one()
    {
        var (owner, staff, category) = await ArrangeAsync();
        var product = await TestData.CreateProductAsync(staff, TestData.Product(category.Id));
        await using var _ = await SettingsApi.OverrideAsync(owner, SettingNames.InquiryMaxPerMinutePerVisitor, "1");
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add(TestClientIpStartupFilter.Header, "10.20.1.1");

        var first = await client.PostJsonAsync("/api/inquiries", Inquiry(product.Id, 1));
        var second = await client.PostJsonAsync("/api/inquiries", Inquiry(product.Id, 1));

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, second.StatusCode);
    }

    // ---- Dashboard.LowStockListSize ----

    [Fact]
    public async Task Dashboard_LowStockListSize_caps_the_low_stock_list_but_not_the_count()
    {
        var (owner, staff, category) = await ArrangeAsync();
        for (var i = 0; i < 3; i++) // no stock movements, so all three are at or below their reorder level
            await TestData.CreateProductAsync(staff, TestData.Product(category.Id) with { Name = $"Low {i}" });
        await using var _ = await SettingsApi.OverrideAsync(owner, SettingNames.DashboardLowStockListSize, "2");

        var summary = await (await owner.GetAsync("/api/admin/dashboard/summary")).ReadAsAsync<DashboardSummary>();

        Assert.Equal(2, summary.LowStock.Count);
        Assert.True(summary.LowStockCount >= 3);
    }

    [Fact]
    public async Task Dashboard_LowStockListSize_default_lists_up_to_ten()
    {
        var (owner, staff, category) = await ArrangeAsync();
        for (var i = 0; i < 11; i++)
            await TestData.CreateProductAsync(staff, TestData.Product(category.Id) with { Name = $"Low {i}" });

        var summary = await (await owner.GetAsync("/api/admin/dashboard/summary")).ReadAsAsync<DashboardSummary>();

        Assert.Equal(10, summary.LowStock.Count);
    }

    // ---- Catalog.DefaultPageSize ----

    [Fact]
    public async Task Catalog_DefaultPageSize_sets_the_page_size_of_the_public_and_admin_lists_when_none_is_asked_for()
    {
        var (owner, staff, category) = await ArrangeAsync();
        for (var i = 0; i < 3; i++)
            await TestData.CreateProductAsync(staff, TestData.Product(category.Id) with { Name = $"P{i}" });
        await using var _ = await SettingsApi.OverrideAsync(owner, SettingNames.CatalogDefaultPageSize, "2");

        var publicList = await (await factory.CreateClient().GetAsync($"/api/catalog/products?categoryId={category.Id}"))
            .ReadAsAsync<PagedResult<CatalogProductDto>>();
        var adminList = await (await staff.GetAsync($"/api/admin/products?categoryId={category.Id}"))
            .ReadAsAsync<PagedResult<AdminProductDto>>();
        var explicitSize = await (await staff.GetAsync($"/api/admin/products?categoryId={category.Id}&pageSize=3"))
            .ReadAsAsync<PagedResult<AdminProductDto>>();

        Assert.Equal(2, publicList.PageSize);
        Assert.Equal(2, publicList.Items.Count);
        Assert.Equal(3, publicList.Total);
        Assert.Equal(2, adminList.PageSize);
        Assert.Equal(2, adminList.Items.Count);
        Assert.Equal(3, explicitSize.PageSize); // a size the client asks for still wins
        Assert.Equal(3, explicitSize.Items.Count);
    }

    [Fact]
    public async Task Catalog_DefaultPageSize_stays_within_each_list_s_hard_maximum()
    {
        var (owner, staff, _) = await ArrangeAsync();
        await using var __ = await SettingsApi.OverrideAsync(owner, SettingNames.CatalogDefaultPageSize, "100");

        var publicList = await (await factory.CreateClient().GetAsync("/api/catalog/products"))
            .ReadAsAsync<PagedResult<CatalogProductDto>>();
        var adminList = await (await staff.GetAsync("/api/admin/products")).ReadAsAsync<PagedResult<AdminProductDto>>();

        Assert.Equal(48, publicList.PageSize);
        Assert.Equal(100, adminList.PageSize);
    }

    // ---- Stock.HistoryRows ----

    [Fact]
    public async Task Stock_HistoryRows_limits_how_many_recent_movements_are_listed()
    {
        var (owner, staff, category) = await ArrangeAsync();
        var product = await TestData.CreateProductAsync(staff, TestData.Product(category.Id));
        var url = $"/api/admin/products/{product.Id}/stock-movements";
        for (var i = 1; i <= 3; i++)
            Assert.Equal(HttpStatusCode.Created, (await staff.PostJsonAsync(url, new StockMovementRequest(i, StockReason.Received, $"n{i}"))).StatusCode);
        await using var _ = await SettingsApi.OverrideAsync(owner, SettingNames.StockHistoryRows, "2");

        var movements = await (await staff.GetAsync(url)).ReadAsAsync<List<StockMovementDto>>();

        Assert.Equal(2, movements.Count);
        Assert.Equal(new[] { "n3", "n2" }, movements.Select(m => m.Note)); // newest first
    }

    // ---- Product.MaxRetailPrice ----

    [Fact]
    public async Task Product_MaxRetailPrice_is_the_ceiling_for_retail_and_cost_price()
    {
        var (owner, staff, category) = await ArrangeAsync();
        await using var _ = await SettingsApi.OverrideAsync(owner, SettingNames.ProductMaxRetailPrice, "100");

        var atLimit = await staff.PostJsonAsync("/api/admin/products", TestData.Product(category.Id) with { Price = 100m, CostPrice = 100m });
        var priceOver = await staff.PostJsonAsync("/api/admin/products", TestData.Product(category.Id) with { Price = 100.01m });
        var costOver = await staff.PostJsonAsync("/api/admin/products", TestData.Product(category.Id) with { CostPrice = 101m });

        Assert.Equal(HttpStatusCode.Created, atLimit.StatusCode);
        var priceErrors = await SettingsApi.ErrorsAsync(priceOver);
        Assert.Equal("Price must be between 0 and 100.", priceErrors["price"][0]);
        var costErrors = await SettingsApi.ErrorsAsync(costOver);
        Assert.Equal("Cost price must be between 0 and 100.", costErrors["costPrice"][0]);
    }

    [Fact]
    public async Task Product_MaxRetailPrice_also_applies_when_updating_a_product_and_can_be_raised()
    {
        var (owner, staff, category) = await ArrangeAsync();
        var product = await TestData.CreateProductAsync(staff, TestData.Product(category.Id));
        await using (await SettingsApi.OverrideAsync(owner, SettingNames.ProductMaxRetailPrice, "50"))
        {
            var rejected = await staff.PutJsonAsync($"/api/admin/products/{product.Id}", TestData.Product(category.Id, product.Sku) with { Price = 60m });
            Assert.Contains("price", (await SettingsApi.ErrorsAsync(rejected)).Keys);
        }

        var accepted = await staff.PutJsonAsync($"/api/admin/products/{product.Id}", TestData.Product(category.Id, product.Sku) with { Price = 60m });

        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
    }

    [Fact]
    public async Task Product_MaxRetailPrice_default_keeps_the_old_ten_million_ceiling()
    {
        var (_, staff, category) = await ArrangeAsync();

        var ok = await staff.PostJsonAsync("/api/admin/products", TestData.Product(category.Id) with { Price = 10_000_000m });
        var over = await staff.PostJsonAsync("/api/admin/products", TestData.Product(category.Id) with { Price = 10_000_000.01m });

        Assert.Equal(HttpStatusCode.Created, ok.StatusCode);
        Assert.Equal("Price must be between 0 and 10,000,000.", (await SettingsApi.ErrorsAsync(over))["price"][0]);
    }
}
