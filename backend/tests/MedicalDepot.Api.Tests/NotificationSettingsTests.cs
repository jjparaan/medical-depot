using System.Net;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Notifications;
using MedicalDepot.Domain.Settings;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Api.Tests;

/// <summary>The read-retention setting, and the table that stores what each person has read.</summary>
public class NotificationSettingsTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Remarks = "How many hours a notification you have read stays in the bell before it is removed.";

    [Theory]
    [InlineData("0", false)]
    [InlineData("1", true)]
    [InlineData("48", true)]
    [InlineData("720", true)]
    [InlineData("721", false)]
    [InlineData("1.5", false)]
    [InlineData("abc", false)]
    public void The_retention_hours_must_be_a_whole_number_from_1_to_720(string value, bool valid)
    {
        var definition = SettingDefinitions.Find(SettingNames.NotificationReadRetentionHours)!;

        Assert.Equal(valid, definition.TryNormalize(value, out _, out var error));
        Assert.Equal(valid, error is null);
    }

    [Fact]
    public async Task The_retention_setting_is_seeded_with_48_and_saves_only_inside_its_range()
    {
        var superAdmin = await factory.ClientAsync(Roles.SuperAdmin);

        var row = await SettingsApi.GetAsync(superAdmin, SettingNames.NotificationReadRetentionHours);
        Assert.Equal("48", row.Value);
        Assert.Equal(Remarks, row.Remarks);

        var tooBig = await SettingsApi.PutAsync(superAdmin, SettingsApi.Item(row.Id, "721", row.Remarks));
        Assert.Equal(HttpStatusCode.BadRequest, tooBig.StatusCode);
        Assert.Equal(["Enter a whole number from 1 to 720."], (await SettingsApi.ErrorsAsync(tooBig))["items[0].value"]);

        var restore = await SettingsApi.OverrideAsync(superAdmin, SettingNames.NotificationReadRetentionHours, "720");
        Assert.Equal("720", (await SettingsApi.GetAsync(superAdmin, SettingNames.NotificationReadRetentionHours)).Value);
        await restore.DisposeAsync();
        Assert.Equal("48", (await SettingsApi.GetAsync(superAdmin, SettingNames.NotificationReadRetentionHours)).Value);
    }

    [Fact]
    public async Task A_read_record_is_stored_once_per_user_kind_and_subject()
    {
        var subject = Guid.NewGuid();
        var at = DateTimeOffset.UtcNow;
        await factory.WithDbAsync(async db =>
        {
            db.NotificationReads.Add(new NotificationRead { UserId = "u1", Kind = NotificationKinds.LowStock, SubjectId = subject, ReadAt = at });
            db.NotificationReads.Add(new NotificationRead { UserId = "u2", Kind = NotificationKinds.LowStock, SubjectId = subject, ReadAt = at });
            db.NotificationReads.Add(new NotificationRead { UserId = "u1", Kind = NotificationKinds.BatchSoon, SubjectId = subject, ReadAt = at });
            await db.SaveChangesAsync();
        });

        var duplicate = await Assert.ThrowsAsync<DbUpdateException>(() => factory.WithDbAsync(async db =>
        {
            db.NotificationReads.Add(new NotificationRead { UserId = "u1", Kind = NotificationKinds.LowStock, SubjectId = subject, ReadAt = at.AddHours(1) });
            await db.SaveChangesAsync();
        }));

        Assert.True(DbErrors.IsUniqueViolation(duplicate));
        Assert.Equal(3, await factory.WithDbAsync(db => db.NotificationReads.CountAsync(r => r.SubjectId == subject)));
    }
}
