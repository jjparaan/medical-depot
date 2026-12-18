using MedicalDepot.Application.Abstractions;

namespace MedicalDepot.Architecture.Tests;

/// <summary>
/// The audit rule: every use case that changes data records an audit entry. A use case that writes must take
/// <see cref="IAuditLog"/>, so a new write action cannot be added without the log (the Api tests hold the matching
/// route guard, so a new write route also forces a human to look at this rule).
/// </summary>
public class AuditGuardTests
{
    // Read-only use cases are recognised by name: Get..., List... or Is...
    private static readonly string[] ReadPrefixes = ["Get", "List", "Is"];

    // The only use case allowed to write without an audit entry. Each entry needs a reason; adding one is a design decision.
    private static readonly Dictionary<string, string> Exempt = new()
    {
        // A customer's public inquiry submission is anonymous: there is no signed-in actor to record, and the
        // inquiry itself is the record. Every later staff action on it (status, notes, follow-up, sale) is audited.
        ["SubmitInquiry"] = "public, anonymous submission: no signed-in actor",
    };

    private static bool IsWriteUseCase(Type type) =>
        type is { IsClass: true, IsSealed: true, IsPublic: true }
        && type.GetMethod("ExecuteAsync") is not null
        && !ReadPrefixes.Any(prefix => type.Name.StartsWith(prefix, StringComparison.Ordinal));

    private static bool TakesAuditLog(Type type) =>
        type.GetConstructors().Any(ctor => ctor.GetParameters().Any(p => p.ParameterType == typeof(IAuditLog)));

    /// <summary>The write use cases among <paramref name="types"/> that neither take IAuditLog nor are exempt, by name.</summary>
    private static List<string> WriteUseCasesWithoutAudit(IEnumerable<Type> types) =>
        types.Where(IsWriteUseCase)
            .Where(type => !Exempt.ContainsKey(type.Name) && !TakesAuditLog(type))
            .Select(type => type.FullName!)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToList();

    [Fact]
    public void Every_write_use_case_takes_IAuditLog()
    {
        var offending = WriteUseCasesWithoutAudit(Layers.Application.GetTypes());

        Assert.True(offending.Count == 0,
            "These use cases write but do not take IAuditLog (inject it and record an entry, or add a justified exemption): "
            + string.Join(", ", offending));
    }

    [Fact]
    public void Every_exemption_names_a_real_write_use_case_that_does_not_take_IAuditLog()
    {
        // A stale or wrong exemption would hide a gap later.
        var writeUseCases = Layers.Application.GetTypes().Where(IsWriteUseCase).ToList();

        foreach (var name in Exempt.Keys)
        {
            var type = Assert.Single(writeUseCases, t => t.Name == name);
            Assert.False(TakesAuditLog(type), $"{name} now takes IAuditLog: remove it from the exemption list.");
        }
    }

    [Fact]
    public void The_scan_finds_the_write_use_cases_and_skips_the_read_ones()
    {
        // Guards the guard: a broken filter (renamed method, moved assembly) must not make the rule pass vacuously.
        var writeUseCases = Layers.Application.GetTypes().Where(IsWriteUseCase).Select(t => t.Name).ToList();

        Assert.Contains("RecordSale", writeUseCases);
        Assert.Contains("VoidSale", writeUseCases);
        Assert.Contains("Login", writeUseCases);
        Assert.Contains("UpdateUser", writeUseCases);
        Assert.Contains("SubmitInquiry", writeUseCases);
        Assert.DoesNotContain("ListProducts", writeUseCases);
        Assert.DoesNotContain("GetSaleDraft", writeUseCases);
        Assert.True(writeUseCases.Count >= 20, $"Expected at least 20 write use cases, found {writeUseCases.Count}.");
    }

    [Fact]
    public void A_write_use_case_without_IAuditLog_is_reported_by_name()
    {
        // Guards the guard: the rule must fail, and name the class, when a write use case skips the log.
        var offending = WriteUseCasesWithoutAudit([typeof(SilentWriteUseCase), typeof(RecordingWriteUseCase), typeof(GetSomething)]);

        Assert.Equal([typeof(SilentWriteUseCase).FullName!], offending);
    }
}

// Synthetic use cases for the guard-the-guard test (top level and public, like the real ones).
public sealed class SilentWriteUseCase
{
    public Task ExecuteAsync() => Task.CompletedTask;
}

public sealed class RecordingWriteUseCase(IAuditLog audit)
{
    public IAuditLog Audit { get; } = audit;
    public Task ExecuteAsync() => Task.CompletedTask;
}

public sealed class GetSomething
{
    public Task ExecuteAsync() => Task.CompletedTask;
}
