using System.Net;
using MedicalDepot.Api.Auth;
using MedicalDepot.Api.Endpoints;
using MedicalDepot.Api.Settings;
using MedicalDepot.Application.Catalog;
using MedicalDepot.Application.Common;
using MedicalDepot.Application.Dashboard;
using MedicalDepot.Application.Inquiries;
using MedicalDepot.Application.Inventory;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Catalog;
using MedicalDepot.Domain.Inquiries;
using MedicalDepot.Domain.Inventory;
using MedicalDepot.Domain.Settings;

namespace MedicalDepot.Api.Tests;

/// <summary>
/// One test per wired setting, each proving that changing the setting through the API changes real behaviour.
/// Every test puts the setting back (the class shares one host and database).
/// </summary>
public class SystemSettingsBehaviourTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private async Task<(HttpClient Owner, HttpClient Staff, CategoryDto Category)> ArrangeAsync()
    {
        var owner = await factory.ClientAsync(Roles.SuperAdmin);
        var staff = await factory.ClientAsync(Roles.Staff);
        return (owner, staff, await TestData.CreateCategoryAsync(staff));
    }

    private static CreateInquiryRequest Inquiry(Guid productId, int quantity) => new(
        "Maria Santos", "0917 123 4567", null, null, [new InquiryItemRequest(productId, quantity)]);

    // ---- inquiry_max_quantity_per_line ----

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

    // ---- inquiry_max_per_minute_per_visitor ----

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

    // ---- shop_page_size / admin_products_page_size ----

    [Fact]
    public async Task At_the_defaults_the_shop_lists_12_per_page_and_admin_Products_20()
    {
        var (_, staff, _) = await ArrangeAsync();

        var shop = await (await factory.CreateClient().GetAsync("/api/catalog/products")).ReadAsAsync<PagedResult<CatalogProductDto>>();
        var admin = await (await staff.GetAsync("/api/admin/products")).ReadAsAsync<PagedResult<AdminProductDto>>();

        Assert.Equal(12, shop.PageSize);
        Assert.Equal(20, admin.PageSize);
    }

    [Fact]
    public async Task Shop_PageSize_sets_only_the_public_list_default()
    {
        var (owner, staff, category) = await ArrangeAsync();
        for (var i = 0; i < 3; i++)
            await TestData.CreateProductAsync(staff, TestData.Product(category.Id) with { Name = $"P{i}" });
        await using var _ = await SettingsApi.OverrideAsync(owner, SettingNames.ShopPageSize, "2");

        var shop = await (await factory.CreateClient().GetAsync($"/api/catalog/products?categoryId={category.Id}"))
            .ReadAsAsync<PagedResult<CatalogProductDto>>();
        var explicitSize = await (await factory.CreateClient().GetAsync($"/api/catalog/products?categoryId={category.Id}&pageSize=3"))
            .ReadAsAsync<PagedResult<CatalogProductDto>>();
        var admin = await (await staff.GetAsync($"/api/admin/products?categoryId={category.Id}")).ReadAsAsync<PagedResult<AdminProductDto>>();

        Assert.Equal(2, shop.PageSize);
        Assert.Equal(2, shop.Items.Count);
        Assert.Equal(3, shop.Total);
        Assert.Equal(3, explicitSize.PageSize); // a size the client asks for still wins
        Assert.Equal(20, admin.PageSize);       // the admin list is not affected
    }

    [Fact]
    public async Task Shop_PageSize_cannot_exceed_the_shop_maximum_of_48()
    {
        var (owner, _, _) = await ArrangeAsync();
        var setting = await SettingsApi.GetAsync(owner, SettingNames.ShopPageSize);

        var rejected = await SettingsApi.ErrorsAsync(await SettingsApi.PutAsync(owner, SettingsApi.Item(setting.Id, "49")));
        await using var __ = await SettingsApi.OverrideAsync(owner, SettingNames.ShopPageSize, "48");
        var shop = await (await factory.CreateClient().GetAsync("/api/catalog/products")).ReadAsAsync<PagedResult<CatalogProductDto>>();

        Assert.Equal("Enter a whole number from 1 to 48.", rejected["items[0].value"][0]);
        Assert.Equal(48, shop.PageSize);
    }

    [Fact]
    public async Task Admin_ProductsPageSize_sets_only_the_admin_list_default()
    {
        var (owner, staff, category) = await ArrangeAsync();
        for (var i = 0; i < 3; i++)
            await TestData.CreateProductAsync(staff, TestData.Product(category.Id) with { Name = $"P{i}" });
        await using var _ = await SettingsApi.OverrideAsync(owner, SettingNames.AdminProductsPageSize, "2");

        var admin = await (await staff.GetAsync($"/api/admin/products?categoryId={category.Id}")).ReadAsAsync<PagedResult<AdminProductDto>>();
        var explicitSize = await (await staff.GetAsync($"/api/admin/products?categoryId={category.Id}&pageSize=3"))
            .ReadAsAsync<PagedResult<AdminProductDto>>();
        var shop = await (await factory.CreateClient().GetAsync($"/api/catalog/products?categoryId={category.Id}"))
            .ReadAsAsync<PagedResult<CatalogProductDto>>();

        Assert.Equal(2, admin.PageSize);
        Assert.Equal(2, admin.Items.Count);
        Assert.Equal(3, explicitSize.PageSize);
        Assert.Equal(12, shop.PageSize); // the shop is not affected
    }

    [Fact]
    public async Task Admin_ProductsPageSize_can_be_raised_to_the_admin_maximum_of_100()
    {
        var (owner, staff, _) = await ArrangeAsync();
        await using var __ = await SettingsApi.OverrideAsync(owner, SettingNames.AdminProductsPageSize, "100");

        var admin = await (await staff.GetAsync("/api/admin/products")).ReadAsAsync<PagedResult<AdminProductDto>>();

        Assert.Equal(100, admin.PageSize);
    }

    // ---- stock_history_rows ----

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

    // ---- product_max_retail_price ----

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

/// <summary>Own host and database, so the exact low-stock counts below cannot be disturbed by other tests' products.</summary>
public class SystemSettingsDashboardTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Dashboard_LowStockListSize_caps_the_list_but_not_the_count_and_defaults_to_ten()
    {
        var owner = await factory.ClientAsync(Roles.SuperAdmin);
        var staff = await factory.ClientAsync(Roles.Staff);
        var category = await TestData.CreateCategoryAsync(staff);
        async Task<DashboardSummary> SummaryAsync() =>
            await (await owner.GetAsync("/api/admin/dashboard/summary")).ReadAsAsync<DashboardSummary>();
        // No stock movements, so every product is at or below its reorder level.
        for (var i = 0; i < 3; i++)
            await TestData.CreateProductAsync(staff, TestData.Product(category.Id) with { Name = $"Low {i}" });

        await using (await SettingsApi.OverrideAsync(owner, SettingNames.DashboardLowStockListSize, "2"))
        {
            var capped = await SummaryAsync();
            Assert.Equal(2, capped.LowStock.Count);
            Assert.Equal(3, capped.LowStockCount);
        }

        for (var i = 3; i < 11; i++)
            await TestData.CreateProductAsync(staff, TestData.Product(category.Id) with { Name = $"Low {i}" });
        var byDefault = await SummaryAsync();
        Assert.Equal(10, byDefault.LowStock.Count);
        Assert.Equal(11, byDefault.LowStockCount);
    }
}
