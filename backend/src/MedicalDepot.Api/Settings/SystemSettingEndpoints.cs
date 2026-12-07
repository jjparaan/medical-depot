using System.Text.RegularExpressions;
using MedicalDepot.Api.Auth;
using MedicalDepot.Api.Common;
using MedicalDepot.Api.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using MedicalDepot.Domain.Auth;
using MedicalDepot.Domain.Settings;

namespace MedicalDepot.Api.Settings;

public record SystemSettingDto(Guid Id, string Name, string Value, string? Remarks, DateTimeOffset ModifiedOn);

public record CreateSettingRequest(string? Name, string? Value, string? Remarks);

// The id is text so a malformed one is reported on that item (items[i].id) instead of failing the whole request.
public record UpdateSettingItem(string? Id, string? Value, string? Remarks);

public record UpdateSettingsRequest(List<UpdateSettingItem?>? Items);

public static partial class SystemSettingEndpoints
{
    private const int MaxNameLength = 100;
    private const int MaxTextLength = 500;

    // Matched against the trimmed, lower-cased name. \z, not $, so a trailing newline is not accepted.
    [GeneratedRegex(@"^[a-z][a-z0-9_]*\z")]
    private static partial Regex NamePattern();

    // There is deliberately no DELETE route: settings can be edited but never removed.
    public static IEndpointRouteBuilder MapSystemSettings(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin/settings").RequirePermission(Permissions.SystemConfig);
        group.MapGet("/", List);
        group.MapPost("/", Create);
        group.MapPut("/", Update);
        return app;
    }

    private static async Task<IResult> List(AppDbContext db) => Results.Ok(await LoadAllAsync(db));

    private static async Task<IResult> Create(
        CreateSettingRequest request, AppDbContext db, TimeProvider clock, SystemSettingsCache cache,
        ILogger<SystemSettingsCache> logger)
    {
        var errors = new ValidationErrors();

        // Names are stored lowercase: "Shop_Foo" is created as "shop_foo".
        var name = (request.Name?.Trim() ?? "").ToLowerInvariant();
        if (name.Length == 0) errors.Add("name", "Name is required.");
        else if (name.Length > MaxNameLength) errors.Add("name", $"Name must be {MaxNameLength} characters or fewer.");
        else if (!NamePattern().IsMatch(name))
            errors.Add("name", "Use lowercase letters, digits and underscores, starting with a letter (e.g. shop_page_size).");
        else
        {
            var normalized = SystemSetting.Normalize(name);
            if (await db.SystemSettings.AnyAsync(s => s.NormalizedName == normalized))
                errors.Add("name", "A setting with this name already exists.");
        }

        var value = ValidateValue(errors, "value", name, request.Value);
        var remarks = ValidateRemarks(errors, "remarks", request.Remarks);
        if (errors.Any) return errors.ToResult();

        var setting = new SystemSetting
        {
            Name = name,
            NormalizedName = SystemSetting.Normalize(name),
            Value = value!,
            Remarks = remarks,
            ModifiedOn = clock.GetUtcNow(),
        };
        db.SystemSettings.Add(setting);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            return errors.Add("name", "A setting with this name already exists.").ToResult();
        }

