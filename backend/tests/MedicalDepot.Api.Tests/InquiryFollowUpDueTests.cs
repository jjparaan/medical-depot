using System.Net;
using MedicalDepot.Application.Common;
using MedicalDepot.Application.Dashboard;
using MedicalDepot.Application.Inquiries;
using MedicalDepot.Application.Reports;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Inquiries;

namespace MedicalDepot.Api.Tests;

/// <summary>
/// Due means a follow-up date on or before Philippine today and an inquiry that is not Closed. Rows are inserted directly
/// (the API refuses past dates). The database is shared by the tests of this class, so each test uses a name token of its own
/// and counts are compared as before/after differences.
/// </summary>
public class InquiryFollowUpDueTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    // The API reads "today" from the real clock, so the tests do too (a midnight crossing mid-test is not worth guarding).
    private static DateOnly Today => PhilippineTime.DateOf(DateTimeOffset.UtcNow);
    private static string UniqueToken() => Guid.NewGuid().ToString("N")[..10];
    private static string UniquePhone() => "09" + Random.Shared.NextInt64(100_000_000, 999_999_999);

    private async Task<Guid> InsertAsync(
        string name, DateOnly? followUpOn, InquiryStatus status = InquiryStatus.New, string? phone = null, int minutesAgo = 0)
    {
        var inquiry = new Inquiry
        {
            CustomerName = name, Phone = phone ?? UniquePhone(), Status = status, FollowUpOn = followUpOn,
            CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-minutesAgo),
        };
        await factory.WithDbAsync(async db =>
        {
            db.Inquiries.Add(inquiry);
            await db.SaveChangesAsync();
        });
        return inquiry.Id;
    }

    private static async Task<int> DueCountAsync(HttpClient client)
    {
        var response = await client.GetAsync("/api/admin/inquiries/follow-up-count");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.ReadAsAsync<FollowUpCountDto>()).Due;
    }

    private static async Task<PagedResult<InquiryDto>> ListAsync(HttpClient client, string query) =>
        await (await client.GetAsync($"/api/admin/inquiries?pageSize=100&{query}")).ReadAsAsync<PagedResult<InquiryDto>>();

    private static async Task<PagedResult<InquiryCustomerDto>> CustomersAsync(HttpClient client, string query) =>
        await (await client.GetAsync($"/api/admin/inquiries/customers?pageSize=100&{query}")).ReadAsAsync<PagedResult<InquiryCustomerDto>>();

    [Fact]
    public async Task The_count_covers_overdue_and_today_but_not_tomorrow_no_date_or_closed()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var token = UniqueToken();
        var before = await DueCountAsync(staff);

        await InsertAsync($"Overdue {token}", Today.AddDays(-5));
        await InsertAsync($"Today {token}", Today, InquiryStatus.Contacted);
        await InsertAsync($"Tomorrow {token}", Today.AddDays(1));
        await InsertAsync($"None {token}", null);
        await InsertAsync($"Closed {token}", Today.AddDays(-2), InquiryStatus.Closed); // a stray stored date on a closed inquiry

        Assert.Equal(before + 2, await DueCountAsync(staff));
    }

    [Fact]
    public async Task The_flat_list_with_follow_up_due_returns_only_due_inquiries_oldest_date_first()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var token = UniqueToken();
        var today = await InsertAsync($"Today {token}", Today, minutesAgo: 5);
        var oldest = await InsertAsync($"Oldest {token}", Today.AddDays(-9), minutesAgo: 30);
        var sameDayOlder = await InsertAsync($"SameDayOlder {token}", Today.AddDays(-3), minutesAgo: 20);
        var sameDayNewer = await InsertAsync($"SameDayNewer {token}", Today.AddDays(-3), minutesAgo: 10);
        await InsertAsync($"Tomorrow {token}", Today.AddDays(1));
        await InsertAsync($"None {token}", null);
        await InsertAsync($"Closed {token}", Today.AddDays(-2), InquiryStatus.Closed);

        var due = await ListAsync(staff, $"followUp=due&search={token}");

        Assert.Equal(4, due.Total);
        Assert.Equal([oldest, sameDayNewer, sameDayOlder, today], due.Items.Select(i => i.Id)); // date, then newest created first
        Assert.Equal(7, (await ListAsync(staff, $"search={token}")).Total);
    }

    [Fact]
    public async Task The_value_is_case_insensitive_and_an_unknown_value_is_ignored()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var token = UniqueToken();
        await InsertAsync($"Due {token}", Today.AddDays(-1));
        await InsertAsync($"Later {token}", Today.AddDays(4));

        Assert.Equal(1, (await ListAsync(staff, $"followUp=DUE&search={token}")).Total);
        Assert.Equal(1, (await ListAsync(staff, $"followUp=Due&search={token}")).Total);
        Assert.Equal(2, (await ListAsync(staff, $"followUp=banana&search={token}")).Total);
        Assert.Equal(2, (await ListAsync(staff, $"followUp=&search={token}")).Total);
        Assert.Equal(1, (await CustomersAsync(staff, $"followUp=DUE&search={token}")).Total);
        Assert.Equal(2, (await CustomersAsync(staff, $"followUp=banana&search={token}")).Total);
    }

    [Fact]
    public async Task Due_combines_with_the_status_and_search_filters()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var token = UniqueToken();
        var dueNew = await InsertAsync($"DueNew {token}", Today.AddDays(-1));
        var dueContacted = await InsertAsync($"DueContacted {token}", Today, InquiryStatus.Contacted);
        await InsertAsync($"Later {token}", Today.AddDays(2));
        await InsertAsync($"Other {UniqueToken()}", Today.AddDays(-1)); // due, but another name

        var all = await ListAsync(staff, $"followUp=due&search={token}");
        var onlyNew = await ListAsync(staff, $"followUp=due&status=New&search={token}");
        var onlyContacted = await ListAsync(staff, $"followUp=due&status=Contacted&search={token}");
        var onlyClosed = await ListAsync(staff, $"followUp=due&status=Closed&search={token}");

        Assert.Equal(new[] { dueNew, dueContacted }.Order(), all.Items.Select(i => i.Id).Order());
        Assert.Equal([dueNew], onlyNew.Items.Select(i => i.Id));
        Assert.Equal([dueContacted], onlyContacted.Items.Select(i => i.Id));
        Assert.Empty(onlyClosed.Items);

        var grouped = await CustomersAsync(staff, $"followUp=due&status=New&search={token}");
        Assert.Equal([dueNew], grouped.Items.SelectMany(c => c.Inquiries).Select(i => i.Id));
    }

    [Fact]
    public async Task The_grouped_list_shows_only_customers_with_a_due_inquiry_and_only_those_inquiries_with_full_history_counts()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var token = UniqueToken();
        var phone = UniquePhone();
        var due = await InsertAsync($"Ana {token}", Today.AddDays(-2), phone: phone, minutesAgo: 30);
        await InsertAsync($"Ana {token}", Today.AddDays(6), phone: phone, minutesAgo: 20);
        await InsertAsync($"Ana {token}", null, InquiryStatus.Contacted, phone: phone, minutesAgo: 10);
        await InsertAsync($"Ana {token}", Today.AddDays(-4), InquiryStatus.Closed, phone: phone, minutesAgo: 5);
        await InsertAsync($"Ben {token}", Today.AddDays(3)); // a customer with nothing due

        var unfiltered = await CustomersAsync(staff, $"search={token}");
        var grouped = await CustomersAsync(staff, $"followUp=due&search={token}");

        Assert.Equal(2, unfiltered.Total);
        Assert.Equal(1, grouped.Total);
        var ana = Assert.Single(grouped.Items);
        Assert.Equal([due], ana.Inquiries.Select(i => i.Id));
        Assert.Equal(4, ana.TotalInquiries);
        Assert.Equal(2, ana.NewCount);
        Assert.Equal(1, ana.ContactedCount);
        Assert.Equal(1, ana.ClosedCount);
    }

    [Fact]
    public async Task The_count_needs_the_inquiries_permission()
    {
        const string url = "/api/admin/inquiries/follow-up-count";

        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await factory.ClientAsync(Roles.Investor)).GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await (await factory.ClientAsync(Roles.Staff)).GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task The_count_route_answers_with_a_due_count_and_an_id_route_still_resolves()
    {
        var staff = await factory.ClientAsync(Roles.Staff);

        var response = await staff.GetAsync("/api/admin/inquiries/follow-up-count");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("\"due\":", await response.Content.ReadAsStringAsync());
        // A real id still reaches the id routes (sale-draft is the only GET with an id).
        var id = await InsertAsync($"Route {UniqueToken()}", null);
        Assert.NotEqual(HttpStatusCode.NotFound, (await staff.GetAsync($"/api/admin/inquiries/{id}/sale-draft")).StatusCode);
    }

    [Fact]
    public async Task The_dashboard_count_matches_the_inquiry_count()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var before = (await (await owner.GetAsync("/api/admin/dashboard/summary")).ReadAsAsync<DashboardSummary>()).FollowUpsDue;
        var token = UniqueToken();
        await InsertAsync($"Overdue {token}", Today.AddDays(-5));
        await InsertAsync($"Today {token}", Today);
        await InsertAsync($"Tomorrow {token}", Today.AddDays(1));
        await InsertAsync($"Closed {token}", Today.AddDays(-1), InquiryStatus.Closed);

        var summary = await (await owner.GetAsync("/api/admin/dashboard/summary")).ReadAsAsync<DashboardSummary>();

        Assert.Equal(before + 2, summary.FollowUpsDue);
        Assert.Equal(summary.FollowUpsDue, await DueCountAsync(owner));
    }
}
