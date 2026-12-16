using System.Text.Json;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Inquiries;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Api.Tests;

public class InquiryFollowUpPersistenceTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static Inquiry NewInquiry(DateOnly? followUpOn = null) => new()
    {
        CustomerName = "Follow Up Customer",
        Phone = "0917 000 1111",
        Status = InquiryStatus.New,
        CreatedAt = DateTimeOffset.UtcNow,
        FollowUpOn = followUpOn,
    };

    private async Task<JsonElement> ListedAsync(Guid inquiryId)
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var response = await staff.GetAsync("/api/admin/inquiries?pageSize=100");
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var items = json.RootElement.GetProperty("items").EnumerateArray().ToList();
        return items.Single(i => i.GetProperty("id").GetGuid() == inquiryId).Clone();
    }

    [Fact]
    public async Task An_inquiry_keeps_its_follow_up_date_as_a_plain_date()
    {
        var inquiry = NewInquiry(new DateOnly(2026, 12, 21));
        await factory.WithDbAsync(async db =>
        {
            db.Inquiries.Add(inquiry);
            await db.SaveChangesAsync();
        });

        var stored = await factory.WithDbAsync(db =>
            db.Inquiries.Where(i => i.Id == inquiry.Id).Select(i => i.FollowUpOn).SingleAsync());
        Assert.Equal(new DateOnly(2026, 12, 21), stored);

        // The column is a calendar date, not a timestamp: nothing to shift by a time zone.
        var columnType = await factory.WithDbAsync(db => db.Database
            .SqlQuery<string>($"SELECT data_type AS \"Value\" FROM information_schema.columns WHERE table_name = 'Inquiries' AND column_name = 'FollowUpOn'")
            .SingleAsync());
        Assert.Equal("date", columnType);
    }

    [Fact]
    public async Task A_new_inquiry_has_no_follow_up_date()
    {
        var inquiry = NewInquiry();
        await factory.WithDbAsync(async db =>
        {
            db.Inquiries.Add(inquiry);
            await db.SaveChangesAsync();
        });

        var stored = await factory.WithDbAsync(db =>
            db.Inquiries.Where(i => i.Id == inquiry.Id).Select(i => i.FollowUpOn).SingleAsync());
        Assert.Null(stored);
    }

    [Fact]
    public async Task Notes_round_trip_with_their_text_author_and_time()
    {
        var inquiry = NewInquiry();
        var at = new DateTimeOffset(2026, 12, 16, 3, 4, 5, TimeSpan.Zero);
        inquiry.Notes.Add(new InquiryNote { Text = "Called, no answer.", AuthorName = "Staff Member", CreatedAt = at });
        await factory.WithDbAsync(async db =>
        {
            db.Inquiries.Add(inquiry);
            await db.SaveChangesAsync();
        });

        var notes = await factory.WithDbAsync(db =>
            db.InquiryNotes.Where(n => n.InquiryId == inquiry.Id).ToListAsync());
        var note = Assert.Single(notes);
        Assert.Equal("Called, no answer.", note.Text);
        Assert.Equal("Staff Member", note.AuthorName);
        Assert.Equal(at, note.CreatedAt);
    }

    [Fact]
    public async Task Deleting_an_inquiry_deletes_its_notes()
    {
        var inquiry = NewInquiry();
        inquiry.Notes.Add(new InquiryNote { Text = "One", AuthorName = "A", CreatedAt = DateTimeOffset.UtcNow });
        inquiry.Notes.Add(new InquiryNote { Text = "Two", AuthorName = "A", CreatedAt = DateTimeOffset.UtcNow });
        await factory.WithDbAsync(async db =>
        {
            db.Inquiries.Add(inquiry);
            await db.SaveChangesAsync();
        });

        await factory.WithDbAsync(async db =>
        {
            db.Inquiries.Remove(await db.Inquiries.SingleAsync(i => i.Id == inquiry.Id));
            await db.SaveChangesAsync();
        });

        Assert.Equal(0, await factory.WithDbAsync(db => db.InquiryNotes.CountAsync(n => n.InquiryId == inquiry.Id)));
    }

    [Fact]
    public async Task The_list_shows_no_follow_up_and_no_notes_for_a_fresh_inquiry()
    {
        var inquiry = NewInquiry();
        await factory.WithDbAsync(async db =>
        {
            db.Inquiries.Add(inquiry);
            await db.SaveChangesAsync();
        });

        var listed = await ListedAsync(inquiry.Id);

        Assert.Equal(JsonValueKind.Null, listed.GetProperty("followUpOn").ValueKind);
        var notes = listed.GetProperty("notes");
        Assert.Equal(JsonValueKind.Array, notes.ValueKind);
        Assert.Equal(0, notes.GetArrayLength());
    }

    [Fact]
    public async Task The_list_shows_a_stored_date_and_the_notes_newest_first()
    {
        var inquiry = NewInquiry(new DateOnly(2026, 12, 21));
        var t = new DateTimeOffset(2026, 12, 16, 1, 0, 0, TimeSpan.Zero);
        inquiry.Notes.Add(new InquiryNote { Text = "oldest", AuthorName = "A", CreatedAt = t });
        inquiry.Notes.Add(new InquiryNote { Text = "newest", AuthorName = "C", CreatedAt = t.AddHours(2) });
        inquiry.Notes.Add(new InquiryNote { Text = "middle", AuthorName = "B", CreatedAt = t.AddHours(1) });
        await factory.WithDbAsync(async db =>
        {
            db.Inquiries.Add(inquiry);
            await db.SaveChangesAsync();
        });

        var listed = await ListedAsync(inquiry.Id);

        Assert.Equal("2026-12-21", listed.GetProperty("followUpOn").GetString());
        var notes = listed.GetProperty("notes").EnumerateArray().ToList();
        Assert.Equal(["newest", "middle", "oldest"], notes.Select(n => n.GetProperty("text").GetString()).ToArray());
        Assert.Equal("C", notes[0].GetProperty("authorName").GetString());
        Assert.Equal(t.AddHours(2), notes[0].GetProperty("createdAt").GetDateTimeOffset());
        Assert.True(notes[0].TryGetProperty("id", out _));
    }
}
