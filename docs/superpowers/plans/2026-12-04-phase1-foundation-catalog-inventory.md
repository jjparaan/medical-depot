# Medical Depot Phase 1 — Foundation, Catalog & Inventory Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Ship a mobile-first web app where consumers browse a pharmacy/medical-equipment catalog and send inquiries, and staff, the owner and investors manage products, stock, inquiries and a dashboard behind role-based login.

**Architecture:** A single ASP.NET Core (.NET 10) minimal-API project organised by feature folder (Auth, Users, Catalog, Inventory, Inquiries, Dashboard) with EF Core on PostgreSQL and ASP.NET Core Identity issuing JWTs. A Vite + React + TypeScript SPA in `frontend/` talks to it over `/api` (Vite dev proxy in development). Stock on hand is derived from an append-only `StockMovement` ledger.

**Tech Stack:** .NET 10, ASP.NET Core minimal APIs, EF Core 10 + Npgsql, ASP.NET Core Identity, JwtBearer, xUnit 2 + `WebApplicationFactory`; React, TypeScript, Vite 6, React Router 7, TanStack Query 5, Vitest 3, Testing Library.

**Spec:** `docs/superpowers/specs/2026-12-04-medical-depot-design.md`

## Global Constraints

Every task's requirements implicitly include this section.

- Back end targets `net10.0` (SDK pinned by `global.json`, `rollForward: latestFeature`); nullable reference types and implicit usings enabled.
- Database is **PostgreSQL**; schema changes are EF Core migrations committed under `backend/src/MedicalDepot.Api/Data/Migrations`.
- Front end is React + TypeScript with **Vite 6** (the dev machine has Node v20.18.0, which Vite 7 does not support). Do not use TypeScript enums or constructor parameter properties (template may enable `erasableSyntaxOnly`); use `import type` for type-only imports (`verbatimModuleSyntax`).
- Currency is **PHP**; displayed prices are VAT-inclusive retail prices.
- Roles are exactly `Owner`, `Staff`, `Investor`. Policy names: `StaffAccess` (Owner+Staff), `FinancialsAccess` (Owner+Investor), `OwnerOnly`.
- **Cost price and exact stock quantities are never returned by `/api/catalog/*` or `/api/inquiries`.** Public responses expose only `inStock: boolean`.
- Stock on hand = sum of `StockMovement.QuantityChange` for the product and may never be negative.
- JSON is camelCase; enums are serialised as strings; validation errors use `Results.ValidationProblem` with **camelCase field keys** (e.g. `sku`, `quantityChange`).
- SKUs are stored trimmed and upper-case. Product slug is `Slugger.From("{name} {sku}")` and never changes after creation.
- Consumers can only *inquire*; there is no payment or checkout. Prescription-only products show a "Prescription required" notice.
- Layouts are mobile-first (design for 320 px width); interactive elements are at least 44 px tall; every form control has a visible `<label>`.
- No FluentAssertions (commercial licence from v8). Use plain xUnit assertions and Testing Library matchers.
- Tests use a real PostgreSQL server (connection from env var `MD_TEST_PG`, default `Host=localhost;Port=5432;Username=postgres;Password=postgres`); each test class gets its own throw-away database.
- Dev-only credentials (`postgres/postgres`, seeded owner `owner@medicaldepot.local` / `Owner#12345`, dev JWT key) live only in `appsettings.Development.json`. Production secrets come from environment variables.

## File Structure

```
medical_depot/
├── .gitignore
├── .config/dotnet-tools.json            # dotnet-ef local tool
├── global.json
├── docker-compose.yml                   # optional local PostgreSQL
├── README.md
├── docs/superpowers/{specs,plans}/
├── backend/
│   ├── MedicalDepot.slnx
│   ├── src/MedicalDepot.Api/
│   │   ├── Program.cs                   # composition root only
│   │   ├── Common/                      # Slug, ValidationErrors, Paging, Like
│   │   ├── Data/                        # AppUser, AppDbContext, DemoDataSeeder, Migrations/
│   │   ├── Auth/                        # Roles/Policies, JwtOptions, TokenService, AuthSetup, AuthEndpoints, IdentitySeeder
│   │   ├── Users/UserEndpoints.cs
│   │   ├── Catalog/                     # Category, Product, AdminCatalogEndpoints, PublicCatalogEndpoints
│   │   ├── Inventory/                   # StockMovement, StockEndpoints
│   │   ├── Inquiries/                   # Inquiry, InquiryEndpoints
│   │   └── Dashboard/DashboardEndpoints.cs
│   └── tests/MedicalDepot.Api.Tests/    # ApiFactory, HttpExtensions, TestData, one *Tests.cs per feature
└── frontend/
    ├── vite.config.ts, index.html, package.json
    └── src/
        ├── main.tsx, App.tsx, AppProviders.tsx, styles/global.css
        ├── api/                         # client.ts, types.ts
        ├── lib/format.ts
        ├── auth/                        # AuthContext.tsx, ProtectedRoute.tsx
        ├── inquiry/InquiryCartContext.tsx
        ├── components/                  # PublicLayout, AdminLayout, ProductCard, Pagination, Field
        ├── pages/public/                # CatalogPage, ProductDetailPage, InquiryPage
        ├── pages/admin/                 # LoginPage, DashboardPage, ProductsPage, ProductFormPage, StockPanel, InquiriesPage, UsersPage
        └── test/                        # setup.ts, mockApi.ts, render.tsx
```

## Conventions used by every task

- Commands are PowerShell, run from the repo root `C:\Users\01PH1714.Jhuan.P\Documents\JJ\projects\medical_depot` unless stated.
- Back-end test command: `dotnet test backend/tests/MedicalDepot.Api.Tests --filter "FullyQualifiedName~<Class>"`.
- Front-end test command (from `frontend/`): `npx vitest run <path>`; type-check: `npm run typecheck`.
- Commit after each task with `git add -A; git commit -m "<message>"`.

---

# Part A — Back end

### Task 1: Repository scaffold, solution and health endpoint

**Files:**
- Create: `.gitignore`, `global.json`
- Create: `backend/MedicalDepot.slnx`
- Create: `backend/src/MedicalDepot.Api/MedicalDepot.Api.csproj`, `Program.cs`, `Properties/launchSettings.json`, `appsettings.json`
- Create: `backend/tests/MedicalDepot.Api.Tests/MedicalDepot.Api.Tests.csproj`, `HealthTests.cs`

**Interfaces:**
- Consumes: nothing.
- Produces: `public partial class Program` (test entry point for `WebApplicationFactory<Program>`); `GET /api/health` → `200 {"status":"ok"}`; API listens on `http://localhost:5080` in development.

- [ ] **Step 1: Initialise the repo and scaffold projects**

```powershell
git init
@'
{
  "sdk": { "version": "10.0.200", "rollForward": "latestFeature" }
}
'@ | Set-Content -Encoding utf8 global.json
dotnet new sln -n MedicalDepot -o backend
dotnet new web -n MedicalDepot.Api -o backend/src/MedicalDepot.Api --framework net10.0
New-Item -ItemType Directory -Force backend/tests/MedicalDepot.Api.Tests | Out-Null
```

Expected: `backend/MedicalDepot.slnx` exists (if the SDK produced `MedicalDepot.sln` instead, use that filename wherever `.slnx` appears below).

- [ ] **Step 2: Write `.gitignore`**

```gitignore
# .NET
bin/
obj/
*.user
.vs/
TestResults/

# Node
node_modules/
dist/
coverage/
*.tsbuildinfo

# Misc
.env
.env.*
!.env.example
*.log
.DS_Store
```

- [ ] **Step 3: Write the test project file and register both projects in the solution**

`backend/tests/MedicalDepot.Api.Tests/MedicalDepot.Api.Tests.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <IsPackable>false</IsPackable>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="Microsoft.NET.Test.Sdk" Version="17.*" />
    <PackageReference Include="xunit" Version="2.9.*" />
    <PackageReference Include="xunit.runner.visualstudio" Version="3.*" />
    <PackageReference Include="Microsoft.AspNetCore.Mvc.Testing" Version="10.0.*" />
  </ItemGroup>

  <ItemGroup>
    <Using Include="Xunit" />
  </ItemGroup>

  <ItemGroup>
    <ProjectReference Include="..\..\src\MedicalDepot.Api\MedicalDepot.Api.csproj" />
  </ItemGroup>

</Project>
```

```powershell
dotnet sln backend/MedicalDepot.slnx add backend/src/MedicalDepot.Api/MedicalDepot.Api.csproj backend/tests/MedicalDepot.Api.Tests/MedicalDepot.Api.Tests.csproj
```

- [ ] **Step 4: Write the failing test**

`backend/tests/MedicalDepot.Api.Tests/HealthTests.cs`:

```csharp
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MedicalDepot.Api.Tests;

public class HealthTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    [Fact]
    public async Task Health_endpoint_returns_ok()
    {
        var client = factory.CreateClient();

        var response = await client.GetAsync("/api/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<Dictionary<string, string>>();
        Assert.Equal("ok", body!["status"]);
    }
}
```

- [ ] **Step 5: Run the test to verify it fails**