        await TryRefreshAsync(cache, db, logger);
        return Results.Created("/api/admin/settings", ToDto(setting));
    }

    private static async Task<IResult> Update(
        UpdateSettingsRequest request, AppDbContext db, TimeProvider clock, SystemSettingsCache cache,
        ILogger<SystemSettingsCache> logger)
    {
        var errors = new ValidationErrors();
        var items = request.Items;
        if (items is null || items.Count == 0)
            return errors.Add("items", "Provide at least one setting to update.").ToResult();

        var ids = items.Select(i => ParseId(i?.Id)).Where(id => id is not null).Select(id => id!.Value).Distinct().ToList();
        var rows = await db.SystemSettings.Where(s => ids.Contains(s.Id)).ToDictionaryAsync(s => s.Id);

        // Validate every item first so one bad row saves nothing. Errors are keyed by the index in the request array.
        var seen = new HashSet<Guid>();
        var changes = new List<(SystemSetting Row, string Value, string? Remarks)>();
        for (var index = 0; index < items.Count; index++)
        {
            var key = $"items[{index}]";
            var item = items[index];
            if (string.IsNullOrWhiteSpace(item?.Id))
            {
                errors.Add($"{key}.id", "Setting id is required.");
                continue;
            }
            if (ParseId(item.Id) is not { } id)
            {
                errors.Add($"{key}.id", "Setting id is not valid.");
                continue;
            }
            if (!seen.Add(id))
            {
                errors.Add($"{key}.id", "This setting appears more than once.");
                continue;
            }
            if (!rows.TryGetValue(id, out var row))
            {
                errors.Add($"{key}.id", "Setting not found.");
                continue;
            }

            var value = ValidateValue(errors, $"{key}.value", row.Name, item.Value);
            var remarks = ValidateRemarks(errors, $"{key}.remarks", item.Remarks);
            if (value is not null && value != row.Value || remarks != row.Remarks)
                changes.Add((row, value ?? row.Value, remarks));
        }
        if (errors.Any) return errors.ToResult();

        if (changes.Count > 0)
        {
            // Only rows whose value or remarks really changed move their ModifiedOn.
            var now = clock.GetUtcNow();
            foreach (var (row, value, remarks) in changes)
            {
                row.Value = value;
                row.Remarks = remarks;
                row.ModifiedOn = now;
            }
            await db.SaveChangesAsync();
            await TryRefreshAsync(cache, db, logger);
        }

        return Results.Ok(await LoadAllAsync(db));
    }

    // ---- helpers ----

    private static Guid? ParseId(string? text) =>
        Guid.TryParse(text, out var id) && id != Guid.Empty ? id : null;

    /// <summary>
    /// The write is already committed when this runs, so a failed cache refresh must not turn the request into a 500
    /// (the client would think nothing was saved). It is logged; the cache catches up on the next write or restart.
    /// </summary>
    private static async Task TryRefreshAsync(SystemSettingsCache cache, AppDbContext db, ILogger logger)
    {
        try
        {
            await cache.RefreshAsync(db);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "The system settings were saved but the in-memory cache could not be refreshed; it keeps its previous values until the next successful refresh.");
        }
    }

    /// <summary>Trims and validates a value (required, length, and the built-in's type/range). Returns the text to store, or null on error.</summary>
    private static string? ValidateValue(ValidationErrors errors, string field, string settingName, string? raw)
    {
        var value = raw?.Trim() ?? "";
        if (value.Length == 0)
        {
            errors.Add(field, "Value is required.");
            return null;
        }
        if (value.Length > MaxTextLength)
        {
            errors.Add(field, $"Value must be {MaxTextLength} characters or fewer.");
            return null;
        }
        if (SettingDefinitions.Find(settingName) is { } definition)
        {
            if (!definition.TryNormalize(value, out var canonical, out var error))
            {
                errors.Add(field, error!);
                return null;
            }
            return canonical;
        }
        return value;
    }

    /// <summary>Trims the remarks; blank becomes null. Over-long remarks are an error (null is returned, which is also a valid value, so check <paramref name="errors"/>).</summary>
    private static string? ValidateRemarks(ValidationErrors errors, string field, string? raw)
    {
        var remarks = string.IsNullOrWhiteSpace(raw) ? null : raw.Trim();
        if (remarks?.Length > MaxTextLength)
        {
            errors.Add(field, $"Remarks must be {MaxTextLength} characters or fewer.");
            return null;
        }
        return remarks;
    }

    private static async Task<List<SystemSettingDto>> LoadAllAsync(AppDbContext db)
    {
        var rows = await db.SystemSettings.AsNoTracking().ToListAsync();
        // Ordinal on the upper-cased name: the same on every database collation, and the front end mirrors it when it inserts a row.
        return rows.OrderBy(s => s.NormalizedName, StringComparer.Ordinal).Select(ToDto).ToList();
    }

    private static SystemSettingDto ToDto(SystemSetting s) => new(s.Id, s.Name, s.Value, s.Remarks, s.ModifiedOn);

    private static bool IsUniqueViolation(DbUpdateException ex) =>
        ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };
}
