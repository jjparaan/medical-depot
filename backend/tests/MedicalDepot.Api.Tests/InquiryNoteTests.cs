using System.Net;
using System.Text.Json;
using MedicalDepot.Application.Auth;
using MedicalDepot.Application.Common;
using MedicalDepot.Application.Inquiries;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Inquiries;

namespace MedicalDepot.Api.Tests;

public class InquiryNoteTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static string NoteUrl(Guid inquiryId) => $"/api/admin/inquiries/{inquiryId}/notes";

    private async Task<Guid> ArrangeInquiryAsync()
    {
        var (inquiryId, _) = await SalesSupport.ArrangeAsync(factory, new SaleLineSpec(Asked: 1, Stock: 3));
        return inquiryId;
    }

    private static async Task<InquiryDto> FindInListAsync(HttpClient client, Guid inquiryId)
    {
        var list = await (await client.GetAsync("/api/admin/inquiries?pageSize=100")).ReadAsAsync<PagedResult<InquiryDto>>();
        return Assert.Single(list.Items, i => i.Id == inquiryId);
    }

    private static async Task<string[]> TextErrorsAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.GetProperty("errors").GetProperty("text").EnumerateArray().Select(e => e.GetString()!).ToArray();
    }

    [Theory]
    [InlineData(Roles.Owner)]
    [InlineData(Roles.Staff)]
    public async Task A_note_is_added_with_the_signed_in_users_name_and_listed_first(string role)
    {
        var client = await factory.ClientAsync(role);
        var me = await (await client.GetAsync("/api/auth/me")).ReadAsAsync<MeResponse>();
        var inquiryId = await ArrangeInquiryAsync();
        var before = DateTimeOffset.UtcNow;

        var response = await client.PostJsonAsync(NoteUrl(inquiryId), new AddInquiryNoteRequest("Quoted 450 per box."));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Null(response.Headers.Location);
        var note = await response.ReadAsAsync<InquiryNoteDto>();
        Assert.NotEqual(Guid.Empty, note.Id);
        Assert.Equal("Quoted 450 per box.", note.Text);
        Assert.Equal(me.FullName, note.AuthorName);
        Assert.InRange(note.CreatedAt, before.AddSeconds(-5), DateTimeOffset.UtcNow.AddSeconds(5));

        var inquiry = await FindInListAsync(client, inquiryId);
        var listed = Assert.Single(inquiry.Notes);
        Assert.Equal((note.Id, note.Text, note.AuthorName), (listed.Id, listed.Text, listed.AuthorName));
        // The database keeps microseconds, the in-memory value has ticks.
        Assert.InRange((listed.CreatedAt - note.CreatedAt).Duration(), TimeSpan.Zero, TimeSpan.FromMilliseconds(1));
    }

    [Fact]
    public async Task Notes_are_listed_newest_first()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var inquiryId = await ArrangeInquiryAsync();

        (await staff.PostJsonAsync(NoteUrl(inquiryId), new AddInquiryNoteRequest("first"))).EnsureSuccessStatusCode();
        (await staff.PostJsonAsync(NoteUrl(inquiryId), new AddInquiryNoteRequest("second"))).EnsureSuccessStatusCode();

        var inquiry = await FindInListAsync(staff, inquiryId);
        Assert.Equal(["second", "first"], inquiry.Notes.Select(n => n.Text).ToArray());
    }

    [Fact]
    public async Task An_inquiry_with_several_items_and_notes_lists_each_note_once_in_the_flat_and_grouped_lists()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var (inquiryId, lines) = await SalesSupport.ArrangeAsync(
            factory, new SaleLineSpec(Asked: 1, Stock: 3), new SaleLineSpec(Asked: 2, Stock: 3), new SaleLineSpec(Asked: 1, Stock: 3));
        foreach (var text in new[] { "one", "two", "three" })
            (await staff.PostJsonAsync(NoteUrl(inquiryId), new AddInquiryNoteRequest(text))).EnsureSuccessStatusCode();

        var flat = await FindInListAsync(staff, inquiryId);
        var grouped = await (await staff.GetAsync("/api/admin/inquiries/customers?pageSize=100")).ReadAsAsync<PagedResult<InquiryCustomerDto>>();
        var inGroup = Assert.Single(grouped.Items.SelectMany(c => c.Inquiries), i => i.Id == inquiryId);

        foreach (var inquiry in new[] { flat, inGroup })
        {
            Assert.Equal(lines.Count, inquiry.Items.Count);
            Assert.Equal(["three", "two", "one"], inquiry.Notes.Select(n => n.Text).ToArray());
        }
    }

    [Fact]
    public async Task The_text_is_trimmed()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var inquiryId = await ArrangeInquiryAsync();

        var response = await staff.PostJsonAsync(NoteUrl(inquiryId), new AddInquiryNoteRequest("  call after 5pm \n"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("call after 5pm", (await response.ReadAsAsync<InquiryNoteDto>()).Text);
        Assert.Equal("call after 5pm", Assert.Single((await FindInListAsync(staff, inquiryId)).Notes).Text);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   \t\n ")]
    public async Task An_empty_note_is_refused(string? text)
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var inquiryId = await ArrangeInquiryAsync();

        var response = await staff.PostJsonAsync(NoteUrl(inquiryId), new AddInquiryNoteRequest(text));

        Assert.Equal(["Note text is required."], await TextErrorsAsync(response));
        Assert.Empty((await FindInListAsync(staff, inquiryId)).Notes);
    }

    [Fact]
    public async Task A_note_may_be_1000_characters_but_not_1001()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var inquiryId = await ArrangeInquiryAsync();

        var ok = await staff.PostJsonAsync(NoteUrl(inquiryId), new AddInquiryNoteRequest(new string('a', 1000)));
        var tooLong = await staff.PostJsonAsync(NoteUrl(inquiryId), new AddInquiryNoteRequest(new string('a', 1001)));

        Assert.Equal(HttpStatusCode.Created, ok.StatusCode);
        Assert.Equal(["Note must be 1000 characters or fewer."], await TextErrorsAsync(tooLong));
        Assert.Single((await FindInListAsync(staff, inquiryId)).Notes);
    }

    [Fact]
    public async Task The_length_limit_applies_after_trimming()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var inquiryId = await ArrangeInquiryAsync();

        var response = await staff.PostJsonAsync(NoteUrl(inquiryId), new AddInquiryNoteRequest("  " + new string('a', 1000) + "  "));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task An_unknown_inquiry_is_not_found()
    {
        var staff = await factory.ClientAsync(Roles.Staff);

        var response = await staff.PostJsonAsync(NoteUrl(Guid.NewGuid()), new AddInquiryNoteRequest("hello"));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Validation_is_checked_before_the_inquiry_is_looked_up()
    {
        var staff = await factory.ClientAsync(Roles.Staff);

        var response = await staff.PostJsonAsync(NoteUrl(Guid.NewGuid()), new AddInquiryNoteRequest(" "));

        Assert.Equal(["Note text is required."], await TextErrorsAsync(response));
    }

    [Fact]
    public async Task A_note_can_be_added_to_a_closed_inquiry()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var inquiryId = await ArrangeInquiryAsync();
        (await staff.PutJsonAsync($"/api/admin/inquiries/{inquiryId}/status", new UpdateInquiryStatusRequest(InquiryStatus.Closed)))
            .EnsureSuccessStatusCode();

        var response = await staff.PostJsonAsync(NoteUrl(inquiryId), new AddInquiryNoteRequest("Customer bought elsewhere."));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Single((await FindInListAsync(staff, inquiryId)).Notes);
    }

    [Fact]
    public async Task An_anonymous_caller_is_unauthorized()
    {
        var response = await factory.CreateClient().PostJsonAsync(NoteUrl(Guid.NewGuid()), new AddInquiryNoteRequest("hi"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task An_investor_is_forbidden_and_nothing_is_stored()
    {
        var inquiryId = await ArrangeInquiryAsync();
        var investor = await factory.ClientAsync(Roles.Investor);

        var response = await investor.PostJsonAsync(NoteUrl(inquiryId), new AddInquiryNoteRequest("hi"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var staff = await factory.ClientAsync(Roles.Staff);
        Assert.Empty((await FindInListAsync(staff, inquiryId)).Notes);
    }
}