Run: `dotnet test backend/tests/MedicalDepot.Api.Tests`
Expected: FAIL — build error `'Program' is inaccessible due to its protection level` (the template's `Program` is internal and has no `/api/health`).

- [ ] **Step 6: Write the minimal implementation**

`backend/src/MedicalDepot.Api/Program.cs`:

```csharp
var builder = WebApplication.CreateBuilder(args);

var app = builder.Build();

app.MapGet("/api/health", () => Results.Ok(new { status = "ok" }));

app.Run();

public partial class Program;
```

`backend/src/MedicalDepot.Api/Properties/launchSettings.json`:

```json
{
  "$schema": "https://json.schemastore.org/launchsettings.json",
  "profiles": {
    "http": {
      "commandName": "Project",
      "dotnetRunMessages": true,
      "launchBrowser": false,
      "applicationUrl": "http://localhost:5080",
      "environmentVariables": {
        "ASPNETCORE_ENVIRONMENT": "Development"
      }
    }
  }
}
```

`backend/src/MedicalDepot.Api/appsettings.json`:

```json
{
  "Logging": {
    "LogLevel": {
      "Default": "Information",
      "Microsoft.AspNetCore": "Warning"
    }
  },
  "AllowedHosts": "*"
}
```

- [ ] **Step 7: Run the test to verify it passes**

Run: `dotnet test backend/tests/MedicalDepot.Api.Tests`
Expected: PASS (1 passed).

- [ ] **Step 8: Commit**

```powershell
git add -A
git commit -m "chore: scaffold .NET 10 solution with health endpoint"
```

---

### Task 2: PostgreSQL, EF Core context, Identity user and test database fixture

**Files:**
- Create: `docker-compose.yml`, `.config/dotnet-tools.json` (via `dotnet new tool-manifest`)
- Modify: `backend/src/MedicalDepot.Api/MedicalDepot.Api.csproj` (packages), `Program.cs`
- Create: `backend/src/MedicalDepot.Api/appsettings.Development.json`
- Create: `backend/src/MedicalDepot.Api/Data/AppUser.cs`, `Data/AppDbContext.cs`, `Data/Migrations/*` (generated)
- Create: `backend/tests/MedicalDepot.Api.Tests/ApiFactory.cs`, `DatabaseTests.cs`
- Modify: `backend/tests/MedicalDepot.Api.Tests/HealthTests.cs`

**Interfaces:**
- Consumes: `Program` from Task 1.
- Produces:
  - `MedicalDepot.Api.Data.AppUser : IdentityUser { string FullName }`
  - `MedicalDepot.Api.Data.AppDbContext : IdentityDbContext<AppUser>` (ctor takes `DbContextOptions<AppDbContext>`)
  - Config keys: `ConnectionStrings:Default`, `Database:MigrateOnStartup` (bool; when true the app runs EF migrations at startup)
  - Test: `MedicalDepot.Api.Tests.ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime` creating and dropping a unique PostgreSQL database per instance.

- [ ] **Step 1: Make a PostgreSQL server available (one-time, needs the user's go-ahead because it installs software)**

Neither Docker nor PostgreSQL is installed on this machine. Ask the user which they prefer, then do exactly one of:

**Option A — native PostgreSQL via winget (elevated PowerShell):**

```powershell
winget install -e --id PostgreSQL.PostgreSQL.17 --override "--mode unattended --unattendedmodeui none --superpassword postgres --serverport 5432"
```

**Option B — Docker Desktop, then use the compose file in Step 2:**

```powershell
winget install -e --id Docker.DockerDesktop
# restart, start Docker Desktop, then:
docker compose up -d db
```

Verify the server is listening:

```powershell
Test-NetConnection localhost -Port 5432 | Select-Object TcpTestSucceeded
```

Expected: `TcpTestSucceeded : True`. If the user chose a different password or port, set `MD_TEST_PG` (e.g. `$env:MD_TEST_PG = "Host=localhost;Port=5433;Username=postgres;Password=secret"`) and adjust `appsettings.Development.json` accordingly.

- [ ] **Step 2: Add `docker-compose.yml` (used by Option B, harmless otherwise)**

```yaml
services:
  db:
    image: postgres:17
    environment:
      POSTGRES_USER: postgres
      POSTGRES_PASSWORD: postgres
      POSTGRES_DB: medical_depot
    ports:
      - "5432:5432"
    volumes:
      - pgdata:/var/lib/postgresql/data

volumes:
  pgdata:
```

- [ ] **Step 3: Add NuGet packages to the API project**

```powershell
dotnet add backend/src/MedicalDepot.Api package Microsoft.AspNetCore.Identity.EntityFrameworkCore --version "10.*"
dotnet add backend/src/MedicalDepot.Api package Npgsql.EntityFrameworkCore.PostgreSQL --version "10.*"
dotnet add backend/src/MedicalDepot.Api package Microsoft.EntityFrameworkCore.Design --version "10.*"
dotnet new tool-manifest
dotnet tool install dotnet-ef --version "10.*"
```

Expected: `dotnet restore` succeeds; `dotnet ef --version` prints `10.x`.

- [ ] **Step 4: Write the failing test and the test factory**

`backend/tests/MedicalDepot.Api.Tests/ApiFactory.cs`:

```csharp
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace MedicalDepot.Api.Tests;

/// <summary>
/// Boots the API against a brand-new PostgreSQL database that is dropped when the fixture is disposed.
/// One instance per test class (use <c>IClassFixture&lt;ApiFactory&gt;</c>).
/// </summary>
public class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly string _adminConnectionString =
        Environment.GetEnvironmentVariable("MD_TEST_PG")
        ?? "Host=localhost;Port=5432;Username=postgres;Password=postgres";

    private readonly string _databaseName = $"md_test_{Guid.NewGuid():N}";

    private string TestConnectionString =>
        new NpgsqlConnectionStringBuilder(_adminConnectionString) { Database = _databaseName }.ToString();

    public async Task InitializeAsync()
    {
        await using var connection = new NpgsqlConnection(_adminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"CREATE DATABASE \"{_databaseName}\"", connection);
        await command.ExecuteNonQueryAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = TestConnectionString,
                ["Database:MigrateOnStartup"] = "true",
            });
        });
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        NpgsqlConnection.ClearAllPools();
        await using var connection = new NpgsqlConnection(_adminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{_databaseName}\" WITH (FORCE)", connection);
        await command.ExecuteNonQueryAsync();
    }
}
```

`backend/tests/MedicalDepot.Api.Tests/DatabaseTests.cs`:

```csharp
using MedicalDepot.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedicalDepot.Api.Tests;

public class DatabaseTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Database_is_created_and_fully_migrated_on_startup()
    {
        _ = factory.CreateClient(); // forces the host (and startup migration) to run

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        Assert.True(await db.Database.CanConnectAsync());
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
    }
}
```

Update `HealthTests.cs` to use the new factory:

```csharp
using System.Net;
using System.Net.Http.Json;

namespace MedicalDepot.Api.Tests;

public class HealthTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Health_endpoint_returns_ok()
    {
        var client = factory.CreateClient();

        var response = await client.GetAsync("/api/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<Dictionary<string, string>>();
        Assert.Equal("ok", body!["status"]);
    }
}
```

- [ ] **Step 5: Run the tests to verify they fail**

Run: `dotnet test backend/tests/MedicalDepot.Api.Tests`
Expected: FAIL — build error `The type or namespace name 'AppDbContext' does not exist`.

- [ ] **Step 6: Implement the data layer and wire it into `Program.cs`**

`backend/src/MedicalDepot.Api/Data/AppUser.cs`:

```csharp
using Microsoft.AspNetCore.Identity;

namespace MedicalDepot.Api.Data;

public class AppUser : IdentityUser
{
    public string FullName { get; set; } = "";
}
```

`backend/src/MedicalDepot.Api/Data/AppDbContext.cs`:

```csharp
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : IdentityDbContext<AppUser>(options)
{
    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.Entity<AppUser>().Property(u => u.FullName).HasMaxLength(200);
    }
}
```

`backend/src/MedicalDepot.Api/Program.cs`:

```csharp
using MedicalDepot.Api.Data;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// The connection string is read lazily so test hosts can override configuration after Program starts.
builder.Services.AddDbContext<AppDbContext>((sp, options) =>
    options.UseNpgsql(sp.GetRequiredService<IConfiguration>().GetConnectionString("Default")));

var app = builder.Build();

if (app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
}

app.MapGet("/api/health", () => Results.Ok(new { status = "ok" }));

app.Run();

public partial class Program;
```

`backend/src/MedicalDepot.Api/appsettings.Development.json`:

```json
{
  "ConnectionStrings": {
    "Default": "Host=localhost;Port=5432;Database=medical_depot;Username=postgres;Password=postgres"
  },
  "Database": {
    "MigrateOnStartup": true
  }
}
```

- [ ] **Step 7: Generate the initial migration**

```powershell
dotnet ef migrations add Initial --project backend/src/MedicalDepot.Api --output-dir Data/Migrations
```

Expected: `Done.` and files under `backend/src/MedicalDepot.Api/Data/Migrations/` including `*_Initial.cs` that creates `AspNetUsers`, `AspNetRoles`, etc.

- [ ] **Step 8: Run the tests to verify they pass**

Run: `dotnet test backend/tests/MedicalDepot.Api.Tests`
Expected: PASS (2 passed). If a connection error appears, re-check Step 1 and `MD_TEST_PG`.

- [ ] **Step 9: Commit**

```powershell
git add -A
git commit -m "feat: add EF Core PostgreSQL context, Identity user, migrations and test database fixture"
```

---

### Task 3: JWT authentication, roles and owner seeding

**Files:**
- Modify: `backend/src/MedicalDepot.Api/MedicalDepot.Api.csproj` (JwtBearer package), `Program.cs`, `appsettings.json`, `appsettings.Development.json`
- Create: `backend/src/MedicalDepot.Api/Common/ValidationErrors.cs`
- Create: `backend/src/MedicalDepot.Api/Auth/Roles.cs`, `JwtOptions.cs`, `TokenService.cs`, `AuthSetup.cs`, `AuthEndpoints.cs`, `IdentitySeeder.cs`
- Modify: `backend/tests/MedicalDepot.Api.Tests/ApiFactory.cs`
- Create: `backend/tests/MedicalDepot.Api.Tests/HttpExtensions.cs`, `AuthTests.cs`

**Interfaces:**
- Consumes: `AppUser`, `AppDbContext` (Task 2).
- Produces:
  - `Roles.Owner|Staff|Investor` (string consts) and `Roles.All`; `Policies.StaffAccess|FinancialsAccess|OwnerOnly` (string consts)
  - `ValidationErrors { bool Any; ValidationErrors Add(string field, string message); IResult ToResult() }` in `MedicalDepot.Api.Common`
  - `POST /api/auth/login` body `{email, password}` → `200 LoginResponse(string AccessToken, DateTimeOffset ExpiresAt, string Id, string Email, string FullName, string[] Roles)`; `401` on any failure
  - `GET /api/auth/me` → `200 MeResponse(string Id, string Email, string FullName, string[] Roles)`
  - JWT claims: `sub`, `email`, `name`, `role` (array); `User.IsInRole` works; `User.FindFirstValue("sub")`
  - `WebApplication` extension `MapAuth()`; `IServiceCollection` extension `AddMedicalDepotAuth()`
  - Test helpers: `ApiFactory.OwnerEmail`, `ApiFactory.Password`, `Task<string> CreateUserAsync(string role)`, `Task<HttpClient> ClientAsync(string? role = null)` (bearer-authenticated for Owner/Staff/Investor), `Task<T> WithDbAsync<T>(Func<AppDbContext, Task<T>>)`, `Task WithDbAsync(Func<AppDbContext, Task>)`; `HttpExtensions.Json`, `PostJsonAsync`, `PutJsonAsync`, `ReadAsAsync<T>()`

- [ ] **Step 1: Add the JwtBearer package**

```powershell
dotnet add backend/src/MedicalDepot.Api package Microsoft.AspNetCore.Authentication.JwtBearer --version "10.*"
```

- [ ] **Step 2: Write the test helpers and the failing tests**

`backend/tests/MedicalDepot.Api.Tests/HttpExtensions.cs`:

```csharp
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MedicalDepot.Api.Tests;

public static class HttpExtensions
{
    /// <summary>Mirrors the API's JSON settings (web defaults + enums as strings).</summary>
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public static Task<HttpResponseMessage> PostJsonAsync<T>(this HttpClient client, string url, T body) =>
        client.PostAsJsonAsync(url, body, Json);

    public static Task<HttpResponseMessage> PutJsonAsync<T>(this HttpClient client, string url, T body) =>
        client.PutAsJsonAsync(url, body, Json);

    public static async Task<T> ReadAsAsync<T>(this HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<T>(Json)
        ?? throw new InvalidOperationException("Response body was empty.");
}
```

Replace `backend/tests/MedicalDepot.Api.Tests/ApiFactory.cs` with:

```csharp
using System.Net.Http.Headers;
using MedicalDepot.Api.Auth;
using MedicalDepot.Api.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MedicalDepot.Api.Tests;

/// <summary>
/// Boots the API against a brand-new PostgreSQL database that is dropped when the fixture is disposed.
/// One instance per test class (use <c>IClassFixture&lt;ApiFactory&gt;</c>).
/// </summary>
public class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string OwnerEmail = "owner@test.local";
    public const string Password = "Passw0rd!test";

    private readonly string _adminConnectionString =
        Environment.GetEnvironmentVariable("MD_TEST_PG")
        ?? "Host=localhost;Port=5432;Username=postgres;Password=postgres";

    private readonly string _databaseName = $"md_test_{Guid.NewGuid():N}";

    private string TestConnectionString =>
        new NpgsqlConnectionStringBuilder(_adminConnectionString) { Database = _databaseName }.ToString();

    public async Task InitializeAsync()
    {
        await using var connection = new NpgsqlConnection(_adminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"CREATE DATABASE \"{_databaseName}\"", connection);
        await command.ExecuteNonQueryAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = TestConnectionString,
                ["Database:MigrateOnStartup"] = "true",
                ["Jwt:Key"] = "test-only-signing-key-0123456789-abcdefghij",
                ["Jwt:Issuer"] = "medical-depot-tests",
                ["Jwt:Audience"] = "medical-depot-tests",
                ["Seed:OwnerEmail"] = OwnerEmail,
                ["Seed:OwnerPassword"] = Password,
                ["RateLimiting:InquiriesPerMinute"] = "1000",
            });
        });
    }

    /// <summary>Runs <paramref name="action"/> with a scoped <see cref="AppDbContext"/> (for arranging test data).</summary>
    public async Task<T> WithDbAsync<T>(Func<AppDbContext, Task<T>> action)
    {
        _ = Server; // ensure the host has started
        using var scope = Services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    public Task WithDbAsync(Func<AppDbContext, Task> action) =>
        WithDbAsync<int>(async db =>
        {
            await action(db);
            return 0;
        });

    /// <summary>Creates a user with the given role directly in the database and returns its email.</summary>
    public async Task<string> CreateUserAsync(string role)
    {
        _ = Server;
        using var scope = Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var email = $"{role.ToLowerInvariant()}-{Guid.NewGuid():N}@test.local";
        var user = new AppUser { UserName = email, Email = email, FullName = $"Test {role}" };
        var created = await users.CreateAsync(user, Password);
        if (!created.Succeeded)
            throw new InvalidOperationException(string.Join("; ", created.Errors.Select(e => e.Description)));
        await users.AddToRoleAsync(user, role);
        return email;
    }

    /// <summary>
    /// Returns a client. With no role it is anonymous; otherwise it is logged in (via the real login endpoint)
    /// as the seeded owner, or as a freshly created Staff/Investor user.
    /// </summary>
    public async Task<HttpClient> ClientAsync(string? role = null)
    {
        var client = CreateClient();
        if (role is null) return client;

        var email = role == Roles.Owner ? OwnerEmail : await CreateUserAsync(role);
        var response = await client.PostJsonAsync("/api/auth/login", new { email, password = Password });
        response.EnsureSuccessStatusCode();
        var login = await response.ReadAsAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        return client;
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        NpgsqlConnection.ClearAllPools();
        await using var connection = new NpgsqlConnection(_adminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{_databaseName}\" WITH (FORCE)", connection);
        await command.ExecuteNonQueryAsync();
    }
}
```

`backend/tests/MedicalDepot.Api.Tests/AuthTests.cs`:

```csharp
using System.Net;
using MedicalDepot.Api.Auth;

namespace MedicalDepot.Api.Tests;

public class AuthTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Login_with_valid_credentials_returns_token_and_roles()
    {
        var client = factory.CreateClient();

        var response = await client.PostJsonAsync("/api/auth/login",
            new { email = ApiFactory.OwnerEmail, password = ApiFactory.Password });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.ReadAsAsync<LoginResponse>();
        Assert.False(string.IsNullOrWhiteSpace(body.AccessToken));
        Assert.Contains(Roles.Owner, body.Roles);
        Assert.True(body.ExpiresAt > DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task Login_with_wrong_password_returns_401()
    {
        var client = factory.CreateClient();

        var response = await client.PostJsonAsync("/api/auth/login",
            new { email = ApiFactory.OwnerEmail, password = "definitely-wrong" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Login_with_unknown_email_returns_401()
    {
        var client = factory.CreateClient();

        var response = await client.PostJsonAsync("/api/auth/login",
            new { email = "nobody@test.local", password = ApiFactory.Password });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Login_with_missing_fields_returns_400_validation_problem()
    {
        var client = factory.CreateClient();

        var response = await client.PostJsonAsync("/api/auth/login", new { email = "", password = "" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Account_is_locked_after_five_failed_attempts()
    {
        var email = await factory.CreateUserAsync(Roles.Staff);
        var client = factory.CreateClient();

        for (var i = 0; i < 5; i++)
            await client.PostJsonAsync("/api/auth/login", new { email, password = "wrong-password" });

        var response = await client.PostJsonAsync("/api/auth/login", new { email, password = ApiFactory.Password });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Me_without_token_returns_401()
    {
        var response = await factory.CreateClient().GetAsync("/api/auth/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Me_with_token_returns_profile_and_roles()
    {
        var client = await factory.ClientAsync(Roles.Staff);

        var response = await client.GetAsync("/api/auth/me");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var me = await response.ReadAsAsync<MeResponse>();
        Assert.StartsWith("staff-", me.Email);
        Assert.Equal(new[] { Roles.Staff }, me.Roles);
    }
}
```

- [ ] **Step 3: Run the tests to verify they fail**

Run: `dotnet test backend/tests/MedicalDepot.Api.Tests --filter "FullyQualifiedName~AuthTests"`
Expected: FAIL — build errors (`Roles`, `LoginResponse`, `MeResponse` do not exist).

- [ ] **Step 4: Implement shared validation helper and auth types**

`backend/src/MedicalDepot.Api/Common/ValidationErrors.cs`:

```csharp
namespace MedicalDepot.Api.Common;

/// <summary>Collects field errors and turns them into an RFC 7807 validation problem (HTTP 400).</summary>
public sealed class ValidationErrors
{
    private readonly Dictionary<string, List<string>> _errors = new();

    public bool Any => _errors.Count > 0;

    public ValidationErrors Add(string field, string message)
    {
        if (!_errors.TryGetValue(field, out var list))
            _errors[field] = list = new List<string>();
        list.Add(message);
        return this;
    }

    public IResult ToResult() =>
        Results.ValidationProblem(_errors.ToDictionary(kv => kv.Key, kv => kv.Value.ToArray()));
}
```

`backend/src/MedicalDepot.Api/Auth/Roles.cs`:

```csharp
namespace MedicalDepot.Api.Auth;

public static class Roles
{
    public const string Owner = "Owner";
    public const string Staff = "Staff";
    public const string Investor = "Investor";

    public static readonly string[] All = [Owner, Staff, Investor];
}

public static class Policies
{
    public const string StaffAccess = "StaffAccess";           // Owner + Staff
    public const string FinancialsAccess = "FinancialsAccess"; // Owner + Investor
    public const string OwnerOnly = "OwnerOnly";
}
```

`backend/src/MedicalDepot.Api/Auth/JwtOptions.cs`:

```csharp
namespace MedicalDepot.Api.Auth;

public sealed class JwtOptions
{
    public const string Section = "Jwt";

    public string Issuer { get; set; } = "";
    public string Audience { get; set; } = "";
    public string Key { get; set; } = "";
    public int ExpiryMinutes { get; set; } = 480;
}
```

`backend/src/MedicalDepot.Api/Auth/TokenService.cs`:

```csharp
using System.Text;
using MedicalDepot.Api.Data;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace MedicalDepot.Api.Auth;

public sealed class TokenService(IOptions<JwtOptions> options, TimeProvider clock)
{
    public (string Token, DateTimeOffset ExpiresAt) Create(AppUser user, IEnumerable<string> roles)
    {
        var jwt = options.Value;
        var expiresAt = clock.GetUtcNow().AddMinutes(jwt.ExpiryMinutes);

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = jwt.Issuer,
            Audience = jwt.Audience,
            Expires = expiresAt.UtcDateTime,
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key)),
                SecurityAlgorithms.HmacSha256),
            Claims = new Dictionary<string, object>
            {
                ["sub"] = user.Id,
                ["email"] = user.Email!,
                ["name"] = user.FullName,
                ["role"] = roles.ToArray(),
            },
        };

        return (new JsonWebTokenHandler().CreateToken(descriptor), expiresAt);
    }
}
```

`backend/src/MedicalDepot.Api/Auth/AuthSetup.cs`:

```csharp
using System.Text;
using MedicalDepot.Api.Data;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace MedicalDepot.Api.Auth;

public static class AuthSetup
{
    public static IServiceCollection AddMedicalDepotAuth(this IServiceCollection services)
    {
        services.AddOptions<JwtOptions>()
            .BindConfiguration(JwtOptions.Section)
            .Validate(o => o.Key.Length >= 32, "Jwt:Key must be at least 32 characters.")
            .ValidateOnStart();
        services.AddSingleton<TokenService>();

        services.AddIdentityCore<AppUser>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.Password.RequiredLength = 8;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
            })
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<AppDbContext>();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        // Configured through options so the signing key is read lazily (tests override configuration after Program starts).
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtOptions>>((bearer, jwtOptions) =>
            {
                var jwt = jwtOptions.Value;
                bearer.MapInboundClaims = false;
                bearer.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwt.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwt.Audience,
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromMinutes(1),
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key)),
                    NameClaimType = "sub",
                    RoleClaimType = "role",
                };
            });

        services.AddAuthorizationBuilder()
            .AddPolicy(Policies.StaffAccess, p => p.RequireRole(Roles.Owner, Roles.Staff))
            .AddPolicy(Policies.FinancialsAccess, p => p.RequireRole(Roles.Owner, Roles.Investor))
            .AddPolicy(Policies.OwnerOnly, p => p.RequireRole(Roles.Owner));

        return services;
    }
}
```

`backend/src/MedicalDepot.Api/Auth/AuthEndpoints.cs`:

```csharp
using System.Security.Claims;
using MedicalDepot.Api.Common;
using MedicalDepot.Api.Data;
using Microsoft.AspNetCore.Identity;

namespace MedicalDepot.Api.Auth;

public record LoginRequest(string Email, string Password);

public record LoginResponse(string AccessToken, DateTimeOffset ExpiresAt, string Id, string Email, string FullName, string[] Roles);

public record MeResponse(string Id, string Email, string FullName, string[] Roles);

public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuth(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth");
        group.MapPost("/login", Login).AllowAnonymous();
        group.MapGet("/me", Me).RequireAuthorization();
        return app;
    }

    private static async Task<IResult> Login(LoginRequest request, UserManager<AppUser> users, TokenService tokens)
    {
        var errors = new ValidationErrors();
        if (string.IsNullOrWhiteSpace(request.Email)) errors.Add("email", "Email is required.");
        if (string.IsNullOrEmpty(request.Password)) errors.Add("password", "Password is required.");
        if (errors.Any) return errors.ToResult();

        var user = await users.FindByEmailAsync(request.Email.Trim());
        if (user is null || await users.IsLockedOutAsync(user)) return InvalidCredentials();

        if (!await users.CheckPasswordAsync(user, request.Password))
        {
            await users.AccessFailedAsync(user);
            return InvalidCredentials();
        }

        await users.ResetAccessFailedCountAsync(user);
        var roles = await users.GetRolesAsync(user);
        var (token, expiresAt) = tokens.Create(user, roles);
        return Results.Ok(new LoginResponse(token, expiresAt, user.Id, user.Email!, user.FullName, roles.ToArray()));
    }

    private static IResult Me(ClaimsPrincipal principal) =>
        Results.Ok(new MeResponse(
            principal.FindFirstValue("sub")!,
            principal.FindFirstValue("email")!,
            principal.FindFirstValue("name") ?? "",
            principal.FindAll("role").Select(c => c.Value).ToArray()));

    private static IResult InvalidCredentials() =>
        Results.Problem(title: "Invalid email or password.", statusCode: StatusCodes.Status401Unauthorized);
}
```

`backend/src/MedicalDepot.Api/Auth/IdentitySeeder.cs`:

```csharp
using MedicalDepot.Api.Data;
using Microsoft.AspNetCore.Identity;

namespace MedicalDepot.Api.Auth;

public static class IdentitySeeder
{
    /// <summary>Ensures the three roles exist and, when configured, creates the first Owner account.</summary>
    public static async Task SeedAsync(IServiceProvider services, IConfiguration configuration)
    {
        var roles = services.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in Roles.All)
        {
            if (!await roles.RoleExistsAsync(role))
                await roles.CreateAsync(new IdentityRole(role));
        }

        var email = configuration["Seed:OwnerEmail"];
        var password = configuration["Seed:OwnerPassword"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password)) return;

        var users = services.GetRequiredService<UserManager<AppUser>>();
        if (await users.FindByEmailAsync(email) is not null) return;

        var owner = new AppUser { UserName = email, Email = email, FullName = "Owner", EmailConfirmed = true };
        var result = await users.CreateAsync(owner, password);
        if (!result.Succeeded)
            throw new InvalidOperationException(
                "Could not create the seed owner: " + string.Join("; ", result.Errors.Select(e => e.Description)));
        await users.AddToRoleAsync(owner, Roles.Owner);
    }
}
```

- [ ] **Step 5: Wire into `Program.cs` and configuration**

`backend/src/MedicalDepot.Api/Program.cs`:

```csharp
using System.Text.Json.Serialization;
using MedicalDepot.Api.Auth;
using MedicalDepot.Api.Data;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// The connection string is read lazily so test hosts can override configuration after Program starts.
builder.Services.AddDbContext<AppDbContext>((sp, options) =>
    options.UseNpgsql(sp.GetRequiredService<IConfiguration>().GetConnectionString("Default")));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddMedicalDepotAuth();

var app = builder.Build();

if (app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
}

using (var scope = app.Services.CreateScope())
{
    await IdentitySeeder.SeedAsync(scope.ServiceProvider, app.Configuration);
}

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/api/health", () => Results.Ok(new { status = "ok" }));
app.MapAuth();

app.Run();

public partial class Program;
```

`appsettings.json` (replace):

```json
{
  "Logging": {
    "LogLevel": {
      "Default": "Information",
      "Microsoft.AspNetCore": "Warning"
    }
  },
  "AllowedHosts": "*",
  "Jwt": {
    "Issuer": "medical-depot",
    "Audience": "medical-depot-web",
    "ExpiryMinutes": 480
  }
}
```

`appsettings.Development.json` (replace):

```json
{
  "ConnectionStrings": {
    "Default": "Host=localhost;Port=5432;Database=medical_depot;Username=postgres;Password=postgres"
  },
  "Database": {
    "MigrateOnStartup": true
  },
  "Jwt": {
    "Key": "dev-only-signing-key-change-me-0123456789abcdef"
  },
  "Seed": {
    "OwnerEmail": "owner@medicaldepot.local",
    "OwnerPassword": "Owner#12345"
  }
}
```

- [ ] **Step 6: Run the tests to verify they pass**

Run: `dotnet test backend/tests/MedicalDepot.Api.Tests`
Expected: PASS (all tests, including Health and Database).

- [ ] **Step 7: Commit**

```powershell
git add -A
git commit -m "feat: add JWT login, roles, policies and owner seeding"
```

---

### Task 4: Owner user management

**Files:**
- Create: `backend/src/MedicalDepot.Api/Users/UserEndpoints.cs`
- Modify: `backend/src/MedicalDepot.Api/Program.cs`
- Test: `backend/tests/MedicalDepot.Api.Tests/UserTests.cs`

**Interfaces:**
- Consumes: `Roles`, `Policies`, `ValidationErrors`, `AppUser`, `ApiFactory.ClientAsync`.
- Produces:
  - `POST /api/admin/users` (OwnerOnly) body `CreateUserRequest(string Email, string FullName, string Password, string Role)` where `Role` ∈ {`Staff`,`Investor`} → `201 UserDto(string Id, string Email, string FullName, string[] Roles)`; `400` validation problem (keys `email`, `fullName`, `password`, `role`)
  - `GET /api/admin/users` (OwnerOnly) → `200 UserDto[]` ordered by email
  - `MapUsers()` endpoint extension

- [ ] **Step 1: Write the failing tests**

`backend/tests/MedicalDepot.Api.Tests/UserTests.cs`:

```csharp
using System.Net;
using MedicalDepot.Api.Auth;
using MedicalDepot.Api.Users;

namespace MedicalDepot.Api.Tests;

public class UserTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CreateUserRequest NewUser(string role = Roles.Staff) =>
        new($"new-{Guid.NewGuid():N}@test.local", "New Person", "Str0ng!pass", role);

    [Fact]
    public async Task Owner_can_create_a_staff_user_who_can_then_log_in()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var request = NewUser(Roles.Staff);

        var response = await owner.PostJsonAsync("/api/admin/users", request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.ReadAsAsync<UserDto>();
        Assert.Equal(request.Email, created.Email);
        Assert.Equal(new[] { Roles.Staff }, created.Roles);

        var login = await factory.CreateClient().PostJsonAsync("/api/auth/login",
            new { email = request.Email, password = request.Password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Fact]
    public async Task Creating_a_user_with_the_owner_role_is_rejected()
    {
        var owner = await factory.ClientAsync(Roles.Owner);

        var response = await owner.PostJsonAsync("/api/admin/users", NewUser(Roles.Owner));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("role", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Duplicate_email_is_rejected()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var request = NewUser();
        await owner.PostJsonAsync("/api/admin/users", request);

        var response = await owner.PostJsonAsync("/api/admin/users", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("email", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Weak_password_is_rejected()
    {
        var owner = await factory.ClientAsync(Roles.Owner);

        var response = await owner.PostJsonAsync("/api/admin/users", NewUser() with { Password = "short" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("password", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Owner_can_list_users()
    {
        var owner = await factory.ClientAsync(Roles.Owner);
        var request = NewUser(Roles.Investor);
        await owner.PostJsonAsync("/api/admin/users", request);

        var response = await owner.GetAsync("/api/admin/users");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var users = await response.ReadAsAsync<List<UserDto>>();
        Assert.Contains(users, u => u.Email == request.Email && u.Roles.Contains(Roles.Investor));
        Assert.Contains(users, u => u.Email == ApiFactory.OwnerEmail);
    }

    [Theory]
    [InlineData(Roles.Staff)]
    [InlineData(Roles.Investor)]
    public async Task Non_owners_are_forbidden(string role)
    {
        var client = await factory.ClientAsync(role);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/admin/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostJsonAsync("/api/admin/users", NewUser())).StatusCode);
    }

    [Fact]
    public async Task Anonymous_requests_are_unauthorized()
    {
        var response = await factory.CreateClient().GetAsync("/api/admin/users");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test backend/tests/MedicalDepot.Api.Tests --filter "FullyQualifiedName~UserTests"`
Expected: FAIL — build error (`CreateUserRequest`/`UserDto` do not exist).

- [ ] **Step 3: Implement the endpoints**

`backend/src/MedicalDepot.Api/Users/UserEndpoints.cs`:

```csharp
using MedicalDepot.Api.Auth;
using MedicalDepot.Api.Common;
using MedicalDepot.Api.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Api.Users;

public record CreateUserRequest(string Email, string FullName, string Password, string Role);

public record UserDto(string Id, string Email, string FullName, string[] Roles);

public static class UserEndpoints
{
    private static readonly string[] AssignableRoles = [Roles.Staff, Roles.Investor];

    public static IEndpointRouteBuilder MapUsers(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin/users").RequireAuthorization(Policies.OwnerOnly);
        group.MapGet("/", List);
        group.MapPost("/", Create);
        return app;
    }

    // One role lookup per user is fine: a shop has tens of accounts, not thousands.
    private static async Task<IResult> List(UserManager<AppUser> users)
    {
        var all = await users.Users.AsNoTracking().OrderBy(u => u.Email).ToListAsync();
        var result = new List<UserDto>();
        foreach (var user in all)
            result.Add(new UserDto(user.Id, user.Email!, user.FullName, (await users.GetRolesAsync(user)).ToArray()));
        return Results.Ok(result);
    }

    private static async Task<IResult> Create(CreateUserRequest request, UserManager<AppUser> users)
    {
        var errors = new ValidationErrors();
        var email = request.Email?.Trim() ?? "";
        var fullName = request.FullName?.Trim() ?? "";
        if (email.Length == 0) errors.Add("email", "Email is required.");
        if (fullName.Length == 0) errors.Add("fullName", "Full name is required.");
        if (string.IsNullOrEmpty(request.Password)) errors.Add("password", "Password is required.");
        if (!AssignableRoles.Contains(request.Role)) errors.Add("role", "Role must be Staff or Investor.");
        if (errors.Any) return errors.ToResult();

        var user = new AppUser { UserName = email, Email = email, FullName = fullName };
        var result = await users.CreateAsync(user, request.Password);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
                errors.Add(error.Code.StartsWith("Password") ? "password" : "email", error.Description);
            return errors.ToResult();
        }

        await users.AddToRoleAsync(user, request.Role);
        return Results.Created($"/api/admin/users/{user.Id}", new UserDto(user.Id, email, fullName, [request.Role]));
    }
}
```

In `Program.cs`, add the using and mapping:

```csharp
using MedicalDepot.Api.Users;   // add with the other usings
...
app.MapAuth();
app.MapUsers();                 // add below MapAuth()
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test backend/tests/MedicalDepot.Api.Tests --filter "FullyQualifiedName~UserTests"`
Expected: PASS (8 passed, counting theory cases).

- [ ] **Step 5: Commit**

```powershell
git add -A
git commit -m "feat: add owner-only user management endpoints"
```

### Task 5: Categories, products and the stock ledger (staff API)

**Files:**
- Create: `backend/src/MedicalDepot.Api/Common/Slugger.cs`, `Common/Paging.cs`, `Common/Like.cs`
- Create: `backend/src/MedicalDepot.Api/Catalog/Category.cs`, `Catalog/Product.cs`, `Catalog/AdminCatalogEndpoints.cs`
- Create: `backend/src/MedicalDepot.Api/Inventory/StockMovement.cs`
- Modify: `backend/src/MedicalDepot.Api/Data/AppDbContext.cs`, `Program.cs`; generate `Data/Migrations/*_AddCatalog.cs`
- Test: `backend/tests/MedicalDepot.Api.Tests/SluggerTests.cs`, `TestData.cs`, `AdminCatalogTests.cs`

**Interfaces:**
- Consumes: `ValidationErrors`, `Policies.StaffAccess`, `ApiFactory.ClientAsync/WithDbAsync`, `HttpExtensions`.
- Produces:
  - `Slugger.From(string) : string`; `Like.Contains(string) : string` (escaped `%term%` for `ILIKE`); `Paging.Normalize(int page, int pageSize, int max = 100) : (int Page, int PageSize)`; `PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize)`
  - Entities: `Category{Id,Name,Slug}`; `Product{Id,Sku,Name,Slug,GenericName,Manufacturer,Description,CategoryId,Category,ProductType,Price,CostPrice,IsPrescriptionOnly,IsPublished,ImageUrl,ReorderLevel,CreatedAt,UpdatedAt}`; `enum ProductType{Pharmacy=1,MedicalEquipment=2}`; `StockMovement{Id,ProductId,Product,QuantityChange,Reason,Note,CreatedBy,CreatedAt}`; `enum StockReason{Received=1,Sold=2,Adjustment=3,Damaged=4,Expired=5,Returned=6}`; `DbSet`s `Categories`, `Products`, `StockMovements`
  - DTOs: `CategoryRequest(string Name)`, `CategoryDto(Guid Id, string Name, string Slug)`, `ProductRequest(string Sku, string Name, string? GenericName, string? Manufacturer, string? Description, Guid CategoryId, ProductType ProductType, decimal Price, decimal CostPrice, bool IsPrescriptionOnly, bool IsPublished, string? ImageUrl, int ReorderLevel)`, `AdminProductDto(Guid Id, string Sku, string Name, string Slug, string? GenericName, string? Manufacturer, string? Description, Guid CategoryId, string CategoryName, ProductType ProductType, decimal Price, decimal CostPrice, bool IsPrescriptionOnly, bool IsPublished, string? ImageUrl, int ReorderLevel, int StockOnHand, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt)`
  - Endpoints (StaffAccess): `GET/POST /api/admin/categories`; `GET /api/admin/products?search&categoryId&lowStockOnly&page&pageSize` → `PagedResult<AdminProductDto>`; `GET /api/admin/products/{id}`; `POST /api/admin/products` (201); `PUT /api/admin/products/{id}`; `MapAdminCatalog()`
  - Test helpers: `TestData.NewSku()`, `TestData.Product(Guid categoryId, string? sku = null) : ProductRequest`, `CreateCategoryAsync(HttpClient, string? name = null)`, `CreateProductAsync(HttpClient, ProductRequest)`, `AddStockAsync(ApiFactory, Guid productId, int quantity, StockReason reason = Received)`

- [ ] **Step 1: Write the failing tests**

`backend/tests/MedicalDepot.Api.Tests/SluggerTests.cs`:

```csharp
using MedicalDepot.Api.Common;

namespace MedicalDepot.Api.Tests;

public class SluggerTests
{
    [Theory]
    [InlineData("Paracetamol 500mg (Tablet)", "paracetamol-500mg-tablet")]
    [InlineData("  Hello   World ", "hello-world")]
    [InlineData("BP Monitor - Digital", "bp-monitor-digital")]
    [InlineData("%%%", "")]
    public void From_produces_url_safe_slugs(string input, string expected) =>
        Assert.Equal(expected, Slugger.From(input));
}
```

`backend/tests/MedicalDepot.Api.Tests/TestData.cs`:

```csharp
using MedicalDepot.Api.Catalog;
using MedicalDepot.Api.Inventory;

namespace MedicalDepot.Api.Tests;

public static class TestData
{
    public static string NewSku() => "SKU-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();

    public static ProductRequest Product(Guid categoryId, string? sku = null) => new(
        Sku: sku ?? NewSku(),
        Name: "Paracetamol 500mg Tablet",
        GenericName: "Paracetamol",
        Manufacturer: "Acme Pharma",
        Description: "Pain reliever and fever reducer.",
        CategoryId: categoryId,
        ProductType: ProductType.Pharmacy,
        Price: 5.50m,
        CostPrice: 3.25m,
        IsPrescriptionOnly: false,
        IsPublished: true,
        ImageUrl: null,
        ReorderLevel: 10);

    public static async Task<CategoryDto> CreateCategoryAsync(HttpClient staff, string? name = null)
    {
        var response = await staff.PostJsonAsync("/api/admin/categories",
            new CategoryRequest(name ?? $"Category {Guid.NewGuid():N}"));
        response.EnsureSuccessStatusCode();
        return await response.ReadAsAsync<CategoryDto>();
    }

    public static async Task<AdminProductDto> CreateProductAsync(HttpClient staff, ProductRequest request)
    {
        var response = await staff.PostJsonAsync("/api/admin/products", request);
        response.EnsureSuccessStatusCode();
        return await response.ReadAsAsync<AdminProductDto>();
    }

    /// <summary>Writes a stock movement straight to the database (bypasses the API's business rules).</summary>
    public static Task AddStockAsync(ApiFactory factory, Guid productId, int quantity, StockReason reason = StockReason.Received) =>
        factory.WithDbAsync(async db =>
        {
            db.StockMovements.Add(new StockMovement
            {
                ProductId = productId,
                QuantityChange = quantity,
                Reason = reason,
                CreatedBy = "test",
                CreatedAt = DateTimeOffset.UtcNow,
            });
            await db.SaveChangesAsync();
        });
}
```

`backend/tests/MedicalDepot.Api.Tests/AdminCatalogTests.cs`:

```csharp
using System.Net;
using MedicalDepot.Api.Auth;
using MedicalDepot.Api.Catalog;
using MedicalDepot.Api.Common;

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
            TestData.Product(category.Id, "  abc-123 "));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var product = await response.ReadAsAsync<AdminProductDto>();
        Assert.Equal("ABC-123", product.Sku);
        Assert.Equal("paracetamol-500mg-tablet-abc-123", product.Slug);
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
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test backend/tests/MedicalDepot.Api.Tests --filter "FullyQualifiedName~AdminCatalogTests|FullyQualifiedName~SluggerTests"`
Expected: FAIL — build errors (`Slugger`, `Catalog` namespace, `StockMovement` do not exist).

- [ ] **Step 3: Implement the shared helpers**

`backend/src/MedicalDepot.Api/Common/Slugger.cs`:

```csharp
using System.Text.RegularExpressions;

namespace MedicalDepot.Api.Common;

public static partial class Slugger
{
    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NonAlphanumeric();

    /// <summary>Lower-cases, replaces runs of non-alphanumerics with '-' and trims '-'. ASCII only.</summary>
    public static string From(string text) =>
        NonAlphanumeric().Replace(text.Trim().ToLowerInvariant(), "-").Trim('-');
}
```

`backend/src/MedicalDepot.Api/Common/Paging.cs`:

```csharp
namespace MedicalDepot.Api.Common;

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);

public static class Paging
{
    public static (int Page, int PageSize) Normalize(int page, int pageSize, int max = 100) =>
        (Math.Max(1, page), Math.Clamp(pageSize, 1, max));
}
```

`backend/src/MedicalDepot.Api/Common/Like.cs`:

```csharp
namespace MedicalDepot.Api.Common;

public static class Like
{
    /// <summary>Builds a "contains" pattern for PostgreSQL ILIKE, escaping the wildcard characters in <paramref name="term"/>.</summary>
    public static string Contains(string term) =>
        "%" + term.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
}
```

- [ ] **Step 4: Implement the entities**

`backend/src/MedicalDepot.Api/Catalog/Category.cs`:

```csharp
namespace MedicalDepot.Api.Catalog;

public class Category
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Slug { get; set; } = "";
}
```

`backend/src/MedicalDepot.Api/Catalog/Product.cs`:

```csharp
namespace MedicalDepot.Api.Catalog;

public enum ProductType
{
    Pharmacy = 1,
    MedicalEquipment = 2,
}

public class Product
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Sku { get; set; } = "";
    public string Name { get; set; } = "";
    public string Slug { get; set; } = "";
    public string? GenericName { get; set; }
    public string? Manufacturer { get; set; }
    public string? Description { get; set; }
    public Guid CategoryId { get; set; }
    public Category? Category { get; set; }
    public ProductType ProductType { get; set; }
    public decimal Price { get; set; }
    public decimal CostPrice { get; set; }
    public bool IsPrescriptionOnly { get; set; }
    public bool IsPublished { get; set; }
    public string? ImageUrl { get; set; }
    public int ReorderLevel { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
```

`backend/src/MedicalDepot.Api/Inventory/StockMovement.cs`:

```csharp
using MedicalDepot.Api.Catalog;

namespace MedicalDepot.Api.Inventory;

public enum StockReason
{
    Received = 1,
    Sold = 2,
    Adjustment = 3,
    Damaged = 4,
    Expired = 5,
    Returned = 6,
}

/// <summary>One immutable line of the stock ledger. Stock on hand is the sum of <see cref="QuantityChange"/>.</summary>
public class StockMovement
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProductId { get; set; }
    public Product? Product { get; set; }
    public int QuantityChange { get; set; }
    public StockReason Reason { get; set; }
    public string? Note { get; set; }
    public string CreatedBy { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
}
```

- [ ] **Step 5: Register the entities in the DbContext and create the migration**

Replace `backend/src/MedicalDepot.Api/Data/AppDbContext.cs`:

```csharp
using MedicalDepot.Api.Catalog;
using MedicalDepot.Api.Inventory;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : IdentityDbContext<AppUser>(options)
{
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.Entity<AppUser>().Property(u => u.FullName).HasMaxLength(200);

        builder.Entity<Category>(e =>
        {
            e.Property(c => c.Name).HasMaxLength(100).IsRequired();
            e.Property(c => c.Slug).HasMaxLength(120).IsRequired();
            e.HasIndex(c => c.Name).IsUnique();
            e.HasIndex(c => c.Slug).IsUnique();
        });

        builder.Entity<Product>(e =>
        {
            e.Property(p => p.Sku).HasMaxLength(50).IsRequired();
            e.Property(p => p.Name).HasMaxLength(200).IsRequired();
            e.Property(p => p.Slug).HasMaxLength(260).IsRequired();
            e.Property(p => p.GenericName).HasMaxLength(200);
            e.Property(p => p.Manufacturer).HasMaxLength(200);
            e.Property(p => p.Description).HasMaxLength(4000);
            e.Property(p => p.ImageUrl).HasMaxLength(500);
            e.Property(p => p.ProductType).HasConversion<string>().HasMaxLength(30);
            e.Property(p => p.Price).HasPrecision(12, 2);
            e.Property(p => p.CostPrice).HasPrecision(12, 2);
            e.HasIndex(p => p.Sku).IsUnique();
            e.HasIndex(p => p.Slug).IsUnique();
            e.HasIndex(p => p.CategoryId);
            e.HasOne(p => p.Category).WithMany().HasForeignKey(p => p.CategoryId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<StockMovement>(e =>
        {
            e.Property(m => m.Reason).HasConversion<string>().HasMaxLength(20);
            e.Property(m => m.Note).HasMaxLength(500);
            e.Property(m => m.CreatedBy).HasMaxLength(200).IsRequired();
            e.HasIndex(m => m.ProductId);
            e.HasOne(m => m.Product).WithMany().HasForeignKey(m => m.ProductId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
```

```powershell
dotnet ef migrations add AddCatalog --project backend/src/MedicalDepot.Api --output-dir Data/Migrations
```

Expected: `Done.`; the new migration creates `Categories`, `Products`, `StockMovements`.

- [ ] **Step 6: Implement the staff catalog endpoints**

`backend/src/MedicalDepot.Api/Catalog/AdminCatalogEndpoints.cs`:

```csharp
using MedicalDepot.Api.Auth;
using MedicalDepot.Api.Common;
using MedicalDepot.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Api.Catalog;

public record CategoryRequest(string Name);

public record CategoryDto(Guid Id, string Name, string Slug);

public record ProductRequest(
    string Sku,
    string Name,
    string? GenericName,
    string? Manufacturer,
    string? Description,
    Guid CategoryId,
    ProductType ProductType,
    decimal Price,
    decimal CostPrice,
    bool IsPrescriptionOnly,
    bool IsPublished,
    string? ImageUrl,
    int ReorderLevel);

public record AdminProductDto(
    Guid Id,
    string Sku,
    string Name,
    string Slug,
    string? GenericName,
    string? Manufacturer,
    string? Description,
    Guid CategoryId,
    string CategoryName,
    ProductType ProductType,
    decimal Price,
    decimal CostPrice,
    bool IsPrescriptionOnly,
    bool IsPublished,
    string? ImageUrl,
    int ReorderLevel,
    int StockOnHand,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public static class AdminCatalogEndpoints
{
    private const decimal MaxPrice = 10_000_000m;

    public static IEndpointRouteBuilder MapAdminCatalog(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin").RequireAuthorization(Policies.StaffAccess);
        group.MapGet("/categories", ListCategories);
        group.MapPost("/categories", CreateCategory);
        group.MapGet("/products", ListProducts);
        group.MapGet("/products/{id:guid}", GetProduct);
        group.MapPost("/products", CreateProduct);
        group.MapPut("/products/{id:guid}", UpdateProduct);
        return app;
    }

    // ---- categories ----

    private static async Task<IResult> ListCategories(AppDbContext db) =>
        Results.Ok(await db.Categories.AsNoTracking()
            .OrderBy(c => c.Name)
            .Select(c => new CategoryDto(c.Id, c.Name, c.Slug))
            .ToListAsync());

    private static async Task<IResult> CreateCategory(CategoryRequest request, AppDbContext db)
    {
        var errors = new ValidationErrors();
        var name = request.Name?.Trim() ?? "";
        var slug = Slugger.From(name);
        if (name.Length == 0) errors.Add("name", "Name is required.");
        else if (name.Length > 100) errors.Add("name", "Name must be 100 characters or fewer.");
        else if (slug.Length == 0) errors.Add("name", "Name must contain letters or numbers.");
        else if (await db.Categories.AnyAsync(c => c.Name.ToLower() == name.ToLower() || c.Slug == slug))
            errors.Add("name", "A category with this name already exists.");
        if (errors.Any) return errors.ToResult();

        var category = new Category { Name = name, Slug = slug };
        db.Categories.Add(category);
        await db.SaveChangesAsync();
        return Results.Created($"/api/admin/categories/{category.Id}", new CategoryDto(category.Id, category.Name, category.Slug));
    }

    // ---- products ----

    private static async Task<IResult> ListProducts(
        AppDbContext db, string? search, Guid? categoryId, bool lowStockOnly = false, int page = 1, int pageSize = 20)
    {
        (page, pageSize) = Paging.Normalize(page, pageSize);

        var query = db.Products.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = Like.Contains(search.Trim());
            query = query.Where(p => EF.Functions.ILike(p.Name, pattern)
                || EF.Functions.ILike(p.Sku, pattern)
                || (p.GenericName != null && EF.Functions.ILike(p.GenericName, pattern)));
        }
        if (categoryId is { } category) query = query.Where(p => p.CategoryId == category);
        if (lowStockOnly)
            query = query.Where(p =>
                (db.StockMovements.Where(m => m.ProductId == p.Id).Sum(m => (int?)m.QuantityChange) ?? 0) <= p.ReorderLevel);

        var total = await query.CountAsync();
        var items = await ProjectAdmin(db,
                query.OrderBy(p => p.Name).ThenBy(p => p.Id).Skip((page - 1) * pageSize).Take(pageSize))
            .ToListAsync();
        return Results.Ok(new PagedResult<AdminProductDto>(items, total, page, pageSize));
    }

    private static async Task<IResult> GetProduct(Guid id, AppDbContext db) =>
        await LoadAsync(db, id) is { } dto ? Results.Ok(dto) : Results.NotFound();

    private static async Task<IResult> CreateProduct(ProductRequest request, AppDbContext db, TimeProvider clock)
    {
        var errors = await ValidateAsync(request, db, existingId: null);
        if (errors.Any) return errors.ToResult();

        var now = clock.GetUtcNow();
        var product = new Product { CreatedAt = now, UpdatedAt = now };
        Apply(product, request);
        product.Slug = Slugger.From($"{product.Name} {product.Sku}");
        db.Products.Add(product);
        await db.SaveChangesAsync();

        return Results.Created($"/api/admin/products/{product.Id}", await LoadAsync(db, product.Id));
    }

    private static async Task<IResult> UpdateProduct(Guid id, ProductRequest request, AppDbContext db, TimeProvider clock)
    {
        var product = await db.Products.FirstOrDefaultAsync(p => p.Id == id);
        if (product is null) return Results.NotFound();

        var errors = await ValidateAsync(request, db, existingId: id);
        if (errors.Any) return errors.ToResult();

        Apply(product, request); // the slug is deliberately left untouched so public links keep working
        product.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync();

        return Results.Ok(await LoadAsync(db, id));
    }

    // ---- helpers ----

    private static IQueryable<AdminProductDto> ProjectAdmin(AppDbContext db, IQueryable<Product> query) =>
        query.Select(p => new AdminProductDto(
            p.Id, p.Sku, p.Name, p.Slug, p.GenericName, p.Manufacturer, p.Description,
            p.CategoryId, p.Category!.Name, p.ProductType, p.Price, p.CostPrice,
            p.IsPrescriptionOnly, p.IsPublished, p.ImageUrl, p.ReorderLevel,
            db.StockMovements.Where(m => m.ProductId == p.Id).Sum(m => (int?)m.QuantityChange) ?? 0,
            p.CreatedAt, p.UpdatedAt));

    private static Task<AdminProductDto?> LoadAsync(AppDbContext db, Guid id) =>
        ProjectAdmin(db, db.Products.AsNoTracking().Where(p => p.Id == id)).FirstOrDefaultAsync();

    private static void Apply(Product product, ProductRequest request)
    {
        product.Sku = request.Sku.Trim().ToUpperInvariant();
        product.Name = request.Name.Trim();
        product.GenericName = NullIfBlank(request.GenericName);
        product.Manufacturer = NullIfBlank(request.Manufacturer);
        product.Description = NullIfBlank(request.Description);
        product.CategoryId = request.CategoryId;
        product.ProductType = request.ProductType;
        product.Price = Math.Round(request.Price, 2);
        product.CostPrice = Math.Round(request.CostPrice, 2);
        product.IsPrescriptionOnly = request.IsPrescriptionOnly;
        product.IsPublished = request.IsPublished;
        product.ImageUrl = NullIfBlank(request.ImageUrl);
        product.ReorderLevel = request.ReorderLevel;
    }

    private static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static async Task<ValidationErrors> ValidateAsync(ProductRequest request, AppDbContext db, Guid? existingId)
    {
        var errors = new ValidationErrors();

        var sku = request.Sku?.Trim().ToUpperInvariant() ?? "";
        if (sku.Length == 0) errors.Add("sku", "SKU is required.");
        else if (sku.Length > 50) errors.Add("sku", "SKU must be 50 characters or fewer.");
        else
        {
            var others = db.Products.Where(p => p.Sku == sku);
            if (existingId is { } self) others = others.Where(p => p.Id != self);
            if (await others.AnyAsync()) errors.Add("sku", "SKU already exists.");
        }

        var name = request.Name?.Trim() ?? "";
        if (name.Length == 0) errors.Add("name", "Name is required.");
        else if (name.Length > 200) errors.Add("name", "Name must be 200 characters or fewer.");

        if (request.GenericName?.Length > 200) errors.Add("genericName", "Generic name must be 200 characters or fewer.");
        if (request.Manufacturer?.Length > 200) errors.Add("manufacturer", "Manufacturer must be 200 characters or fewer.");
        if (request.Description?.Length > 4000) errors.Add("description", "Description must be 4000 characters or fewer.");

        if (request.Price < 0 || request.Price > MaxPrice) errors.Add("price", "Price must be between 0 and 10,000,000.");
        if (request.CostPrice < 0 || request.CostPrice > MaxPrice) errors.Add("costPrice", "Cost price must be between 0 and 10,000,000.");
        if (request.ReorderLevel < 0) errors.Add("reorderLevel", "Reorder level cannot be negative.");

        if (!Enum.IsDefined(request.ProductType)) errors.Add("productType", "Product type is invalid.");
        else if (request.IsPrescriptionOnly && request.ProductType != ProductType.Pharmacy)
            errors.Add("isPrescriptionOnly", "Only pharmacy products can be prescription-only.");

        if (!string.IsNullOrWhiteSpace(request.ImageUrl))
        {
            var valid = Uri.TryCreate(request.ImageUrl.Trim(), UriKind.Absolute, out var uri)
                && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
            if (!valid) errors.Add("imageUrl", "Image URL must be a valid http(s) URL.");
            else if (request.ImageUrl.Length > 500) errors.Add("imageUrl", "Image URL must be 500 characters or fewer.");
        }

        if (!await db.Categories.AnyAsync(c => c.Id == request.CategoryId))
            errors.Add("categoryId", "Category does not exist.");

        return errors;
    }
}
```

Register in `Program.cs` (add `using MedicalDepot.Api.Catalog;` and below `app.MapUsers();`):

```csharp
app.MapAdminCatalog();
```

- [ ] **Step 7: Run the tests to verify they pass**

Run: `dotnet test backend/tests/MedicalDepot.Api.Tests`
Expected: PASS (all tests). If the `Assert.Equivalent` call is flagged missing, the xunit package is older than 2.5 — confirm the csproj uses `2.9.*`.

- [ ] **Step 8: Commit**

```powershell
git add -A
git commit -m "feat: add category and product staff API with stock-on-hand projection"
```

---

### Task 6: Stock movement endpoints

**Files:**
- Create: `backend/src/MedicalDepot.Api/Inventory/StockEndpoints.cs`
- Modify: `backend/src/MedicalDepot.Api/Program.cs`
- Test: `backend/tests/MedicalDepot.Api.Tests/StockTests.cs`

**Interfaces:**
- Consumes: `StockMovement`, `StockReason`, `Product`, `AdminProductDto`, `TestData`, `Policies.StaffAccess`, `ValidationErrors`.
- Produces:
  - `POST /api/admin/products/{productId}/stock-movements` body `StockMovementRequest(int QuantityChange, StockReason Reason, string? Note)` → `201 StockMovementDto(Guid Id, int QuantityChange, StockReason Reason, string? Note, string CreatedBy, DateTimeOffset CreatedAt)`; `400` validation (key `quantityChange`, `reason`, `note`); `404` unknown product
  - `GET /api/admin/products/{productId}/stock-movements` → `200 StockMovementDto[]`, newest first, at most 200
  - `MapStock()`
  - Rules: `Received`/`Returned` must be positive; `Sold`/`Damaged`/`Expired` must be negative; `Adjustment` either sign; never zero; on-hand may not drop below zero; concurrent requests for the same product are serialised with a row lock.

- [ ] **Step 1: Write the failing tests**

`backend/tests/MedicalDepot.Api.Tests/StockTests.cs`:

```csharp
using System.Net;
using MedicalDepot.Api.Auth;
using MedicalDepot.Api.Catalog;
using MedicalDepot.Api.Inventory;

namespace MedicalDepot.Api.Tests;

public class StockTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static string Url(Guid productId) => $"/api/admin/products/{productId}/stock-movements";

    private static StockMovementRequest Move(int quantity, StockReason reason, string? note = null) =>
        new(quantity, reason, note);

    private async Task<(HttpClient Staff, AdminProductDto Product)> ArrangeAsync()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var category = await TestData.CreateCategoryAsync(staff);
        var product = await TestData.CreateProductAsync(staff, TestData.Product(category.Id));
        return (staff, product);
    }

    private static async Task<int> OnHandAsync(HttpClient staff, Guid productId) =>
        (await (await staff.GetAsync($"/api/admin/products/{productId}")).ReadAsAsync<AdminProductDto>()).StockOnHand;

    [Fact]
    public async Task Receiving_then_selling_updates_stock_on_hand()
    {
        var (staff, product) = await ArrangeAsync();

        var received = await staff.PostJsonAsync(Url(product.Id), Move(10, StockReason.Received, "Initial delivery"));
        var sold = await staff.PostJsonAsync(Url(product.Id), Move(-3, StockReason.Sold));

        Assert.Equal(HttpStatusCode.Created, received.StatusCode);
        Assert.Equal(HttpStatusCode.Created, sold.StatusCode);
        Assert.Equal(7, await OnHandAsync(staff, product.Id));
    }

    [Fact]
    public async Task Selling_more_than_on_hand_is_rejected_and_changes_nothing()
    {
        var (staff, product) = await ArrangeAsync();
        await staff.PostJsonAsync(Url(product.Id), Move(2, StockReason.Received));

        var response = await staff.PostJsonAsync(Url(product.Id), Move(-3, StockReason.Sold));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("quantityChange", body);
        Assert.Contains("On hand: 2", body);
        Assert.Equal(2, await OnHandAsync(staff, product.Id));
    }

    [Theory]
    [InlineData(StockReason.Received, -1)]
    [InlineData(StockReason.Returned, -1)]
    [InlineData(StockReason.Sold, 1)]
    [InlineData(StockReason.Damaged, 1)]
    [InlineData(StockReason.Expired, 1)]
    public async Task Quantity_sign_must_match_the_reason(StockReason reason, int quantity)
    {
        var (staff, product) = await ArrangeAsync();
        await TestData.AddStockAsync(factory, product.Id, 100);

        var response = await staff.PostJsonAsync(Url(product.Id), Move(quantity, reason));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("quantityChange", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Zero_quantity_is_rejected()
    {
        var (staff, product) = await ArrangeAsync();

        var response = await staff.PostJsonAsync(Url(product.Id), Move(0, StockReason.Adjustment));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Adjustments_may_be_positive_or_negative()
    {
        var (staff, product) = await ArrangeAsync();

        await staff.PostJsonAsync(Url(product.Id), Move(5, StockReason.Adjustment, "Stock count"));
        var down = await staff.PostJsonAsync(Url(product.Id), Move(-2, StockReason.Adjustment, "Recount"));

        Assert.Equal(HttpStatusCode.Created, down.StatusCode);
        Assert.Equal(3, await OnHandAsync(staff, product.Id));
    }

    [Fact]
    public async Task History_is_newest_first_and_records_who_made_the_change()
    {
        var (staff, product) = await ArrangeAsync();
        await staff.PostJsonAsync(Url(product.Id), Move(10, StockReason.Received, "first"));
        await staff.PostJsonAsync(Url(product.Id), Move(-1, StockReason.Sold, "second"));

        var history = await (await staff.GetAsync(Url(product.Id))).ReadAsAsync<List<StockMovementDto>>();

        Assert.Equal(new[] { "second", "first" }, history.Select(h => h.Note));
        Assert.All(history, h => Assert.Equal("Test Staff", h.CreatedBy));
    }

    [Fact]
    public async Task Unknown_product_returns_404()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        var url = Url(Guid.NewGuid());

        Assert.Equal(HttpStatusCode.NotFound, (await staff.PostJsonAsync(url, Move(1, StockReason.Received))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await staff.GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task Investors_are_forbidden_and_anonymous_is_unauthorized()
    {
        var (_, product) = await ArrangeAsync();
        var investor = await factory.ClientAsync(Roles.Investor);

        Assert.Equal(HttpStatusCode.Forbidden, (await investor.GetAsync(Url(product.Id))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await investor.PostJsonAsync(Url(product.Id), Move(1, StockReason.Received))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync(Url(product.Id))).StatusCode);
    }

    [Fact]
    public async Task Concurrent_sales_can_never_drive_stock_below_zero()
    {
        var (staff, product) = await ArrangeAsync();
        await TestData.AddStockAsync(factory, product.Id, 3);

        var responses = await Task.WhenAll(Enumerable.Range(0, 6)
            .Select(_ => staff.PostJsonAsync(Url(product.Id), Move(-1, StockReason.Sold))));

        Assert.Equal(3, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(3, responses.Count(r => r.StatusCode == HttpStatusCode.BadRequest));
        Assert.Equal(0, await OnHandAsync(staff, product.Id));
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test backend/tests/MedicalDepot.Api.Tests --filter "FullyQualifiedName~StockTests"`
Expected: FAIL — build error (`StockMovementRequest`/`StockMovementDto` do not exist).

- [ ] **Step 3: Implement the endpoints**

`backend/src/MedicalDepot.Api/Inventory/StockEndpoints.cs`:

```csharp
using System.Security.Claims;
using MedicalDepot.Api.Auth;
using MedicalDepot.Api.Common;
using MedicalDepot.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Api.Inventory;

public record StockMovementRequest(int QuantityChange, StockReason Reason, string? Note);

public record StockMovementDto(
    Guid Id, int QuantityChange, StockReason Reason, string? Note, string CreatedBy, DateTimeOffset CreatedAt);

public static class StockEndpoints
{
    public static IEndpointRouteBuilder MapStock(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin/products/{productId:guid}/stock-movements")
            .RequireAuthorization(Policies.StaffAccess);
        group.MapGet("/", List);
        group.MapPost("/", Record);
        return app;
    }

    private static async Task<IResult> List(Guid productId, AppDbContext db)
    {
        if (!await db.Products.AnyAsync(p => p.Id == productId)) return Results.NotFound();

        var movements = await db.StockMovements.AsNoTracking()
            .Where(m => m.ProductId == productId)
            .OrderByDescending(m => m.CreatedAt).ThenByDescending(m => m.Id)
            .Take(200)
            .Select(m => new StockMovementDto(m.Id, m.QuantityChange, m.Reason, m.Note, m.CreatedBy, m.CreatedAt))
            .ToListAsync();
        return Results.Ok(movements);
    }

    private static async Task<IResult> Record(
        Guid productId, StockMovementRequest request, AppDbContext db, ClaimsPrincipal user, TimeProvider clock)
    {
        var errors = Validate(request);
        if (errors.Any) return errors.ToResult();
        if (!await db.Products.AnyAsync(p => p.Id == productId)) return Results.NotFound();

        // Lock the product row so concurrent movements for the same product are serialised:
        // the on-hand check below then always sees every committed movement.
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM \"Products\" WHERE \"Id\" = {productId} FOR UPDATE");

        var onHand = await db.StockMovements
            .Where(m => m.ProductId == productId)
            .SumAsync(m => (int?)m.QuantityChange) ?? 0;
        if (onHand + request.QuantityChange < 0)
            return errors.Add("quantityChange", $"Not enough stock. On hand: {onHand}.").ToResult(); // disposing the transaction rolls back

        var movement = new StockMovement
        {
            ProductId = productId,
            QuantityChange = request.QuantityChange,
            Reason = request.Reason,
            Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim(),
            CreatedBy = user.FindFirstValue("name") ?? user.FindFirstValue("email") ?? "unknown",
            CreatedAt = clock.GetUtcNow(),
        };
        db.StockMovements.Add(movement);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return Results.Created(
            $"/api/admin/products/{productId}/stock-movements",
            new StockMovementDto(movement.Id, movement.QuantityChange, movement.Reason, movement.Note, movement.CreatedBy, movement.CreatedAt));
    }

    private static ValidationErrors Validate(StockMovementRequest request)
    {
        var errors = new ValidationErrors();

        if (!Enum.IsDefined(request.Reason))
            errors.Add("reason", "Reason is invalid.");

        if (request.QuantityChange == 0)
            errors.Add("quantityChange", "Quantity change cannot be zero.");
        else if (request.Reason is StockReason.Received or StockReason.Returned && request.QuantityChange < 0)
            errors.Add("quantityChange", $"{request.Reason} must be a positive quantity.");
        else if (request.Reason is StockReason.Sold or StockReason.Damaged or StockReason.Expired && request.QuantityChange > 0)
            errors.Add("quantityChange", $"{request.Reason} must be a negative quantity.");

        if (request.Note?.Length > 500)
            errors.Add("note", "Note must be 500 characters or fewer.");

        return errors;
    }
}
```

In `Program.cs` add `using MedicalDepot.Api.Inventory;` and, below `app.MapAdminCatalog();`:

```csharp
app.MapStock();
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test backend/tests/MedicalDepot.Api.Tests --filter "FullyQualifiedName~StockTests"`
Expected: PASS (13 passed, counting theory cases), including the concurrency test.

- [ ] **Step 5: Commit**

```powershell
git add -A
git commit -m "feat: add stock movement endpoints with non-negative stock guarantee"
```

### Task 7: Public catalog API

**Files:**
- Create: `backend/src/MedicalDepot.Api/Catalog/PublicCatalogEndpoints.cs`
- Modify: `backend/src/MedicalDepot.Api/Program.cs`
- Test: `backend/tests/MedicalDepot.Api.Tests/PublicCatalogTests.cs`

**Interfaces:**
- Consumes: `Product`, `Category`, `StockMovement`, `ProductType`, `PagedResult<T>`, `Paging`, `Like`, `TestData`.
- Produces (all anonymous):
  - `GET /api/catalog/categories` → `CatalogCategoryDto(Guid Id, string Name, string Slug, int ProductCount)[]` (only categories with ≥1 published product, ordered by name)
  - `GET /api/catalog/products?search&categoryId&type&page&pageSize` (defaults page 1, pageSize 12, max 48) → `PagedResult<CatalogProductDto>`; published products only, ordered by name; `search` matches name, generic name or manufacturer (case-insensitive)
  - `GET /api/catalog/products/{slug}` → `CatalogProductDto` or `404`
  - `CatalogProductDto(Guid Id, string Slug, string Name, string? GenericName, string? Manufacturer, string? Description, Guid CategoryId, string CategoryName, ProductType ProductType, decimal Price, bool IsPrescriptionOnly, string? ImageUrl, bool InStock)` — **no SKU, cost price or stock quantity**
  - `MapPublicCatalog()`

- [ ] **Step 1: Write the failing tests**

`backend/tests/MedicalDepot.Api.Tests/PublicCatalogTests.cs`:

```csharp
using System.Net;
using MedicalDepot.Api.Auth;
using MedicalDepot.Api.Catalog;
using MedicalDepot.Api.Common;

namespace MedicalDepot.Api.Tests;

public class PublicCatalogTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static string Token() => Guid.NewGuid().ToString("N")[..8];

    private async Task<(HttpClient Staff, CategoryDto Category)> ArrangeAsync()
    {
        var staff = await factory.ClientAsync(Roles.Staff);
        return (staff, await TestData.CreateCategoryAsync(staff));
    }

    private static async Task<PagedResult<CatalogProductDto>> ListAsync(HttpClient client, string query) =>
        await (await client.GetAsync($"/api/catalog/products?{query}")).ReadAsAsync<PagedResult<CatalogProductDto>>();

    [Fact]
    public async Task Only_published_products_are_listed_and_no_login_is_needed()
    {
        var (staff, category) = await ArrangeAsync();
        var visible = await TestData.CreateProductAsync(staff, TestData.Product(category.Id));
        await TestData.CreateProductAsync(staff, TestData.Product(category.Id) with { IsPublished = false });

        var page = await ListAsync(factory.CreateClient(), $"categoryId={category.Id}");

        Assert.Equal(visible.Id, Assert.Single(page.Items).Id);
        Assert.Equal(1, page.Total);
    }

    [Fact]
    public async Task Public_json_never_contains_cost_price_sku_or_stock_quantity()
    {
        var (staff, category) = await ArrangeAsync();
        var product = await TestData.CreateProductAsync(staff, TestData.Product(category.Id));
        await TestData.AddStockAsync(factory, product.Id, 42);
        var client = factory.CreateClient();

        var listJson = await (await client.GetAsync($"/api/catalog/products?categoryId={category.Id}")).Content.ReadAsStringAsync();
        var detailJson = await (await client.GetAsync($"/api/catalog/products/{product.Slug}")).Content.ReadAsStringAsync();

        foreach (var json in new[] { listJson, detailJson })
        {
            Assert.DoesNotContain("costPrice", json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("stockOnHand", json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("\"sku\"", json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("quantity", json, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task In_stock_reflects_the_stock_ledger()
    {
        var (staff, category) = await ArrangeAsync();
        var stocked = await TestData.CreateProductAsync(staff, TestData.Product(category.Id));
        var empty = await TestData.CreateProductAsync(staff, TestData.Product(category.Id));
        await TestData.AddStockAsync(factory, stocked.Id, 1);

        var page = await ListAsync(factory.CreateClient(), $"categoryId={category.Id}");

        Assert.True(page.Items.Single(p => p.Id == stocked.Id).InStock);
        Assert.False(page.Items.Single(p => p.Id == empty.Id).InStock);
    }

    [Fact]
    public async Task Search_matches_name_generic_name_and_manufacturer_case_insensitively()
    {
        var (staff, category) = await ArrangeAsync();
        var token = Token();
        var byName = await TestData.CreateProductAsync(staff, TestData.Product(category.Id) with { Name = $"Cough Syrup {token}" });
        var byGeneric = await TestData.CreateProductAsync(staff, TestData.Product(category.Id) with { GenericName = $"gen-{token}" });
        var byMaker = await TestData.CreateProductAsync(staff, TestData.Product(category.Id) with { Manufacturer = $"Maker {token}" });
        await TestData.CreateProductAsync(staff, TestData.Product(category.Id));

        var page = await ListAsync(factory.CreateClient(), $"search={token.ToUpperInvariant()}");

        Assert.Equivalent(new[] { byName.Id, byGeneric.Id, byMaker.Id }, page.Items.Select(p => p.Id));
    }

    [Fact]
    public async Task Search_treats_percent_and_underscore_literally()
    {
        var (staff, category) = await ArrangeAsync();
        await TestData.CreateProductAsync(staff, TestData.Product(category.Id));

        var page = await ListAsync(factory.CreateClient(), "search=%25_%25");

        Assert.Empty(page.Items);
    }

    [Fact]
    public async Task Filters_by_category_and_product_type()
    {
        var (staff, category) = await ArrangeAsync();
        var medicine = await TestData.CreateProductAsync(staff, TestData.Product(category.Id));
        var device = await TestData.CreateProductAsync(staff,
            TestData.Product(category.Id) with { ProductType = ProductType.MedicalEquipment });

        var devices = await ListAsync(factory.CreateClient(), $"categoryId={category.Id}&type=MedicalEquipment");
        var medicines = await ListAsync(factory.CreateClient(), $"categoryId={category.Id}&type=Pharmacy");

        Assert.Equal(device.Id, Assert.Single(devices.Items).Id);
        Assert.Equal(medicine.Id, Assert.Single(medicines.Items).Id);
    }

    [Fact]
    public async Task Paging_defaults_and_page_size_is_capped()
    {
        var (staff, category) = await ArrangeAsync();
        for (var i = 0; i < 3; i++)
            await TestData.CreateProductAsync(staff, TestData.Product(category.Id) with { Name = $"P{i}" });

        var defaults = await ListAsync(factory.CreateClient(), $"categoryId={category.Id}");
        var capped = await ListAsync(factory.CreateClient(), $"categoryId={category.Id}&pageSize=1000");
        var second = await ListAsync(factory.CreateClient(), $"categoryId={category.Id}&page=2&pageSize=2");

        Assert.Equal(12, defaults.PageSize);
        Assert.Equal(48, capped.PageSize);
        Assert.Equal(3, second.Total);
        Assert.Single(second.Items);
    }

    [Fact]
    public async Task Detail_by_slug_returns_the_product_including_the_prescription_flag()
    {
        var (staff, category) = await ArrangeAsync();
        var product = await TestData.CreateProductAsync(staff, TestData.Product(category.Id) with
        {
            IsPrescriptionOnly = true,
            Description = "Take with food.",
        });

        var response = await factory.CreateClient().GetAsync($"/api/catalog/products/{product.Slug}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var dto = await response.ReadAsAsync<CatalogProductDto>();
        Assert.Equal(product.Id, dto.Id);
        Assert.True(dto.IsPrescriptionOnly);
        Assert.Equal("Take with food.", dto.Description);
        Assert.Equal(category.Name, dto.CategoryName);
    }

    [Fact]
    public async Task Detail_returns_404_for_unknown_or_unpublished_products()
    {
        var (staff, category) = await ArrangeAsync();
        var hidden = await TestData.CreateProductAsync(staff, TestData.Product(category.Id) with { IsPublished = false });
        var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/catalog/products/{hidden.Slug}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/catalog/products/does-not-exist")).StatusCode);
    }

    [Fact]
    public async Task Categories_only_include_those_with_published_products_and_count_them()
    {
        var (staff, withProducts) = await ArrangeAsync();
        var onlyHidden = await TestData.CreateCategoryAsync(staff);
        await TestData.CreateProductAsync(staff, TestData.Product(withProducts.Id));
        await TestData.CreateProductAsync(staff, TestData.Product(withProducts.Id));
        await TestData.CreateProductAsync(staff, TestData.Product(withProducts.Id) with { IsPublished = false });
        await TestData.CreateProductAsync(staff, TestData.Product(onlyHidden.Id) with { IsPublished = false });

        var categories = await (await factory.CreateClient().GetAsync("/api/catalog/categories"))
            .ReadAsAsync<List<CatalogCategoryDto>>();

        Assert.Equal(2, categories.Single(c => c.Id == withProducts.Id).ProductCount);
        Assert.DoesNotContain(categories, c => c.Id == onlyHidden.Id);
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test backend/tests/MedicalDepot.Api.Tests --filter "FullyQualifiedName~PublicCatalogTests"`
Expected: FAIL — build error (`CatalogProductDto`/`CatalogCategoryDto` do not exist).

- [ ] **Step 3: Implement the endpoints**

`backend/src/MedicalDepot.Api/Catalog/PublicCatalogEndpoints.cs`:

```csharp
using MedicalDepot.Api.Common;
using MedicalDepot.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Api.Catalog;

public record CatalogCategoryDto(Guid Id, string Name, string Slug, int ProductCount);

public record CatalogProductDto(
    Guid Id,
    string Slug,
    string Name,
    string? GenericName,
    string? Manufacturer,
    string? Description,
    Guid CategoryId,
    string CategoryName,
    ProductType ProductType,
    decimal Price,
    bool IsPrescriptionOnly,
    string? ImageUrl,
    bool InStock);

public static class PublicCatalogEndpoints
{
    public static IEndpointRouteBuilder MapPublicCatalog(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/catalog").AllowAnonymous();
        group.MapGet("/categories", ListCategories);
        group.MapGet("/products", ListProducts);
        group.MapGet("/products/{slug}", GetProduct);
        return app;
    }

    private static async Task<IResult> ListCategories(AppDbContext db) =>
        Results.Ok(await db.Categories.AsNoTracking()
            .Where(c => db.Products.Any(p => p.CategoryId == c.Id && p.IsPublished))
            .OrderBy(c => c.Name)
            .Select(c => new CatalogCategoryDto(
                c.Id, c.Name, c.Slug, db.Products.Count(p => p.CategoryId == c.Id && p.IsPublished)))
            .ToListAsync());

    private static async Task<IResult> ListProducts(
        AppDbContext db, string? search, Guid? categoryId, ProductType? type, int page = 1, int pageSize = 12)
    {
        (page, pageSize) = Paging.Normalize(page, pageSize, max: 48);

        var query = db.Products.AsNoTracking().Where(p => p.IsPublished);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = Like.Contains(search.Trim());
            query = query.Where(p => EF.Functions.ILike(p.Name, pattern)
                || (p.GenericName != null && EF.Functions.ILike(p.GenericName, pattern))
                || (p.Manufacturer != null && EF.Functions.ILike(p.Manufacturer, pattern)));
        }
        if (categoryId is { } category) query = query.Where(p => p.CategoryId == category);
        if (type is { } productType) query = query.Where(p => p.ProductType == productType);

        var total = await query.CountAsync();
        var items = await Project(db,
                query.OrderBy(p => p.Name).ThenBy(p => p.Id).Skip((page - 1) * pageSize).Take(pageSize))
            .ToListAsync();
        return Results.Ok(new PagedResult<CatalogProductDto>(items, total, page, pageSize));
    }

    private static async Task<IResult> GetProduct(string slug, AppDbContext db)
    {
        var dto = await Project(db, db.Products.AsNoTracking().Where(p => p.IsPublished && p.Slug == slug))
            .FirstOrDefaultAsync();
        return dto is null ? Results.NotFound() : Results.Ok(dto);
    }

    private static IQueryable<CatalogProductDto> Project(AppDbContext db, IQueryable<Product> query) =>
        query.Select(p => new CatalogProductDto(
            p.Id, p.Slug, p.Name, p.GenericName, p.Manufacturer, p.Description,
            p.CategoryId, p.Category!.Name, p.ProductType, p.Price, p.IsPrescriptionOnly, p.ImageUrl,
            (db.StockMovements.Where(m => m.ProductId == p.Id).Sum(m => (int?)m.QuantityChange) ?? 0) > 0));
}
```

In `Program.cs`, below `app.MapStock();`:

```csharp
app.MapPublicCatalog();
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test backend/tests/MedicalDepot.Api.Tests --filter "FullyQualifiedName~PublicCatalogTests"`
Expected: PASS (9 passed).

- [ ] **Step 5: Commit**

```powershell
git add -A
git commit -m "feat: add anonymous catalog endpoints that hide cost and stock quantities"
```

---

### Task 8: Inquiries (public submit, staff inbox) with rate limiting

**Files:**
- Create: `backend/src/MedicalDepot.Api/Inquiries/Inquiry.cs`, `Inquiries/InquiryEndpoints.cs`
- Modify: `backend/src/MedicalDepot.Api/Data/AppDbContext.cs`, `Program.cs`; generate `Data/Migrations/*_AddInquiries.cs`
- Test: `backend/tests/MedicalDepot.Api.Tests/InquiryTests.cs`

**Interfaces:**
- Consumes: `Product`, `Policies.StaffAccess`, `ValidationErrors`, `PagedResult<T>`, `Paging`, `TestData`, `ApiFactory`.
- Produces:
  - Entities `Inquiry{Id,CustomerName,Phone,Email,Message,Status,CreatedAt,Items}`, `InquiryItem{Id,InquiryId,ProductId,ProductName,Quantity,IsPrescriptionOnly}`, `enum InquiryStatus{New=1,Contacted=2,Closed=3}`; `DbSet<Inquiry> Inquiries`
  - `POST /api/inquiries` (anonymous, rate limited by policy `"inquiries"`, limit from `RateLimiting:InquiriesPerMinute`, default 10) body `CreateInquiryRequest(string CustomerName, string Phone, string? Email, string? Message, List<InquiryItemRequest> Items)` with `InquiryItemRequest(Guid ProductId, int Quantity)` → `201 InquiryCreatedDto(Guid Id, bool RequiresPrescription)`; `400` validation keys `customerName`, `phone`, `email`, `message`, `items`; `429` when rate limited. Duplicate product lines are merged.
  - `GET /api/admin/inquiries?status&page&pageSize` (StaffAccess, newest first, default pageSize 20) → `PagedResult<InquiryDto>`
  - `PUT /api/admin/inquiries/{id}/status` body `UpdateInquiryStatusRequest(InquiryStatus Status)` → `200 InquiryDto` or `404`
  - `InquiryDto(Guid Id, string CustomerName, string Phone, string? Email, string? Message, InquiryStatus Status, DateTimeOffset CreatedAt, List<InquiryLineDto> Items)`; `InquiryLineDto(Guid ProductId, string ProductName, int Quantity, bool IsPrescriptionOnly)`
  - `InquiryEndpoints.RateLimitPolicy` const; `MapInquiries()`

- [ ] **Step 1: Write the failing tests**

`backend/tests/MedicalDepot.Api.Tests/InquiryTests.cs`:

```csharp
using System.Net;
using MedicalDepot.Api.Auth;
using MedicalDepot.Api.Catalog;
using MedicalDepot.Api.Common;
using MedicalDepot.Api.Inquiries;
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
    public async Task Submissions_are_rate_limited_per_client()
    {
        var (_, product) = await ArrangeAsync();
        using var limited = factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?> { ["RateLimiting:InquiriesPerMinute"] = "2" })));
        var client = limited.CreateClient();

        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 3; i++)
            statuses.Add((await client.PostJsonAsync("/api/inquiries", Valid((product.Id, 1)))).StatusCode);

        Assert.Equal(new[] { HttpStatusCode.Created, HttpStatusCode.Created, HttpStatusCode.TooManyRequests }, statuses);
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test backend/tests/MedicalDepot.Api.Tests --filter "FullyQualifiedName~InquiryTests"`
Expected: FAIL — build error (`Inquiries` namespace does not exist).

- [ ] **Step 3: Implement the entities and register them**

`backend/src/MedicalDepot.Api/Inquiries/Inquiry.cs`:

```csharp
namespace MedicalDepot.Api.Inquiries;

public enum InquiryStatus
{
    New = 1,
    Contacted = 2,
    Closed = 3,
}

public class Inquiry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string CustomerName { get; set; } = "";
    public string Phone { get; set; } = "";
    public string? Email { get; set; }
    public string? Message { get; set; }
    public InquiryStatus Status { get; set; } = InquiryStatus.New;
    public DateTimeOffset CreatedAt { get; set; }
    public List<InquiryItem> Items { get; set; } = [];
}

/// <summary>A line on an inquiry. Name and prescription flag are snapshots so history survives product edits.</summary>
public class InquiryItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid InquiryId { get; set; }
    public Guid ProductId { get; set; }
    public string ProductName { get; set; } = "";
    public int Quantity { get; set; }
    public bool IsPrescriptionOnly { get; set; }
}
```

In `Data/AppDbContext.cs`: add `using MedicalDepot.Api.Inquiries;`, add the DbSet next to the others, and add the two entity blocks at the end of `OnModelCreating`:

```csharp
    public DbSet<Inquiry> Inquiries => Set<Inquiry>();
```

```csharp
        builder.Entity<Inquiry>(e =>
        {
            e.Property(i => i.CustomerName).HasMaxLength(120).IsRequired();
            e.Property(i => i.Phone).HasMaxLength(40).IsRequired();
            e.Property(i => i.Email).HasMaxLength(200);
            e.Property(i => i.Message).HasMaxLength(1000);
            e.Property(i => i.Status).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(i => new { i.Status, i.CreatedAt });
            e.HasMany(i => i.Items).WithOne().HasForeignKey(i => i.InquiryId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<InquiryItem>(e =>
        {
            e.Property(i => i.ProductName).HasMaxLength(200).IsRequired();
            e.HasOne<Product>().WithMany().HasForeignKey(i => i.ProductId).OnDelete(DeleteBehavior.Restrict);
        });
```

```powershell
dotnet ef migrations add AddInquiries --project backend/src/MedicalDepot.Api --output-dir Data/Migrations
```

Expected: `Done.`; the migration creates `Inquiries` and `InquiryItem`.

- [ ] **Step 4: Implement the endpoints**

`backend/src/MedicalDepot.Api/Inquiries/InquiryEndpoints.cs`:

```csharp
using System.Net.Mail;
using MedicalDepot.Api.Auth;
using MedicalDepot.Api.Common;
using MedicalDepot.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Api.Inquiries;

public record InquiryItemRequest(Guid ProductId, int Quantity);

public record CreateInquiryRequest(
    string CustomerName, string Phone, string? Email, string? Message, List<InquiryItemRequest> Items);

public record InquiryCreatedDto(Guid Id, bool RequiresPrescription);

public record InquiryLineDto(Guid ProductId, string ProductName, int Quantity, bool IsPrescriptionOnly);

public record InquiryDto(
    Guid Id, string CustomerName, string Phone, string? Email, string? Message,
    InquiryStatus Status, DateTimeOffset CreatedAt, List<InquiryLineDto> Items)
{
    public static InquiryDto From(Inquiry i) => new(
        i.Id, i.CustomerName, i.Phone, i.Email, i.Message, i.Status, i.CreatedAt,
        i.Items.Select(x => new InquiryLineDto(x.ProductId, x.ProductName, x.Quantity, x.IsPrescriptionOnly)).ToList());
}

public record UpdateInquiryStatusRequest(InquiryStatus Status);

public static class InquiryEndpoints
{
    public const string RateLimitPolicy = "inquiries";

    public static IEndpointRouteBuilder MapInquiries(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/inquiries", Create).AllowAnonymous().RequireRateLimiting(RateLimitPolicy);

        var admin = app.MapGroup("/api/admin/inquiries").RequireAuthorization(Policies.StaffAccess);
        admin.MapGet("/", List);
        admin.MapPut("/{id:guid}/status", UpdateStatus);
        return app;
    }

    private static async Task<IResult> Create(CreateInquiryRequest request, AppDbContext db, TimeProvider clock)
    {
        var errors = new ValidationErrors();

        var name = request.CustomerName?.Trim() ?? "";
        if (name.Length == 0) errors.Add("customerName", "Name is required.");
        else if (name.Length > 120) errors.Add("customerName", "Name must be 120 characters or fewer.");

        var phone = request.Phone?.Trim() ?? "";
        if (phone.Length == 0) errors.Add("phone", "Phone number is required.");
        else if (phone.Length > 40) errors.Add("phone", "Phone number must be 40 characters or fewer.");

        var email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim();
        if (email is not null && (email.Length > 200 || !MailAddress.TryCreate(email, out _)))
            errors.Add("email", "Email address is not valid.");

        if (request.Message?.Length > 1000) errors.Add("message", "Message must be 1000 characters or fewer.");

        var rawItems = request.Items ?? [];
        if (rawItems.Count == 0) errors.Add("items", "Add at least one product.");
        else if (rawItems.Count > 50) errors.Add("items", "An inquiry can include at most 50 products.");
        else if (rawItems.Any(i => i.Quantity is < 1 or > 999)) errors.Add("items", "Quantity must be between 1 and 999 for each product.");

        if (errors.Any) return errors.ToResult();

        var lines = rawItems
            .GroupBy(i => i.ProductId)
            .Select(g => (ProductId: g.Key, Quantity: g.Sum(i => i.Quantity)))
            .ToList();
        if (lines.Any(l => l.Quantity > 999))
            return errors.Add("items", "Quantity must be between 1 and 999 for each product.").ToResult();

        var ids = lines.Select(l => l.ProductId).ToList();
        var products = await db.Products.AsNoTracking()
            .Where(p => ids.Contains(p.Id) && p.IsPublished)
            .ToDictionaryAsync(p => p.Id);
        if (products.Count != lines.Count)
            return errors.Add("items", "One or more products are not available.").ToResult();

        var inquiry = new Inquiry
        {
            CustomerName = name,
            Phone = phone,
            Email = email,
            Message = string.IsNullOrWhiteSpace(request.Message) ? null : request.Message.Trim(),
            CreatedAt = clock.GetUtcNow(),
            Items = lines.Select(l => new InquiryItem
            {
                ProductId = l.ProductId,
                ProductName = products[l.ProductId].Name,
                Quantity = l.Quantity,
                IsPrescriptionOnly = products[l.ProductId].IsPrescriptionOnly,
            }).ToList(),
        };
        db.Inquiries.Add(inquiry);
        await db.SaveChangesAsync();

        return Results.Json(
            new InquiryCreatedDto(inquiry.Id, inquiry.Items.Any(i => i.IsPrescriptionOnly)),
            statusCode: StatusCodes.Status201Created);
    }

    private static async Task<IResult> List(AppDbContext db, InquiryStatus? status, int page = 1, int pageSize = 20)
    {
        (page, pageSize) = Paging.Normalize(page, pageSize);

        var query = db.Inquiries.AsNoTracking().AsQueryable();
        if (status is { } s) query = query.Where(i => i.Status == s);

        var total = await query.CountAsync();
        var rows = await query
            .OrderByDescending(i => i.CreatedAt).ThenByDescending(i => i.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Include(i => i.Items)
            .ToListAsync();
        return Results.Ok(new PagedResult<InquiryDto>(rows.Select(InquiryDto.From).ToList(), total, page, pageSize));
    }

    private static async Task<IResult> UpdateStatus(Guid id, UpdateInquiryStatusRequest request, AppDbContext db)
    {
        if (!Enum.IsDefined(request.Status))
            return new ValidationErrors().Add("status", "Status is invalid.").ToResult();

        var inquiry = await db.Inquiries.Include(i => i.Items).FirstOrDefaultAsync(i => i.Id == id);
        if (inquiry is null) return Results.NotFound();

        inquiry.Status = request.Status;
        await db.SaveChangesAsync();
        return Results.Ok(InquiryDto.From(inquiry));
    }
}
```

In `Program.cs` add these usings and registrations:

```csharp
using System.Threading.RateLimiting;
using MedicalDepot.Api.Inquiries;
using Microsoft.AspNetCore.RateLimiting;
```

Service registration (below `AddMedicalDepotAuth()`):

```csharp
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(InquiryEndpoints.RateLimitPolicy, context =>
    {
        // Read per request so the limit can be changed through configuration (and overridden in tests).
        var permitLimit = context.RequestServices.GetRequiredService<IConfiguration>()
            .GetValue("RateLimiting:InquiriesPerMinute", 10);
        return RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = permitLimit, Window = TimeSpan.FromMinutes(1) });
    });
});
```

Middleware (immediately before `app.UseAuthentication();`) and mapping (below `app.MapPublicCatalog();`):

```csharp
app.UseRateLimiter();
```

```csharp
app.MapInquiries();
```

- [ ] **Step 5: Run the tests to verify they pass**

Run: `dotnet test backend/tests/MedicalDepot.Api.Tests --filter "FullyQualifiedName~InquiryTests"`
Expected: PASS (14 passed, counting theory cases).

- [ ] **Step 6: Commit**

```powershell
git add -A
git commit -m "feat: add public inquiry submission with rate limiting and staff inbox"
```

---

### Task 9: Owner/investor dashboard summary

**Files:**
- Create: `backend/src/MedicalDepot.Api/Dashboard/DashboardEndpoints.cs`
- Modify: `backend/src/MedicalDepot.Api/Program.cs`
- Test: `backend/tests/MedicalDepot.Api.Tests/DashboardTests.cs`

**Interfaces:**
- Consumes: `Product`, `StockMovement`, `Inquiry`, `InquiryStatus`, `Policies.FinancialsAccess`.
- Produces:
  - `GET /api/admin/dashboard/summary` (FinancialsAccess: Owner + Investor) → `DashboardSummary(int TotalProducts, int PublishedProducts, int UnitsOnHand, decimal InventoryCostValue, decimal InventoryRetailValue, int LowStockCount, int OutOfStockCount, int OpenInquiries, IReadOnlyList<LowStockItem> LowStock)`
  - `LowStockItem(Guid ProductId, string Sku, string Name, int StockOnHand, int ReorderLevel)`
  - Definitions: *low stock* = stock on hand ≤ reorder level; *out of stock* = stock on hand ≤ 0; *open inquiries* = status New or Contacted; inventory values count every product (published or not); `LowStock` lists at most 10, ordered by `stock − reorderLevel` ascending then name.
  - `MapDashboard()`

- [ ] **Step 1: Write the failing tests**

`backend/tests/MedicalDepot.Api.Tests/DashboardTests.cs`:

```csharp
using System.Net;
using MedicalDepot.Api.Auth;
using MedicalDepot.Api.Catalog;
using MedicalDepot.Api.Dashboard;
using MedicalDepot.Api.Inquiries;
using MedicalDepot.Api.Inventory;

namespace MedicalDepot.Api.Tests;

public class DashboardSummaryTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Summary_aggregates_inventory_value_stock_health_and_open_inquiries()
    {
        var now = DateTimeOffset.UtcNow;
        await factory.WithDbAsync(async db =>
        {
            var category = new Category { Name = "Cat", Slug = "cat" };
            db.Categories.Add(category);

            Product Make(string sku, decimal price, decimal cost, int reorder, bool published) => new()
            {
                Sku = sku, Name = $"Product {sku}", Slug = sku.ToLowerInvariant(), CategoryId = category.Id,
                ProductType = ProductType.Pharmacy, Price = price, CostPrice = cost, ReorderLevel = reorder,
                IsPublished = published, CreatedAt = now, UpdatedAt = now,
            };
            StockMovement Stock(Product p, int qty) => new()
            {
                ProductId = p.Id, QuantityChange = qty, Reason = StockReason.Received, CreatedBy = "t", CreatedAt = now,
            };

            var a = Make("A", price: 15m, cost: 10m, reorder: 5, published: true);    // 10 in stock: healthy
            var b = Make("B", price: 30m, cost: 20m, reorder: 5, published: true);    // 5 in stock: low (== reorder)
            var c = Make("C", price: 150m, cost: 100m, reorder: 2, published: false); // 0 in stock: low and out
            db.Products.AddRange(a, b, c);
            db.StockMovements.AddRange(Stock(a, 12), Stock(a, -2), Stock(b, 5));

            db.Inquiries.AddRange(
                new Inquiry { CustomerName = "n1", Phone = "1", Status = InquiryStatus.New, CreatedAt = now },
                new Inquiry { CustomerName = "n2", Phone = "2", Status = InquiryStatus.Contacted, CreatedAt = now },
                new Inquiry { CustomerName = "n3", Phone = "3", Status = InquiryStatus.Closed, CreatedAt = now });
            await db.SaveChangesAsync();
        });
        var owner = await factory.ClientAsync(Roles.Owner);

        var response = await owner.GetAsync("/api/admin/dashboard/summary");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var summary = await response.ReadAsAsync<DashboardSummary>();
        Assert.Equal(3, summary.TotalProducts);
        Assert.Equal(2, summary.PublishedProducts);
        Assert.Equal(15, summary.UnitsOnHand);
        Assert.Equal(200m, summary.InventoryCostValue);   // 10*10 + 5*20 + 0*100
        Assert.Equal(300m, summary.InventoryRetailValue); // 10*15 + 5*30 + 0*150
        Assert.Equal(2, summary.LowStockCount);
        Assert.Equal(1, summary.OutOfStockCount);
        Assert.Equal(2, summary.OpenInquiries);
        Assert.Equal(new[] { "C", "B" }, summary.LowStock.Select(l => l.Sku)); // C: 0-2 = -2, B: 5-5 = 0
        Assert.Equal(0, summary.LowStock[0].StockOnHand);
        Assert.Equal(2, summary.LowStock[0].ReorderLevel);
    }

    [Fact]
    public async Task Owner_and_investor_can_read_but_staff_and_anonymous_cannot()
    {
        const string url = "/api/admin/dashboard/summary";

        Assert.Equal(HttpStatusCode.OK, (await (await factory.ClientAsync(Roles.Owner)).GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await (await factory.ClientAsync(Roles.Investor)).GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await factory.ClientAsync(Roles.Staff)).GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync(url)).StatusCode);
    }
}

public class DashboardEmptyTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Empty_database_returns_zeroes_and_an_empty_low_stock_list()
    {
        var owner = await factory.ClientAsync(Roles.Owner);

        var summary = await (await owner.GetAsync("/api/admin/dashboard/summary")).ReadAsAsync<DashboardSummary>();

        Assert.Equal(0, summary.TotalProducts);
        Assert.Equal(0, summary.UnitsOnHand);
        Assert.Equal(0m, summary.InventoryCostValue);
        Assert.Equal(0, summary.OpenInquiries);
        Assert.Empty(summary.LowStock);
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test backend/tests/MedicalDepot.Api.Tests --filter "FullyQualifiedName~Dashboard"`
Expected: FAIL — build error (`MedicalDepot.Api.Dashboard` does not exist).

- [ ] **Step 3: Implement the endpoint**

`backend/src/MedicalDepot.Api/Dashboard/DashboardEndpoints.cs`:

```csharp
using MedicalDepot.Api.Auth;
using MedicalDepot.Api.Data;
using MedicalDepot.Api.Inquiries;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Api.Dashboard;

public record LowStockItem(Guid ProductId, string Sku, string Name, int StockOnHand, int ReorderLevel);

public record DashboardSummary(
    int TotalProducts,
    int PublishedProducts,
    int UnitsOnHand,
    decimal InventoryCostValue,
    decimal InventoryRetailValue,
    int LowStockCount,
    int OutOfStockCount,
    int OpenInquiries,
    IReadOnlyList<LowStockItem> LowStock);

public static class DashboardEndpoints
{
    public static IEndpointRouteBuilder MapDashboard(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/admin/dashboard/summary", Summary).RequireAuthorization(Policies.FinancialsAccess);
        return app;
    }

    // Aggregation happens in memory after one projected query. That is plenty for a shop-sized catalogue;
    // revisit with SQL aggregation or a materialised view if the catalogue grows into the tens of thousands.
    private static async Task<IResult> Summary(AppDbContext db)
    {
        var rows = await db.Products.AsNoTracking()
            .Select(p => new
            {
                p.Id, p.Sku, p.Name, p.Price, p.CostPrice, p.ReorderLevel, p.IsPublished,
                Stock = db.StockMovements.Where(m => m.ProductId == p.Id).Sum(m => (int?)m.QuantityChange) ?? 0,
            })
            .ToListAsync();
        var openInquiries = await db.Inquiries.CountAsync(i => i.Status != InquiryStatus.Closed);

        var low = rows.Where(r => r.Stock <= r.ReorderLevel).ToList();
        return Results.Ok(new DashboardSummary(
            TotalProducts: rows.Count,
            PublishedProducts: rows.Count(r => r.IsPublished),
            UnitsOnHand: rows.Sum(r => r.Stock),
            InventoryCostValue: rows.Sum(r => r.Stock * r.CostPrice),
            InventoryRetailValue: rows.Sum(r => r.Stock * r.Price),
            LowStockCount: low.Count,
            OutOfStockCount: rows.Count(r => r.Stock <= 0),
            OpenInquiries: openInquiries,
            LowStock: low
                .OrderBy(r => r.Stock - r.ReorderLevel).ThenBy(r => r.Name)
                .Take(10)
                .Select(r => new LowStockItem(r.Id, r.Sku, r.Name, r.Stock, r.ReorderLevel))
                .ToList()));
    }
}
```

In `Program.cs` add `using MedicalDepot.Api.Dashboard;` and below `app.MapInquiries();`:

```csharp
app.MapDashboard();
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test backend/tests/MedicalDepot.Api.Tests --filter "FullyQualifiedName~Dashboard"`
Expected: PASS (3 passed).

- [ ] **Step 5: Commit**

```powershell
git add -A
git commit -m "feat: add owner/investor dashboard summary endpoint"
```

---

### Task 10: Development demo data

**Files:**
- Create: `backend/src/MedicalDepot.Api/Data/DemoDataSeeder.cs`
- Modify: `backend/src/MedicalDepot.Api/Program.cs`, `appsettings.Development.json`
- Test: `backend/tests/MedicalDepot.Api.Tests/DemoDataSeederTests.cs`

**Interfaces:**
- Consumes: `AppDbContext`, entities from Tasks 5 and 8, `Slugger`.
- Produces: `DemoDataSeeder.SeedAsync(AppDbContext db, TimeProvider clock) : Task` — idempotent (does nothing if any product exists); creates 5 categories, 12 products (11 published, 1 unpublished; one prescription-only; some low or out of stock), opening stock movements and 2 inquiries. Config flag `Seed:DemoData` (true only in `appsettings.Development.json`).

- [ ] **Step 1: Write the failing test**

`backend/tests/MedicalDepot.Api.Tests/DemoDataSeederTests.cs`:

```csharp
using MedicalDepot.Api.Catalog;
using MedicalDepot.Api.Common;
using MedicalDepot.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Api.Tests;

public class DemoDataSeederTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Seeding_creates_a_realistic_catalogue_and_is_idempotent()
    {
        await factory.WithDbAsync(db => DemoDataSeeder.SeedAsync(db, TimeProvider.System));
        await factory.WithDbAsync(db => DemoDataSeeder.SeedAsync(db, TimeProvider.System)); // second run must be a no-op

        await factory.WithDbAsync(async db =>
        {
            Assert.Equal(5, await db.Categories.CountAsync());
            Assert.Equal(12, await db.Products.CountAsync());
            Assert.Equal(11, await db.Products.CountAsync(p => p.IsPublished));
            Assert.Equal(1, await db.Products.CountAsync(p => p.IsPrescriptionOnly));
            Assert.Equal(2, await db.Inquiries.CountAsync());
            Assert.True(await db.StockMovements.AnyAsync());
        });

        var catalogue = await (await factory.CreateClient().GetAsync("/api/catalog/products?pageSize=48"))
            .ReadAsAsync<PagedResult<CatalogProductDto>>();
        Assert.Equal(11, catalogue.Total);
        Assert.Contains(catalogue.Items, p => !p.InStock); // at least one out-of-stock item to exercise the UI
    }
}
```

- [ ] **Step 2: Run the test to verify it fails**

Run: `dotnet test backend/tests/MedicalDepot.Api.Tests --filter "FullyQualifiedName~DemoDataSeederTests"`
Expected: FAIL — build error (`DemoDataSeeder` does not exist).

- [ ] **Step 3: Implement the seeder**

`backend/src/MedicalDepot.Api/Data/DemoDataSeeder.cs`:

```csharp
using MedicalDepot.Api.Catalog;
using MedicalDepot.Api.Common;
using MedicalDepot.Api.Inquiries;
using MedicalDepot.Api.Inventory;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Api.Data;

/// <summary>Fills an empty development database with a believable catalogue. Never run in production.</summary>
public static class DemoDataSeeder
{
    public static async Task SeedAsync(AppDbContext db, TimeProvider clock)
    {
        if (await db.Products.AnyAsync()) return;

        var now = clock.GetUtcNow();
        var categories = new[] { "Pain Relief", "Vitamins & Supplements", "First Aid", "Diagnostic Devices", "Mobility Aids" }
            .Select(name => new Category { Name = name, Slug = Slugger.From(name) })
            .ToDictionary(c => c.Name);
        db.Categories.AddRange(categories.Values);

        var catalogue = new List<(Product Product, int Stock)>();
        void Add(string sku, string name, string? generic, string? maker, string category, ProductType type,
            decimal price, decimal cost, bool rx, int reorder, int stock, string description, bool published = true)
        {
            catalogue.Add((new Product
            {
                Sku = sku,
                Name = name,
                Slug = Slugger.From($"{name} {sku}"),
                GenericName = generic,
                Manufacturer = maker,
                Description = description,
                CategoryId = categories[category].Id,
                ProductType = type,
                Price = price,
                CostPrice = cost,
                IsPrescriptionOnly = rx,
                IsPublished = published,
                ReorderLevel = reorder,
                CreatedAt = now,
                UpdatedAt = now,
            }, stock));
        }

        const ProductType Medicine = ProductType.Pharmacy;
        const ProductType Device = ProductType.MedicalEquipment;
        Add("PCM500", "Paracetamol 500mg Tablet", "Paracetamol", "Generic Pharma", "Pain Relief", Medicine, 4.50m, 2.80m, false, 50, 400, "Relieves mild to moderate pain and reduces fever.");
        Add("IBU200", "Ibuprofen 200mg Tablet", "Ibuprofen", "Generic Pharma", "Pain Relief", Medicine, 6.00m, 3.50m, false, 50, 30, "Anti-inflammatory pain reliever.");
        Add("AMX500", "Amoxicillin 500mg Capsule", "Amoxicillin", "Generic Pharma", "Pain Relief", Medicine, 12.00m, 7.50m, true, 40, 120, "Antibiotic. Prescription required.");
        Add("VITC500", "Vitamin C 500mg Tablet", "Ascorbic acid", "Wellness Labs", "Vitamins & Supplements", Medicine, 5.00m, 3.00m, false, 100, 0, "Daily immune support.");
        Add("MULTI30", "Multivitamin Tablets (30s)", null, "Wellness Labs", "Vitamins & Supplements", Medicine, 350.00m, 240.00m, false, 10, 25, "Complete daily multivitamin.");
        Add("ALC500", "Isopropyl Alcohol 70% 500ml", "Isopropyl alcohol", "CleanCare", "First Aid", Medicine, 95.00m, 60.00m, false, 20, 80, "Antiseptic for skin and surfaces.");
        Add("BAND100", "Adhesive Bandages (100 pcs)", null, "CleanCare", "First Aid", Device, 120.00m, 75.00m, false, 15, 12, "Assorted sizes, breathable.");
        Add("BPM-D01", "Digital Blood Pressure Monitor", null, "MediTech", "Diagnostic Devices", Device, 1850.00m, 1300.00m, false, 5, 14, "Upper-arm automatic monitor with memory.");
        Add("THERM-IR", "Infrared Forehead Thermometer", null, "MediTech", "Diagnostic Devices", Device, 950.00m, 640.00m, false, 8, 22, "Non-contact reading in one second.");
        Add("OXI-F1", "Fingertip Pulse Oximeter", null, "MediTech", "Diagnostic Devices", Device, 1200.00m, 800.00m, false, 5, 3, "SpO2 and pulse rate display.");
        Add("WC-STD", "Standard Wheelchair", null, "CareMove", "Mobility Aids", Device, 7800.00m, 5600.00m, false, 2, 6, "Foldable steel frame with footrests.");
        Add("CRUTCH-AL", "Aluminum Crutches (pair)", null, "CareMove", "Mobility Aids", Device, 1450.00m, 980.00m, false, 4, 9, "Adjustable height. Not yet listed.", published: false);

        db.Products.AddRange(catalogue.Select(c => c.Product));
        db.StockMovements.AddRange(catalogue.Where(c => c.Stock > 0).Select(c => new StockMovement
        {
            ProductId = c.Product.Id,
            QuantityChange = c.Stock,
            Reason = StockReason.Received,
            Note = "Demo opening stock",
            CreatedBy = "Demo data",
            CreatedAt = now,
        }));

        Product Find(string sku) => catalogue.Single(c => c.Product.Sku == sku).Product;
        InquiryItem Line(string sku, int qty) => new()
        {
            ProductId = Find(sku).Id,
            ProductName = Find(sku).Name,
            Quantity = qty,
            IsPrescriptionOnly = Find(sku).IsPrescriptionOnly,
        };
        db.Inquiries.AddRange(
            new Inquiry
            {
                CustomerName = "Maria Santos", Phone = "0917 123 4567", Email = "maria@example.com",
                Message = "Is the monitor available for pickup today?", Status = InquiryStatus.New,
                CreatedAt = now.AddHours(-3), Items = [Line("BPM-D01", 1), Line("THERM-IR", 1)],
            },
            new Inquiry
            {
                CustomerName = "Juan Dela Cruz", Phone = "0998 765 4321",
                Message = "I have a prescription for this.", Status = InquiryStatus.Contacted,
                CreatedAt = now.AddDays(-1), Items = [Line("AMX500", 2)],
            });

        await db.SaveChangesAsync();
    }
}
```

In `Program.cs`, after the identity seeding block:

```csharp
if (app.Configuration.GetValue<bool>("Seed:DemoData"))
{
    using var scope = app.Services.CreateScope();
    await DemoDataSeeder.SeedAsync(
        scope.ServiceProvider.GetRequiredService<AppDbContext>(),
        scope.ServiceProvider.GetRequiredService<TimeProvider>());
}
```

In `appsettings.Development.json` extend the `Seed` section:

```json
  "Seed": {
    "OwnerEmail": "owner@medicaldepot.local",
    "OwnerPassword": "Owner#12345",
    "DemoData": true
  }
```

- [ ] **Step 4: Run the full back-end suite**

Run: `dotnet test backend/MedicalDepot.slnx`
Expected: PASS (all tests, 0 failed).

- [ ] **Step 5: Run the API once and smoke-test it**

```powershell
dotnet run --project backend/src/MedicalDepot.Api
```

In a second terminal:

```powershell
(Invoke-RestMethod http://localhost:5080/api/catalog/products?pageSize=3).items | Select-Object name, price, inStock
```

Expected: three products with names, prices and `inStock` values. Stop the API with Ctrl+C.

- [ ] **Step 6: Commit**

```powershell
git add -A
git commit -m "feat: add idempotent development demo data seeder"
```

---

# Part B — Front end

> All commands in Part B run from `frontend/` unless stated: `cd frontend`.
> Test helpers (`mockApi`, `renderApp`, `signedIn`) are defined in Tasks 11 and 14 and used by every later task.

### Task 11: Front-end scaffold, API client, styling and test harness

**Files:**
- Create (scaffold): `frontend/` via Vite; modify `package.json`, `vite.config.ts`, `index.html`
- Delete: `src/App.css`, `src/index.css`, `src/assets/react.svg`, `public/vite.svg`
- Create: `src/styles/global.css`, `src/api/types.ts`, `src/api/client.ts`, `src/lib/format.ts`
- Create: `src/AppProviders.tsx`, `src/main.tsx`, `src/App.tsx`, `src/components/PublicLayout.tsx`, `src/pages/NotFoundPage.tsx`
- Create: `src/test/setup.ts`, `src/test/mockApi.ts`, `src/test/render.tsx`
- Test: `src/api/client.test.ts`, `src/lib/format.test.ts`, `src/App.test.tsx`

**Interfaces:**
- Consumes: the API contract from Part A (`/api/...`, camelCase JSON, enum strings).
- Produces:
  - `api<T>(path: string, options?: { method?: 'GET'|'POST'|'PUT'|'DELETE'; body?: unknown; query?: Record<string, string|number|boolean|null|undefined> }): Promise<T>` — prefixes `/api`, adds `Authorization: Bearer <token>`, drops empty/`false` query values, throws `ApiError`
  - `class ApiError extends Error { status: number; errors: Record<string, string[]> }`
  - `tokenStore { get(): string|null; set(token: string): void; clear(): void }` (localStorage key `md.token`); `setUnauthorizedHandler(fn: (() => void) | null)` (called after a 401 that was sent with a token)
  - `formatMoney(n: number): string` (PHP), `formatDateTime(iso: string): string`
  - All DTO types in `src/api/types.ts` (see Step 5)
  - `<AppProviders>` (React Query now; auth and inquiry cart are added in Tasks 13–14), `<App/>` (routes), `<PublicLayout/>` (header, `<Outlet/>`, footer)
  - Test helpers: `mockApi(routes: Record<string, (req: MockRequest) => unknown>): { calls: MockRequest[]; callsTo(key: string): MockRequest[] }` where route keys are `"METHOD /api/path"` and a handler returns JSON data or a `Response` (use `jsonResponse(status, body)`); `renderApp(url = '/')`; `renderRoute(element, { path?, url? })`
  - CSS utility classes used by later tasks: `container page stack row row--between row--end muted grid grid--stats card btn btn-primary btn-danger btn-block badge badge--rx badge--bad badge--good chips chip field field--check field-error alert alert--error alert--info alert--success pagination form-grid form-grid--2 site-nav admin-bar`

- [ ] **Step 1: Scaffold the Vite project and install dependencies**

Run from the repo root:

```powershell
npm create vite@6 frontend -- --template react-ts
cd frontend
npm install
npm install react-router-dom@7 @tanstack/react-query@5
npm install -D vitest@3 jsdom @testing-library/react@16 @testing-library/dom @testing-library/jest-dom @testing-library/user-event
npm pkg set scripts.typecheck="tsc -b" scripts.test="vitest run"
Remove-Item src/App.css, src/index.css, src/assets/react.svg, public/vite.svg -ErrorAction SilentlyContinue
```

Expected: installs succeed with no engine errors (Vite 6 supports Node 20.18).

- [ ] **Step 2: Configure Vite (dev proxy and Vitest) and the HTML shell**

`frontend/vite.config.ts` (replace):

```ts
import react from '@vitejs/plugin-react'
import { defineConfig } from 'vitest/config'

export default defineConfig({
  plugins: [react()],
  server: {
    port: 5173,
    proxy: { '/api': 'http://localhost:5080' },
  },
  test: {
    environment: 'jsdom',
    setupFiles: ['./src/test/setup.ts'],
    css: false,
  },
})
```

`frontend/index.html` (replace):

```html
<!doctype html>
<html lang="en">
  <head>
    <meta charset="UTF-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1.0" />
    <meta name="theme-color" content="#0f766e" />
    <title>Medical Depot</title>
  </head>
  <body>
    <div id="root"></div>
    <script type="module" src="/src/main.tsx"></script>
  </body>
</html>
```

- [ ] **Step 3: Write the failing tests**

`frontend/src/test/setup.ts`:

```ts
import '@testing-library/jest-dom/vitest'
import { cleanup } from '@testing-library/react'
import { afterEach, vi } from 'vitest'

afterEach(() => {
  cleanup()
  vi.restoreAllMocks()
  localStorage.clear()
})
```

`frontend/src/test/mockApi.ts`:

```ts
import { vi } from 'vitest'

export interface MockRequest {
  url: URL
  method: string
  body: unknown
  headers: Headers
}

type Handler = (request: MockRequest) => unknown

export function jsonResponse(status: number, body: unknown): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' },
  })
}

/**
 * Replaces global fetch. Route keys look like "GET /api/catalog/products" (method + path, no query string).
 * A handler returns JSON data (sent as 200) or a Response (use jsonResponse for other statuses).
 * Any request without a matching route throws, so tests fail loudly on unexpected calls.
 */
export function mockApi(routes: Record<string, Handler>) {
  const calls: MockRequest[] = []

  vi.spyOn(globalThis, 'fetch').mockImplementation(async (input, init) => {
    const href = typeof input === 'string' ? input : input instanceof URL ? input.href : input.url
    const url = new URL(href, 'http://localhost')
    const method = (init?.method ?? 'GET').toUpperCase()
    const key = `${method} ${url.pathname}`
    const handler = routes[key]
    if (!handler) throw new Error(`Unmocked request: ${key}`)

    const request: MockRequest = {
      url,
      method,
      body: init?.body ? JSON.parse(String(init.body)) : undefined,
      headers: new Headers(init?.headers),
    }
    calls.push(request)

    const result = handler(request)
    return result instanceof Response ? result : jsonResponse(200, result)
  })

  return {
    calls,
    callsTo: (key: string) => calls.filter((call) => `${call.method} ${call.url.pathname}` === key),
  }
}
```

`frontend/src/api/client.test.ts`:

```ts
import { afterEach, describe, expect, it, vi } from 'vitest'
import { jsonResponse, mockApi } from '../test/mockApi'
import { ApiError, api, setUnauthorizedHandler, tokenStore } from './client'

afterEach(() => setUnauthorizedHandler(null))

describe('api client', () => {
  it('calls /api with GET and drops empty query values', async () => {
    const mock = mockApi({ 'GET /api/things': () => [{ id: 1 }] })

    const result = await api<{ id: number }[]>('/things', {
      query: { search: 'abc', page: 2, categoryId: '', flag: false, none: undefined, nothing: null },
    })

    expect(result).toEqual([{ id: 1 }])
    expect(mock.calls[0].url.search).toBe('?search=abc&page=2')
    expect(mock.calls[0].headers.get('Authorization')).toBeNull()
  })

  it('sends the bearer token when signed in', async () => {
    tokenStore.set('jwt-1')
    const mock = mockApi({ 'GET /api/things': () => [] })

    await api('/things')

    expect(mock.calls[0].headers.get('Authorization')).toBe('Bearer jwt-1')
  })

  it('posts JSON bodies', async () => {
    const mock = mockApi({ 'POST /api/things': () => ({ ok: true }) })

    await api('/things', { method: 'POST', body: { a: 1 } })

    expect(mock.calls[0].method).toBe('POST')
    expect(mock.calls[0].headers.get('Content-Type')).toBe('application/json')
    expect(mock.calls[0].body).toEqual({ a: 1 })
  })

  it('throws ApiError carrying the status, title and field errors', async () => {
    mockApi({
      'POST /api/things': () => jsonResponse(400, { title: 'Bad input', errors: { sku: ['Taken'] } }),
    })

    const error = await api('/things', { method: 'POST', body: {} }).catch((e: unknown) => e)

    expect(error).toBeInstanceOf(ApiError)
    expect(error).toMatchObject({ status: 400, message: 'Bad input', errors: { sku: ['Taken'] } })
  })

  it('falls back to a generic message when the error body is not JSON', async () => {
    mockApi({ 'GET /api/things': () => new Response('boom', { status: 500 }) })

    await expect(api('/things')).rejects.toMatchObject({ status: 500, message: 'Request failed (500)' })
  })

  it('clears the token and notifies the handler on 401 when a token was sent', async () => {
    tokenStore.set('expired')
    const handler = vi.fn()
    setUnauthorizedHandler(handler)
    mockApi({ 'GET /api/things': () => jsonResponse(401, {}) })

    await expect(api('/things')).rejects.toMatchObject({ status: 401 })

    expect(tokenStore.get()).toBeNull()
    expect(handler).toHaveBeenCalledTimes(1)
  })

  it('does not notify on 401 when no token was sent (for example a failed login)', async () => {
    const handler = vi.fn()
    setUnauthorizedHandler(handler)
    mockApi({ 'POST /api/auth/login': () => jsonResponse(401, { title: 'Invalid email or password.' }) })

    await expect(api('/auth/login', { method: 'POST', body: {} })).rejects.toMatchObject({
      status: 401,
      message: 'Invalid email or password.',
    })

    expect(handler).not.toHaveBeenCalled()
  })

  it('returns undefined for 204 responses', async () => {
    mockApi({ 'DELETE /api/things': () => new Response(null, { status: 204 }) })

    await expect(api('/things', { method: 'DELETE' })).resolves.toBeUndefined()
  })
})
```

`frontend/src/lib/format.test.ts`:

```ts
import { describe, expect, it } from 'vitest'
import { formatDateTime, formatMoney } from './format'

describe('format', () => {
  it('formats money as Philippine pesos with two decimals', () => {
    expect(formatMoney(1234.5)).toMatch(/1,234\.50$/)
    expect(formatMoney(0)).toMatch(/0\.00$/)
  })

  it('formats timestamps', () => {
    expect(formatDateTime('2026-03-05T08:30:00Z')).toMatch(/2026/)
  })
})
```

`frontend/src/test/render.tsx`:

```tsx
import { render } from '@testing-library/react'
import type { ReactElement } from 'react'
import { MemoryRouter, Route, Routes } from 'react-router-dom'
import { App } from '../App'
import { AppProviders } from '../AppProviders'

/** Renders the whole application (providers + routes) at the given URL. */
export function renderApp(url = '/') {
  return render(
    <AppProviders>
      <MemoryRouter initialEntries={[url]}>
        <App />
      </MemoryRouter>
    </AppProviders>,
  )
}

/** Renders a single element at a route (useful for components that need route params). */
export function renderRoute(element: ReactElement, { path = '/', url = path }: { path?: string; url?: string } = {}) {
  return render(
    <AppProviders>
      <MemoryRouter initialEntries={[url]}>
        <Routes>
          <Route path={path} element={element} />
        </Routes>
      </MemoryRouter>
    </AppProviders>,
  )
}
```

`frontend/src/App.test.tsx`:

```tsx
import { screen, within } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { renderApp } from './test/render'

describe('App shell', () => {
  it('wraps pages in the public layout with navigation', () => {
    renderApp('/nowhere')

    expect(screen.getByRole('link', { name: 'Medical Depot' })).toHaveAttribute('href', '/')
    const nav = screen.getByRole('navigation', { name: 'Main' })
    expect(within(nav).getByRole('link', { name: 'Products' })).toHaveAttribute('href', '/')
    expect(within(nav).getByRole('link', { name: /^Inquiry list/ })).toHaveAttribute('href', '/inquiry')
    expect(screen.getByRole('heading', { name: 'Page not found' })).toBeInTheDocument()
  })
})
```

- [ ] **Step 4: Run the tests to verify they fail**

Run: `npx vitest run`
Expected: FAIL — `Failed to resolve import "./client"` / `"../App"` (modules do not exist yet).

- [ ] **Step 5: Implement types, client and formatting**

`frontend/src/api/types.ts`:

```ts
export type Role = 'Owner' | 'Staff' | 'Investor'
export type ProductType = 'Pharmacy' | 'MedicalEquipment'
export type StockReason = 'Received' | 'Sold' | 'Adjustment' | 'Damaged' | 'Expired' | 'Returned'
export type InquiryStatus = 'New' | 'Contacted' | 'Closed'

export interface Paged<T> {
  items: T[]
  total: number
  page: number
  pageSize: number
}

// ---- auth & users ----
export interface Me {
  id: string
  email: string
  fullName: string
  roles: Role[]
}
export interface LoginResponse extends Me {
  accessToken: string
  expiresAt: string
}
export interface UserSummary {
  id: string
  email: string
  fullName: string
  roles: Role[]
}
export interface CreateUserInput {
  email: string
  fullName: string
  password: string
  role: 'Staff' | 'Investor'
}

// ---- public catalog ----
export interface CatalogCategory {
  id: string
  name: string
  slug: string
  productCount: number
}
export interface CatalogProduct {
  id: string
  slug: string
  name: string
  genericName: string | null
  manufacturer: string | null
  description: string | null
  categoryId: string
  categoryName: string
  productType: ProductType
  price: number
  isPrescriptionOnly: boolean
  imageUrl: string | null
  inStock: boolean
}

// ---- inquiries ----
export interface CreateInquiryRequest {
  customerName: string
  phone: string
  email: string | null
  message: string | null
  items: { productId: string; quantity: number }[]
}
export interface InquiryCreated {
  id: string
  requiresPrescription: boolean
}
export interface InquiryLine {
  productId: string
  productName: string
  quantity: number
  isPrescriptionOnly: boolean
}
export interface Inquiry {
  id: string
  customerName: string
  phone: string
  email: string | null
  message: string | null
  status: InquiryStatus
  createdAt: string
  items: InquiryLine[]
}

// ---- staff catalog & stock ----
export interface Category {
  id: string
  name: string
  slug: string
}
export interface AdminProduct {
  id: string
  sku: string
  name: string
  slug: string
  genericName: string | null
  manufacturer: string | null
  description: string | null
  categoryId: string
  categoryName: string
  productType: ProductType
  price: number
  costPrice: number
  isPrescriptionOnly: boolean
  isPublished: boolean
  imageUrl: string | null
  reorderLevel: number
  stockOnHand: number
  createdAt: string
  updatedAt: string
}
export interface ProductInput {
  sku: string
  name: string
  genericName: string | null
  manufacturer: string | null
  description: string | null
  categoryId: string
  productType: ProductType
  price: number
  costPrice: number
  isPrescriptionOnly: boolean
  isPublished: boolean
  imageUrl: string | null
  reorderLevel: number
}
export interface StockMovement {
  id: string
  quantityChange: number
  reason: StockReason
  note: string | null
  createdBy: string
  createdAt: string
}
export interface StockMovementInput {
  quantityChange: number
  reason: StockReason
  note: string | null
}

// ---- dashboard ----
export interface LowStockItem {
  productId: string
  sku: string
  name: string
  stockOnHand: number
  reorderLevel: number
}
export interface DashboardSummary {
  totalProducts: number
  publishedProducts: number
  unitsOnHand: number
  inventoryCostValue: number
  inventoryRetailValue: number
  lowStockCount: number
  outOfStockCount: number
  openInquiries: number
  lowStock: LowStockItem[]
}
```

`frontend/src/api/client.ts`:

```ts
const TOKEN_KEY = 'md.token'

export const tokenStore = {
  get: (): string | null => localStorage.getItem(TOKEN_KEY),
  set: (token: string): void => localStorage.setItem(TOKEN_KEY, token),
  clear: (): void => localStorage.removeItem(TOKEN_KEY),
}

export class ApiError extends Error {
  status: number
  errors: Record<string, string[]>

  constructor(status: number, message: string, errors: Record<string, string[]> = {}) {
    super(message)
    this.name = 'ApiError'
    this.status = status
    this.errors = errors
  }
}

let unauthorizedHandler: (() => void) | null = null

/** Called after a 401 response to a request that carried a token (i.e. the session expired). */
export function setUnauthorizedHandler(handler: (() => void) | null): void {
  unauthorizedHandler = handler
}

type Query = Record<string, string | number | boolean | null | undefined>

interface Options {
  method?: 'GET' | 'POST' | 'PUT' | 'DELETE'
  body?: unknown
  query?: Query
}

function toQueryString(query?: Query): string {
  if (!query) return ''
  const params = new URLSearchParams()
  for (const [key, value] of Object.entries(query)) {
    if (value === undefined || value === null || value === '' || value === false) continue
    params.set(key, String(value))
  }
  const text = params.toString()
  return text ? `?${text}` : ''
}

export async function api<T>(path: string, options: Options = {}): Promise<T> {
  const headers: Record<string, string> = { Accept: 'application/json' }
  const token = tokenStore.get()
  if (token) headers.Authorization = `Bearer ${token}`

  let body: string | undefined
  if (options.body !== undefined) {
    headers['Content-Type'] = 'application/json'
    body = JSON.stringify(options.body)
  }

  const response = await fetch(`/api${path}${toQueryString(options.query)}`, {
    method: options.method ?? 'GET',
    headers,
    body,
  })

  if (response.ok) {
    if (response.status === 204) return undefined as T
    return (await response.json()) as T
  }

  if (response.status === 401 && token) {
    tokenStore.clear()
    unauthorizedHandler?.()
  }

  const problem = (await response.json().catch(() => null)) as {
    title?: string
    errors?: Record<string, string[]>
  } | null
  throw new ApiError(response.status, problem?.title ?? `Request failed (${response.status})`, problem?.errors ?? {})
}
```

`frontend/src/lib/format.ts`:

```ts
const money = new Intl.NumberFormat('en-PH', { style: 'currency', currency: 'PHP' })
const dateTime = new Intl.DateTimeFormat('en-PH', { dateStyle: 'medium', timeStyle: 'short' })

export const formatMoney = (value: number): string => money.format(value)
export const formatDateTime = (iso: string): string => dateTime.format(new Date(iso))
```

- [ ] **Step 6: Implement providers, layout, routes and styling**

`frontend/src/AppProviders.tsx`:

```tsx
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { useState } from 'react'
import type { ReactNode } from 'react'

function createQueryClient() {
  return new QueryClient({
    defaultOptions: {
      queries: {
        retry: import.meta.env.MODE === 'test' ? false : 1,
        refetchOnWindowFocus: false,
        staleTime: 15_000,
      },
    },
  })
}

export function AppProviders({ children }: { children: ReactNode }) {
  const [queryClient] = useState(createQueryClient)
  return <QueryClientProvider client={queryClient}>{children}</QueryClientProvider>
}
```

`frontend/src/main.tsx`:

```tsx
import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { BrowserRouter } from 'react-router-dom'
import { App } from './App'
import { AppProviders } from './AppProviders'
import './styles/global.css'

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <AppProviders>
      <BrowserRouter>
        <App />
      </BrowserRouter>
    </AppProviders>
  </StrictMode>,
)
```

`frontend/src/components/PublicLayout.tsx`:

```tsx
import { Link, NavLink, Outlet } from 'react-router-dom'

export function PublicLayout() {
  return (
    <>
      <header className="site-header">
        <div className="container site-header__inner">
          <Link to="/" className="brand">
            Medical Depot
          </Link>
          <nav aria-label="Main" className="site-nav">
            <NavLink to="/" end>
              Products
            </NavLink>
            <NavLink to="/inquiry">Inquiry list</NavLink>
            <NavLink to="/admin">Staff</NavLink>
          </nav>
        </div>
      </header>
      <main className="container page">
        <Outlet />
      </main>
      <footer className="site-footer">
        <div className="container">
          <p>Prices include VAT. Prescription medicines require a valid prescription.</p>
        </div>
      </footer>
    </>
  )
}
```

`frontend/src/pages/NotFoundPage.tsx`:

```tsx
import { Link } from 'react-router-dom'

export function NotFoundPage() {
  return (
    <div className="stack">
      <h1>Page not found</h1>
      <p>The page you are looking for does not exist.</p>
      <Link to="/" className="btn btn-primary">
        Back to products
      </Link>
    </div>
  )
}
```

`frontend/src/App.tsx`:

```tsx
import { Route, Routes } from 'react-router-dom'
import { PublicLayout } from './components/PublicLayout'
import { NotFoundPage } from './pages/NotFoundPage'

export function App() {
  return (
    <Routes>
      <Route element={<PublicLayout />}>
        <Route path="*" element={<NotFoundPage />} />
      </Route>
    </Routes>
  )
}
```

`frontend/src/styles/global.css`:

```css
:root {
  --color-bg: #f6f8f9;
  --color-surface: #ffffff;
  --color-text: #14202b;
  --color-muted: #5b6b79;
  --color-border: #d6dde3;
  --color-primary: #0f766e;
  --color-primary-dark: #0b5a54;
  --color-danger: #b42318;
  --color-danger-bg: #fde8e6;
  --color-warning-bg: #fff4d6;
  --color-warning-text: #7a4b00;
  --color-success-bg: #dcf5ea;
  --color-success-text: #0b5a3c;
  --radius: 10px;
  font-family: system-ui, -apple-system, 'Segoe UI', Roboto, sans-serif;
  color: var(--color-text);
  background: var(--color-bg);
  line-height: 1.5;
}

* { box-sizing: border-box; }
body { margin: 0; }
img { display: block; max-width: 100%; }
a { color: var(--color-primary-dark); }
h1 { font-size: 1.5rem; margin: 0 0 0.75rem; }
h2 { font-size: 1.2rem; margin: 0 0 0.5rem; }
p { margin: 0; }
ul { margin: 0; padding: 0; list-style: none; }

/* ---- layout ---- */
.container { width: 100%; max-width: 1100px; margin: 0 auto; padding: 0 1rem; }
.page { padding-top: 1rem; padding-bottom: 2rem; min-height: 70vh; }
.site-header { background: var(--color-primary); color: #fff; }
.site-header__inner { display: flex; flex-wrap: wrap; align-items: center; justify-content: space-between; gap: 0.25rem 1rem; padding-top: 0.5rem; padding-bottom: 0.5rem; }
.brand { color: #fff; font-weight: 700; font-size: 1.15rem; text-decoration: none; }
.site-nav { display: flex; flex-wrap: wrap; align-items: center; gap: 0.25rem; }
.site-nav a, .site-nav button { display: inline-flex; align-items: center; gap: 0.4rem; min-height: 44px; padding: 0.5rem 0.75rem; border: 0; border-radius: 8px; background: transparent; color: #fff; font: inherit; text-decoration: none; cursor: pointer; }
.site-nav a:hover, .site-nav a.active, .site-nav button:hover { background: rgba(255, 255, 255, 0.18); }
.admin-bar { background: #0b3b38; }
.site-footer { border-top: 1px solid var(--color-border); color: var(--color-muted); font-size: 0.875rem; padding: 1rem 0 2rem; }

/* ---- helpers ---- */
.stack > * + * { margin-top: 0.75rem; }
.row { display: flex; flex-wrap: wrap; gap: 0.5rem; align-items: center; }
.row--between { justify-content: space-between; }
.row--end { align-items: flex-end; }
.muted { color: var(--color-muted); }
.card { background: var(--color-surface); border: 1px solid var(--color-border); border-radius: var(--radius); padding: 1rem; }

/* ---- grids ---- */
.grid { display: grid; gap: 0.75rem; grid-template-columns: repeat(2, minmax(0, 1fr)); }
@media (min-width: 640px) { .grid { grid-template-columns: repeat(3, minmax(0, 1fr)); } }
@media (min-width: 960px) { .grid { grid-template-columns: repeat(4, minmax(0, 1fr)); } }
.grid--stats { grid-template-columns: repeat(2, minmax(0, 1fr)); }
@media (min-width: 640px) { .grid--stats { grid-template-columns: repeat(2, minmax(0, 1fr)); } }
@media (min-width: 960px) { .grid--stats { grid-template-columns: repeat(4, minmax(0, 1fr)); } }

/* ---- product card ---- */
.product-card { display: flex; flex-direction: column; gap: 0.35rem; height: 100%; padding: 0.75rem; color: inherit; text-decoration: none; }
.product-card__image { display: grid; place-items: center; aspect-ratio: 1 / 1; overflow: hidden; border-radius: 8px; background: #eef2f4; color: var(--color-muted); font-size: 0.8rem; }
.product-card__image img { width: 100%; height: 100%; object-fit: cover; }
.product-card__name { font-weight: 600; }
.price { font-weight: 700; }

/* ---- controls ---- */
.btn { display: inline-flex; align-items: center; justify-content: center; gap: 0.4rem; min-height: 44px; padding: 0.5rem 1rem; border: 1px solid var(--color-border); border-radius: 8px; background: var(--color-surface); color: var(--color-text); font: inherit; font-weight: 600; text-decoration: none; cursor: pointer; }
.btn:disabled { opacity: 0.55; cursor: not-allowed; }
.btn-primary { background: var(--color-primary); border-color: var(--color-primary); color: #fff; }
.btn-primary:hover:not(:disabled) { background: var(--color-primary-dark); }
.btn-danger { border-color: var(--color-danger); color: var(--color-danger); }
.btn-block { width: 100%; }
.badge { display: inline-block; padding: 0.1rem 0.5rem; border-radius: 999px; background: #e7edf1; color: var(--color-text); font-size: 0.75rem; font-weight: 600; }
.badge--rx { background: var(--color-warning-bg); color: var(--color-warning-text); }
.badge--bad { background: var(--color-danger-bg); color: var(--color-danger); }
.badge--good { background: var(--color-success-bg); color: var(--color-success-text); }
.chips { display: flex; gap: 0.5rem; padding-bottom: 0.25rem; overflow-x: auto; }
.chip { flex: none; min-height: 44px; padding: 0.4rem 0.9rem; border: 1px solid var(--color-border); border-radius: 999px; background: var(--color-surface); font: inherit; cursor: pointer; }
.chip[aria-pressed='true'] { border-color: var(--color-primary); background: var(--color-primary); color: #fff; }
.pagination { display: flex; align-items: center; justify-content: center; gap: 1rem; margin-top: 1rem; }

/* ---- forms ---- */
.field { display: flex; flex-direction: column; gap: 0.25rem; }
.field label { font-weight: 600; }
.field input, .field select, .field textarea { width: 100%; min-height: 44px; padding: 0.5rem 0.75rem; border: 1px solid var(--color-border); border-radius: 8px; background: #fff; font: inherit; }
.field textarea { min-height: 96px; }
.field--check { flex-direction: row; align-items: center; gap: 0.5rem; }
.field--check input { width: 1.25rem; min-height: 1.25rem; }
.field-error { color: var(--color-danger); font-size: 0.875rem; }
.form-grid { display: grid; gap: 0.75rem; }
@media (min-width: 640px) { .form-grid--2 { grid-template-columns: 1fr 1fr; } }
.alert { padding: 0.75rem 1rem; border-radius: 8px; }
.alert--error { background: var(--color-danger-bg); color: var(--color-danger); }
.alert--info { background: var(--color-warning-bg); color: var(--color-warning-text); }
.alert--success { background: var(--color-success-bg); color: var(--color-success-text); }
```

- [ ] **Step 7: Run the tests and type-check**

Run: `npx vitest run; npm run typecheck`
Expected: all tests PASS (client 8, format 2, App 1) and `tsc` prints no errors.

- [ ] **Step 8: Commit**

```powershell
cd ..
git add -A
git commit -m "feat: scaffold React app with API client, styling and test harness"
```

---

### Task 12: Public catalog page

**Files:**
- Create: `src/api/catalog.ts`, `src/components/ProductCard.tsx`, `src/components/Pagination.tsx`, `src/pages/public/CatalogPage.tsx`
- Modify: `src/App.tsx`
- Create: `src/test/fixtures.ts`
- Test: `src/pages/public/CatalogPage.test.tsx`

**Interfaces:**
- Consumes: `api`, types, `formatMoney`, `mockApi`, `renderApp`.
- Produces:
  - `catalogApi.categories(): Promise<CatalogCategory[]>`, `catalogApi.products(filters: { q?: string; categoryId?: string; type?: ProductType; page?: number }): Promise<Paged<CatalogProduct>>`, `catalogApi.product(slug: string): Promise<CatalogProduct>`
  - `<ProductCard product={CatalogProduct}/>`; `<Pagination page pageSize total onChange/>` (renders nothing when only one page; buttons "Previous"/"Next"; text "Page X of Y")
  - `<CatalogPage/>` at route `/`; its filters live in the URL: `?q=&category=&type=&page=`
  - Fixtures: `catalogProduct(overrides?)`, `catalogCategory(overrides?)`, `paged(items, overrides?)`

- [ ] **Step 1: Write the fixtures and the failing tests**

`frontend/src/test/fixtures.ts`:

```ts
import type { CatalogCategory, CatalogProduct, Paged } from '../api/types'

export function catalogProduct(overrides: Partial<CatalogProduct> = {}): CatalogProduct {
  return {
    id: 'p1',
    slug: 'paracetamol-500mg-tablet-pcm500',
    name: 'Paracetamol 500mg Tablet',
    genericName: 'Paracetamol',
    manufacturer: 'Generic Pharma',
    description: 'Relieves mild pain and fever.',
    categoryId: 'c1',
    categoryName: 'Pain Relief',
    productType: 'Pharmacy',
    price: 4.5,
    isPrescriptionOnly: false,
    imageUrl: null,
    inStock: true,
    ...overrides,
  }
}

export function catalogCategory(overrides: Partial<CatalogCategory> = {}): CatalogCategory {
  return { id: 'c1', name: 'Pain Relief', slug: 'pain-relief', productCount: 3, ...overrides }
}

export function paged<T>(items: T[], overrides: Partial<Paged<T>> = {}): Paged<T> {
  return { items, total: items.length, page: 1, pageSize: 12, ...overrides }
}
```

`frontend/src/pages/public/CatalogPage.test.tsx`:

```tsx
import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { catalogCategory, catalogProduct, paged } from '../../test/fixtures'
import { jsonResponse, mockApi } from '../../test/mockApi'
import { renderApp } from '../../test/render'

const PRODUCTS = 'GET /api/catalog/products'

function setup(products = paged([catalogProduct()]), categories = [catalogCategory()]) {
  return mockApi({
    'GET /api/catalog/categories': () => categories,
    [PRODUCTS]: () => products,
  })
}

const lastParams = (api: ReturnType<typeof mockApi>) => api.callsTo(PRODUCTS).at(-1)!.url.searchParams

describe('CatalogPage', () => {
  it('lists products with price, prescription badge and stock status', async () => {
    setup(
      paged([
        catalogProduct(),
        catalogProduct({
          id: 'p2',
          slug: 'amoxicillin',
          name: 'Amoxicillin 500mg Capsule',
          price: 12,
          isPrescriptionOnly: true,
          inStock: false,
        }),
      ]),
    )

    renderApp('/')

    const list = await screen.findByRole('list', { name: 'Products' })
    const items = within(list).getAllByRole('listitem')
    expect(items).toHaveLength(2)
    expect(within(items[0]).getByText('Paracetamol 500mg Tablet')).toBeInTheDocument()
    expect(within(items[0]).getByText(/4\.50/)).toBeInTheDocument()
    expect(within(items[0]).getByText('In stock')).toBeInTheDocument()
    expect(within(items[1]).getByText('Prescription required')).toBeInTheDocument()
    expect(within(items[1]).getByText('Out of stock')).toBeInTheDocument()
    expect(within(items[0]).getByRole('link')).toHaveAttribute('href', '/products/paracetamol-500mg-tablet-pcm500')
  })

  it('sends the search term to the API', async () => {
    const user = userEvent.setup()
    const api = setup()
    renderApp('/')
    await screen.findByRole('list', { name: 'Products' })

    await user.type(screen.getByLabelText('Search products'), 'cough')
    await user.click(screen.getByRole('button', { name: 'Search' }))

    await waitFor(() => expect(lastParams(api).get('search')).toBe('cough'))
  })

  it('filters by category when a chip is chosen', async () => {
    const user = userEvent.setup()
    const api = setup(paged([catalogProduct()]), [
      catalogCategory(),
      catalogCategory({ id: 'c2', name: 'First Aid', slug: 'first-aid' }),
    ])
    renderApp('/')

    await user.click(await screen.findByRole('button', { name: 'First Aid' }))

    await waitFor(() => expect(lastParams(api).get('categoryId')).toBe('c2'))
    expect(screen.getByRole('button', { name: 'First Aid' })).toHaveAttribute('aria-pressed', 'true')
  })

  it('filters by product type', async () => {
    const user = userEvent.setup()
    const api = setup()
    renderApp('/')

    await user.selectOptions(await screen.findByLabelText('Type'), 'MedicalEquipment')

    await waitFor(() => expect(lastParams(api).get('type')).toBe('MedicalEquipment'))
  })

  it('pages through results', async () => {
    const user = userEvent.setup()
    const api = setup(paged([catalogProduct()], { total: 25, pageSize: 12 }))
    renderApp('/')

    expect(await screen.findByText('Page 1 of 3')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Next' }))

    await waitFor(() => expect(lastParams(api).get('page')).toBe('2'))
    expect(await screen.findByText('Page 2 of 3')).toBeInTheDocument()
  })

  it('reads filters from the URL', async () => {
    const api = setup()

    renderApp('/?q=syrup&category=c9&type=Pharmacy&page=2')

    await waitFor(() => expect(api.callsTo(PRODUCTS)).not.toHaveLength(0))
    const params = lastParams(api)
    expect(params.get('search')).toBe('syrup')
    expect(params.get('categoryId')).toBe('c9')
    expect(params.get('type')).toBe('Pharmacy')
    expect(params.get('page')).toBe('2')
  })

  it('shows an empty state', async () => {
    setup(paged([]))

    renderApp('/')

    expect(await screen.findByText('No products found.')).toBeInTheDocument()
  })

  it('shows an error when the catalog cannot be loaded', async () => {
    mockApi({
      'GET /api/catalog/categories': () => [],
      [PRODUCTS]: () => jsonResponse(500, {}),
    })

    renderApp('/')

    expect(await screen.findByRole('alert')).toHaveTextContent('Could not load products')
  })
})
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `npx vitest run src/pages/public/CatalogPage.test.tsx`
Expected: FAIL — the `/` route renders "Page not found", so `findByRole('list', { name: 'Products' })` times out.

- [ ] **Step 3: Implement the API module and components**

`frontend/src/api/catalog.ts`:

```ts
import { api } from './client'
import type { CatalogCategory, CatalogProduct, Paged, ProductType } from './types'

export interface CatalogFilters {
  q?: string
  categoryId?: string
  type?: ProductType
  page?: number
}

export const catalogApi = {
  categories: () => api<CatalogCategory[]>('/catalog/categories'),
  products: ({ q, categoryId, type, page }: CatalogFilters) =>
    api<Paged<CatalogProduct>>('/catalog/products', { query: { search: q, categoryId, type, page } }),
  product: (slug: string) => api<CatalogProduct>(`/catalog/products/${encodeURIComponent(slug)}`),
}
```

`frontend/src/components/Pagination.tsx`:

```tsx
interface Props {
  page: number
  pageSize: number
  total: number
  onChange: (page: number) => void
}

export function Pagination({ page, pageSize, total, onChange }: Props) {
  const pages = Math.max(1, Math.ceil(total / pageSize))
  if (pages <= 1) return null

  return (
    <nav className="pagination" aria-label="Pagination">
      <button type="button" className="btn" disabled={page <= 1} onClick={() => onChange(page - 1)}>
        Previous
      </button>
      <span>
        Page {page} of {pages}
      </span>
      <button type="button" className="btn" disabled={page >= pages} onClick={() => onChange(page + 1)}>
        Next
      </button>
    </nav>
  )
}
```

`frontend/src/components/ProductCard.tsx`:

```tsx
import { Link } from 'react-router-dom'
import type { CatalogProduct } from '../api/types'
import { formatMoney } from '../lib/format'

export function ProductCard({ product }: { product: CatalogProduct }) {
  return (
    <Link to={`/products/${product.slug}`} className="card product-card">
      <div className="product-card__image">
        {product.imageUrl ? (
          <img src={product.imageUrl} alt="" loading="lazy" />
        ) : (
          <span aria-hidden="true">No image</span>
        )}
      </div>
      <span className="product-card__name">{product.name}</span>
      {product.genericName && <span className="muted">{product.genericName}</span>}
      <span className="price">{formatMoney(product.price)}</span>
      <span className="row">
        {product.isPrescriptionOnly && <span className="badge badge--rx">Prescription required</span>}
        <span className={`badge ${product.inStock ? 'badge--good' : 'badge--bad'}`}>
          {product.inStock ? 'In stock' : 'Out of stock'}
        </span>
      </span>
    </Link>
  )
}
```

- [ ] **Step 4: Implement the page and route**

`frontend/src/pages/public/CatalogPage.tsx`:

```tsx
import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { useState } from 'react'
import type { FormEvent } from 'react'
import { useSearchParams } from 'react-router-dom'
import { catalogApi } from '../../api/catalog'
import type { ProductType } from '../../api/types'
import { Pagination } from '../../components/Pagination'
import { ProductCard } from '../../components/ProductCard'

export function CatalogPage() {
  const [params, setParams] = useSearchParams()
  const q = params.get('q') ?? ''
  const categoryId = params.get('category') ?? ''
  const type = params.get('type') ?? ''
  const page = Math.max(1, Number(params.get('page')) || 1)
  const [search, setSearch] = useState(q)

  const categories = useQuery({ queryKey: ['catalog', 'categories'], queryFn: catalogApi.categories })
  const products = useQuery({
    queryKey: ['catalog', 'products', q, categoryId, type, page],
    queryFn: () => catalogApi.products({ q, categoryId, type: (type || undefined) as ProductType | undefined, page }),
    placeholderData: keepPreviousData,
  })

  function update(changes: Record<string, string | null>) {
    const next = new URLSearchParams(params)
    for (const [key, value] of Object.entries(changes)) {
      if (value) next.set(key, value)
      else next.delete(key)
    }
    if (!('page' in changes)) next.delete('page') // any filter change returns to page 1
    setParams(next)
  }

  function onSearch(event: FormEvent) {
    event.preventDefault()
    update({ q: search.trim() || null })
  }

  return (
    <div className="stack">
      <h1>Medicines &amp; medical equipment</h1>

      <form role="search" className="row row--end" onSubmit={onSearch}>
        <div className="field" style={{ flex: '1 1 14rem' }}>
          <label htmlFor="catalog-search">Search products</label>
          <input
            id="catalog-search"
            type="search"
            value={search}
            onChange={(event) => setSearch(event.target.value)}
            placeholder="Name, generic name or brand"
          />
        </div>
        <button type="submit" className="btn btn-primary">
          Search
        </button>
      </form>

      <div className="field">
        <label htmlFor="catalog-type">Type</label>
        <select id="catalog-type" value={type} onChange={(event) => update({ type: event.target.value || null })}>
          <option value="">All types</option>
          <option value="Pharmacy">Medicines</option>
          <option value="MedicalEquipment">Medical equipment</option>
        </select>
      </div>

      <div className="chips" role="group" aria-label="Categories">
        <button type="button" className="chip" aria-pressed={!categoryId} onClick={() => update({ category: null })}>
          All
        </button>
        {categories.data?.map((category) => (
          <button
            key={category.id}
            type="button"
            className="chip"
            aria-pressed={categoryId === category.id}
            onClick={() => update({ category: category.id })}
          >
            {category.name}
          </button>
        ))}
      </div>

      {products.isPending && <p role="status">Loading products…</p>}
      {products.isError && (
        <div role="alert" className="alert alert--error">
          Could not load products. Please try again.
        </div>
      )}
      {products.data && products.data.items.length === 0 && <p>No products found.</p>}
      {products.data && products.data.items.length > 0 && (
        <>
          <ul className="grid" aria-label="Products">
            {products.data.items.map((product) => (
              <li key={product.id}>
                <ProductCard product={product} />
              </li>
            ))}
          </ul>
          <Pagination
            page={page}
            pageSize={products.data.pageSize}
            total={products.data.total}
            onChange={(next) => update({ page: String(next) })}
          />
        </>
      )}
    </div>
  )
}
```

`frontend/src/App.tsx` (replace):

```tsx
import { Route, Routes } from 'react-router-dom'
import { PublicLayout } from './components/PublicLayout'
import { NotFoundPage } from './pages/NotFoundPage'
import { CatalogPage } from './pages/public/CatalogPage'

export function App() {
  return (
    <Routes>
      <Route element={<PublicLayout />}>
        <Route index element={<CatalogPage />} />
        <Route path="*" element={<NotFoundPage />} />
      </Route>
    </Routes>
  )
}
```

- [ ] **Step 5: Run the tests and type-check**

Run: `npx vitest run; npm run typecheck`
Expected: PASS (all tests) and no type errors.

- [ ] **Step 6: Commit**

```powershell
cd ..
git add -A
git commit -m "feat: add public catalog page with search, filters and pagination"
```

---

### Task 13: Product detail, inquiry list and inquiry submission

**Files:**
- Create: `src/inquiry/InquiryCartContext.tsx`, `src/api/inquiries.ts`, `src/components/Field.tsx`, `src/pages/public/ProductDetailPage.tsx`, `src/pages/public/InquiryPage.tsx`
- Modify: `src/AppProviders.tsx`, `src/components/PublicLayout.tsx`, `src/App.tsx`
- Test: `src/pages/public/ProductDetailPage.test.tsx`, `src/pages/public/InquiryPage.test.tsx`

**Interfaces:**
- Consumes: `catalogApi.product`, `api`, `ApiError`, types, `formatMoney`, fixtures, `mockApi`, `renderApp`.
- Produces:
  - `InquiryCartProvider` and `useInquiryCart(): { lines: CartLine[]; count: number; add(product: CatalogProduct, quantity?: number): void; setQuantity(productId: string, quantity: number): void; remove(productId: string): void; clear(): void }`; `CartLine { productId; slug; name; price; isPrescriptionOnly; quantity }`; persisted in `localStorage['md.inquiry-cart']`; quantity clamped to 1–999
  - `inquiryApi.create(input: CreateInquiryRequest): Promise<InquiryCreated>`
  - `<Field id label error?>` (label + control + error text) and `<CheckField id label checked onChange disabled?>` in `src/components/Field.tsx`; `firstError(errors: Record<string,string[]>, key: string): string | undefined`
  - Routes `/products/:slug` and `/inquiry`; the header link "Inquiry list" shows the item count

- [ ] **Step 1: Write the failing tests**

`frontend/src/pages/public/ProductDetailPage.test.tsx`:

```tsx
import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { catalogProduct } from '../../test/fixtures'
import { jsonResponse, mockApi } from '../../test/mockApi'
import { renderApp } from '../../test/render'

const SLUG = 'paracetamol-500mg-tablet-pcm500'
const DETAIL = `GET /api/catalog/products/${SLUG}`

describe('ProductDetailPage', () => {
  it('shows the product details', async () => {
    mockApi({ [DETAIL]: () => catalogProduct() })

    renderApp(`/products/${SLUG}`)

    expect(await screen.findByRole('heading', { name: 'Paracetamol 500mg Tablet' })).toBeInTheDocument()
    expect(screen.getByText('Relieves mild pain and fever.')).toBeInTheDocument()
    expect(screen.getByText(/4\.50/)).toBeInTheDocument()
    expect(screen.getByText('In stock')).toBeInTheDocument()
    expect(screen.queryByText(/requires a valid prescription/i)).not.toBeInTheDocument()
  })

  it('warns that prescription-only products need a prescription', async () => {
    mockApi({ [DETAIL]: () => catalogProduct({ isPrescriptionOnly: true }) })

    renderApp(`/products/${SLUG}`)

    expect(await screen.findByText(/requires a valid prescription/i)).toBeInTheDocument()
  })

  it('still allows inquiring about out-of-stock products', async () => {
    mockApi({ [DETAIL]: () => catalogProduct({ inStock: false }) })

    renderApp(`/products/${SLUG}`)

    expect(await screen.findByText(/currently out of stock/i)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Add to inquiry list' })).toBeEnabled()
  })

  it('adds the chosen quantity to the inquiry list and updates the header count', async () => {
    const user = userEvent.setup()
    mockApi({ [DETAIL]: () => catalogProduct() })
    renderApp(`/products/${SLUG}`)

    const quantity = await screen.findByLabelText('Quantity')
    await user.clear(quantity)
    await user.type(quantity, '3')
    await user.click(screen.getByRole('button', { name: 'Add to inquiry list' }))

    expect(await screen.findByText('Added to your inquiry list.')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: /^Inquiry list/ })).toHaveTextContent('3')
    expect(JSON.parse(localStorage.getItem('md.inquiry-cart')!)[0]).toMatchObject({ productId: 'p1', quantity: 3 })
  })

  it('shows "Product not found" for unknown products', async () => {
    mockApi({ [DETAIL]: () => jsonResponse(404, { title: 'Not Found' }) })

    renderApp(`/products/${SLUG}`)

    expect(await screen.findByRole('heading', { name: 'Product not found' })).toBeInTheDocument()
  })
})
```

`frontend/src/pages/public/InquiryPage.test.tsx`:

```tsx
import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { jsonResponse, mockApi } from '../../test/mockApi'
import { renderApp } from '../../test/render'

const line = (overrides: Record<string, unknown> = {}) => ({
  productId: 'p1',
  slug: 'paracetamol',
  name: 'Paracetamol 500mg Tablet',
  price: 4.5,
  isPrescriptionOnly: false,
  quantity: 2,
  ...overrides,
})

const seedCart = (...lines: ReturnType<typeof line>[]) =>
  localStorage.setItem('md.inquiry-cart', JSON.stringify(lines))

async function fillContact(user: ReturnType<typeof userEvent.setup>) {
  await user.type(await screen.findByLabelText('Your name'), '  Maria Santos ')
  await user.type(screen.getByLabelText('Phone number'), '0917 123 4567')
}

describe('InquiryPage', () => {
  it('explains that the list is empty', async () => {
    renderApp('/inquiry')

    expect(await screen.findByText('Your inquiry list is empty.')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Browse products' })).toHaveAttribute('href', '/')
  })

  it('lists items, adjusts quantities, removes lines and shows an estimated total', async () => {
    const user = userEvent.setup()
    seedCart(line(), line({ productId: 'p2', name: 'Vitamin C 500mg', price: 5, quantity: 1 }))
    renderApp('/inquiry')

    const total = await screen.findByRole('region', { name: 'Estimated total' })
    expect(total).toHaveTextContent('14.00') // 2 x 4.50 + 1 x 5.00

    await user.click(screen.getByRole('button', { name: 'Increase quantity of Paracetamol 500mg Tablet' }))
    expect(total).toHaveTextContent('18.50')

    await user.click(screen.getByRole('button', { name: 'Remove Vitamin C 500mg' }))
    expect(screen.queryByText('Vitamin C 500mg')).not.toBeInTheDocument()
    expect(total).toHaveTextContent('13.50')
  })

  it('submits the inquiry, confirms it and empties the list', async () => {
    const user = userEvent.setup()
    seedCart(line(), line({ productId: 'p2', name: 'Amoxicillin', quantity: 1, isPrescriptionOnly: true }))
    const api = mockApi({ 'POST /api/inquiries': () => ({ id: 'i1', requiresPrescription: true }) })
    renderApp('/inquiry')

    await fillContact(user)
    await user.click(screen.getByRole('button', { name: 'Send inquiry' }))

    expect(await screen.findByRole('heading', { name: 'Inquiry sent' })).toBeInTheDocument()
    expect(screen.getByText(/0917 123 4567/)).toBeInTheDocument()
    expect(screen.getByText(/bring a valid prescription/i)).toBeInTheDocument()
    expect(api.calls[0].body).toEqual({
      customerName: 'Maria Santos',
      phone: '0917 123 4567',
      email: null,
      message: null,
      items: [
        { productId: 'p1', quantity: 2 },
        { productId: 'p2', quantity: 1 },
      ],
    })
    expect(JSON.parse(localStorage.getItem('md.inquiry-cart') ?? '[]')).toEqual([])
  })

  it('asks for a name and phone number before calling the API', async () => {
    const user = userEvent.setup()
    seedCart(line())
    const api = mockApi({})
    renderApp('/inquiry')

    await user.click(await screen.findByRole('button', { name: 'Send inquiry' }))

    expect(screen.getByText('Please enter your name.')).toBeInTheDocument()
    expect(screen.getByText('Please enter a phone number we can reach you on.')).toBeInTheDocument()
    expect(api.calls).toHaveLength(0)
  })

  it('shows server validation errors and keeps the list', async () => {
    const user = userEvent.setup()
    seedCart(line())
    mockApi({
      'POST /api/inquiries': () =>
        jsonResponse(400, { title: 'Invalid', errors: { items: ['One or more products are not available.'] } }),
    })
    renderApp('/inquiry')

    await fillContact(user)
    await user.click(screen.getByRole('button', { name: 'Send inquiry' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('One or more products are not available.')
    expect(screen.getByText('Paracetamol 500mg Tablet')).toBeInTheDocument()
  })

  it('tells the visitor to wait when rate limited', async () => {
    const user = userEvent.setup()
    seedCart(line())
    mockApi({ 'POST /api/inquiries': () => jsonResponse(429, {}) })
    renderApp('/inquiry')

    await fillContact(user)
    await user.click(screen.getByRole('button', { name: 'Send inquiry' }))

    const alert = await screen.findByRole('alert')
    expect(within(alert).getByText(/too many requests/i)).toBeInTheDocument()
  })
})
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `npx vitest run src/pages/public`
Expected: FAIL — routes `/products/:slug` and `/inquiry` do not exist yet (pages render "Page not found").

- [ ] **Step 3: Implement the cart, form helpers and API module**

`frontend/src/inquiry/InquiryCartContext.tsx`:

```tsx
import { createContext, useContext, useEffect, useMemo, useState } from 'react'
import type { ReactNode } from 'react'
import type { CatalogProduct } from '../api/types'

export interface CartLine {
  productId: string
  slug: string
  name: string
  price: number
  isPrescriptionOnly: boolean
  quantity: number
}

interface CartApi {
  lines: CartLine[]
  count: number
  add: (product: CatalogProduct, quantity?: number) => void
  setQuantity: (productId: string, quantity: number) => void
  remove: (productId: string) => void
  clear: () => void
}

const STORAGE_KEY = 'md.inquiry-cart'
const clamp = (quantity: number) => Math.min(999, Math.max(1, Math.floor(quantity) || 1))

function load(): CartLine[] {
  try {
    const parsed: unknown = JSON.parse(localStorage.getItem(STORAGE_KEY) ?? '[]')
    return Array.isArray(parsed) ? (parsed as CartLine[]) : []
  } catch {
    return []
  }
}

const CartContext = createContext<CartApi | null>(null)

export function InquiryCartProvider({ children }: { children: ReactNode }) {
  const [lines, setLines] = useState<CartLine[]>(load)

  useEffect(() => {
    localStorage.setItem(STORAGE_KEY, JSON.stringify(lines))
  }, [lines])

  const value = useMemo<CartApi>(
    () => ({
      lines,
      count: lines.reduce((total, l) => total + l.quantity, 0),
      add: (product, quantity = 1) =>
        setLines((current) => {
          const existing = current.find((l) => l.productId === product.id)
          if (existing) {
            return current.map((l) =>
              l.productId === product.id ? { ...l, quantity: clamp(l.quantity + quantity) } : l,
            )
          }
          return [
            ...current,
            {
              productId: product.id,
              slug: product.slug,
              name: product.name,
              price: product.price,
              isPrescriptionOnly: product.isPrescriptionOnly,
              quantity: clamp(quantity),
            },
          ]
        }),
      setQuantity: (productId, quantity) =>
        setLines((current) => current.map((l) => (l.productId === productId ? { ...l, quantity: clamp(quantity) } : l))),
      remove: (productId) => setLines((current) => current.filter((l) => l.productId !== productId)),
      clear: () => setLines([]),
    }),
    [lines],
  )

  return <CartContext.Provider value={value}>{children}</CartContext.Provider>
}

export function useInquiryCart(): CartApi {
  const context = useContext(CartContext)
  if (!context) throw new Error('useInquiryCart must be used inside <InquiryCartProvider>')
  return context
}
```

`frontend/src/api/inquiries.ts`:

```ts
import { api } from './client'
import type { CreateInquiryRequest, InquiryCreated } from './types'

export const inquiryApi = {
  create: (input: CreateInquiryRequest) => api<InquiryCreated>('/inquiries', { method: 'POST', body: input }),
}
```

`frontend/src/components/Field.tsx`:

```tsx
import type { ReactNode } from 'react'

export const firstError = (errors: Record<string, string[]>, key: string): string | undefined => errors[key]?.[0]

interface FieldProps {
  id: string
  label: string
  error?: string
  children: ReactNode
}

/** A label, a control (pass the input as children, with the same id) and an optional error message. */
export function Field({ id, label, error, children }: FieldProps) {
  return (
    <div className="field">
      <label htmlFor={id}>{label}</label>
      {children}
      {error && (
        <span id={`${id}-error`} className="field-error">
          {error}
        </span>
      )}
    </div>
  )
}

interface CheckFieldProps {
  id: string
  label: string
  checked: boolean
  onChange: (checked: boolean) => void
  disabled?: boolean
}

export function CheckField({ id, label, checked, onChange, disabled }: CheckFieldProps) {
  return (
    <div className="field field--check">
      <input
        id={id}
        type="checkbox"
        checked={checked}
        disabled={disabled}
        onChange={(event) => onChange(event.target.checked)}
      />
      <label htmlFor={id}>{label}</label>
    </div>
  )
}
```

- [ ] **Step 4: Implement the pages**

`frontend/src/pages/public/ProductDetailPage.tsx`:

```tsx
import { useQuery } from '@tanstack/react-query'
import { useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import { catalogApi } from '../../api/catalog'
import { ApiError } from '../../api/client'
import { useInquiryCart } from '../../inquiry/InquiryCartContext'
import { formatMoney } from '../../lib/format'

export function ProductDetailPage() {
  const { slug = '' } = useParams()
  const cart = useInquiryCart()
  const [quantity, setQuantity] = useState('1')
  const [added, setAdded] = useState(false)
  const query = useQuery({ queryKey: ['catalog', 'product', slug], queryFn: () => catalogApi.product(slug) })

  if (query.isPending) return <p role="status">Loading product…</p>

  if (query.isError) {
    if (query.error instanceof ApiError && query.error.status === 404) {
      return (
        <div className="stack">
          <h1>Product not found</h1>
          <p>It may have been removed or is no longer available.</p>
          <Link to="/" className="btn btn-primary">
            Back to products
          </Link>
        </div>
      )
    }
    return (
      <div role="alert" className="alert alert--error">
        Could not load this product. Please try again.
      </div>
    )
  }

  const product = query.data

  function onAdd() {
    cart.add(product, Number(quantity) || 1)
    setAdded(true)
  }

  return (
    <div className="stack">
      <Link to="/">← All products</Link>
      <h1>{product.name}</h1>
      <div className="product-card__image" style={{ maxWidth: '20rem' }}>
        {product.imageUrl ? <img src={product.imageUrl} alt="" /> : <span aria-hidden="true">No image</span>}
      </div>
      {product.genericName && <p className="muted">{product.genericName}</p>}
      <p className="muted">
        {product.categoryName}
        {product.manufacturer ? ` · ${product.manufacturer}` : ''}
      </p>
      <p className="price">{formatMoney(product.price)}</p>
      <p className="row">
        {product.isPrescriptionOnly && <span className="badge badge--rx">Prescription required</span>}
        <span className={`badge ${product.inStock ? 'badge--good' : 'badge--bad'}`}>
          {product.inStock ? 'In stock' : 'Out of stock'}
        </span>
      </p>
      {product.description && <p>{product.description}</p>}

      {product.isPrescriptionOnly && (
        <div className="alert alert--info">
          This medicine requires a valid prescription. Please bring it when you collect your order.
        </div>
      )}
      {!product.inStock && (
        <div className="alert alert--info">
          Currently out of stock. You can still add it to your inquiry list and we will let you know when it is available.
        </div>
      )}

      <div className="row row--end">
        <div className="field">
          <label htmlFor="quantity">Quantity</label>
          <input
            id="quantity"
            type="number"
            min={1}
            max={999}
            inputMode="numeric"
            value={quantity}
            onChange={(event) => setQuantity(event.target.value)}
            style={{ width: '6rem' }}
          />
        </div>
        <button type="button" className="btn btn-primary" onClick={onAdd}>
          Add to inquiry list
        </button>
      </div>

      <p aria-live="polite">
        {added && (
          <>
            Added to your inquiry list. <Link to="/inquiry">View list</Link>
          </>
        )}
      </p>
    </div>
  )
}
```

`frontend/src/pages/public/InquiryPage.tsx`:

```tsx
import { useMutation } from '@tanstack/react-query'
import { useState } from 'react'
import type { FormEvent } from 'react'
import { Link } from 'react-router-dom'
import { ApiError } from '../../api/client'
import { inquiryApi } from '../../api/inquiries'
import type { InquiryCreated } from '../../api/types'
import { Field, firstError } from '../../components/Field'
import { useInquiryCart } from '../../inquiry/InquiryCartContext'
import { formatMoney } from '../../lib/format'

export function InquiryPage() {
  const cart = useInquiryCart()
  const [form, setForm] = useState({ customerName: '', phone: '', email: '', message: '' })
  const [errors, setErrors] = useState<Record<string, string[]>>({})
  const [formError, setFormError] = useState<string | null>(null)
  const [sent, setSent] = useState<{ result: InquiryCreated; phone: string } | null>(null)

  const submit = useMutation({
    mutationFn: inquiryApi.create,
    onSuccess: (result, input) => {
      setSent({ result, phone: input.phone })
      cart.clear()
    },
    onError: (error) => {
      if (error instanceof ApiError && error.status === 400) {
        setErrors(error.errors)
        setFormError(error.errors.items?.[0] ?? null)
      } else if (error instanceof ApiError && error.status === 429) {
        setFormError('Too many requests. Please wait a minute and try again.')
      } else {
        setFormError('We could not send your inquiry. Please try again.')
      }
    },
  })

  if (sent) {
    return (
      <div className="stack">
        <h1>Inquiry sent</h1>
        <p>Thank you. Our staff will contact you on {sent.phone} to confirm availability.</p>
        {sent.result.requiresPrescription && (
          <div className="alert alert--info">
            Some items need a prescription. Please bring a valid prescription when you collect them.
          </div>
        )}
        <Link to="/" className="btn btn-primary">
          Continue browsing
        </Link>
      </div>
    )
  }

  if (cart.lines.length === 0) {
    return (
      <div className="stack">
        <h1>Your inquiry list</h1>
        <p>Your inquiry list is empty.</p>
        <Link to="/" className="btn btn-primary">
          Browse products
        </Link>
      </div>
    )
  }

  const estimatedTotal = cart.lines.reduce((total, l) => total + l.price * l.quantity, 0)

  function onSubmit(event: FormEvent) {
    event.preventDefault()
    const local: Record<string, string[]> = {}
    if (!form.customerName.trim()) local.customerName = ['Please enter your name.']
    if (!form.phone.trim()) local.phone = ['Please enter a phone number we can reach you on.']
    setErrors(local)
    setFormError(null)
    if (Object.keys(local).length > 0) return

    submit.mutate({
      customerName: form.customerName.trim(),
      phone: form.phone.trim(),
      email: form.email.trim() || null,
      message: form.message.trim() || null,
      items: cart.lines.map((l) => ({ productId: l.productId, quantity: l.quantity })),
    })
  }

  const set = (key: keyof typeof form) => (event: { target: { value: string } }) =>
    setForm((current) => ({ ...current, [key]: event.target.value }))

  return (
    <div className="stack">
      <h1>Your inquiry list</h1>
      <p className="muted">
        This is not an order. Tell us what you need and our staff will confirm availability and the final price.
      </p>

      <ul className="stack" aria-label="Items">
        {cart.lines.map((l) => (
          <li key={l.productId} className="card stack">
            <div className="row row--between">
              <Link to={`/products/${l.slug}`}>{l.name}</Link>
              <span className="price">{formatMoney(l.price * l.quantity)}</span>
            </div>
            {l.isPrescriptionOnly && <span className="badge badge--rx">Prescription required</span>}
            <div className="row row--between">
              <div className="row">
                <button
                  type="button"
                  className="btn"
                  disabled={l.quantity <= 1}
                  aria-label={`Decrease quantity of ${l.name}`}
                  onClick={() => cart.setQuantity(l.productId, l.quantity - 1)}
                >
                  −
                </button>
                <span aria-live="polite">{l.quantity}</span>
                <button
                  type="button"
                  className="btn"
                  disabled={l.quantity >= 999}
                  aria-label={`Increase quantity of ${l.name}`}
                  onClick={() => cart.setQuantity(l.productId, l.quantity + 1)}
                >
                  +
                </button>
              </div>
              <button type="button" className="btn btn-danger" onClick={() => cart.remove(l.productId)}>
                Remove {l.name}
              </button>
            </div>
          </li>
        ))}
      </ul>

      <section aria-label="Estimated total" className="card row row--between">
        <span>Estimated total</span>
        <span className="price">{formatMoney(estimatedTotal)}</span>
      </section>

      <form className="stack" onSubmit={onSubmit} noValidate>
        <h2>Your contact details</h2>
        {formError && (
          <div role="alert" className="alert alert--error">
            {formError}
          </div>
        )}
        <div className="form-grid form-grid--2">
          <Field id="customerName" label="Your name" error={firstError(errors, 'customerName')}>
            <input id="customerName" autoComplete="name" value={form.customerName} onChange={set('customerName')} />
          </Field>
          <Field id="phone" label="Phone number" error={firstError(errors, 'phone')}>
            <input id="phone" type="tel" autoComplete="tel" value={form.phone} onChange={set('phone')} />
          </Field>
        </div>
        <Field id="email" label="Email (optional)" error={firstError(errors, 'email')}>
          <input id="email" type="email" autoComplete="email" value={form.email} onChange={set('email')} />
        </Field>
        <Field id="message" label="Message (optional)" error={firstError(errors, 'message')}>
          <textarea id="message" value={form.message} onChange={set('message')} />
        </Field>
        <button type="submit" className="btn btn-primary btn-block" disabled={submit.isPending}>
          Send inquiry
        </button>
      </form>
    </div>
  )
}
```

- [ ] **Step 5: Wire the cart into providers, header and routes**

`frontend/src/AppProviders.tsx` (replace):

```tsx
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { useState } from 'react'
import type { ReactNode } from 'react'
import { InquiryCartProvider } from './inquiry/InquiryCartContext'

function createQueryClient() {
  return new QueryClient({
    defaultOptions: {
      queries: {
        retry: import.meta.env.MODE === 'test' ? false : 1,
        refetchOnWindowFocus: false,
        staleTime: 15_000,
      },
    },
  })
}

export function AppProviders({ children }: { children: ReactNode }) {
  const [queryClient] = useState(createQueryClient)
  return (
    <QueryClientProvider client={queryClient}>
      <InquiryCartProvider>{children}</InquiryCartProvider>
    </QueryClientProvider>
  )
}
```

`frontend/src/components/PublicLayout.tsx` — add the import and replace the "Inquiry list" link:

```tsx
import { useInquiryCart } from '../inquiry/InquiryCartContext'
```

```tsx
export function PublicLayout() {
  const { count } = useInquiryCart()
  return (
    <>
      <header className="site-header">
        <div className="container site-header__inner">
          <Link to="/" className="brand">
            Medical Depot
          </Link>
          <nav aria-label="Main" className="site-nav">
            <NavLink to="/" end>
              Products
            </NavLink>
            <NavLink to="/inquiry">
              Inquiry list
              {count > 0 && <span className="badge">{count}</span>}
            </NavLink>
            <NavLink to="/admin">Staff</NavLink>
          </nav>
        </div>
      </header>
```

(keep the `<main>` and `<footer>` from Task 11 unchanged below it).

`frontend/src/App.tsx` — add imports and two routes:

```tsx
import { InquiryPage } from './pages/public/InquiryPage'
import { ProductDetailPage } from './pages/public/ProductDetailPage'
```

```tsx
        <Route index element={<CatalogPage />} />
        <Route path="products/:slug" element={<ProductDetailPage />} />
        <Route path="inquiry" element={<InquiryPage />} />
        <Route path="*" element={<NotFoundPage />} />
```

- [ ] **Step 6: Run the tests and type-check**

Run: `npx vitest run; npm run typecheck`
Expected: PASS (all tests so far) and no type errors.

- [ ] **Step 7: Commit**

```powershell
cd ..
git add -A
git commit -m "feat: add product detail page and inquiry list submission flow"
```

### Task 14: Authentication, route protection and the admin shell

**Files:**
- Create: `src/auth/AuthContext.tsx`, `src/auth/ProtectedRoute.tsx`, `src/components/AdminLayout.tsx`
- Create: `src/pages/ForbiddenPage.tsx`, `src/pages/admin/LoginPage.tsx`, `src/pages/admin/AdminHome.tsx`
- Modify: `src/AppProviders.tsx`, `src/App.tsx`
- Create: `src/test/auth.ts`
- Test: `src/auth/auth.test.tsx`

**Interfaces:**
- Consumes: `api`, `ApiError`, `tokenStore`, `setUnauthorizedHandler`, `LoginResponse`, `Me`, `Role`, `mockApi`, `renderApp`.
- Produces:
  - `AuthProvider` and `useAuth(): { user: Me | null; loading: boolean; login(email, password): Promise<Me>; logout(): void; hasRole(...roles: Role[]): boolean }` (`loading` is true while a stored token is being validated via `GET /api/auth/me`; logging out or a 401 also clears the React Query cache)
  - `<ProtectedRoute roles?: Role[]/>` — layout route: shows "Loading…", redirects anonymous visitors to `/admin/login` (remembering the path in `location.state.from`), shows `<ForbiddenPage/>` when the role is not allowed, otherwise `<Outlet/>`
  - `<AdminLayout/>` (header nav labelled "Admin" with role-based links Dashboard/Products/Inquiries/Users, "View shop", "Sign out" button), `<AdminHome/>` (heading `Welcome, {fullName}` and cards linking to the sections the role may use), `<LoginPage/>` at `/admin/login`
  - Test helper `signedIn(role: Role, fullName?: string)` — stores a fake token and returns `{ 'GET /api/auth/me': ... }` to spread into `mockApi`

- [ ] **Step 1: Write the test helper and the failing tests**

`frontend/src/test/auth.ts`:

```ts
import type { Me, Role } from '../api/types'

/** Pretends a user with the given role is signed in: stores a token and returns the /auth/me route for mockApi. */
export function signedIn(role: Role, fullName = `Test ${role}`) {
  localStorage.setItem('md.token', 'test-token')
  return {
    'GET /api/auth/me': (): Me => ({
      id: 'u1',
      email: `${role.toLowerCase()}@test.local`,
      fullName,
      roles: [role],
    }),
  }
}
```

`frontend/src/auth/auth.test.tsx`:

```tsx
import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter, Route, Routes } from 'react-router-dom'
import { describe, expect, it } from 'vitest'
import { AppProviders } from '../AppProviders'
import { signedIn } from '../test/auth'
import { jsonResponse, mockApi } from '../test/mockApi'
import { renderApp } from '../test/render'
import { ProtectedRoute } from './ProtectedRoute'

describe('sign in', () => {
  it('signs in, stores the token and lands on the admin home', async () => {
    const user = userEvent.setup()
    const api = mockApi({
      'POST /api/auth/login': () => ({
        accessToken: 'jwt-123',
        expiresAt: '2030-01-01T00:00:00Z',
        id: 'u1',
        email: 'staff@test.local',
        fullName: 'Sam Staff',
        roles: ['Staff'],
      }),
    })
    renderApp('/admin/login')

    await user.type(screen.getByLabelText('Email'), 'staff@test.local')
    await user.type(screen.getByLabelText('Password'), 'Passw0rd!x')
    await user.click(screen.getByRole('button', { name: 'Sign in' }))

    expect(await screen.findByText('Welcome, Sam Staff')).toBeInTheDocument()
    expect(localStorage.getItem('md.token')).toBe('jwt-123')
    expect(api.calls[0].body).toEqual({ email: 'staff@test.local', password: 'Passw0rd!x' })
  })

  it('shows an error for wrong credentials and stores nothing', async () => {
    const user = userEvent.setup()
    mockApi({ 'POST /api/auth/login': () => jsonResponse(401, { title: 'Invalid email or password.' }) })
    renderApp('/admin/login')

    await user.type(screen.getByLabelText('Email'), 'staff@test.local')
    await user.type(screen.getByLabelText('Password'), 'wrong')
    await user.click(screen.getByRole('button', { name: 'Sign in' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Invalid email or password.')
    expect(localStorage.getItem('md.token')).toBeNull()
  })
})

describe('route protection', () => {
  it('sends anonymous visitors to the login page', async () => {
    renderApp('/admin')

    expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeInTheDocument()
  })

  it('sends visitors with an expired token to the login page and forgets the token', async () => {
    localStorage.setItem('md.token', 'old')
    mockApi({ 'GET /api/auth/me': () => jsonResponse(401, {}) })

    renderApp('/admin')

    expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeInTheDocument()
    expect(localStorage.getItem('md.token')).toBeNull()
  })

  it('restores the session from a stored token and can sign out', async () => {
    const user = userEvent.setup()
    mockApi({ ...signedIn('Staff', 'Sam Staff') })
    renderApp('/admin')

    expect(await screen.findByText('Welcome, Sam Staff')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Sign out' }))

    expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeInTheDocument()
    expect(localStorage.getItem('md.token')).toBeNull()
  })

  it('refuses roles that are not allowed on a protected route', async () => {
    mockApi({ ...signedIn('Staff') })

    render(
      <AppProviders>
        <MemoryRouter initialEntries={['/secret']}>
          <Routes>
            <Route element={<ProtectedRoute roles={['Owner']} />}>
              <Route path="/secret" element={<p>Owner secret</p>} />
            </Route>
          </Routes>
        </MemoryRouter>
      </AppProviders>,
    )

    expect(await screen.findByText(/don.t have access/i)).toBeInTheDocument()
    expect(screen.queryByText('Owner secret')).not.toBeInTheDocument()
  })
})

describe('admin navigation', () => {
  const linksFor = async (role: 'Owner' | 'Staff' | 'Investor') => {
    mockApi({ ...signedIn(role) })
    renderApp('/admin')
    const nav = await screen.findByRole('navigation', { name: 'Admin' })
    return (name: string) => within(nav).queryByRole('link', { name })
  }

  it('shows everything to the owner', async () => {
    const link = await linksFor('Owner')
    for (const name of ['Dashboard', 'Products', 'Inquiries', 'Users']) expect(link(name)).toBeInTheDocument()
  })

  it('shows products and inquiries to staff only', async () => {
    const link = await linksFor('Staff')
    expect(link('Products')).toBeInTheDocument()
    expect(link('Inquiries')).toBeInTheDocument()
    expect(link('Dashboard')).not.toBeInTheDocument()
    expect(link('Users')).not.toBeInTheDocument()
  })

  it('shows the dashboard to investors only', async () => {
    const link = await linksFor('Investor')
    expect(link('Dashboard')).toBeInTheDocument()
    expect(link('Products')).not.toBeInTheDocument()
    expect(link('Inquiries')).not.toBeInTheDocument()
  })
})
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `npx vitest run src/auth`
Expected: FAIL — `Failed to resolve import "./ProtectedRoute"`.

- [ ] **Step 3: Implement the auth context and route guard**

`frontend/src/auth/AuthContext.tsx`:

```tsx
import { useQueryClient } from '@tanstack/react-query'
import { createContext, useCallback, useContext, useEffect, useMemo, useState } from 'react'
import type { ReactNode } from 'react'
import { api, setUnauthorizedHandler, tokenStore } from '../api/client'
import type { LoginResponse, Me, Role } from '../api/types'

interface AuthApi {
  user: Me | null
  loading: boolean
  login: (email: string, password: string) => Promise<Me>
  logout: () => void
  hasRole: (...roles: Role[]) => boolean
}

const AuthContext = createContext<AuthApi | null>(null)

export function AuthProvider({ children }: { children: ReactNode }) {
  const queryClient = useQueryClient()
  const [user, setUser] = useState<Me | null>(null)
  const [loading, setLoading] = useState(() => tokenStore.get() !== null)

  useEffect(() => {
    let cancelled = false
    setUnauthorizedHandler(() => {
      setUser(null)
      queryClient.clear()
    })
    if (tokenStore.get()) {
      api<Me>('/auth/me')
        .then((me) => {
          if (!cancelled) setUser(me)
        })
        .catch(() => {
          // A 401 has already cleared the token; any other failure simply leaves the visitor signed out.
        })
        .finally(() => {
          if (!cancelled) setLoading(false)
        })
    }
    return () => {
      cancelled = true
      setUnauthorizedHandler(null)
    }
  }, [queryClient])

  const login = useCallback(async (email: string, password: string) => {
    const response = await api<LoginResponse>('/auth/login', { method: 'POST', body: { email, password } })
    tokenStore.set(response.accessToken)
    const me: Me = { id: response.id, email: response.email, fullName: response.fullName, roles: response.roles }
    setUser(me)
    setLoading(false)
    return me
  }, [])

  const logout = useCallback(() => {
    tokenStore.clear()
    setUser(null)
    queryClient.clear()
  }, [queryClient])

  const hasRole = useCallback(
    (...roles: Role[]) => user !== null && roles.some((role) => user.roles.includes(role)),
    [user],
  )

  const value = useMemo(() => ({ user, loading, login, logout, hasRole }), [user, loading, login, logout, hasRole])
  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>
}

export function useAuth(): AuthApi {
  const context = useContext(AuthContext)
  if (!context) throw new Error('useAuth must be used inside <AuthProvider>')
  return context
}
```

`frontend/src/pages/ForbiddenPage.tsx`:

```tsx
import { Link } from 'react-router-dom'

export function ForbiddenPage() {
  return (
    <div className="stack">
      <h1>Access denied</h1>
      <p>You don't have access to this page.</p>
      <Link to="/admin" className="btn btn-primary">
        Back to admin home
      </Link>
    </div>
  )
}
```

`frontend/src/auth/ProtectedRoute.tsx`:

```tsx
import { Navigate, Outlet, useLocation } from 'react-router-dom'
import type { Role } from '../api/types'
import { ForbiddenPage } from '../pages/ForbiddenPage'
import { useAuth } from './AuthContext'

/** Layout route: lets signed-in users (optionally restricted to certain roles) through to its child routes. */
export function ProtectedRoute({ roles }: { roles?: Role[] }) {
  const { user, loading, hasRole } = useAuth()
  const location = useLocation()

  if (loading) return <p role="status" className="container page">Loading…</p>
  if (!user) return <Navigate to="/admin/login" replace state={{ from: location.pathname }} />
  if (roles && !hasRole(...roles)) return <ForbiddenPage />
  return <Outlet />
}
```

- [ ] **Step 4: Implement the layout and pages**

`frontend/src/components/AdminLayout.tsx`:

```tsx
import { Link, NavLink, Outlet, useNavigate } from 'react-router-dom'
import { useAuth } from '../auth/AuthContext'

export function AdminLayout() {
  const { logout, hasRole } = useAuth()
  const navigate = useNavigate()

  return (
    <>
      <header className="site-header admin-bar">
        <div className="container site-header__inner">
          <Link to="/admin" className="brand">
            Medical Depot Admin
          </Link>
          <nav aria-label="Admin" className="site-nav">
            {hasRole('Owner', 'Investor') && <NavLink to="/admin/dashboard">Dashboard</NavLink>}
            {hasRole('Owner', 'Staff') && <NavLink to="/admin/products">Products</NavLink>}
            {hasRole('Owner', 'Staff') && <NavLink to="/admin/inquiries">Inquiries</NavLink>}
            {hasRole('Owner') && <NavLink to="/admin/users">Users</NavLink>}
            <Link to="/">View shop</Link>
            <button
              type="button"
              onClick={() => {
                logout()
                navigate('/admin/login')
              }}
            >
              Sign out
            </button>
          </nav>
        </div>
      </header>
      <main className="container page">
        <Outlet />
      </main>
    </>
  )
}
```

`frontend/src/pages/admin/AdminHome.tsx`:

```tsx
import { Link } from 'react-router-dom'
import type { Role } from '../../api/types'
import { useAuth } from '../../auth/AuthContext'

const sections: { to: string; label: string; text: string; roles: Role[] }[] = [
  { to: '/admin/dashboard', label: 'Dashboard', text: 'Inventory value, stock health and open inquiries.', roles: ['Owner', 'Investor'] },
  { to: '/admin/products', label: 'Products', text: 'Maintain the catalogue and record stock movements.', roles: ['Owner', 'Staff'] },
  { to: '/admin/inquiries', label: 'Inquiries', text: 'Follow up on customer inquiries.', roles: ['Owner', 'Staff'] },
  { to: '/admin/users', label: 'Users', text: 'Add staff and investor accounts.', roles: ['Owner'] },
]

export function AdminHome() {
  const { user, hasRole } = useAuth()

  return (
    <div className="stack">
      <h1>{`Welcome, ${user?.fullName ?? ''}`}</h1>
      <ul className="stack">
        {sections
          .filter((section) => hasRole(...section.roles))
          .map((section) => (
            <li key={section.to}>
              <Link to={section.to} className="card stack" style={{ display: 'block', textDecoration: 'none', color: 'inherit' }}>
                <strong>{section.label}</strong>
                <span className="muted"> — {section.text}</span>
              </Link>
            </li>
          ))}
      </ul>
    </div>
  )
}
```

`frontend/src/pages/admin/LoginPage.tsx`:

```tsx
import { useState } from 'react'
import type { FormEvent } from 'react'
import { useLocation, useNavigate } from 'react-router-dom'
import { ApiError } from '../../api/client'
import { useAuth } from '../../auth/AuthContext'
import { Field } from '../../components/Field'

export function LoginPage() {
  const { login } = useAuth()
  const navigate = useNavigate()
  const location = useLocation()
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const from = (location.state as { from?: string } | null)?.from

  async function onSubmit(event: FormEvent) {
    event.preventDefault()
    setError(null)
    setBusy(true)
    try {
      await login(email.trim(), password)
      navigate(from && from.startsWith('/admin') ? from : '/admin', { replace: true })
    } catch (caught) {
      if (caught instanceof ApiError && caught.status === 401) setError('Invalid email or password.')
      else if (caught instanceof ApiError && caught.status === 400) setError('Enter your email and password.')
      else setError('Could not sign in. Please try again.')
      setBusy(false)
    }
  }

  return (
    <form className="stack card" style={{ maxWidth: '26rem', margin: '1rem auto' }} onSubmit={onSubmit} noValidate>
      <h1>Sign in</h1>
      <p className="muted">For staff, the owner and investors.</p>
      {error && (
        <div role="alert" className="alert alert--error">
          {error}
        </div>
      )}
      <Field id="email" label="Email">
        <input id="email" type="email" autoComplete="username" value={email} onChange={(e) => setEmail(e.target.value)} />
      </Field>
      <Field id="password" label="Password">
        <input
          id="password"
          type="password"
          autoComplete="current-password"
          value={password}
          onChange={(e) => setPassword(e.target.value)}
        />
      </Field>
      <button type="submit" className="btn btn-primary btn-block" disabled={busy}>
        Sign in
      </button>
    </form>
  )
}
```

- [ ] **Step 5: Wire providers and routes**

`frontend/src/AppProviders.tsx` — add the import and nest the provider (React Query outermost so auth can clear the cache):

```tsx
import { AuthProvider } from './auth/AuthContext'
```

```tsx
    <QueryClientProvider client={queryClient}>
      <AuthProvider>
        <InquiryCartProvider>{children}</InquiryCartProvider>
      </AuthProvider>
    </QueryClientProvider>
```

`frontend/src/App.tsx` (replace):

```tsx
import { Route, Routes } from 'react-router-dom'
import { ProtectedRoute } from './auth/ProtectedRoute'
import { AdminLayout } from './components/AdminLayout'
import { PublicLayout } from './components/PublicLayout'
import { NotFoundPage } from './pages/NotFoundPage'
import { AdminHome } from './pages/admin/AdminHome'
import { LoginPage } from './pages/admin/LoginPage'
import { CatalogPage } from './pages/public/CatalogPage'
import { InquiryPage } from './pages/public/InquiryPage'
import { ProductDetailPage } from './pages/public/ProductDetailPage'

export function App() {
  return (
    <Routes>
      <Route element={<PublicLayout />}>
        <Route index element={<CatalogPage />} />
        <Route path="products/:slug" element={<ProductDetailPage />} />
        <Route path="inquiry" element={<InquiryPage />} />
        <Route path="admin/login" element={<LoginPage />} />
        <Route path="*" element={<NotFoundPage />} />
      </Route>

      <Route path="admin" element={<ProtectedRoute />}>
        <Route element={<AdminLayout />}>
          <Route index element={<AdminHome />} />
          {/* Section routes (dashboard, products, inquiries, users) are added by Tasks 15-19. */}
        </Route>
      </Route>
    </Routes>
  )
}
```

- [ ] **Step 6: Run the tests and type-check**

Run: `npx vitest run; npm run typecheck`
Expected: PASS (all tests so far) and no type errors.

- [ ] **Step 7: Commit**

```powershell
cd ..
git add -A
git commit -m "feat: add login, role-based route protection and admin shell"
```

---

### Task 15: Admin products list and product form

**Files:**
- Create: `src/api/admin.ts`, `src/pages/admin/ProductsPage.tsx`, `src/pages/admin/ProductFormPage.tsx`
- Modify: `src/App.tsx`, `src/test/fixtures.ts`
- Test: `src/pages/admin/ProductsPage.test.tsx`, `src/pages/admin/ProductFormPage.test.tsx`

**Interfaces:**
- Consumes: `api`, types (`AdminProduct`, `Category`, `ProductInput`, `Paged`), `Field`/`CheckField`/`firstError`, `ProtectedRoute`, `signedIn`, `mockApi`, `renderApp`.
- Produces:
  - `adminApi.categories(): Promise<Category[]>`, `adminApi.createCategory(name): Promise<Category>`, `adminApi.products(filters: { search?: string; categoryId?: string; lowStockOnly?: boolean; page?: number }): Promise<Paged<AdminProduct>>`, `adminApi.product(id)`, `adminApi.createProduct(input: ProductInput)`, `adminApi.updateProduct(id, input)`
  - Routes (Owner/Staff): `/admin/products`, `/admin/products/new`, `/admin/products/:id`
  - Fixtures `adminProduct(overrides?)`, `adminCategory(overrides?)`
  - Product form labels (used by tests): `SKU`, `Name`, `Generic name`, `Manufacturer`, `Category`, `New category` (+ button `Add category`), `Product type`, `Retail price (PHP)`, `Cost price (PHP)`, `Reorder level`, `Image URL`, `Description`, `Prescription only`, `Published (visible in the shop)`; submit button `Save product`; new products default to unpublished; after create the app navigates to `/admin/products/{id}` showing "Product created."; after update it shows "Saved."

- [ ] **Step 1: Add fixtures and write the failing tests**

In `frontend/src/test/fixtures.ts` change the type import and append the two builders:

```ts
import type { AdminProduct, CatalogCategory, CatalogProduct, Category, Paged } from '../api/types'
```

```ts
export function adminCategory(overrides: Partial<Category> = {}): Category {
  return { id: 'c1', name: 'Pain Relief', slug: 'pain-relief', ...overrides }
}

export function adminProduct(overrides: Partial<AdminProduct> = {}): AdminProduct {
  return {
    id: 'a1',
    sku: 'PCM500',
    name: 'Paracetamol 500mg Tablet',
    slug: 'paracetamol-500mg-tablet-pcm500',
    genericName: 'Paracetamol',
    manufacturer: 'Generic Pharma',
    description: null,
    categoryId: 'c1',
    categoryName: 'Pain Relief',
    productType: 'Pharmacy',
    price: 4.5,
    costPrice: 2.8,
    isPrescriptionOnly: false,
    isPublished: true,
    imageUrl: null,
    reorderLevel: 50,
    stockOnHand: 120,
    createdAt: '2026-01-01T00:00:00Z',
    updatedAt: '2026-01-01T00:00:00Z',
    ...overrides,
  }
}
```

`frontend/src/pages/admin/ProductsPage.test.tsx`:

```tsx
import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { adminCategory, adminProduct, paged } from '../../test/fixtures'
import { signedIn } from '../../test/auth'
import { mockApi } from '../../test/mockApi'
import { renderApp } from '../../test/render'

const PRODUCTS = 'GET /api/admin/products'

function setup(products = paged([adminProduct()])) {
  return mockApi({
    ...signedIn('Staff'),
    'GET /api/admin/categories': () => [adminCategory(), adminCategory({ id: 'c2', name: 'First Aid', slug: 'first-aid' })],
    [PRODUCTS]: () => products,
  })
}

const lastParams = (api: ReturnType<typeof mockApi>) => api.callsTo(PRODUCTS).at(-1)!.url.searchParams

describe('ProductsPage', () => {
  it('lists products with SKU, price, stock and visibility', async () => {
    setup(
      paged([
        adminProduct(),
        adminProduct({ id: 'a2', sku: 'IBU200', name: 'Ibuprofen 200mg', stockOnHand: 10, reorderLevel: 50, isPublished: false, isPrescriptionOnly: true }),
      ]),
    )

    renderApp('/admin/products')

    const list = await screen.findByRole('list', { name: 'Products' })
    const [healthy, low] = within(list).getAllByRole('listitem')
    expect(within(healthy).getByRole('link', { name: 'Paracetamol 500mg Tablet' })).toHaveAttribute('href', '/admin/products/a1')
    expect(within(healthy).getByText(/PCM500/)).toBeInTheDocument()
    expect(within(healthy).getByText('120 in stock')).toBeInTheDocument()
    expect(within(low).getByText('Low stock: 10')).toBeInTheDocument()
    expect(within(low).getByText('Hidden')).toBeInTheDocument()
    expect(within(low).getByText('Rx')).toBeInTheDocument()
  })

  it('links to the new product form', async () => {
    setup()
    renderApp('/admin/products')

    expect(await screen.findByRole('link', { name: 'New product' })).toHaveAttribute('href', '/admin/products/new')
  })

  it('searches, filters by category and by low stock', async () => {
    const user = userEvent.setup()
    const api = setup()
    renderApp('/admin/products')
    await screen.findByRole('list', { name: 'Products' })

    await user.type(screen.getByLabelText('Search products'), 'pcm')
    await user.click(screen.getByRole('button', { name: 'Search' }))
    await waitFor(() => expect(lastParams(api).get('search')).toBe('pcm'))

    await user.selectOptions(screen.getByLabelText('Category'), 'c2')
    await waitFor(() => expect(lastParams(api).get('categoryId')).toBe('c2'))

    await user.click(screen.getByLabelText('Low stock only'))
    await waitFor(() => expect(lastParams(api).get('lowStockOnly')).toBe('true'))
  })

  it('pages through results and shows an empty state', async () => {
    const user = userEvent.setup()
    const api = setup(paged([adminProduct()], { total: 45, pageSize: 20 }))
    renderApp('/admin/products')

    expect(await screen.findByText('Page 1 of 3')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Next' }))
    await waitFor(() => expect(lastParams(api).get('page')).toBe('2'))
  })

  it('shows an empty state when nothing matches', async () => {
    setup(paged([]))
    renderApp('/admin/products')

    expect(await screen.findByText('No products found.')).toBeInTheDocument()
  })

  it('is not available to investors', async () => {
    mockApi({ ...signedIn('Investor') })
    renderApp('/admin/products')

    expect(await screen.findByRole('heading', { name: 'Access denied' })).toBeInTheDocument()
  })
})
```

`frontend/src/pages/admin/ProductFormPage.test.tsx`:

```tsx
import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { adminCategory, adminProduct } from '../../test/fixtures'
import { signedIn } from '../../test/auth'
import { jsonResponse, mockApi } from '../../test/mockApi'
import type { MockRequest } from '../../test/mockApi'
import { renderApp } from '../../test/render'

function setup(extra: Record<string, (request: MockRequest) => unknown> = {}, categories = [adminCategory()]) {
  return mockApi({
    ...signedIn('Staff'),
    'GET /api/admin/categories': () => categories,
    // Stock history is rendered on the edit page (Task 16); harmless before that.
    'GET /api/admin/products/a1/stock-movements': () => [],
    'GET /api/admin/products/new1/stock-movements': () => [],
    ...extra,
  })
}

async function fillBasics(user: ReturnType<typeof userEvent.setup>) {
  await user.type(await screen.findByLabelText('SKU'), 'pcm500')
  await user.type(screen.getByLabelText('Name'), 'Paracetamol 500mg Tablet')
  await screen.findByRole('option', { name: 'Pain Relief' }) // categories load asynchronously
  await user.selectOptions(screen.getByLabelText('Category'), 'c1')
  await user.type(screen.getByLabelText('Retail price (PHP)'), '4.5')
  await user.type(screen.getByLabelText('Cost price (PHP)'), '2.8')
  await user.clear(screen.getByLabelText('Reorder level'))
  await user.type(screen.getByLabelText('Reorder level'), '50')
}

describe('ProductFormPage — new product', () => {
  it('creates a product (unpublished by default) and opens it for editing', async () => {
    const user = userEvent.setup()
    const api = setup({
      'POST /api/admin/products': () => adminProduct({ id: 'new1' }),
      'GET /api/admin/products/new1': () => adminProduct({ id: 'new1' }),
    })
    renderApp('/admin/products/new')

    await fillBasics(user)
    await user.click(screen.getByRole('button', { name: 'Save product' }))

    expect(await screen.findByText('Product created.')).toBeInTheDocument()
    expect(api.callsTo('POST /api/admin/products')[0].body).toEqual({
      sku: 'pcm500',
      name: 'Paracetamol 500mg Tablet',
      genericName: null,
      manufacturer: null,
      description: null,
      categoryId: 'c1',
      productType: 'Pharmacy',
      price: 4.5,
      costPrice: 2.8,
      isPrescriptionOnly: false,
      isPublished: false,
      imageUrl: null,
      reorderLevel: 50,
    })
  })

  it('sends the prescription and published flags when ticked', async () => {
    const user = userEvent.setup()
    const api = setup({
      'POST /api/admin/products': () => adminProduct({ id: 'new1' }),
      'GET /api/admin/products/new1': () => adminProduct({ id: 'new1' }),
    })
    renderApp('/admin/products/new')

    await fillBasics(user)
    await user.click(screen.getByLabelText('Prescription only'))
    await user.click(screen.getByLabelText('Published (visible in the shop)'))
    await user.click(screen.getByRole('button', { name: 'Save product' }))

    await waitFor(() => expect(api.callsTo('POST /api/admin/products')).toHaveLength(1))
    expect(api.callsTo('POST /api/admin/products')[0].body).toMatchObject({ isPrescriptionOnly: true, isPublished: true })
  })

  it('shows server validation errors next to the field and stays on the page', async () => {
    const user = userEvent.setup()
    setup({
      'POST /api/admin/products': () =>
        jsonResponse(400, { title: 'Invalid', errors: { sku: ['SKU already exists.'] } }),
    })
    renderApp('/admin/products/new')

    await fillBasics(user)
    await user.click(screen.getByRole('button', { name: 'Save product' }))

    expect(await screen.findByText('SKU already exists.')).toBeInTheDocument()
    expect(screen.getByRole('heading', { name: 'New product' })).toBeInTheDocument()
  })

  it('only allows prescription-only for pharmacy products', async () => {
    const user = userEvent.setup()
    setup()
    renderApp('/admin/products/new')

    await user.click(await screen.findByLabelText('Prescription only'))
    expect(screen.getByLabelText('Prescription only')).toBeChecked()

    await user.selectOptions(screen.getByLabelText('Product type'), 'MedicalEquipment')

    expect(screen.getByLabelText('Prescription only')).toBeDisabled()
    expect(screen.getByLabelText('Prescription only')).not.toBeChecked()
  })

  it('adds a category inline and selects it', async () => {
    const user = userEvent.setup()
    const categories = [adminCategory()]
    const api = setup(
      {
        'POST /api/admin/categories': (request) => {
          const created = adminCategory({ id: 'c9', name: (request.body as { name: string }).name, slug: 'vitamins' })
          categories.push(created)
          return created
        },
      },
      categories,
    )
    renderApp('/admin/products/new')

    await user.type(await screen.findByLabelText('New category'), 'Vitamins')
    await user.click(screen.getByRole('button', { name: 'Add category' }))

    await waitFor(() => expect(screen.getByLabelText('Category')).toHaveValue('c9'))
    expect(api.callsTo('POST /api/admin/categories')[0].body).toEqual({ name: 'Vitamins' })
  })
})

describe('ProductFormPage — edit product', () => {
  it('loads the product, saves changes with PUT and confirms', async () => {
    const user = userEvent.setup()
    const api = setup({
      'GET /api/admin/products/a1': () => adminProduct({ description: 'Pain relief' }),
      'PUT /api/admin/products/a1': () => adminProduct({ name: 'Paracetamol Forte' }),
    })
    renderApp('/admin/products/a1')

    const name = await screen.findByLabelText('Name')
    expect(name).toHaveValue('Paracetamol 500mg Tablet')
    expect(screen.getByLabelText('SKU')).toHaveValue('PCM500')
    expect(screen.getByLabelText('Description')).toHaveValue('Pain relief')
    expect(screen.getByLabelText('Published (visible in the shop)')).toBeChecked()

    await user.clear(name)
    await user.type(name, 'Paracetamol Forte')
    await user.click(screen.getByRole('button', { name: 'Save product' }))

    expect(await screen.findByText('Saved.')).toBeInTheDocument()
    expect(api.callsTo('PUT /api/admin/products/a1')[0].body).toMatchObject({
      name: 'Paracetamol Forte',
      sku: 'PCM500',
      description: 'Pain relief',
      price: 4.5,
      costPrice: 2.8,
    })
  })

  it('shows a message when the product does not exist', async () => {
    setup({ 'GET /api/admin/products/zzz': () => jsonResponse(404, {}) })
    renderApp('/admin/products/zzz')

    expect(await screen.findByRole('alert')).toHaveTextContent('Could not load this product')
  })
})
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `npx vitest run src/pages/admin`
Expected: FAIL — the product routes do not exist (admin pages render "Page not found").

- [ ] **Step 3: Implement the admin API module**

`frontend/src/api/admin.ts`:

```ts
import { api } from './client'
import type { AdminProduct, Category, Paged, ProductInput } from './types'

export type AdminProductFilters = {
  search?: string
  categoryId?: string
  lowStockOnly?: boolean
  page?: number
}

export const adminApi = {
  categories: () => api<Category[]>('/admin/categories'),
  createCategory: (name: string) => api<Category>('/admin/categories', { method: 'POST', body: { name } }),

  products: (filters: AdminProductFilters) => api<Paged<AdminProduct>>('/admin/products', { query: filters }),
  product: (id: string) => api<AdminProduct>(`/admin/products/${id}`),
  createProduct: (input: ProductInput) => api<AdminProduct>('/admin/products', { method: 'POST', body: input }),
  updateProduct: (id: string, input: ProductInput) =>
    api<AdminProduct>(`/admin/products/${id}`, { method: 'PUT', body: input }),
}
```

- [ ] **Step 4: Implement the products list page**

`frontend/src/pages/admin/ProductsPage.tsx`:

```tsx
import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { useState } from 'react'
import type { FormEvent } from 'react'
import { Link } from 'react-router-dom'
import { adminApi } from '../../api/admin'
import { CheckField } from '../../components/Field'
import { Pagination } from '../../components/Pagination'
import { formatMoney } from '../../lib/format'

export function ProductsPage() {
  const [search, setSearch] = useState('')
  const [term, setTerm] = useState('')
  const [categoryId, setCategoryId] = useState('')
  const [lowStockOnly, setLowStockOnly] = useState(false)
  const [page, setPage] = useState(1)

  const categories = useQuery({ queryKey: ['admin', 'categories'], queryFn: adminApi.categories })
  const products = useQuery({
    queryKey: ['admin', 'products', term, categoryId, lowStockOnly, page],
    queryFn: () => adminApi.products({ search: term, categoryId, lowStockOnly, page }),
    placeholderData: keepPreviousData,
  })

  function onSearch(event: FormEvent) {
    event.preventDefault()
    setTerm(search.trim())
    setPage(1)
  }

  return (
    <div className="stack">
      <div className="row row--between">
        <h1>Products</h1>
        <Link to="/admin/products/new" className="btn btn-primary">
          New product
        </Link>
      </div>

      <form role="search" className="row row--end" onSubmit={onSearch}>
        <div className="field" style={{ flex: '1 1 14rem' }}>
          <label htmlFor="product-search">Search products</label>
          <input
            id="product-search"
            type="search"
            value={search}
            onChange={(event) => setSearch(event.target.value)}
            placeholder="Name, SKU or generic name"
          />
        </div>
        <button type="submit" className="btn btn-primary">
          Search
        </button>
      </form>

      <div className="row row--end">
        <div className="field">
          <label htmlFor="product-category">Category</label>
          <select
            id="product-category"
            value={categoryId}
            onChange={(event) => {
              setCategoryId(event.target.value)
              setPage(1)
            }}
          >
            <option value="">All categories</option>
            {categories.data?.map((category) => (
              <option key={category.id} value={category.id}>
                {category.name}
              </option>
            ))}
          </select>
        </div>
        <CheckField
          id="low-stock-only"
          label="Low stock only"
          checked={lowStockOnly}
          onChange={(checked) => {
            setLowStockOnly(checked)
            setPage(1)
          }}
        />
      </div>

      {products.isPending && <p role="status">Loading products…</p>}
      {products.isError && (
        <div role="alert" className="alert alert--error">
          Could not load products. Please try again.
        </div>
      )}
      {products.data && products.data.items.length === 0 && <p>No products found.</p>}
      {products.data && products.data.items.length > 0 && (
        <>
          <ul className="stack" aria-label="Products">
            {products.data.items.map((product) => {
              const low = product.stockOnHand <= product.reorderLevel
              return (
                <li key={product.id} className="card stack">
                  <div className="row row--between">
                    <Link to={`/admin/products/${product.id}`}>
                      <strong>{product.name}</strong>
                    </Link>
                    <span className="price">{formatMoney(product.price)}</span>
                  </div>
                  <span className="muted">
                    {product.sku} · {product.categoryName}
                  </span>
                  <span className="row">
                    <span className={`badge ${low ? 'badge--bad' : 'badge--good'}`}>
                      {low ? `Low stock: ${product.stockOnHand}` : `${product.stockOnHand} in stock`}
                    </span>
                    {!product.isPublished && <span className="badge">Hidden</span>}
                    {product.isPrescriptionOnly && <span className="badge badge--rx">Rx</span>}
                  </span>
                </li>
              )
            })}
          </ul>
          <Pagination
            page={page}
            pageSize={products.data.pageSize}
            total={products.data.total}
            onChange={setPage}
          />
        </>
      )}
    </div>
  )
}
```

- [ ] **Step 5: Implement the product form page**

`frontend/src/pages/admin/ProductFormPage.tsx`:

```tsx
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import type { FormEvent } from 'react'
import { Link, useLocation, useNavigate, useParams } from 'react-router-dom'
import { adminApi } from '../../api/admin'
import { ApiError } from '../../api/client'
import type { AdminProduct, ProductInput, ProductType } from '../../api/types'
import { CheckField, Field, firstError } from '../../components/Field'

interface FormValues {
  sku: string
  name: string
  genericName: string
  manufacturer: string
  description: string
  categoryId: string
  productType: ProductType
  price: string
  costPrice: string
  reorderLevel: string
  imageUrl: string
  isPrescriptionOnly: boolean
  isPublished: boolean
}

const emptyValues: FormValues = {
  sku: '',
  name: '',
  genericName: '',
  manufacturer: '',
  description: '',
  categoryId: '',
  productType: 'Pharmacy',
  price: '',
  costPrice: '',
  reorderLevel: '0',
  imageUrl: '',
  isPrescriptionOnly: false,
  isPublished: false,
}

const fromProduct = (p: AdminProduct): FormValues => ({
  sku: p.sku,
  name: p.name,
  genericName: p.genericName ?? '',
  manufacturer: p.manufacturer ?? '',
  description: p.description ?? '',
  categoryId: p.categoryId,
  productType: p.productType,
  price: String(p.price),
  costPrice: String(p.costPrice),
  reorderLevel: String(p.reorderLevel),
  imageUrl: p.imageUrl ?? '',
  isPrescriptionOnly: p.isPrescriptionOnly,
  isPublished: p.isPublished,
})

const blankToNull = (text: string) => text.trim() || null

const toInput = (v: FormValues): ProductInput => ({
  sku: v.sku.trim(),
  name: v.name.trim(),
  genericName: blankToNull(v.genericName),
  manufacturer: blankToNull(v.manufacturer),
  description: blankToNull(v.description),
  categoryId: v.categoryId,
  productType: v.productType,
  price: Number(v.price || 0),
  costPrice: Number(v.costPrice || 0),
  isPrescriptionOnly: v.productType === 'Pharmacy' && v.isPrescriptionOnly,
  isPublished: v.isPublished,
  imageUrl: blankToNull(v.imageUrl),
  reorderLevel: Math.trunc(Number(v.reorderLevel || 0)),
})

export function ProductFormPage() {
  const { id } = useParams()
  const product = useQuery({ queryKey: ['admin', 'product', id], queryFn: () => adminApi.product(id!), enabled: !!id })

  if (id && product.isPending) return <p role="status">Loading product…</p>
  if (id && product.isError) {
    return (
      <div role="alert" className="alert alert--error">
        Could not load this product. <Link to="/admin/products">Back to products</Link>
      </div>
    )
  }

  return <ProductForm key={id ?? 'new'} product={product.data} />
}

function ProductForm({ product }: { product?: AdminProduct }) {
  const navigate = useNavigate()
  const location = useLocation()
  const queryClient = useQueryClient()
  const flash = (location.state as { flash?: string } | null)?.flash

  const [values, setValues] = useState<FormValues>(product ? fromProduct(product) : emptyValues)
  const [errors, setErrors] = useState<Record<string, string[]>>({})
  const [saved, setSaved] = useState(false)
  const [newCategory, setNewCategory] = useState('')
  const [categoryError, setCategoryError] = useState<string | null>(null)

  const categories = useQuery({ queryKey: ['admin', 'categories'], queryFn: adminApi.categories })

  const set = <K extends keyof FormValues>(key: K, value: FormValues[K]) =>
    setValues((current) => ({ ...current, [key]: value }))

  const save = useMutation({
    mutationFn: (input: ProductInput) =>
      product ? adminApi.updateProduct(product.id, input) : adminApi.createProduct(input),
    onSuccess: async (result) => {
      await queryClient.invalidateQueries({ queryKey: ['admin'] })
      await queryClient.invalidateQueries({ queryKey: ['catalog'] })
      if (product) setSaved(true)
      else navigate(`/admin/products/${result.id}`, { replace: true, state: { flash: 'Product created.' } })
    },
    onError: (error) => {
      if (error instanceof ApiError && error.status === 400) setErrors(error.errors)
      else setErrors({ form: ['Could not save the product. Please try again.'] })
    },
  })

  const addCategory = useMutation({
    mutationFn: adminApi.createCategory,
    onSuccess: async (category) => {
      await queryClient.invalidateQueries({ queryKey: ['admin', 'categories'] })
      set('categoryId', category.id)
      setNewCategory('')
      setCategoryError(null)
    },
    onError: (error) =>
      setCategoryError(
        error instanceof ApiError ? (firstError(error.errors, 'name') ?? error.message) : 'Could not add the category.',
      ),
  })

  function onSubmit(event: FormEvent) {
    event.preventDefault()
    setSaved(false)
    const local: Record<string, string[]> = {}
    for (const key of ['price', 'costPrice', 'reorderLevel'] as const) {
      const text = values[key].trim()
      if (text !== '' && !Number.isFinite(Number(text))) local[key] = ['Enter a valid number.']
    }
    setErrors(local)
    if (Object.keys(local).length === 0) save.mutate(toInput(values))
  }

  const error = (key: string) => firstError(errors, key)

  return (
    <form className="stack" onSubmit={onSubmit} noValidate>
      <h1>{product ? 'Edit product' : 'New product'}</h1>
      {flash && <div role="status" className="alert alert--success">{flash}</div>}
      {saved && <div role="status" className="alert alert--success">Saved.</div>}
      {error('form') && <div role="alert" className="alert alert--error">{error('form')}</div>}

      <div className="form-grid form-grid--2">
        <Field id="sku" label="SKU" error={error('sku')}>
          <input id="sku" value={values.sku} onChange={(e) => set('sku', e.target.value)} />
        </Field>
        <Field id="name" label="Name" error={error('name')}>
          <input id="name" value={values.name} onChange={(e) => set('name', e.target.value)} />
        </Field>
        <Field id="genericName" label="Generic name" error={error('genericName')}>
          <input id="genericName" value={values.genericName} onChange={(e) => set('genericName', e.target.value)} />
        </Field>
        <Field id="manufacturer" label="Manufacturer" error={error('manufacturer')}>
          <input id="manufacturer" value={values.manufacturer} onChange={(e) => set('manufacturer', e.target.value)} />
        </Field>
      </div>

      <div className="form-grid form-grid--2">
        <Field id="categoryId" label="Category" error={error('categoryId')}>
          <select id="categoryId" value={values.categoryId} onChange={(e) => set('categoryId', e.target.value)}>
            <option value="">Select a category</option>
            {categories.data?.map((category) => (
              <option key={category.id} value={category.id}>
                {category.name}
              </option>
            ))}
          </select>
        </Field>
        <Field id="productType" label="Product type" error={error('productType')}>
          <select
            id="productType"
            value={values.productType}
            onChange={(e) => {
              const productType = e.target.value as ProductType
              setValues((current) => ({
                ...current,
                productType,
                isPrescriptionOnly: productType === 'Pharmacy' ? current.isPrescriptionOnly : false,
              }))
            }}
          >
            <option value="Pharmacy">Medicine (pharmacy)</option>
            <option value="MedicalEquipment">Medical equipment</option>
          </select>
        </Field>
      </div>

      <div className="row row--end">
        <Field id="newCategory" label="New category" error={categoryError ?? undefined}>
          <input
            id="newCategory"
            value={newCategory}
            onChange={(e) => setNewCategory(e.target.value)}
            onKeyDown={(e) => {
              // Enter here must add the category, not submit the whole product form.
              if (e.key === 'Enter') {
                e.preventDefault()
                if (newCategory.trim()) addCategory.mutate(newCategory.trim())
              }
            }}
          />
        </Field>
        <button
          type="button"
          className="btn"
          disabled={addCategory.isPending || newCategory.trim() === ''}
          onClick={() => addCategory.mutate(newCategory.trim())}
        >
          Add category
        </button>
      </div>

      <div className="form-grid form-grid--2">
        <Field id="price" label="Retail price (PHP)" error={error('price')}>
          <input id="price" type="number" step="0.01" min="0" inputMode="decimal" value={values.price} onChange={(e) => set('price', e.target.value)} />
        </Field>
        <Field id="costPrice" label="Cost price (PHP)" error={error('costPrice')}>
          <input id="costPrice" type="number" step="0.01" min="0" inputMode="decimal" value={values.costPrice} onChange={(e) => set('costPrice', e.target.value)} />
        </Field>
        <Field id="reorderLevel" label="Reorder level" error={error('reorderLevel')}>
          <input id="reorderLevel" type="number" step="1" min="0" inputMode="numeric" value={values.reorderLevel} onChange={(e) => set('reorderLevel', e.target.value)} />
        </Field>
        <Field id="imageUrl" label="Image URL" error={error('imageUrl')}>
          <input id="imageUrl" type="url" inputMode="url" value={values.imageUrl} onChange={(e) => set('imageUrl', e.target.value)} />
        </Field>
      </div>

      <Field id="description" label="Description" error={error('description')}>
        <textarea id="description" value={values.description} onChange={(e) => set('description', e.target.value)} />
      </Field>

      <CheckField
        id="isPrescriptionOnly"
        label="Prescription only"
        checked={values.isPrescriptionOnly}
        disabled={values.productType !== 'Pharmacy'}
        onChange={(checked) => set('isPrescriptionOnly', checked)}
      />
      {error('isPrescriptionOnly') && <span className="field-error">{error('isPrescriptionOnly')}</span>}
      <CheckField
        id="isPublished"
        label="Published (visible in the shop)"
        checked={values.isPublished}
        onChange={(checked) => set('isPublished', checked)}
      />

      <div className="row">
        <button type="submit" className="btn btn-primary" disabled={save.isPending}>
          Save product
        </button>
        <Link to="/admin/products" className="btn">
          Back to products
        </Link>
      </div>
    </form>
  )
}
```

- [ ] **Step 6: Add the routes**

In `frontend/src/App.tsx` add imports:

```tsx
import { ProductFormPage } from './pages/admin/ProductFormPage'
import { ProductsPage } from './pages/admin/ProductsPage'
```

and replace the `{/* Section routes ... */}` comment line inside the admin layout route with:

```tsx
          <Route element={<ProtectedRoute roles={['Owner', 'Staff']} />}>
            <Route path="products" element={<ProductsPage />} />
            <Route path="products/new" element={<ProductFormPage />} />
            <Route path="products/:id" element={<ProductFormPage />} />
          </Route>
          {/* Dashboard, inquiries and users routes are added by Tasks 17-19. */}
```

- [ ] **Step 7: Run the tests and type-check**

Run: `npx vitest run; npm run typecheck`
Expected: PASS (all tests so far) and no type errors.

- [ ] **Step 8: Commit**

```powershell
cd ..
git add -A
git commit -m "feat: add admin product list and create/edit form"
```

---

### Task 16: Stock panel on the product page

**Files:**
- Modify: `src/api/admin.ts`, `src/pages/admin/ProductFormPage.tsx`
- Create: `src/pages/admin/StockPanel.tsx`
- Test: `src/pages/admin/StockPanel.test.tsx`

**Interfaces:**
- Consumes: `adminApi`, `AdminProduct`, `StockMovement`, `StockMovementInput`, `StockReason`, `Field`, `ApiError`, `formatDateTime`, `adminProduct` fixture.
- Produces:
  - `adminApi.stockMovements(productId): Promise<StockMovement[]>`, `adminApi.recordStock(productId, input: StockMovementInput): Promise<StockMovement>`
  - `<StockPanel product={AdminProduct}/>` — shows "On hand", a movement form (labels `Quantity`, `Reason`, `Direction` (Adjustment only), `Note`; button `Record movement`) and a history list (`aria-label="Stock history"`). The user always enters a positive whole number; the sign is derived: Received/Returned → +, Sold/Damaged/Expired → −, Adjustment → by `Direction` (Increase/Decrease). Successful recording invalidates all `['admin', …]` queries.
  - The panel appears on the product *edit* page only.

- [ ] **Step 1: Write the failing tests**

`frontend/src/pages/admin/StockPanel.test.tsx`:

```tsx
import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import type { StockMovement } from '../../api/types'
import { signedIn } from '../../test/auth'
import { adminCategory, adminProduct } from '../../test/fixtures'
import { jsonResponse, mockApi } from '../../test/mockApi'
import { renderApp, renderRoute } from '../../test/render'
import { StockPanel } from './StockPanel'

const URL_PATH = '/api/admin/products/a1/stock-movements'

const movement = (overrides: Partial<StockMovement> = {}): StockMovement => ({
  id: 'm1',
  quantityChange: 10,
  reason: 'Received',
  note: 'Opening stock',
  createdBy: 'Sam Staff',
  createdAt: '2026-02-01T09:00:00Z',
  ...overrides,
})

function setup(history: StockMovement[] = [movement()], onPost?: () => unknown) {
  return mockApi({
    [`GET ${URL_PATH}`]: () => history,
    [`POST ${URL_PATH}`]: onPost ?? (() => movement()),
  })
}

const panel = (stock = 5, reorderLevel = 10) =>
  renderRoute(<StockPanel product={adminProduct({ stockOnHand: stock, reorderLevel })} />)

async function record(user: ReturnType<typeof userEvent.setup>, reason: string, quantity: string, note = '') {
  await user.selectOptions(await screen.findByLabelText('Reason'), reason)
  await user.type(screen.getByLabelText('Quantity'), quantity)
  if (note) await user.type(screen.getByLabelText('Note'), note)
  await user.click(screen.getByRole('button', { name: 'Record movement' }))
}

describe('StockPanel', () => {
  it('shows stock on hand, a low-stock warning and the history', async () => {
    setup([movement(), movement({ id: 'm2', quantityChange: -5, reason: 'Sold', note: null })])

    panel(5, 10)

    expect(await screen.findByText('Low stock')).toBeInTheDocument()
    expect(screen.getByText(/On hand/)).toHaveTextContent('5')
    const history = await screen.findByRole('list', { name: 'Stock history' })
    const [received, sold] = within(history).getAllByRole('listitem')
    expect(received).toHaveTextContent('+10')
    expect(received).toHaveTextContent('Received')
    expect(received).toHaveTextContent('Opening stock')
    expect(received).toHaveTextContent('Sam Staff')
    expect(sold).toHaveTextContent('-5')
  })

  it('records received stock as a positive change and clears the form', async () => {
    const user = userEvent.setup()
    const api = setup()
    panel()

    await record(user, 'Received', '10', 'Delivery')

    await waitFor(() => expect(api.callsTo(`POST ${URL_PATH}`)).toHaveLength(1))
    expect(api.callsTo(`POST ${URL_PATH}`)[0].body).toEqual({ quantityChange: 10, reason: 'Received', note: 'Delivery' })
    await waitFor(() => expect(screen.getByLabelText('Quantity')).toHaveValue(null))
  })

  it.each<[string, number, number]>([
    ['Sold', 3, -3],
    ['Damaged', 2, -2],
    ['Expired', 1, -1],
    ['Returned', 4, 4],
  ])('records %s as a signed quantity', async (reason, entered, sent) => {
    const user = userEvent.setup()
    const api = setup()
    panel()

    await record(user, reason, String(entered))

    await waitFor(() => expect(api.callsTo(`POST ${URL_PATH}`)).toHaveLength(1))
    expect(api.callsTo(`POST ${URL_PATH}`)[0].body).toEqual({ quantityChange: sent, reason, note: null })
  })

  it('asks for a direction only for adjustments', async () => {
    const user = userEvent.setup()
    const api = setup()
    panel()

    expect(screen.queryByLabelText('Direction')).not.toBeInTheDocument()
    await user.selectOptions(await screen.findByLabelText('Reason'), 'Adjustment')
    await user.selectOptions(screen.getByLabelText('Direction'), 'Decrease')
    await user.type(screen.getByLabelText('Quantity'), '2')
    await user.type(screen.getByLabelText('Note'), 'Recount')
    await user.click(screen.getByRole('button', { name: 'Record movement' }))

    await waitFor(() => expect(api.callsTo(`POST ${URL_PATH}`)).toHaveLength(1))
    expect(api.callsTo(`POST ${URL_PATH}`)[0].body).toEqual({ quantityChange: -2, reason: 'Adjustment', note: 'Recount' })
  })

  it('requires a whole number of at least 1 before calling the API', async () => {
    const user = userEvent.setup()
    const api = setup()
    panel()

    await user.click(await screen.findByRole('button', { name: 'Record movement' }))

    expect(screen.getByText('Enter a whole number of 1 or more.')).toBeInTheDocument()
    expect(api.callsTo(`POST ${URL_PATH}`)).toHaveLength(0)
  })

  it('shows the server message when there is not enough stock', async () => {
    const user = userEvent.setup()
    setup([movement()], () =>
      jsonResponse(400, { title: 'Invalid', errors: { quantityChange: ['Not enough stock. On hand: 2.'] } }),
    )
    panel(2, 1)

    await record(user, 'Sold', '5')

    expect(await screen.findByText('Not enough stock. On hand: 2.')).toBeInTheDocument()
  })
})

describe('product page integration', () => {
  it('shows the stock panel when editing a product but not when creating one', async () => {
    mockApi({
      ...signedIn('Staff'),
      'GET /api/admin/categories': () => [adminCategory()],
      'GET /api/admin/products/a1': () => adminProduct(),
      [`GET ${URL_PATH}`]: () => [movement()],
    })

    renderApp('/admin/products/a1')

    expect(await screen.findByRole('heading', { name: 'Stock' })).toBeInTheDocument()
    expect(await screen.findByRole('list', { name: 'Stock history' })).toBeInTheDocument()
  })

  it('does not show the stock panel on the new-product page', async () => {
    mockApi({ ...signedIn('Staff'), 'GET /api/admin/categories': () => [adminCategory()] })

    renderApp('/admin/products/new')

    expect(await screen.findByRole('heading', { name: 'New product' })).toBeInTheDocument()
    expect(screen.queryByRole('heading', { name: 'Stock' })).not.toBeInTheDocument()
  })
})
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `npx vitest run src/pages/admin/StockPanel.test.tsx`
Expected: FAIL — `Failed to resolve import "./StockPanel"`.

- [ ] **Step 3: Extend the admin API module**

In `frontend/src/api/admin.ts`, extend the type import and add two functions to `adminApi`:

```ts
import type { AdminProduct, Category, Paged, ProductInput, StockMovement, StockMovementInput } from './types'
```

```ts
  stockMovements: (productId: string) => api<StockMovement[]>(`/admin/products/${productId}/stock-movements`),
  recordStock: (productId: string, input: StockMovementInput) =>
    api<StockMovement>(`/admin/products/${productId}/stock-movements`, { method: 'POST', body: input }),
```

- [ ] **Step 4: Implement the panel**

`frontend/src/pages/admin/StockPanel.tsx`:

```tsx
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import type { FormEvent } from 'react'
import { adminApi } from '../../api/admin'
import { ApiError } from '../../api/client'
import type { AdminProduct, StockMovementInput, StockReason } from '../../api/types'
import { Field, firstError } from '../../components/Field'
import { formatDateTime } from '../../lib/format'

/** sign: +1 adds stock, -1 removes it, 0 means the user chooses (adjustments). */
const reasons: { value: StockReason; sign: 1 | -1 | 0 }[] = [
  { value: 'Received', sign: 1 },
  { value: 'Returned', sign: 1 },
  { value: 'Sold', sign: -1 },
  { value: 'Damaged', sign: -1 },
  { value: 'Expired', sign: -1 },
  { value: 'Adjustment', sign: 0 },
]

export function StockPanel({ product }: { product: AdminProduct }) {
  const queryClient = useQueryClient()
  const [reason, setReason] = useState<StockReason>('Received')
  const [direction, setDirection] = useState<'increase' | 'decrease'>('increase')
  const [quantity, setQuantity] = useState('')
  const [note, setNote] = useState('')
  const [errors, setErrors] = useState<Record<string, string[]>>({})

  const history = useQuery({
    queryKey: ['admin', 'stock', product.id],
    queryFn: () => adminApi.stockMovements(product.id),
  })

  const record = useMutation({
    mutationFn: (input: StockMovementInput) => adminApi.recordStock(product.id, input),
    onSuccess: async () => {
      setQuantity('')
      setNote('')
      setErrors({})
      await queryClient.invalidateQueries({ queryKey: ['admin'] })
    },
    onError: (error) =>
      setErrors(
        error instanceof ApiError && error.status === 400
          ? error.errors
          : { form: ['Could not record the movement. Please try again.'] },
      ),
  })

  const fixedSign = reasons.find((r) => r.value === reason)!.sign
  const low = product.stockOnHand <= product.reorderLevel

  function onSubmit(event: FormEvent) {
    event.preventDefault()
    const amount = Number(quantity)
    if (!Number.isInteger(amount) || amount < 1) {
      setErrors({ quantityChange: ['Enter a whole number of 1 or more.'] })
      return
    }
    const sign = fixedSign !== 0 ? fixedSign : direction === 'increase' ? 1 : -1
    setErrors({})
    record.mutate({ quantityChange: sign * amount, reason, note: note.trim() || null })
  }

  return (
    <section className="card stack" aria-labelledby="stock-heading">
      <h2 id="stock-heading">Stock</h2>
      <p className="row">
        <span>
          On hand: <strong>{product.stockOnHand}</strong>
        </span>
        {low && <span className="badge badge--bad">Low stock</span>}
      </p>

      <form className="stack" onSubmit={onSubmit} noValidate>
        {firstError(errors, 'form') && (
          <div role="alert" className="alert alert--error">
            {firstError(errors, 'form')}
          </div>
        )}
        <div className="form-grid form-grid--2">
          <Field id="stock-reason" label="Reason" error={firstError(errors, 'reason')}>
            <select id="stock-reason" value={reason} onChange={(e) => setReason(e.target.value as StockReason)}>
              {reasons.map((r) => (
                <option key={r.value} value={r.value}>
                  {r.value}
                </option>
              ))}
            </select>
          </Field>
          {fixedSign === 0 && (
            <Field id="stock-direction" label="Direction">
              <select
                id="stock-direction"
                value={direction}
                onChange={(e) => setDirection(e.target.value as 'increase' | 'decrease')}
              >
                <option value="increase">Increase</option>
                <option value="decrease">Decrease</option>
              </select>
            </Field>
          )}
          <Field id="stock-quantity" label="Quantity" error={firstError(errors, 'quantityChange')}>
            <input
              id="stock-quantity"
              type="number"
              min="1"
              step="1"
              inputMode="numeric"
              value={quantity}
              onChange={(e) => setQuantity(e.target.value)}
            />
          </Field>
          <Field id="stock-note" label="Note" error={firstError(errors, 'note')}>
            <input id="stock-note" value={note} onChange={(e) => setNote(e.target.value)} />
          </Field>
        </div>
        <button type="submit" className="btn btn-primary" disabled={record.isPending}>
          Record movement
        </button>
      </form>

      {history.isError && (
        <div role="alert" className="alert alert--error">
          Could not load the stock history.
        </div>
      )}
      {history.data && history.data.length === 0 && <p className="muted">No stock movements yet.</p>}
      {history.data && history.data.length > 0 && (
        <ul className="stack" aria-label="Stock history">
          {history.data.map((m) => (
            <li key={m.id} className="row row--between">
              <span>
                <strong>{m.quantityChange > 0 ? `+${m.quantityChange}` : m.quantityChange}</strong> {m.reason}
                {m.note ? ` — ${m.note}` : ''}
              </span>
              <span className="muted">
                {m.createdBy} · {formatDateTime(m.createdAt)}
              </span>
            </li>
          ))}
        </ul>
      )}
    </section>
  )
}
```

- [ ] **Step 5: Show the panel on the edit page**

In `frontend/src/pages/admin/ProductFormPage.tsx` add the import:

```tsx
import { StockPanel } from './StockPanel'
```

and replace the final line of `ProductFormPage`:

```tsx
  return <ProductForm key={id ?? 'new'} product={product.data} />
```

with:

```tsx
  return (
    <div className="stack">
      <ProductForm key={id ?? 'new'} product={product.data} />
      {product.data && <StockPanel product={product.data} />}
    </div>
  )
```

- [ ] **Step 6: Run the tests and type-check**

Run: `npx vitest run; npm run typecheck`
Expected: PASS (all tests so far) and no type errors. The `getByText(/On hand/)` assertion matches the `<span>` containing "On hand: 5".

- [ ] **Step 7: Commit**

```powershell
cd ..
git add -A
git commit -m "feat: add stock panel with signed movements and history"
```

### Task 17: Inquiries inbox

**Files:**
- Modify: `src/api/admin.ts`, `src/App.tsx`
- Create: `src/pages/admin/InquiriesPage.tsx`
- Test: `src/pages/admin/InquiriesPage.test.tsx`

**Interfaces:**
- Consumes: `adminApi`, `Inquiry`, `InquiryStatus`, `Paged`, `Pagination`, `formatDateTime`, `paged` fixture, `signedIn`.
- Produces:
  - `adminApi.inquiries(filters: { status?: InquiryStatus; page?: number }): Promise<Paged<Inquiry>>`, `adminApi.updateInquiryStatus(id, status): Promise<Inquiry>`
  - Route `/admin/inquiries` (Owner/Staff). Status chips `All`, `New` (default), `Contacted`, `Closed`; each inquiry shows contact links (`tel:` with spaces removed, `mailto:`), message, line items (`{qty} × {name}` plus an `Rx` badge) and action buttons named `"{action} for {customerName}"`: New → `Mark contacted`, `Close`; Contacted → `Close`, `Reopen`; Closed → `Reopen`.

- [ ] **Step 1: Write the failing tests**

`frontend/src/pages/admin/InquiriesPage.test.tsx`:

```tsx
import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import type { Inquiry } from '../../api/types'
import { signedIn } from '../../test/auth'
import { paged } from '../../test/fixtures'
import { mockApi } from '../../test/mockApi'
import { renderApp } from '../../test/render'

const INQUIRIES = 'GET /api/admin/inquiries'

const inquiry = (overrides: Partial<Inquiry> = {}): Inquiry => ({
  id: 'i1',
  customerName: 'Maria Santos',
  phone: '0917 123 4567',
  email: 'maria@example.com',
  message: 'Is it available today?',
  status: 'New',
  createdAt: '2026-03-01T10:00:00Z',
  items: [
    { productId: 'p1', productName: 'Digital BP Monitor', quantity: 1, isPrescriptionOnly: false },
    { productId: 'p2', productName: 'Amoxicillin 500mg', quantity: 2, isPrescriptionOnly: true },
  ],
  ...overrides,
})

const lastParams = (api: ReturnType<typeof mockApi>) => api.callsTo(INQUIRIES).at(-1)!.url.searchParams

describe('InquiriesPage', () => {
  it('shows new inquiries by default with contact details and items', async () => {
    const api = mockApi({ ...signedIn('Staff'), [INQUIRIES]: () => paged([inquiry()], { pageSize: 20 }) })

    renderApp('/admin/inquiries')

    const list = await screen.findByRole('list', { name: 'Inquiries' })
    expect(lastParams(api).get('status')).toBe('New')
    expect(within(list).getByText('Maria Santos')).toBeInTheDocument()
    expect(within(list).getByRole('link', { name: '0917 123 4567' })).toHaveAttribute('href', 'tel:09171234567')
    expect(within(list).getByRole('link', { name: 'maria@example.com' })).toHaveAttribute('href', 'mailto:maria@example.com')
    expect(within(list).getByText('Is it available today?')).toBeInTheDocument()
    expect(within(list).getByText(/1 × Digital BP Monitor/)).toBeInTheDocument()
    expect(within(list).getByText(/2 × Amoxicillin 500mg/)).toBeInTheDocument()
    expect(within(list).getByText('Rx')).toBeInTheDocument()
  })

  it('filters by status', async () => {
    const user = userEvent.setup()
    const api = mockApi({ ...signedIn('Staff'), [INQUIRIES]: () => paged([inquiry()]) })
    renderApp('/admin/inquiries')
    await screen.findByRole('list', { name: 'Inquiries' })

    await user.click(screen.getByRole('button', { name: 'Contacted' }))
    await waitFor(() => expect(lastParams(api).get('status')).toBe('Contacted'))
    expect(screen.getByRole('button', { name: 'Contacted' })).toHaveAttribute('aria-pressed', 'true')

    await user.click(screen.getByRole('button', { name: 'All' }))
    await waitFor(() => expect(lastParams(api).get('status')).toBeNull())
  })

  it('marks an inquiry as contacted and refreshes the list', async () => {
    const user = userEvent.setup()
    let current = inquiry()
    const api = mockApi({
      ...signedIn('Staff'),
      [INQUIRIES]: () => paged(current.status === 'New' ? [current] : []),
      'PUT /api/admin/inquiries/i1/status': (request) => {
        current = { ...current, status: (request.body as { status: Inquiry['status'] }).status }
        return current
      },
    })
    renderApp('/admin/inquiries')

    await user.click(await screen.findByRole('button', { name: 'Mark contacted for Maria Santos' }))

    expect(await screen.findByText('No inquiries in this view.')).toBeInTheDocument()
    expect(api.callsTo('PUT /api/admin/inquiries/i1/status')[0].body).toEqual({ status: 'Contacted' })
  })

  it('offers the right actions for each status', async () => {
    const user = userEvent.setup()
    mockApi({
      ...signedIn('Staff'),
      [INQUIRIES]: () => paged([inquiry({ status: 'Contacted' }), inquiry({ id: 'i2', customerName: 'Juan Dela Cruz', status: 'Closed' })]),
    })
    renderApp('/admin/inquiries')

    await user.click(await screen.findByRole('button', { name: 'All' }))

    expect(await screen.findByRole('button', { name: 'Close for Maria Santos' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Reopen for Maria Santos' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Reopen for Juan Dela Cruz' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Close for Juan Dela Cruz' })).not.toBeInTheDocument()
  })

  it('shows an empty state and is closed to investors', async () => {
    mockApi({ ...signedIn('Staff'), [INQUIRIES]: () => paged([]) })
    renderApp('/admin/inquiries')
    expect(await screen.findByText('No inquiries in this view.')).toBeInTheDocument()
  })

  it('refuses investors', async () => {
    mockApi({ ...signedIn('Investor') })
    renderApp('/admin/inquiries')
    expect(await screen.findByRole('heading', { name: 'Access denied' })).toBeInTheDocument()
  })
})
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `npx vitest run src/pages/admin/InquiriesPage.test.tsx`
Expected: FAIL — the route does not exist yet.

- [ ] **Step 3: Extend the admin API module**

In `frontend/src/api/admin.ts` extend the type import (`Inquiry`, `InquiryStatus`), add a filters type and two functions:

```ts
import type { AdminProduct, Category, Inquiry, InquiryStatus, Paged, ProductInput, StockMovement, StockMovementInput } from './types'
```

```ts
export type InquiryFilters = { status?: InquiryStatus; page?: number }
```

```ts
  inquiries: (filters: InquiryFilters) => api<Paged<Inquiry>>('/admin/inquiries', { query: filters }),
  updateInquiryStatus: (id: string, status: InquiryStatus) =>
    api<Inquiry>(`/admin/inquiries/${id}/status`, { method: 'PUT', body: { status } }),
```

- [ ] **Step 4: Implement the page**

`frontend/src/pages/admin/InquiriesPage.tsx`:

```tsx
import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { adminApi } from '../../api/admin'
import type { InquiryStatus } from '../../api/types'
import { Pagination } from '../../components/Pagination'
import { formatDateTime } from '../../lib/format'

const filters: { label: string; value: InquiryStatus | '' }[] = [
  { label: 'All', value: '' },
  { label: 'New', value: 'New' },
  { label: 'Contacted', value: 'Contacted' },
  { label: 'Closed', value: 'Closed' },
]

const actions: Record<InquiryStatus, { label: string; to: InquiryStatus }[]> = {
  New: [
    { label: 'Mark contacted', to: 'Contacted' },
    { label: 'Close', to: 'Closed' },
  ],
  Contacted: [
    { label: 'Close', to: 'Closed' },
    { label: 'Reopen', to: 'New' },
  ],
  Closed: [{ label: 'Reopen', to: 'New' }],
}

const badgeClass: Record<InquiryStatus, string> = {
  New: 'badge badge--rx',
  Contacted: 'badge',
  Closed: 'badge badge--good',
}

export function InquiriesPage() {
  const queryClient = useQueryClient()
  const [status, setStatus] = useState<InquiryStatus | ''>('New')
  const [page, setPage] = useState(1)

  const inquiries = useQuery({
    queryKey: ['admin', 'inquiries', status, page],
    queryFn: () => adminApi.inquiries({ status: status || undefined, page }),
    placeholderData: keepPreviousData,
  })

  const update = useMutation({
    mutationFn: ({ id, to }: { id: string; to: InquiryStatus }) => adminApi.updateInquiryStatus(id, to),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['admin'] }),
  })

  return (
    <div className="stack">
      <h1>Inquiries</h1>

      <div className="chips" role="group" aria-label="Filter by status">
        {filters.map((filter) => (
          <button
            key={filter.label}
            type="button"
            className="chip"
            aria-pressed={status === filter.value}
            onClick={() => {
              setStatus(filter.value)
              setPage(1)
            }}
          >
            {filter.label}
          </button>
        ))}
      </div>

      {update.isError && (
        <div role="alert" className="alert alert--error">
          Could not update the inquiry. Please try again.
        </div>
      )}
      {inquiries.isPending && <p role="status">Loading inquiries…</p>}
      {inquiries.isError && (
        <div role="alert" className="alert alert--error">
          Could not load inquiries. Please try again.
        </div>
      )}
      {inquiries.data && inquiries.data.items.length === 0 && <p>No inquiries in this view.</p>}
      {inquiries.data && inquiries.data.items.length > 0 && (
        <>
          <ul className="stack" aria-label="Inquiries">
            {inquiries.data.items.map((inquiry) => (
              <li key={inquiry.id} className="card stack">
                <div className="row row--between">
                  <strong>{inquiry.customerName}</strong>
                  <span className={badgeClass[inquiry.status]}>{inquiry.status}</span>
                </div>
                <span className="muted">{formatDateTime(inquiry.createdAt)}</span>
                <span className="row">
                  <a href={`tel:${inquiry.phone.replace(/\s+/g, '')}`}>{inquiry.phone}</a>
                  {inquiry.email && <a href={`mailto:${inquiry.email}`}>{inquiry.email}</a>}
                </span>
                {inquiry.message && <p>{inquiry.message}</p>}
                <ul aria-label={`Items for ${inquiry.customerName}`}>
                  {inquiry.items.map((line) => (
                    <li key={line.productId} className="row">
                      <span>
                        {line.quantity} × {line.productName}
                      </span>
                      {line.isPrescriptionOnly && <span className="badge badge--rx">Rx</span>}
                    </li>
                  ))}
                </ul>
                <div className="row">
                  {actions[inquiry.status].map((action) => (
                    <button
                      key={action.label}
                      type="button"
                      className="btn"
                      aria-label={`${action.label} for ${inquiry.customerName}`}
                      disabled={update.isPending}
                      onClick={() => update.mutate({ id: inquiry.id, to: action.to })}
                    >
                      {action.label}
                    </button>
                  ))}
                </div>
              </li>
            ))}
          </ul>
          <Pagination
            page={page}
            pageSize={inquiries.data.pageSize}
            total={inquiries.data.total}
            onChange={setPage}
          />
        </>
      )}
    </div>
  )
}
```

- [ ] **Step 5: Add the route**

In `frontend/src/App.tsx` add `import { InquiriesPage } from './pages/admin/InquiriesPage'` and inside the `roles={['Owner', 'Staff']}` route group add:

```tsx
            <Route path="inquiries" element={<InquiriesPage />} />
```

- [ ] **Step 6: Run the tests and type-check**

Run: `npx vitest run; npm run typecheck`
Expected: PASS (all tests so far) and no type errors.

- [ ] **Step 7: Commit**

```powershell
cd ..
git add -A
git commit -m "feat: add staff inquiries inbox with status workflow"
```

---

### Task 18: Owner / investor dashboard

**Files:**
- Modify: `src/api/admin.ts`, `src/App.tsx`, `src/styles/global.css`
- Create: `src/pages/admin/DashboardPage.tsx`
- Test: `src/pages/admin/DashboardPage.test.tsx`

**Interfaces:**
- Consumes: `adminApi`, `DashboardSummary`, `formatMoney`, `useAuth`, `signedIn`.
- Produces:
  - `adminApi.dashboard(): Promise<DashboardSummary>`
  - Route `/admin/dashboard` (Owner/Investor). Seven stat regions (each `<section aria-label="{label}">`): `Products` (hint "{n} published"), `Units on hand`, `Inventory value (cost)`, `Inventory value (retail)`, `Low stock`, `Out of stock`, `Open inquiries`; a list `aria-label="Low stock items"` whose product names link to `/admin/products/{id}` only for Owner (investors cannot open product pages) — empty state "Nothing needs restocking."

- [ ] **Step 1: Write the failing tests**

`frontend/src/pages/admin/DashboardPage.test.tsx`:

```tsx
import { screen, within } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import type { DashboardSummary } from '../../api/types'
import { signedIn } from '../../test/auth'
import { jsonResponse, mockApi } from '../../test/mockApi'
import { renderApp } from '../../test/render'

const SUMMARY = 'GET /api/admin/dashboard/summary'

const summary = (overrides: Partial<DashboardSummary> = {}): DashboardSummary => ({
  totalProducts: 12,
  publishedProducts: 11,
  unitsOnHand: 15,
  inventoryCostValue: 200,
  inventoryRetailValue: 300,
  lowStockCount: 2,
  outOfStockCount: 1,
  openInquiries: 4,
  lowStock: [
    { productId: 'pc', sku: 'C', name: 'Product C', stockOnHand: 0, reorderLevel: 2 },
    { productId: 'pb', sku: 'B', name: 'Product B', stockOnHand: 5, reorderLevel: 5 },
  ],
  ...overrides,
})

const stat = (label: string) => within(screen.getByRole('region', { name: label }))

describe('DashboardPage', () => {
  it('shows the key figures', async () => {
    mockApi({ ...signedIn('Owner'), [SUMMARY]: () => summary() })

    renderApp('/admin/dashboard')

    expect(await screen.findByRole('region', { name: 'Units on hand' })).toBeInTheDocument()
    expect(stat('Products').getByText('12')).toBeInTheDocument()
    expect(stat('Products').getByText('11 published')).toBeInTheDocument()
    expect(stat('Units on hand').getByText('15')).toBeInTheDocument()
    expect(stat('Inventory value (cost)').getByText(/200\.00/)).toBeInTheDocument()
    expect(stat('Inventory value (retail)').getByText(/300\.00/)).toBeInTheDocument()
    expect(stat('Low stock').getByText('2')).toBeInTheDocument()
    expect(stat('Out of stock').getByText('1')).toBeInTheDocument()
    expect(stat('Open inquiries').getByText('4')).toBeInTheDocument()
  })

  it('lists low stock items and links them to the product page for the owner', async () => {
    mockApi({ ...signedIn('Owner'), [SUMMARY]: () => summary() })

    renderApp('/admin/dashboard')

    const list = await screen.findByRole('list', { name: 'Low stock items' })
    expect(within(list).getByRole('link', { name: 'Product C' })).toHaveAttribute('href', '/admin/products/pc')
    expect(within(list).getByText(/0 on hand/)).toBeInTheDocument()
    expect(within(list).getByText(/reorder at 5/)).toBeInTheDocument()
  })

  it('shows investors the same figures without product links', async () => {
    mockApi({ ...signedIn('Investor'), [SUMMARY]: () => summary() })

    renderApp('/admin/dashboard')

    const list = await screen.findByRole('list', { name: 'Low stock items' })
    expect(within(list).getByText('Product C')).toBeInTheDocument()
    expect(within(list).queryByRole('link')).not.toBeInTheDocument()
  })

  it('says when nothing needs restocking', async () => {
    mockApi({ ...signedIn('Owner'), [SUMMARY]: () => summary({ lowStockCount: 0, lowStock: [] }) })

    renderApp('/admin/dashboard')

    expect(await screen.findByText('Nothing needs restocking.')).toBeInTheDocument()
  })

  it('shows an error when the summary cannot be loaded', async () => {
    mockApi({ ...signedIn('Owner'), [SUMMARY]: () => jsonResponse(500, {}) })

    renderApp('/admin/dashboard')

    expect(await screen.findByRole('alert')).toHaveTextContent('Could not load the dashboard')
  })

  it('is closed to staff', async () => {
    mockApi({ ...signedIn('Staff') })

    renderApp('/admin/dashboard')

    expect(await screen.findByRole('heading', { name: 'Access denied' })).toBeInTheDocument()
  })
})
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `npx vitest run src/pages/admin/DashboardPage.test.tsx`
Expected: FAIL — the route does not exist yet.

- [ ] **Step 3: Implement the API call, page, style and route**

In `frontend/src/api/admin.ts` add `DashboardSummary` to the type import and this function to `adminApi`:

```ts
  dashboard: () => api<DashboardSummary>('/admin/dashboard/summary'),
```

Append to `frontend/src/styles/global.css`:

```css
.stat-value { font-size: 1.5rem; font-weight: 700; }
```

`frontend/src/pages/admin/DashboardPage.tsx`:

```tsx
import { useQuery } from '@tanstack/react-query'
import { Link } from 'react-router-dom'
import { adminApi } from '../../api/admin'
import { useAuth } from '../../auth/AuthContext'
import { formatMoney } from '../../lib/format'

function Stat({ label, value, hint }: { label: string; value: string; hint?: string }) {
  return (
    <section aria-label={label} className="card">
      <div className="muted">{label}</div>
      <div className="stat-value">{value}</div>
      {hint && <div className="muted">{hint}</div>}
    </section>
  )
}

export function DashboardPage() {
  const { hasRole } = useAuth()
  const summary = useQuery({ queryKey: ['admin', 'dashboard'], queryFn: adminApi.dashboard })

  if (summary.isPending) return <p role="status">Loading dashboard…</p>
  if (summary.isError) {
    return (
      <div role="alert" className="alert alert--error">
        Could not load the dashboard. Please try again.
      </div>
    )
  }

  const data = summary.data
  const canOpenProducts = hasRole('Owner', 'Staff')

  return (
    <div className="stack">
      <h1>Dashboard</h1>

      <div className="grid grid--stats">
        <Stat label="Products" value={String(data.totalProducts)} hint={`${data.publishedProducts} published`} />
        <Stat label="Units on hand" value={String(data.unitsOnHand)} />
        <Stat label="Inventory value (cost)" value={formatMoney(data.inventoryCostValue)} />
        <Stat label="Inventory value (retail)" value={formatMoney(data.inventoryRetailValue)} />
        <Stat label="Low stock" value={String(data.lowStockCount)} />
        <Stat label="Out of stock" value={String(data.outOfStockCount)} />
        <Stat label="Open inquiries" value={String(data.openInquiries)} />
      </div>

      <h2>Low stock items</h2>
      {data.lowStock.length === 0 ? (
        <p>Nothing needs restocking.</p>
      ) : (
        <ul className="stack" aria-label="Low stock items">
          {data.lowStock.map((item) => (
            <li key={item.productId} className="card row row--between">
              <span>
                {canOpenProducts ? <Link to={`/admin/products/${item.productId}`}>{item.name}</Link> : item.name}{' '}
                <span className="muted">({item.sku})</span>
              </span>
              <span className="badge badge--bad">
                {item.stockOnHand} on hand · reorder at {item.reorderLevel}
              </span>
            </li>
          ))}
        </ul>
      )}
    </div>
  )
}
```

In `frontend/src/App.tsx` add `import { DashboardPage } from './pages/admin/DashboardPage'` and, replacing the comment line `{/* Dashboard, inquiries and users routes ... */}`, add:

```tsx
          <Route element={<ProtectedRoute roles={['Owner', 'Investor']} />}>
            <Route path="dashboard" element={<DashboardPage />} />
          </Route>
          {/* The users route is added by Task 19. */}
```

- [ ] **Step 4: Run the tests and type-check**

Run: `npx vitest run; npm run typecheck`
Expected: PASS (all tests so far) and no type errors.

- [ ] **Step 5: Commit**

```powershell
cd ..
git add -A
git commit -m "feat: add owner/investor dashboard"
```

---

### Task 19: User management page (Owner)

**Files:**
- Modify: `src/api/admin.ts`, `src/App.tsx`
- Create: `src/pages/admin/UsersPage.tsx`
- Test: `src/pages/admin/UsersPage.test.tsx`

**Interfaces:**
- Consumes: `adminApi`, `UserSummary`, `CreateUserInput`, `Field`, `firstError`, `ApiError`, `signedIn`.
- Produces:
  - `adminApi.users(): Promise<UserSummary[]>`, `adminApi.createUser(input: CreateUserInput): Promise<UserSummary>`
  - Route `/admin/users` (Owner only). List `aria-label="Users"`; form labels `Full name`, `Email`, `Password` (type password), `Role` (`Staff` | `Investor`); button `Add user`; success message "User added."; server field errors shown under the fields.

- [ ] **Step 1: Write the failing tests**

`frontend/src/pages/admin/UsersPage.test.tsx`:

```tsx
import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import type { UserSummary } from '../../api/types'
import { signedIn } from '../../test/auth'
import { jsonResponse, mockApi } from '../../test/mockApi'
import type { MockRequest } from '../../test/mockApi'
import { renderApp } from '../../test/render'

const USERS = 'GET /api/admin/users'

const owner: UserSummary = { id: 'u0', email: 'owner@test.local', fullName: 'Olivia Owner', roles: ['Owner'] }

async function fillForm(user: ReturnType<typeof userEvent.setup>) {
  await user.type(await screen.findByLabelText('Full name'), 'Sam Staff')
  await user.type(screen.getByLabelText('Email'), 'sam@test.local')
  await user.type(screen.getByLabelText('Password'), 'Str0ng!pass')
}

describe('UsersPage', () => {
  it('lists users with their roles', async () => {
    mockApi({ ...signedIn('Owner'), [USERS]: () => [owner, { ...owner, id: 'u1', email: 'inv@test.local', fullName: 'Ivy Investor', roles: ['Investor'] }] })

    renderApp('/admin/users')

    const list = await screen.findByRole('list', { name: 'Users' })
    const [first, second] = within(list).getAllByRole('listitem')
    expect(first).toHaveTextContent('Olivia Owner')
    expect(first).toHaveTextContent('Owner')
    expect(second).toHaveTextContent('Ivy Investor')
    expect(second).toHaveTextContent('Investor')
  })

  it('creates a staff user and refreshes the list', async () => {
    const user = userEvent.setup()
    const users = [owner]
    const api = mockApi({
      ...signedIn('Owner'),
      [USERS]: () => users,
      'POST /api/admin/users': (request: MockRequest) => {
        const input = request.body as { email: string; fullName: string; role: 'Staff' | 'Investor' }
        const created: UserSummary = { id: 'u9', email: input.email, fullName: input.fullName, roles: [input.role] }
        users.push(created)
        return created
      },
    })
    renderApp('/admin/users')

    await fillForm(user)
    await user.click(screen.getByRole('button', { name: 'Add user' }))

    expect(await screen.findByText('User added.')).toBeInTheDocument()
    await waitFor(() => expect(screen.getByText('Sam Staff')).toBeInTheDocument())
    expect(api.callsTo('POST /api/admin/users')[0].body).toEqual({
      email: 'sam@test.local',
      fullName: 'Sam Staff',
      password: 'Str0ng!pass',
      role: 'Staff',
    })
    expect(screen.getByLabelText('Password')).toHaveValue('')
  })

  it('can create an investor', async () => {
    const user = userEvent.setup()
    const api = mockApi({
      ...signedIn('Owner'),
      [USERS]: () => [owner],
      'POST /api/admin/users': () => ({ id: 'u9', email: 'x', fullName: 'x', roles: ['Investor'] }),
    })
    renderApp('/admin/users')

    await fillForm(user)
    await user.selectOptions(screen.getByLabelText('Role'), 'Investor')
    await user.click(screen.getByRole('button', { name: 'Add user' }))

    await waitFor(() => expect(api.callsTo('POST /api/admin/users')).toHaveLength(1))
    expect(api.callsTo('POST /api/admin/users')[0].body).toMatchObject({ role: 'Investor' })
  })

  it('shows server validation errors under the fields', async () => {
    const user = userEvent.setup()
    mockApi({
      ...signedIn('Owner'),
      [USERS]: () => [owner],
      'POST /api/admin/users': () =>
        jsonResponse(400, {
          title: 'Invalid',
          errors: { email: ['Email is already taken.'], password: ['Passwords must be at least 8 characters.'] },
        }),
    })
    renderApp('/admin/users')

    await fillForm(user)
    await user.click(screen.getByRole('button', { name: 'Add user' }))

    expect(await screen.findByText('Email is already taken.')).toBeInTheDocument()
    expect(screen.getByText('Passwords must be at least 8 characters.')).toBeInTheDocument()
  })

  it('is closed to staff', async () => {
    mockApi({ ...signedIn('Staff') })

    renderApp('/admin/users')

    expect(await screen.findByRole('heading', { name: 'Access denied' })).toBeInTheDocument()
  })
})
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `npx vitest run src/pages/admin/UsersPage.test.tsx`
Expected: FAIL — the route does not exist yet.

- [ ] **Step 3: Implement the API calls and page**

In `frontend/src/api/admin.ts` add `CreateUserInput` and `UserSummary` to the type import and these functions to `adminApi`:

```ts
  users: () => api<UserSummary[]>('/admin/users'),
  createUser: (input: CreateUserInput) => api<UserSummary>('/admin/users', { method: 'POST', body: input }),
```

`frontend/src/pages/admin/UsersPage.tsx`:

```tsx
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import type { FormEvent } from 'react'
import { adminApi } from '../../api/admin'
import { ApiError } from '../../api/client'
import type { CreateUserInput } from '../../api/types'
import { Field, firstError } from '../../components/Field'

const emptyForm: CreateUserInput = { email: '', fullName: '', password: '', role: 'Staff' }

export function UsersPage() {
  const queryClient = useQueryClient()
  const [form, setForm] = useState<CreateUserInput>(emptyForm)
  const [errors, setErrors] = useState<Record<string, string[]>>({})
  const [added, setAdded] = useState(false)

  const users = useQuery({ queryKey: ['admin', 'users'], queryFn: adminApi.users })

  const create = useMutation({
    mutationFn: adminApi.createUser,
    onSuccess: async () => {
      setForm(emptyForm)
      setErrors({})
      setAdded(true)
      await queryClient.invalidateQueries({ queryKey: ['admin', 'users'] })
    },
    onError: (error) => {
      setAdded(false)
      setErrors(
        error instanceof ApiError && error.status === 400
          ? error.errors
          : { form: ['Could not add the user. Please try again.'] },
      )
    },
  })

  function onSubmit(event: FormEvent) {
    event.preventDefault()
    setAdded(false)
    create.mutate({ ...form, email: form.email.trim(), fullName: form.fullName.trim() })
  }

  const set = (key: keyof CreateUserInput) => (event: { target: { value: string } }) =>
    setForm((current) => ({ ...current, [key]: event.target.value }))

  return (
    <div className="stack">
      <h1>Users</h1>

      {users.isPending && <p role="status">Loading users…</p>}
      {users.isError && (
        <div role="alert" className="alert alert--error">
          Could not load users. Please try again.
        </div>
      )}
      {users.data && (
        <ul className="stack" aria-label="Users">
          {users.data.map((user) => (
            <li key={user.id} className="card row row--between">
              <span>
                <strong>{user.fullName}</strong> <span className="muted">{user.email}</span>
              </span>
              <span className="row">
                {user.roles.map((role) => (
                  <span key={role} className="badge">
                    {role}
                  </span>
                ))}
              </span>
            </li>
          ))}
        </ul>
      )}

      <form className="card stack" onSubmit={onSubmit} noValidate>
        <h2>Add a user</h2>
        {added && (
          <div role="status" className="alert alert--success">
            User added.
          </div>
        )}
        {firstError(errors, 'form') && (
          <div role="alert" className="alert alert--error">
            {firstError(errors, 'form')}
          </div>
        )}
        <div className="form-grid form-grid--2">
          <Field id="fullName" label="Full name" error={firstError(errors, 'fullName')}>
            <input id="fullName" autoComplete="off" value={form.fullName} onChange={set('fullName')} />
          </Field>
          <Field id="userEmail" label="Email" error={firstError(errors, 'email')}>
            <input id="userEmail" type="email" autoComplete="off" value={form.email} onChange={set('email')} />
          </Field>
          <Field id="userPassword" label="Password" error={firstError(errors, 'password')}>
            <input id="userPassword" type="password" autoComplete="new-password" value={form.password} onChange={set('password')} />
          </Field>
          <Field id="userRole" label="Role" error={firstError(errors, 'role')}>
            <select id="userRole" value={form.role} onChange={set('role')}>
              <option value="Staff">Staff</option>
              <option value="Investor">Investor</option>
            </select>
          </Field>
        </div>
        <button type="submit" className="btn btn-primary" disabled={create.isPending}>
          Add user
        </button>
      </form>
    </div>
  )
}
```

In `frontend/src/App.tsx` add `import { UsersPage } from './pages/admin/UsersPage'` and replace the comment `{/* The users route is added by Task 19. */}` with:

```tsx
          <Route element={<ProtectedRoute roles={['Owner']} />}>
            <Route path="users" element={<UsersPage />} />
          </Route>
```

- [ ] **Step 4: Run the tests and type-check**

Run: `npx vitest run; npm run typecheck`
Expected: PASS (all front-end tests) and no type errors. `set('role')` assigns a `string` to the `'Staff' | 'Investor'` field through the loose `{ target: { value: string } }` event type; if `tsc` objects, cast inside `set`: `[key]: event.target.value as never`.

- [ ] **Step 5: Commit**

```powershell
cd ..
git add -A
git commit -m "feat: add owner user management page"
```

---

### Task 20: README, production build and end-to-end verification

**Files:**
- Create: `README.md`
- No source changes expected (fix anything the checks below reveal, with a test where it is a behaviour bug).

**Interfaces:**
- Consumes: everything above.
- Produces: documented local setup; a verified production build; a manual smoke-test checklist result.

- [ ] **Step 1: Write the README**

`README.md`:

````markdown
# Medical Depot

Mobile-first web app for a pharmacy and medical-equipment business: a public catalogue with inquiries for consumers, and role-based tools (products, stock, inquiries, dashboard) for staff, the owner and investors.

- Design: `docs/superpowers/specs/2026-12-04-medical-depot-design.md`
- Phase 1 plan: `docs/superpowers/plans/2026-12-04-phase1-foundation-catalog-inventory.md`

## Prerequisites

- .NET 10 SDK
- Node.js 20.18+ (Vite 6) — Node 22 LTS recommended
- PostgreSQL 17 on `localhost:5432` (user `postgres`, password `postgres`), or `docker compose up -d db`

## Run it locally

```powershell
# 1. API (creates and migrates the medical_depot database, seeds roles, the owner and demo data)
dotnet run --project backend/src/MedicalDepot.Api        # http://localhost:5080

# 2. Web app (proxies /api to the API)
cd frontend
npm install
npm run dev                                              # http://localhost:5173
```

Development owner login: `owner@medicaldepot.local` / `Owner#12345` (development settings only). Sign in at `/admin/login`, then add staff and investor accounts under **Users**.

## Tests

```powershell
dotnet test backend/MedicalDepot.slnx      # needs PostgreSQL; override with $env:MD_TEST_PG
cd frontend; npm test; npm run typecheck
```

Each back-end test class creates and drops its own throw-away database.

## Configuration (production)

Set through environment variables (double underscore for nesting):

| Variable | Purpose |
|---|---|
| `ConnectionStrings__Default` | PostgreSQL connection string |
| `Jwt__Key` | Signing key, at least 32 random characters |
| `Jwt__Issuer`, `Jwt__Audience` | Token issuer/audience (defaults in `appsettings.json`) |
| `Seed__OwnerEmail`, `Seed__OwnerPassword` | Creates the first owner on startup if missing |
| `Database__MigrateOnStartup` | `true` to apply EF migrations at startup (otherwise run `dotnet ef database update`) |
| `RateLimiting__InquiriesPerMinute` | Public inquiry submissions per client IP per minute (default 10) |

Notes: serve the built SPA (`frontend/dist`) and the API from the same origin (reverse proxy `/api` to the API) so no CORS configuration is needed. Behind a reverse proxy, enable forwarded headers so the rate limiter sees real client IPs. Never enable `Seed__DemoData` in production.

## Layout

`backend/src/MedicalDepot.Api` — feature folders (Auth, Users, Catalog, Inventory, Inquiries, Dashboard). `backend/tests` — xUnit integration tests. `frontend/src` — React app (`api`, `auth`, `inquiry`, `components`, `pages/public`, `pages/admin`).
````

- [ ] **Step 2: Run the complete automated suites and the production build**

```powershell
dotnet test backend/MedicalDepot.slnx
cd frontend
npx vitest run
npm run typecheck
npm run build
cd ..
```

Expected: all back-end tests pass; all front-end tests pass; `tsc` clean; `vite build` finishes with `✓ built` and creates `frontend/dist`. Fix any failure before continuing (write a failing test first if it is a behaviour bug).

- [ ] **Step 3: Smoke-test the running app on a phone-sized viewport**

Start both servers (API in one terminal, `npm run dev` in `frontend/` in another), open `http://localhost:5173` and emulate a 375 × 812 viewport (browser dev tools, or the built-in browser's `resize_window` mobile preset). Confirm each line; stop and fix on the first failure.

- [ ] Catalogue shows the 11 published demo products in a 2-column grid; no horizontal scroll; chips scroll sideways.
- [ ] Searching "para" finds Paracetamol; choosing "Medical equipment" lists devices; "Amoxicillin" shows the *Prescription required* badge; "Vitamin C" shows *Out of stock*.
- [ ] Open a product, add 2 to the inquiry list: header badge shows 2. On `/inquiry` change a quantity, submit with name + phone: confirmation appears (and the prescription reminder when an Rx item is included).
- [ ] `/admin/login` as the owner: Welcome page lists Dashboard, Products, Inquiries, Users.
- [ ] Inquiries → the new inquiry is under *New*; **Mark contacted** moves it to *Contacted*.
- [ ] Products → open "Fingertip Pulse Oximeter": record *Sold* 2 (stock 3 → 1, low-stock badge). Record *Sold* 5: server message "Not enough stock. On hand: 1." is shown. Record *Received* 20.
- [ ] Products → New product: create an unpublished product, confirm it is absent from the public catalogue, then tick *Published* and confirm it appears.
- [ ] Dashboard figures match (units on hand, cost vs retail value, low-stock list, open inquiries).
- [ ] Users → add an Investor; sign out; sign in as the investor: only **Dashboard** in the nav; visiting `/admin/products` shows *Access denied*; low-stock names are not links.
- [ ] Tap targets are comfortable (at least 44 px) and every form field has a visible label.

- [ ] **Step 4: Commit**

```powershell
git add -A
git commit -m "docs: add README and complete phase 1 verification"
```

---

## Out of scope for this plan (next plans)

Phase 2 (batches and expiry, suppliers, purchase orders, barcode lookup, image upload), phase 3 (sales records, reports and exports, audit log), phase 4 (online checkout, payments, notifications, prescription verification), phase 5 (multi-branch, investor report packs), phase 6 (PWA, customer accounts). See the spec's roadmap.
