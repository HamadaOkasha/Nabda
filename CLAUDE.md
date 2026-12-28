# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

Nabda is a multi-tenant ASP.NET Core (net10.0) API with an Angular 21 client, built on **ASP.NET Boilerplate** (`Abp.*` 10.5.2 with Module Zero). This is not ABP.IO: `Volo.Abp.*` packages, docs and samples do not apply. Doctors are the tenants. The features of the trial release (section 9 of the development plan) exist: registration and review, clinic setup, booking, reception, reminders and the monthly report.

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
dotnet test test/Nabda.Api.Tests/Nabda.Api.Tests.csproj             # whole API, same database rules

# Migrations: the EF project is its own startup project (design-time factory)
dotnet ef migrations add <Name> --project src/Nabda.EntityFrameworkCore --startup-project src/Nabda.EntityFrameworkCore

# Apply migrations and seed the database. -q skips prompts and sets the exit code
dotnet run --project src/Nabda.Migrator -- -q

# API on https://localhost:44144, Swagger UI at /swagger. The DB must exist first: startup seeds it
dotnet run --project src/Nabda.Web.Host --launch-profile Nabda.Web.Host
```

The Angular client lives inside `src/Nabda.Web.Host` (run from there): `yarn install`, `yarn start` (port 4144), `yarn lint`, `yarn test`. Use Yarn 1, not npm: only `yarn.lock` is kept. After changing an API contract, start the API and run `refresh.bat` from `nswag/` to regenerate `src/shared/service-proxies/service-proxies.ts`; do not edit that file by hand.

## Architecture

Dependencies: `Web.Host → Web.Core → Application + EntityFrameworkCore → Core`. `Migrator` uses `EntityFrameworkCore` without the web layer. Each project has one `AbpModule` class whose `[DependsOn]` mirrors these references. ABP configuration goes in that module's `PreInitialize`, not in `Startup`.

- **App services are the API.** `NabdaWebCoreModule` exposes every app service in `Nabda.Application` as `/api/services/app/<Service>/<Method>`, dropping the `AppService` and `Async` suffixes. The HTTP verb comes from the method name prefix, defaulting to POST. Write controllers only for things that are not app services, such as `TokenAuthController`.
- **Cross-cutting behaviour is implicit.** Validation, unit of work/transaction, auditing, exception handling and the JSON result envelope are applied around app service methods by the framework.
- **App services are anonymous unless marked** with `[AbpAuthorize]`. Every service must say who may call it: a guard test in `test/Nabda.Tests/Architecture` fails otherwise.
- **Data types.** Every entity is `IClinicData`, `IHasOwnerDoctor` or `[PlatformData]`. Filters and a write guard isolate the first two. Turning a filter off, raw SQL, bulk updates and switching tenant are allowed only in the places listed in `SourceCode_Tests`, each with a reason.
- **Permissions** need three edits: the constant in `PermissionNames`, the registration in `NabdaAuthorizationProvider`, and the text in `Nabda.Core/Localization/SourceFiles/*.xml`. The static `Doctor` role gets every tenant-side permission from the provider, with no seeding. `Receptionist` starts with none, and each receptionist is granted their own.
- **Multi-tenancy** is on (`NabdaConsts.MultiTenancyEnabled`). `IMustHaveTenant`/`IMayHaveTenant` entities are filtered by the session's tenant. All tenants share one database. The tenant comes from the signed token, never from a request header (only the old `Authenticate` still reads one).
- **Auth** is under `/api/TokenAuth`: `PortalLogin`, `SelectClinic` and `PatientLogin` return a short-lived JWT and set a refresh cookie for `Refresh` and `Logout`. The template's `Authenticate` answers 404 unless `App:LegacyLoginEnabled` is on, and will be removed. SignalR (`/signalr`) takes the encrypted token in the `enc_auth_token` query parameter instead.
- **Configuration** is `appsettings.json`, then `appsettings.{Environment}.json`, environment variables, and user secrets (Development only). The connection string is in `appsettings.Development.json` of both `Web.Host` and `Migrator`, so keep the two in step.
- **Texts** need a key in both `Nabda-ar.xml` (the default language) and `Nabda.xml`. Texts that users see say "doctor", never "tenant"; code keeps `Tenant`.
- **Time** is stored in UTC. Clinic days and hours are in Egypt time, so convert them instead of using the UTC date.
- **Portal screens** (`src/app`) are standalone, zoneless components with signals. Pages extend `LoadedPage` or `PagedPage` (`shared/`), dialogs extend `SetupDialog`. Forms import `FORM_IMPORTS`, and `yarn check:forms` checks their rules. Routes and menu items carry the same permission as the service; `forApplicant` opens a page to a doctor whose clinic is not open yet. Names and phone numbers of patients never go into the address.
- **Offline mode** (`/offline`, `src/shared/offline`, `Offline/` in Core and Application): a change to the queue, bookings, payments or visit notes must also hold for work that is sent later. See "Working without internet" in README. The service worker is in production builds only.
- **Where code goes:** models in `Nabda.Core`, services in `Nabda.Application`, API code in `Nabda.Web.Core`, the front end (Angular portal and public Razor Pages) in `Nabda.Web.Host`. Do not add projects for these.
- **Required secrets** are never in source: `Encryption:PassPhrase` and `Authentication:JwtBearer:SecurityKey` (32 characters or more), plus `App:InitialAdminPassword` while an admin user has to be created. The app refuses to start without them. README has the setup steps.

## Tests

`Nabda.Tests` runs app services through the real ABP modules against EF Core InMemory with seeded data, so no SQL Server is needed. Derive from `NabdaTestBase`, get services with `Resolve<T>()`, and check data with `UsingDbContextAsync`. Tests start logged in as the default tenant's admin; switch with `LoginAsHostAdmin()` or `LoginAsTenant(...)`. InMemory does not catch SQL translation or relational constraint errors: test locks, indexes and SQL in `Nabda.SqlTests`, which creates and drops its own database.

## Git

CI runs on pull requests and on pushes to `main` and `phase-*` branches. Merge into `main` only when all five checks are green.

## Known traps

- `Nabda.Web.Core` and `Nabda.Web.Host` are pinned to `LangVersion` 7.2: no file-scoped namespaces or other newer C# syntax there. The other projects use the default version.
- `dotnet publish` on `Web.Host` publishes the API only. The client is built and served from its own image (`Dockerfile.client`).
- EF Core stays on 9: ABP 10.5.2 fails at startup with EF Core 10. `Directory.Build.props` lists the accepted package risks.
- Keep `UseAbpQueryCompiler` on. Without it, every clinic query scans the appointments of all clinics. `test/load` measures it.
- Services for daily clinic work (appointments, payments, queue) check `DoctorAccess.CheckForWorkAsync`, which also refuses a suspended clinic. A permission check alone does not.
