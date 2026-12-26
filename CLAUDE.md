# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

Nabda is a multi-tenant ASP.NET Core (net10.0) API with an Angular 21 client, built on **ASP.NET Boilerplate** (`Abp.*` 10.5.2 with Module Zero). This is not ABP.IO: `Volo.Abp.*` packages, docs and samples do not apply. The code is still the stock template, with no business entities yet.

[README.md](README.md) holds the ABP conventions, a tested "add a feature" walkthrough, and links to the framework docs by topic. Read it before adding an entity, app service, permission, setting or background job.

[docs/Development_Plan.md](docs/Development_Plan.md) lists the tasks and the rules for each, [docs/Database_Design.md](docs/Database_Design.md) is the approved design, and [docs/Open_Decisions.md](docs/Open_Decisions.md) holds what the product owner has not decided yet, with the choice to use meanwhile.

## Commands

Run from the repository root.

```bash
dotnet build Nabda.sln
dotnet test test/Nabda.Tests/Nabda.Tests.csproj
dotnet test test/Nabda.Tests/Nabda.Tests.csproj --filter "FullyQualifiedName~UserAppService_Tests.GetUsers_Test"
dotnet test test/Nabda.Web.Host.Tests/Nabda.Web.Host.Tests.csproj   # HTTPS, proxies, rate limits
dotnet test test/Nabda.SqlTests/Nabda.SqlTests.csproj               # needs LocalDB, or NABDA_TEST_SQL

# Migrations: the EF project is its own startup project (design-time factory)
dotnet ef migrations add <Name> --project src/Nabda.EntityFrameworkCore --startup-project src/Nabda.EntityFrameworkCore

# Apply migrations and seed the host DB and any tenant DBs. -q skips prompts and sets the exit code
dotnet run --project src/Nabda.Migrator -- -q

# API on https://localhost:44144, Swagger UI at /swagger. The DB must exist first: startup seeds it
dotnet run --project src/Nabda.Web.Host --launch-profile Nabda.Web.Host
```

The Angular client lives inside `src/Nabda.Web.Host` (run from there): `yarn install`, `yarn start` (port 4144), `yarn lint`, `yarn test`. Use Yarn 1, not npm: only `yarn.lock` is kept. After changing an API contract, start the API and run `refresh.bat` from `nswag/` to regenerate `src/shared/service-proxies/service-proxies.ts`; do not edit that file by hand.

## Architecture

Dependencies: `Web.Host → Web.Core → Application + EntityFrameworkCore → Core`. `Migrator` uses `EntityFrameworkCore` without the web layer. Each project has one `AbpModule` class whose `[DependsOn]` mirrors these references. ABP configuration goes in that module's `PreInitialize`, not in `Startup`.

- **App services are the API.** `NabdaWebCoreModule` exposes every app service in `Nabda.Application` as `/api/services/app/<Service>/<Method>`, dropping the `AppService` and `Async` suffixes. The HTTP verb comes from the method name prefix, defaulting to POST. Write controllers only for things that are not app services, such as `TokenAuthController`.
- **Cross-cutting behaviour is implicit.** Validation, unit of work/transaction, auditing, exception handling and the JSON result envelope are applied around app service methods by the framework.
- **App services are anonymous unless marked** with `[AbpAuthorize]`.
- **Permissions** need three edits: the constant in `PermissionNames`, the registration in `NabdaAuthorizationProvider`, and the text in `Nabda.Core/Localization/SourceFiles/*.xml`. Seeding grants new tenant-side permissions to the Admin role of the default tenant only. Admin roles of other existing tenants must be granted them separately.
- **Multi-tenancy** is on (`NabdaConsts.MultiTenancyEnabled`). `IMustHaveTenant`/`IMayHaveTenant` entities are filtered by the session's tenant. A tenant may have its own database, which is why `Migrator` loops over tenants. Clients pick a tenant with the `Abp-TenantId` header (a hyphen, not a dot: another name is ignored, and the login silently runs as host). No header means host.
- **Auth** is JWT from `POST /api/TokenAuth/Authenticate`. SignalR (`/signalr`) takes the encrypted token in the `enc_auth_token` query parameter instead.
- **Configuration** is `appsettings.json`, then `appsettings.{Environment}.json`, environment variables, and user secrets (Development only). The connection string is in `appsettings.Development.json` of both `Web.Host` and `Migrator`, so keep the two in step.
- **Required secrets** are never in source: `Encryption:PassPhrase` and `Authentication:JwtBearer:SecurityKey` (32 characters or more), plus `App:InitialAdminPassword` while an admin user has to be created. The app refuses to start without them. README has the setup steps.

## Tests

`Nabda.Tests` runs app services through the real ABP modules against EF Core InMemory with seeded data, so no SQL Server is needed. Derive from `NabdaTestBase`, get services with `Resolve<T>()`, and check data with `UsingDbContextAsync`. Tests start logged in as the default tenant's admin; switch with `LoginAsHostAdmin()` or `LoginAsTenant(...)`. InMemory does not catch SQL translation or relational constraint errors: test locks, indexes and SQL in `Nabda.SqlTests`, which creates and drops its own database.

## Known traps

- `Nabda.Web.Core` and `Nabda.Web.Host` are pinned to `LangVersion` 7.2: no file-scoped namespaces or other newer C# syntax there. The other projects use the default version.
- `dotnet publish` on `Web.Host` publishes the API only. The client is built and served from its own image (`Dockerfile.client`).
- EF Core stays on 9: ABP 10.5.2 fails at startup with EF Core 10. `Directory.Build.props` lists the accepted package risks.
