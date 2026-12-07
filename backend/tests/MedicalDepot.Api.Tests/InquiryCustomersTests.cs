using System.Net;
using MedicalDepot.Application.Catalog;
using MedicalDepot.Application.Common;
using MedicalDepot.Application.Inquiries;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Inquiries;

namespace MedicalDepot.Api.Tests;

/// <summary>The inbox grouped by customer: same phone number or same email means the same customer.</summary>
public class InquiryCustomersTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    // The database is shared by the tests of this class, so each test works with contact details of its own.
    private static string UniqueToken() => Guid.NewGuid().ToString("N")[..10];
    private static string UniquePhone() => "09" + Random.Shared.NextInt64(100_000_000, 999_999_999);

    private async Task<(HttpClient Staff, Guid ProductId)> ArrangeAsync()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var category = await TestData.CreateCategoryAsync(staff);
        var product = await TestData.CreateProductAsync(staff, TestData.Product(category.Id));
        return (staff, product.Id);
    }

    private async Task<Guid> SubmitAsync(Guid productId, string name, string phone, string? email = null)
    {
        var response = await factory.CreateClient().PostJsonAsync("/api/inquiries",
            new CreateInquiryRequest(name, phone, email, "Is it available?", [new InquiryItemRequest(productId, 1)]));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.ReadAsAsync<InquiryCreatedDto>()).Id;
    }

    private static async Task<PagedResult<InquiryCustomerDto>> CustomersAsync(HttpClient staff, string query) =>
        await (await staff.GetAsync($"/api/admin/inquiries/customers?{query}")).ReadAsAsync<PagedResult<InquiryCustomerDto>>();

    [Fact]
    public async Task Repeat_inquiries_from_the_same_phone_number_become_one_customer_however_it_is_typed()
    {
        var (staff, productId) = await ArrangeAsync();
        var token = UniqueToken();
        var digits = UniquePhone();
        var first = await SubmitAsync(productId, $"Jacob {token}", digits);
        var second = await SubmitAsync(productId, $"Jacob {token}", $"{digits[..4]} {digits[4..7]} {digits[7..]}");
        var third = await SubmitAsync(productId, $"Jacob {token}", $"+63{digits[1..]}");

        var customers = await CustomersAsync(staff, $"search={token}");

        var jacob = Assert.Single(customers.Items);
        Assert.Equal(1, customers.Total);
        Assert.Equal($"Jacob {token}", jacob.CustomerName);
        Assert.Equal(3, jacob.TotalInquiries);
        Assert.Equal(3, jacob.NewCount);
        Assert.Equal(new[] { first, second, third }.Order(), jacob.Inquiries.Select(i => i.Id).Order());
        Assert.Equal([$"+63{digits[1..]}"], jacob.Phones); // one number, as the newest inquiry typed it
        Assert.All(jacob.Inquiries, i => Assert.Single(i.Items));
    }

    [Fact]
    public async Task The_same_email_links_customers_who_used_different_phone_numbers()
    {
        var (staff, productId) = await ArrangeAsync();
        var token = UniqueToken();
        var email = $"{token}@Example.com";
        await SubmitAsync(productId, $"Ana {token}", UniquePhone(), email);
        await SubmitAsync(productId, $"Ana {token}", UniquePhone(), email.ToLowerInvariant());

        var customers = await CustomersAsync(staff, $"search={token}");

        var ana = Assert.Single(customers.Items);
        Assert.Equal(2, ana.TotalInquiries);
        Assert.Equal(2, ana.Phones.Count);
        Assert.Single(ana.Emails);
    }

    [Fact]
    public async Task A_chain_of_shared_details_links_every_inquiry_into_one_customer()
    {
        var (staff, productId) = await ArrangeAsync();
        var token = UniqueToken();
        var phoneA = UniquePhone();
        var phoneB = UniquePhone();
        var email = $"{token}@example.com";
        await SubmitAsync(productId, $"Chain {token}", phoneA);
        await SubmitAsync(productId, $"Chain {token}", phoneA, email);
        await SubmitAsync(productId, $"Chain {token}", phoneB, email);

        var customers = await CustomersAsync(staff, $"search={token}");

        Assert.Equal(3, Assert.Single(customers.Items).TotalInquiries);
    }

    [Fact]
    public async Task Different_phone_numbers_and_emails_stay_separate_customers()
    {
        var (staff, productId) = await ArrangeAsync();
        var token = UniqueToken();
        await SubmitAsync(productId, $"Eve {token}", UniquePhone(), $"a{token}@example.com");
        await SubmitAsync(productId, $"Eve {token}", UniquePhone(), $"b{token}@example.com");

        var customers = await CustomersAsync(staff, $"search={token}");

        Assert.Equal(2, customers.Total);
        Assert.All(customers.Items, c => Assert.Equal(1, c.TotalInquiries));
    }

    [Fact]
    public async Task The_status_filter_lists_the_customer_with_whole_history_counts_but_only_the_matching_inquiries()
    {
        var (staff, productId) = await ArrangeAsync();
        var token = UniqueToken();
        var phone = UniquePhone();
        var contacted = await SubmitAsync(productId, $"Ben {token}", phone);
        var open = await SubmitAsync(productId, $"Ben {token}", phone);
        await staff.PutJsonAsync($"/api/admin/inquiries/{contacted}/status", new UpdateInquiryStatusRequest(InquiryStatus.Contacted));

        var onlyNew = Assert.Single((await CustomersAsync(staff, $"status=New&search={token}")).Items);
        var onlyContacted = Assert.Single((await CustomersAsync(staff, $"status=Contacted&search={token}")).Items);
        var closed = await CustomersAsync(staff, $"status=Closed&search={token}");

        Assert.Equal(open, Assert.Single(onlyNew.Inquiries).Id);
        Assert.Equal((2, 1, 1, 0), (onlyNew.TotalInquiries, onlyNew.NewCount, onlyNew.ContactedCount, onlyNew.ClosedCount));
        Assert.Equal(contacted, Assert.Single(onlyContacted.Inquiries).Id);
        Assert.Equal(2, onlyContacted.TotalInquiries);
        Assert.Empty(closed.Items);
        Assert.Equal(0, closed.Total);
    }

    [Fact]
    public async Task Customers_are_paged_and_ordered_by_their_latest_matching_inquiry()
    {
        var (staff, productId) = await ArrangeAsync();
        var token = UniqueToken();
        var oldCustomerPhone = UniquePhone();
        await SubmitAsync(productId, $"Old {token}", oldCustomerPhone);
        await Task.Delay(20);
        await SubmitAsync(productId, $"Mid {token}", UniquePhone());
        await Task.Delay(20);
        await SubmitAsync(productId, $"Old {token}", oldCustomerPhone); // the old customer is active again
        await Task.Delay(20);
        await SubmitAsync(productId, $"New {token}", UniquePhone());

        var firstPage = await CustomersAsync(staff, $"search={token}&page=1&pageSize=2");
        var secondPage = await CustomersAsync(staff, $"search={token}&page=2&pageSize=2");

        Assert.Equal(3, firstPage.Total);
        Assert.Equal([$"New {token}", $"Old {token}"], firstPage.Items.Select(c => c.CustomerName));
        Assert.Equal([$"Mid {token}"], secondPage.Items.Select(c => c.CustomerName));
        Assert.Equal(2, firstPage.Items[1].Inquiries.Count);
    }

    [Fact]
    public async Task Search_matches_name_phone_and_email_ignoring_case()
    {
        var (staff, productId) = await ArrangeAsync();
        var token = UniqueToken();
        var phone = UniquePhone();
        await SubmitAsync(productId, $"Cara {token}", phone, $"cara.{token}@example.com");

        foreach (var term in new[] { token.ToUpperInvariant(), phone, $"CARA.{token}@EXAMPLE.COM" })
            Assert.Single((await CustomersAsync(staff, $"search={Uri.EscapeDataString(term)}")).Items);
        Assert.Empty((await CustomersAsync(staff, $"search={token}zzz")).Items);
    }

    [Fact]
    public async Task The_flat_list_accepts_the_same_search()
    {
        var (staff, productId) = await ArrangeAsync();
        var token = UniqueToken();
        await SubmitAsync(productId, $"Dina {token}", UniquePhone());
        await SubmitAsync(productId, $"Other {UniqueToken()}", UniquePhone());

        var page = await (await staff.GetAsync($"/api/admin/inquiries?search={token}")).ReadAsAsync<PagedResult<InquiryDto>>();

        Assert.Equal($"Dina {token}", Assert.Single(page.Items).CustomerName);
    }

    [Fact]
    public async Task Several_inquiries_can_be_moved_to_a_status_in_one_call()
    {
        var (staff, productId) = await ArrangeAsync();
        var token = UniqueToken();
        var phone = UniquePhone();
        var ids = new List<Guid>
        {
            await SubmitAsync(productId, $"Finn {token}", phone),
            await SubmitAsync(productId, $"Finn {token}", phone),
        };

        var response = await staff.PutJsonAsync("/api/admin/inquiries/status",
            new UpdateInquiriesStatusRequest([.. ids, Guid.NewGuid()], InquiryStatus.Contacted));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2, (await response.ReadAsAsync<UpdateInquiriesStatusResult>()).Updated);
        var finn = Assert.Single((await CustomersAsync(staff, $"status=Contacted&search={token}")).Items);
        Assert.Equal(2, finn.ContactedCount);
        Assert.Equal(0, finn.NewCount);
    }

    [Fact]
    public async Task Moving_many_inquiries_validates_the_ids_and_the_status()
    {
        var (staff, _) = await ArrangeAsync();

        var none = await staff.PutJsonAsync("/api/admin/inquiries/status", new UpdateInquiriesStatusRequest([], InquiryStatus.Closed));
        var tooMany = await staff.PutJsonAsync("/api/admin/inquiries/status",
            new UpdateInquiriesStatusRequest(Enumerable.Range(0, 201).Select(_ => Guid.NewGuid()).ToList(), InquiryStatus.Closed));
        var badStatus = await staff.PutJsonAsync("/api/admin/inquiries/status",
            new UpdateInquiriesStatusRequest([Guid.NewGuid()], (InquiryStatus)99));

        foreach (var (response, field) in new[] { (none, "ids"), (tooMany, "ids"), (badStatus, "status") })
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Contains($"\"{field}\"", await response.Content.ReadAsStringAsync());
        }
    }

    [Fact]
    public async Task The_customer_endpoints_need_the_inquiries_permission()
    {
        var anonymous = factory.CreateClient();
        var investor = await factory.ClientAsync(Roles.Investor);

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/admin/inquiries/customers")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await investor.GetAsync("/api/admin/inquiries/customers")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await investor.PutJsonAsync("/api/admin/inquiries/status",
            new UpdateInquiriesStatusRequest([Guid.NewGuid()], InquiryStatus.Closed))).StatusCode);
    }
}
