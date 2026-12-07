using System.Net;
using MedicalDepot.Api.Auth;
using MedicalDepot.Application.Catalog;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Catalog;
using MedicalDepot.Domain.Common;
using MedicalDepot.Domain.Inventory;
using Inventory = MedicalDepot.Domain.Inventory;

namespace MedicalDepot.Api.Tests;

public class AdminCatalogTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static async Task AssertInvalidAsync(HttpResponseMessage response, string field)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains($"\"{field}\"", await response.Content.ReadAsStringAsync());
    }

    // ---- security ----

    [Theory]
    [InlineData("/api/admin/products")]
    [InlineData("/api/admin/categories")]
    public async Task Anonymous_requests_are_unauthorized(string url) =>
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync(url)).StatusCode);

    [Theory]
    [InlineData("/api/admin/products")]
    [InlineData("/api/admin/categories")]
    public async Task Investors_are_forbidden(string url)
    {
        var investor = await factory.ClientAsync(Roles.Investor);
        Assert.Equal(HttpStatusCode.Forbidden, (await investor.GetAsync(url)).StatusCode);
    }

    // ---- categories ----

    [Fact]
    public async Task Staff_can_create_and_list_categories()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var name = $"First Aid {Guid.NewGuid():N}";

        var response = await staff.PostJsonAsync("/api/admin/categories", new CategoryRequest(name));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.ReadAsAsync<CategoryDto>();
        Assert.Equal(Slugger.From(name), created.Slug);

        var list = await (await staff.GetAsync("/api/admin/categories")).ReadAsAsync<List<CategoryDto>>();
        Assert.Contains(list, c => c.Id == created.Id);
    }

    [Fact]
    public async Task Duplicate_category_name_is_rejected_case_insensitively()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var name = $"Vitamins {Guid.NewGuid():N}";
        await staff.PostJsonAsync("/api/admin/categories", new CategoryRequest(name));

        var response = await staff.PostJsonAsync("/api/admin/categories", new CategoryRequest(name.ToUpperInvariant()));

        await AssertInvalidAsync(response, "name");
    }

    [Fact]
    public async Task Blank_category_name_is_rejected()
    {
        var staff = await factory.ClientAsync(Roles.Staff);

        var response = await staff.PostJsonAsync("/api/admin/categories", new CategoryRequest("   "));

        await AssertInvalidAsync(response, "name");
    }

    // ---- products: create ----

    [Fact]
    public async Task Create_product_normalises_sku_builds_slug_and_starts_with_zero_stock()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var category = await TestData.CreateCategoryAsync(staff);

        var response = await staff.PostJsonAsync("/api/admin/products",
            TestData.Product(category.Id, "  zqx-123 ") with { Name = $"Slug Check {Guid.NewGuid():N}" });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var product = await response.ReadAsAsync<AdminProductDto>();
        Assert.Equal("ZQX-123", product.Sku);
        Assert.Equal(Slugger.From(product.Name), product.Slug);
        Assert.DoesNotContain("zqx", product.Slug);
        Assert.Equal(category.Name, product.CategoryName);
        Assert.Equal(0, product.StockOnHand);
        Assert.Equal(3.25m, product.CostPrice);
        Assert.NotEqual(default, product.CreatedAt);
    }

    [Fact]
    public async Task Create_product_rejects_negative_price()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var category = await TestData.CreateCategoryAsync(staff);

        var response = await staff.PostJsonAsync("/api/admin/products", TestData.Product(category.Id) with { Price = -1m });

        await AssertInvalidAsync(response, "price");
    }

    [Fact]
    public async Task Create_product_rejects_unknown_category()
    {
        var staff = await factory.ClientAsync(Roles.Staff);

        var response = await staff.PostJsonAsync("/api/admin/products", TestData.Product(Guid.NewGuid()));

        await AssertInvalidAsync(response, "categoryId");
    }

    [Fact]
    public async Task Create_product_rejects_prescription_only_equipment()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var category = await TestData.CreateCategoryAsync(staff);

        var response = await staff.PostJsonAsync("/api/admin/products",
            TestData.Product(category.Id) with { ProductType = ProductType.MedicalEquipment, IsPrescriptionOnly = true });

        await AssertInvalidAsync(response, "isPrescriptionOnly");
    }

    [Fact]
    public async Task Create_product_rejects_invalid_image_url()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var category = await TestData.CreateCategoryAsync(staff);

        var response = await staff.PostJsonAsync("/api/admin/products",
            TestData.Product(category.Id) with { ImageUrl = "javascript:alert(1)" });

        await AssertInvalidAsync(response, "imageUrl");
    }

    [Fact]
    public async Task Create_product_rejects_duplicate_sku_ignoring_case()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var category = await TestData.CreateCategoryAsync(staff);
        var sku = TestData.NewSku();
        await TestData.CreateProductAsync(staff, TestData.Product(category.Id, sku));

        var response = await staff.PostJsonAsync("/api/admin/products", TestData.Product(category.Id, sku.ToLowerInvariant()));

        await AssertInvalidAsync(response, "sku");
    }

    [Fact]
    public async Task Products_with_the_same_name_get_numbered_slugs_that_never_contain_the_sku()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var category = await TestData.CreateCategoryAsync(staff);
        var name = $"Twin Product {Guid.NewGuid():N}";
        var skus = new[] { "SECRET-AAA", "SECRET-BBB", "SECRET-CCC" };

        var created = new List<AdminProductDto>();
        foreach (var sku in skus)
            created.Add(await TestData.CreateProductAsync(staff, TestData.Product(category.Id, sku) with { Name = name }));

        var baseSlug = Slugger.From(name);
        Assert.Equal(new[] { baseSlug, $"{baseSlug}-2", $"{baseSlug}-3" }, created.Select(p => p.Slug));
        Assert.All(created, p => Assert.DoesNotContain("secret", p.Slug));
    }

    [Fact]
    public async Task A_name_with_no_letters_or_digits_still_gets_a_slug()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var category = await TestData.CreateCategoryAsync(staff);

        var product = await TestData.CreateProductAsync(staff, TestData.Product(category.Id) with { Name = "%%%" });

        Assert.StartsWith("product", product.Slug);
    }

    [Fact]
    public async Task Concurrent_creates_with_the_same_name_but_different_skus_all_succeed_with_distinct_slugs()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var category = await TestData.CreateCategoryAsync(staff);
        var name = $"Racing Name {Guid.NewGuid():N}";

        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ =>
            staff.PostJsonAsync("/api/admin/products", TestData.Product(category.Id) with { Name = name })));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));
        var slugs = await Task.WhenAll(responses.Select(async r => (await r.ReadAsAsync<AdminProductDto>()).Slug));
        Assert.Equal(4, slugs.Distinct().Count());
    }

    [Theory]
    [InlineData("\"\"")]
    [InlineData("null")]
    [InlineData("\"not-a-guid\"")]
    [InlineData("123")]
    public async Task Create_product_with_an_empty_or_invalid_category_id_returns_a_field_keyed_validation_error(string categoryIdJson)
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var body = $$"""
            {"sku":"{{TestData.NewSku()}}","name":"X","categoryId":{{categoryIdJson}},"productType":"Pharmacy",
             "price":1,"costPrice":1,"isPrescriptionOnly":false,"isPublished":true,"reorderLevel":0}
            """;

        var response = await staff.PostAsync("/api/admin/products", new StringContent(body, System.Text.Encoding.UTF8, "application/json"));

        await AssertInvalidAsync(response, "categoryId");
    }

    [Fact]
    public async Task Create_product_rejects_a_plain_http_image_url()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var category = await TestData.CreateCategoryAsync(staff);

        var response = await staff.PostJsonAsync("/api/admin/products",
            TestData.Product(category.Id) with { ImageUrl = "http://example.com/a.png" });

        await AssertInvalidAsync(response, "imageUrl");
    }

    [Fact]
    public async Task Concurrent_product_creates_with_the_same_sku_never_return_500()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var category = await TestData.CreateCategoryAsync(staff);
        var sku = TestData.NewSku();

        var responses = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ =>
            staff.PostJsonAsync("/api/admin/products", TestData.Product(category.Id, sku))));

        Assert.DoesNotContain(responses, r => r.StatusCode == HttpStatusCode.InternalServerError);
        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.BadRequest));
    }

    [Fact]
    public async Task Concurrent_category_creates_with_the_same_name_never_return_500()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var name = $"Racing {Guid.NewGuid():N}";

        var responses = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ =>
            staff.PostJsonAsync("/api/admin/categories", new CategoryRequest(name))));

        Assert.DoesNotContain(responses, r => r.StatusCode == HttpStatusCode.InternalServerError);
        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.BadRequest));
    }

    // ---- products: read / update ----

    [Fact]
    public async Task Get_unknown_product_returns_404()
    {
        var staff = await factory.ClientAsync(Roles.Staff);

        Assert.Equal(HttpStatusCode.NotFound, (await staff.GetAsync($"/api/admin/products/{Guid.NewGuid()}")).StatusCode);
    }

    [Fact]
    public async Task Update_changes_fields_but_keeps_the_slug()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var category = await TestData.CreateCategoryAsync(staff);
        var created = await TestData.CreateProductAsync(staff, TestData.Product(category.Id));

        var response = await staff.PutJsonAsync($"/api/admin/products/{created.Id}",
            TestData.Product(category.Id, created.Sku) with { Name = "Renamed Product", Price = 9.99m, IsPublished = false });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = await response.ReadAsAsync<AdminProductDto>();
        Assert.Equal("Renamed Product", updated.Name);
        Assert.Equal(9.99m, updated.Price);
        Assert.False(updated.IsPublished);
        Assert.Equal(created.Slug, updated.Slug);
        Assert.True(updated.UpdatedAt >= created.UpdatedAt);
    }

    [Fact]
    public async Task Update_cannot_take_another_products_sku()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var category = await TestData.CreateCategoryAsync(staff);
        var first = await TestData.CreateProductAsync(staff, TestData.Product(category.Id));
        var second = await TestData.CreateProductAsync(staff, TestData.Product(category.Id));

        var response = await staff.PutJsonAsync($"/api/admin/products/{second.Id}",
            TestData.Product(category.Id, first.Sku));

        await AssertInvalidAsync(response, "sku");
    }

    [Fact]
    public async Task Update_unknown_product_returns_404()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var category = await TestData.CreateCategoryAsync(staff);

        var response = await staff.PutJsonAsync($"/api/admin/products/{Guid.NewGuid()}", TestData.Product(category.Id));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // ---- products: list ----

    [Fact]
    public async Task List_searches_name_sku_and_generic_name_case_insensitively()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var category = await TestData.CreateCategoryAsync(staff);
        var token = Guid.NewGuid().ToString("N")[..8];
        var byName = await TestData.CreateProductAsync(staff, TestData.Product(category.Id) with { Name = $"Zyx {token} Syrup" });
        var bySku = await TestData.CreateProductAsync(staff, TestData.Product(category.Id, $"Q{token}"));
        var byGeneric = await TestData.CreateProductAsync(staff, TestData.Product(category.Id) with { GenericName = $"gen-{token}" });
        await TestData.CreateProductAsync(staff, TestData.Product(category.Id)); // does not match

        var page = await (await staff.GetAsync($"/api/admin/products?search={token.ToUpperInvariant()}"))
            .ReadAsAsync<PagedResult<AdminProductDto>>();

        Assert.Equal(3, page.Total);
        Assert.Equivalent(new[] { byName.Id, bySku.Id, byGeneric.Id }, page.Items.Select(p => p.Id));
    }

    [Fact]
    public async Task List_filters_by_category_and_reports_paging()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var category = await TestData.CreateCategoryAsync(staff);
        for (var i = 0; i < 3; i++)
            await TestData.CreateProductAsync(staff, TestData.Product(category.Id) with { Name = $"Item {i}" });

        var page = await (await staff.GetAsync($"/api/admin/products?categoryId={category.Id}&page=2&pageSize=2"))
            .ReadAsAsync<PagedResult<AdminProductDto>>();

        Assert.Equal(3, page.Total);
        Assert.Equal(2, page.Page);
        Assert.Equal(2, page.PageSize);
        Assert.Single(page.Items);
    }

    [Fact]
    public async Task List_includes_stock_on_hand_and_can_filter_low_stock()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var category = await TestData.CreateCategoryAsync(staff);
        var token = Guid.NewGuid().ToString("N")[..8];
        var low = await TestData.CreateProductAsync(staff,
            TestData.Product(category.Id) with { Name = $"Low {token}", ReorderLevel = 10 });
        var healthy = await TestData.CreateProductAsync(staff,
            TestData.Product(category.Id) with { Name = $"Healthy {token}", ReorderLevel = 2 });
        await TestData.AddStockAsync(factory, low.Id, 10);
        await TestData.AddStockAsync(factory, low.Id, -5, Inventory.StockReason.Sold);
        await TestData.AddStockAsync(factory, healthy.Id, 50);

        var all = await (await staff.GetAsync($"/api/admin/products?search={token}"))
            .ReadAsAsync<PagedResult<AdminProductDto>>();
        var lowOnly = await (await staff.GetAsync($"/api/admin/products?search={token}&lowStockOnly=true"))
            .ReadAsAsync<PagedResult<AdminProductDto>>();

        Assert.Equal(5, all.Items.Single(p => p.Id == low.Id).StockOnHand);
        Assert.Equal(50, all.Items.Single(p => p.Id == healthy.Id).StockOnHand);
        Assert.Equal(low.Id, Assert.Single(lowOnly.Items).Id);
    }
}
