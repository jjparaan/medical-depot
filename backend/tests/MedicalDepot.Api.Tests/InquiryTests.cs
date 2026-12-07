using System.Net;
using System.Text;
using MedicalDepot.Api.Auth;
using MedicalDepot.Api.Settings;
using MedicalDepot.Application.Catalog;
using MedicalDepot.Application.Common;
using MedicalDepot.Application.Inquiries;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Catalog;
using MedicalDepot.Domain.Inquiries;
using MedicalDepot.Domain.Settings;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;

namespace MedicalDepot.Api.Tests;

public class InquiryTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CreateInquiryRequest Valid(params (Guid ProductId, int Quantity)[] lines) => new(
        "Maria Santos",
        "0917 123 4567",
        "maria@example.com",
        "Do you have this in stock?",
        lines.Select(l => new InquiryItemRequest(l.ProductId, l.Quantity)).ToList());

    private async Task<(HttpClient Staff, AdminProductDto Product)> ArrangeAsync(Func<ProductRequest, ProductRequest>? customise = null)
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var category = await TestData.CreateCategoryAsync(staff);
        var request = TestData.Product(category.Id);
        var product = await TestData.CreateProductAsync(staff, customise?.Invoke(request) ?? request);
        return (staff, product);
    }

    private static async Task AssertInvalidAsync(HttpResponseMessage response, string field)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains($"\"{field}\"", await response.Content.ReadAsStringAsync());
    }

    private static async Task<List<InquiryDto>> ListAsync(HttpClient staff, string query = "pageSize=100") =>
        (await (await staff.GetAsync($"/api/admin/inquiries?{query}")).ReadAsAsync<PagedResult<InquiryDto>>()).Items.ToList();

    // ---- public submit ----

    [Fact]
    public async Task Anonymous_visitor_can_submit_an_inquiry_and_staff_can_read_it()
    {
        var (staff, product) = await ArrangeAsync();

        var response = await factory.CreateClient().PostJsonAsync("/api/inquiries", Valid((product.Id, 2)));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.ReadAsAsync<InquiryCreatedDto>();
        Assert.False(created.RequiresPrescription);

        var inquiry = (await ListAsync(staff)).Single(i => i.Id == created.Id);
        Assert.Equal("Maria Santos", inquiry.CustomerName);
        Assert.Equal(InquiryStatus.New, inquiry.Status);
        var line = Assert.Single(inquiry.Items);
        Assert.Equal(product.Name, line.ProductName);
        Assert.Equal(2, line.Quantity);
    }

    [Fact]
    public async Task Prescription_items_set_the_requires_prescription_flag()
    {
        var (_, product) = await ArrangeAsync(r => r with { IsPrescriptionOnly = true });

        var response = await factory.CreateClient().PostJsonAsync("/api/inquiries", Valid((product.Id, 1)));

        Assert.True((await response.ReadAsAsync<InquiryCreatedDto>()).RequiresPrescription);
    }

    [Fact]
    public async Task Duplicate_product_lines_are_merged()
    {
        var (staff, product) = await ArrangeAsync();

        var created = await (await factory.CreateClient().PostJsonAsync("/api/inquiries", Valid((product.Id, 2), (product.Id, 3))))
            .ReadAsAsync<InquiryCreatedDto>();

        var inquiry = (await ListAsync(staff)).Single(i => i.Id == created.Id);
        Assert.Equal(5, Assert.Single(inquiry.Items).Quantity);
    }

    [Fact]
    public async Task Name_and_phone_are_required()
    {
        var (_, product) = await ArrangeAsync();
        var client = factory.CreateClient();

        await AssertInvalidAsync(await client.PostJsonAsync("/api/inquiries", Valid((product.Id, 1)) with { CustomerName = " " }), "customerName");
        await AssertInvalidAsync(await client.PostJsonAsync("/api/inquiries", Valid((product.Id, 1)) with { Phone = "" }), "phone");
    }

    [Fact]
    public async Task Email_must_be_valid_when_given()
    {
        var (_, product) = await ArrangeAsync();

        var response = await factory.CreateClient().PostJsonAsync("/api/inquiries",
            Valid((product.Id, 1)) with { Email = "not-an-email" });

        await AssertInvalidAsync(response, "email");
    }

    [Fact]
    public async Task At_least_one_item_is_required()
    {
        var response = await factory.CreateClient().PostJsonAsync("/api/inquiries", Valid());

        await AssertInvalidAsync(response, "items");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(1000)]
    public async Task Quantity_must_be_between_1_and_999(int quantity)
    {
        var (_, product) = await ArrangeAsync();

        var response = await factory.CreateClient().PostJsonAsync("/api/inquiries", Valid((product.Id, quantity)));

        await AssertInvalidAsync(response, "items");
    }

    [Fact]
    public async Task Null_item_elements_are_rejected_instead_of_crashing()
    {
        var (_, product) = await ArrangeAsync();
        var client = factory.CreateClient();

        var onlyNull = new StringContent("""{"customerName":"A","phone":"0917","items":[null]}""", Encoding.UTF8, "application/json");
        await AssertInvalidAsync(await client.PostAsync("/api/inquiries", onlyNull), "items");

        var mixed = new StringContent(
            $$"""{"customerName":"A","phone":"0917","items":[{"productId":"{{product.Id}}","quantity":1},null]}""",
            Encoding.UTF8, "application/json");
        await AssertInvalidAsync(await client.PostAsync("/api/inquiries", mixed), "items");
    }

    [Fact]
    public async Task Unknown_or_unpublished_products_are_rejected()
    {
        var (_, hidden) = await ArrangeAsync(r => r with { IsPublished = false });
        var client = factory.CreateClient();

        await AssertInvalidAsync(await client.PostJsonAsync("/api/inquiries", Valid((hidden.Id, 1))), "items");
        await AssertInvalidAsync(await client.PostJsonAsync("/api/inquiries", Valid((Guid.NewGuid(), 1))), "items");
    }

    // ---- staff inbox ----

    [Fact]
    public async Task Only_staff_and_owner_can_list_inquiries()
    {
        var investor = await factory.ClientAsync(Roles.Investor);
        var owner = await factory.ClientAsync(Roles.Owner);

        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync("/api/admin/inquiries")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await investor.GetAsync("/api/admin/inquiries")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync("/api/admin/inquiries")).StatusCode);
    }

    [Fact]
    public async Task Staff_can_move_an_inquiry_through_its_statuses_and_filter_by_status()
    {
        var (staff, product) = await ArrangeAsync();
        var created = await (await factory.CreateClient().PostJsonAsync("/api/inquiries", Valid((product.Id, 1))))
            .ReadAsAsync<InquiryCreatedDto>();

        var response = await staff.PutJsonAsync($"/api/admin/inquiries/{created.Id}/status",
            new UpdateInquiryStatusRequest(InquiryStatus.Contacted));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(InquiryStatus.Contacted, (await response.ReadAsAsync<InquiryDto>()).Status);
        Assert.Contains(await ListAsync(staff, "status=Contacted&pageSize=100"), i => i.Id == created.Id);
        Assert.DoesNotContain(await ListAsync(staff, "status=New&pageSize=100"), i => i.Id == created.Id);
    }

    [Fact]
    public async Task Updating_an_unknown_inquiry_returns_404()
    {
        var staff = await factory.ClientAsync(Roles.Staff);

        var response = await staff.PutJsonAsync($"/api/admin/inquiries/{Guid.NewGuid()}/status",
            new UpdateInquiryStatusRequest(InquiryStatus.Closed));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // ---- abuse protection ----

    [Fact]
    public async Task Submissions_are_rate_limited_per_client_ip()
    {
        var (_, product) = await ArrangeAsync();
        // The limit is the inquiry_max_per_minute_per_visitor system setting (the config key only seeds its first value).
        var owner = await factory.ClientAsync(Roles.SuperAdmin);
        await using var _ = await SettingsApi.OverrideAsync(owner, SettingNames.InquiryMaxPerMinutePerVisitor, "2");

        async Task<HttpStatusCode> SubmitAsync(string ip)
        {
            var client = factory.CreateClient();
            client.DefaultRequestHeaders.Add(TestClientIpStartupFilter.Header, ip);
            return (await client.PostJsonAsync("/api/inquiries", Valid((product.Id, 1)))).StatusCode;
        }

        var first = new[] { await SubmitAsync("10.1.0.1"), await SubmitAsync("10.1.0.1"), await SubmitAsync("10.1.0.1") };
        var otherClient = await SubmitAsync("10.1.0.2");

        Assert.Equal(new[] { HttpStatusCode.Created, HttpStatusCode.Created, HttpStatusCode.TooManyRequests }, first);
        Assert.Equal(HttpStatusCode.Created, otherClient);
    }

    [Fact]
    public async Task A_non_guid_product_id_returns_a_field_keyed_validation_error()
    {
        var response = await factory.CreateClient().PostAsync("/api/inquiries", new StringContent(
            """{"customerName":"A","phone":"1","items":[{"productId":"nope","quantity":1}]}""",
            Encoding.UTF8, "application/json"));

        await AssertInvalidAsync(response, "items");
    }
}
