using System.Net;
using System.Text.Json;
using MedicalDepot.Application.Common;
using MedicalDepot.Application.Inquiries;
using MedicalDepot.Application.Reports;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Inquiries;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Api.Tests;

public class InquiryFollowUpTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static string FollowUpUrl(Guid inquiryId) => $"/api/admin/inquiries/{inquiryId}/follow-up";
    private static string StatusUrl(Guid inquiryId) => $"/api/admin/inquiries/{inquiryId}/status";

    // The API reads "today" from the real clock, so the tests do too (a midnight crossing mid-test is not worth guarding).
    private static DateOnly Today => PhilippineTime.DateOf(DateTimeOffset.UtcNow);

    private static string Wire(DateOnly date) => date.ToString("yyyy-MM-dd");

    private static object Body(string? followUpOn) => new { followUpOn };

    private async Task<Guid> ArrangeInquiryAsync()
    {
        var (inquiryId, _) = await SalesSupport.ArrangeAsync(factory, new SaleLineSpec(Asked: 1, Stock: 3));
        return inquiryId;
    }

    private Task<DateOnly?> StoredAsync(Guid inquiryId) =>
        factory.WithDbAsync(db => db.Inquiries.Where(i => i.Id == inquiryId).Select(i => i.FollowUpOn).SingleAsync());

    private static async Task<InquiryDto> FindInListAsync(HttpClient client, Guid inquiryId)
    {
        var list = await (await client.GetAsync("/api/admin/inquiries?pageSize=100")).ReadAsAsync<PagedResult<InquiryDto>>();
        return Assert.Single(list.Items, i => i.Id == inquiryId);
    }

    private static async Task<string[]> DateErrorsAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.GetProperty("errors").GetProperty("followUpOn").EnumerateArray().Select(e => e.GetString()!).ToArray();
    }

    [Fact]
    public async Task A_future_date_is_set_and_echoed()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var inquiryId = await ArrangeInquiryAsync();
        var date = Today.AddDays(7);

        var response = await staff.PutJsonAsync(FollowUpUrl(inquiryId), Body(Wire(date)));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var dto = await response.ReadAsAsync<InquiryDto>();
        Assert.Equal(inquiryId, dto.Id);
        Assert.Equal(date, dto.FollowUpOn);
        Assert.Equal(date, await StoredAsync(inquiryId));
        Assert.Equal(date, (await FindInListAsync(staff, inquiryId)).FollowUpOn);
        Assert.Contains($"\"followUpOn\":\"{Wire(date)}\"", await (await staff.GetAsync("/api/admin/inquiries?pageSize=100")).Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Setting_it_again_replaces_it()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var inquiryId = await ArrangeInquiryAsync();
        (await staff.PutJsonAsync(FollowUpUrl(inquiryId), Body(Wire(Today.AddDays(3))))).EnsureSuccessStatusCode();

        var response = await staff.PutJsonAsync(FollowUpUrl(inquiryId), Body(Wire(Today.AddDays(10))));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(Today.AddDays(10), (await response.ReadAsAsync<InquiryDto>()).FollowUpOn);
        Assert.Equal(Today.AddDays(10), await StoredAsync(inquiryId));
    }

    [Fact]
    public async Task It_is_cleared_with_null_or_an_empty_body()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var inquiryId = await ArrangeInquiryAsync();

        foreach (object clear in new object[] { Body(null), new { } })
        {
            (await staff.PutJsonAsync(FollowUpUrl(inquiryId), Body(Wire(Today.AddDays(5))))).EnsureSuccessStatusCode();

            var response = await staff.PutJsonAsync(FollowUpUrl(inquiryId), clear);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Null((await response.ReadAsAsync<InquiryDto>()).FollowUpOn);
            Assert.Null(await StoredAsync(inquiryId));
            Assert.Null((await FindInListAsync(staff, inquiryId)).FollowUpOn);
        }
    }

    [Fact]
    public async Task Today_and_a_year_ahead_are_accepted()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var inquiryId = await ArrangeInquiryAsync();

        var today = await staff.PutJsonAsync(FollowUpUrl(inquiryId), Body(Wire(Today)));
        Assert.Equal(HttpStatusCode.OK, today.StatusCode);
        Assert.Equal(Today, await StoredAsync(inquiryId));

        var limit = await staff.PutJsonAsync(FollowUpUrl(inquiryId), Body(Wire(Today.AddDays(365))));
        Assert.Equal(HttpStatusCode.OK, limit.StatusCode);
        Assert.Equal(Today.AddDays(365), await StoredAsync(inquiryId));
    }

    [Fact]
    public async Task Yesterday_is_refused()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var inquiryId = await ArrangeInquiryAsync();

        var response = await staff.PutJsonAsync(FollowUpUrl(inquiryId), Body(Wire(Today.AddDays(-1))));

        Assert.Equal(["Pick today or a later date."], await DateErrorsAsync(response));
        Assert.Null(await StoredAsync(inquiryId));
    }

    [Fact]
    public async Task More_than_a_year_ahead_is_refused()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var inquiryId = await ArrangeInquiryAsync();

        var response = await staff.PutJsonAsync(FollowUpUrl(inquiryId), Body(Wire(Today.AddDays(366))));

        Assert.Equal(["Pick a date within a year."], await DateErrorsAsync(response));
        Assert.Null(await StoredAsync(inquiryId));
    }

    [Theory]
    [InlineData("2026-13-40")]
    [InlineData("tomorrow")]
    [InlineData("")]
    [InlineData("2026-1-5")]
    [InlineData("12/28/2026")]
    [InlineData("2026-12-28T00:00:00")]
    public async Task Anything_that_is_not_a_real_date_is_invalid(string value)
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var inquiryId = await ArrangeInquiryAsync();

        var response = await staff.PutJsonAsync(FollowUpUrl(inquiryId), Body(value));

        Assert.Equal(["Date is invalid."], await DateErrorsAsync(response));
        Assert.Null(await StoredAsync(inquiryId));
    }

    [Fact]
    public async Task An_unknown_inquiry_is_not_found()
    {
        var staff = await factory.ClientAsync(Roles.Staff);

        var response = await staff.PutJsonAsync(FollowUpUrl(Guid.NewGuid()), Body(Wire(Today.AddDays(2))));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Validation_is_checked_before_the_inquiry_is_looked_up()
    {
        var staff = await factory.ClientAsync(Roles.Staff);

        var response = await staff.PutJsonAsync(FollowUpUrl(Guid.NewGuid()), Body("tomorrow"));

        Assert.Equal(["Date is invalid."], await DateErrorsAsync(response));
    }

    [Fact]
    public async Task Setting_on_a_closed_inquiry_is_a_conflict_but_clearing_is_allowed()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var inquiryId = await ArrangeInquiryAsync();
        (await staff.PutJsonAsync(StatusUrl(inquiryId), new UpdateInquiryStatusRequest(InquiryStatus.Closed))).EnsureSuccessStatusCode();

        var set = await staff.PutJsonAsync(FollowUpUrl(inquiryId), Body(Wire(Today.AddDays(4))));

        Assert.Equal(HttpStatusCode.Conflict, set.StatusCode);
        Assert.Contains("A closed inquiry has no follow-up.", await set.Content.ReadAsStringAsync());
        Assert.Null(await StoredAsync(inquiryId));

        var clear = await staff.PutJsonAsync(FollowUpUrl(inquiryId), Body(null));
        Assert.Equal(HttpStatusCode.OK, clear.StatusCode);
        Assert.Null((await clear.ReadAsAsync<InquiryDto>()).FollowUpOn);
    }

    [Fact]
    public async Task A_reopened_inquiry_can_have_a_follow_up_again()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var inquiryId = await ArrangeInquiryAsync();
        (await staff.PutJsonAsync(StatusUrl(inquiryId), new UpdateInquiryStatusRequest(InquiryStatus.Closed))).EnsureSuccessStatusCode();
        (await staff.PutJsonAsync(StatusUrl(inquiryId), new UpdateInquiryStatusRequest(InquiryStatus.Contacted))).EnsureSuccessStatusCode();

        var response = await staff.PutJsonAsync(FollowUpUrl(inquiryId), Body(Wire(Today.AddDays(4))));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task The_owner_can_set_a_follow_up_too()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var inquiryId = await ArrangeInquiryAsync();

        var response = await owner.PutJsonAsync(FollowUpUrl(inquiryId), Body(Wire(Today.AddDays(1))));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task An_anonymous_caller_is_unauthorized()
    {
        var response = await factory.CreateClient().PutJsonAsync(FollowUpUrl(Guid.NewGuid()), Body(null));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task An_investor_is_forbidden_and_nothing_changes()
    {
        var inquiryId = await ArrangeInquiryAsync();
        var investor = await factory.ClientAsync(Roles.Investor);

        var response = await investor.PutJsonAsync(FollowUpUrl(inquiryId), Body(Wire(Today.AddDays(2))));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Null(await StoredAsync(inquiryId));
    }

    // Probabilistic by nature: it fires a close and a set-follow-up of the same inquiry together, and the two requests
    // may not overlap on a given run (then it passes trivially). It asserts only the invariant, never that a conflict
    // happened: whichever order they land in, a Closed inquiry must never keep a follow-up date. No sleeps.
    [Fact]
    public async Task A_close_racing_a_set_never_leaves_a_closed_inquiry_with_a_follow_up()
    {
        var staff = await factory.ClientAsync(Roles.Staff);

        for (var round = 0; round < 5; round++)
        {
            var inquiryId = await ArrangeInquiryAsync();

            var responses = await Task.WhenAll(
                staff.PutJsonAsync(StatusUrl(inquiryId), new UpdateInquiryStatusRequest(InquiryStatus.Closed)),
                staff.PutJsonAsync(FollowUpUrl(inquiryId), Body(Wire(Today.AddDays(5)))));

            Assert.Equal(HttpStatusCode.OK, responses[0].StatusCode);
            Assert.Contains(responses[1].StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.Conflict });

            var (status, followUpOn) = await factory.WithDbAsync(async db =>
            {
                var row = await db.Inquiries.Where(i => i.Id == inquiryId).Select(i => new { i.Status, i.FollowUpOn }).SingleAsync();
                return (row.Status, row.FollowUpOn);
            });
            Assert.Equal(InquiryStatus.Closed, status);
            Assert.Null(followUpOn);
        }
    }
}
