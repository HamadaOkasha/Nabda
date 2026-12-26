# Nabda

A multi-tenant ASP.NET Core (.NET 10) API with an Angular 19 client. It is built on [ASP.NET Boilerplate](https://aspnetboilerplate.com/Pages/Documents) (ABP) 10.5 with Module Zero, which supplies tenants, users, roles, permissions, settings, localization and audit logs.

> **Framework status.** ASP.NET Boilerplate has [left active development](https://aspnetboilerplate.com/EndOfSupport). The open-source framework received bug fixes and critical updates until May 12, 2026. Its authors recommend ABP.IO for new projects, and suggest that projects with a long roadmap consider migrating. ABP.IO is a different framework, so its docs and `Volo.Abp.*` packages do not apply here.

## Getting started

You need the .NET 10 SDK, SQL Server, the EF Core tools (`dotnet tool install --global dotnet-ef`), and Node.js with Yarn 1 (`npm install --global yarn`) for the client. Use Yarn rather than `npm install`: the client's package versions are pinned in `yarn.lock`.

1. Check `ConnectionStrings:Default` in both `src/Nabda.Web.Host/appsettings.Development.json` and `src/Nabda.Migrator/appsettings.Development.json`. The default is database `NabdaDb` on `localhost` with Windows authentication.
2. Set the two secrets, which are not stored in the repository. Use a different random value of at least 32 characters for each. In PowerShell, this generates 32 random bytes as base64:

   ```powershell
   $bytes = New-Object byte[] 32
   [System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
   [Convert]::ToBase64String($bytes)
   ```

   Run it once per secret, and store the results as [user secrets](https://learn.microsoft.com/aspnet/core/security/app-secrets):

   ```bash
   dotnet user-secrets set "Authentication:JwtBearer:SecurityKey" "<value>" --project src/Nabda.Core
   dotnet user-secrets set "Encryption:PassPhrase" "<value>" --project src/Nabda.Core
   ```

   The API and the Migrator share these. They do not start without them. Data encrypted with one pass phrase cannot be read with another, so keep it with the database.
3. Set the password of the `admin` users that seeding creates (8 to 32 characters). It is needed only while there are admin users to create, so an already seeded database starts without it:

   ```bash
   dotnet user-secrets set "App:InitialAdminPassword" "<password>" --project src/Nabda.Core
   ```
4. Create and seed the database, then start the API:

   ```bash
   dotnet run --project src/Nabda.Migrator
   dotnet run --project src/Nabda.Web.Host --launch-profile Nabda.Web.Host
   ```

   Swagger UI is at <https://localhost:44144/swagger>. It is served only when `Swagger:Enabled` is `true`, as it is in `appsettings.Development.json`.
5. Start the client at <http://localhost:4144>:

   ```bash
   cd src/Nabda.Web.Host
   yarn install --frozen-lockfile
   npm start
   ```

Seeding creates an `admin` user for the host and another for the `Default` tenant, both with the password from `App:InitialAdminPassword`. Change it after the first sign-in. The admin of a tenant created later gets the `adminPassword` sent with that request.

User secrets and `appsettings.Development.json` are read only in the `Development` environment. In other environments, set these environment variables:

- `ConnectionStrings__Default`
- `Encryption__PassPhrase`
- `Authentication__JwtBearer__SecurityKey`
- `App__InitialAdminPassword` (only while admin users have to be created)

`dotnet run` uses the launch profile, which sets `Development`. Outside `Development`, run the published Migrator, or use `dotnet run --no-launch-profile` with `ASPNETCORE_ENVIRONMENT` set.

Run the tests, which use an in-memory database:

```bash
dotnet test test/Nabda.Tests/Nabda.Tests.csproj
```

Tests that need real locks, indexes or SQL are in `test/Nabda.SqlTests`. They create a temporary `NabdaTests_*` database on LocalDB and drop it afterwards. To use another server, set `NABDA_TEST_SQL` to a connection string without a database.

```bash
dotnet test test/Nabda.SqlTests/Nabda.SqlTests.csproj
```

## Health checks, HTTPS and rate limits

`GET /health/live` answers when the process runs, and `GET /health/ready` when the host database can be reached too. Both are anonymous, return only `Healthy` or `Unhealthy` (status 503), work over plain HTTP and are not rate limited.

These settings are in `src/Nabda.Web.Host/appsettings.json`. Override them with environment variables such as `App__KnownProxies`.

| Setting | Default | Meaning |
| --- | --- | --- |
| `App:HttpsRedirection` | `true` | Redirect HTTP to HTTPS and send HSTS. Never applies in `Development`. |
| `App:HttpsPort` | `443` | The port redirected requests are sent to. |
| `App:KnownProxies` | empty | Comma separated IP addresses of reverse proxies. Their `X-Forwarded-For` and `X-Forwarded-Proto` headers are trusted; all others are ignored. |
| `RateLimiting:Global` | 300 per 60 s | Requests per signed-in user, or per client IP for anonymous callers. |
| `RateLimiting:TokenAuth` | 10 per 60 s | Requests to `/api/TokenAuth` per client IP. |
| `RateLimiting:ChangePassword` | 10 per 60 s | Requests to `/api/services/app/Profile/ChangePassword` per client IP. |

## Outbox

To do something outside the database after a change, such as sending a message, call `IOutbox.EnqueueAsync(eventType, payload)` in the same transaction as the change, and implement `IOutboxHandler` for that event type. The payload holds IDs only. A handler can get the same message twice, so it must use the message ID to avoid repeating its effect.

The API processes the outbox in the background. Set `App:OutboxWorkerEnabled` to `false` to turn that off. Failed messages are retried with doubling delays, controlled by the `App.Outbox.*` settings in `AppSettingProvider`. After the last attempt, `FailedAt` is set and `IOutboxAlert` writes an error log.

For the IP limits, an IPv6 client is its /64 prefix. Behind a proxy that terminates TLS, set `App:KnownProxies`. Without it, requests are redirected in a loop, and all callers share the proxy's IP limit.

Each `RateLimiting` group has a `PermitLimit` and a `WindowSeconds`. A request over a limit gets status 429 with a `Retry-After` header. To add a group, add it in `RateLimitingConfigurer` and in the settings. Limits are counted in memory, so each instance of the API counts its own.

## Notifications

`NotificationManager` sends SMS and email, and keeps one `NotificationLogs` row per message with the masked recipient, the provider and the cost. For a message caused by a change, derive a handler from `NotificationOutboxHandler`: it fills the `NotificationTemplates` row of its event type, channel and language (`{Name}` placeholders), and sends once per outbox message. OTP codes are sent with `SendAsync` directly, after the transaction has committed.

The API checks these settings at startup. Set them with environment variables such as `Notifications__Email__Smtp__Password`, or user secrets in `Development`; never put a password in `appsettings.json`.

| Setting | Meaning |
| --- | --- |
| `Notifications:Sms:Provider` | `Disabled` or `Fake`. No real SMS provider has been chosen yet. |
| `Notifications:Email:Provider` | `Smtp`, `Disabled` or `Fake`. |
| `Notifications:Email:Smtp:Host`, `Port` | The SMTP server. The port is 587 unless set. |
| `Notifications:Email:Smtp:UserName`, `Password` | Leave empty for a server without sign-in. |
| `Notifications:Email:Smtp:FromAddress`, `FromName` | The sender. |
| `Notifications:Email:Smtp:EnableSsl` | `true` unless set. STARTTLS; implicit TLS (port 465) is not supported. `false` is allowed only in `Development`. |

`Fake` sends nothing, and is used when no provider is set in `Development`. Outside `Development` it is refused, and a missing or unknown value stops startup.

`Disabled` lets the API start without a provider: it logs a warning at startup, and every send of that channel fails. **No SMS can be sent, so nothing that needs an OTP code works**, until a real SMS provider has been added. It is never the default.

To add a provider, implement `INotificationSender` in a class in `Nabda.Core`: return its `Channel`, a `Provider` name and, from `SendAsync`, the provider's message ID and cost. Read its settings in `NotificationSettings.Read` and check them in `EnsureConfigured`, then put the name in the configuration. It is registered automatically.

## One-time codes

`OtpManager` sends six-digit codes by SMS and checks them. It does not look at accounts and has no endpoint of its own.

1. `RequestAsync(phone, purpose)` gives a reference. Call it outside a transaction: on an app service use `[UnitOfWork(IsDisabled = true)]`.
2. `VerifyAsync(reference, phone, purpose, code)` gives a proof, or null.
3. `ConsumeAsync(proof, purpose)`, inside the transaction of the next step, gives the verified phone, or null. A rollback leaves the proof usable.

Put `[DisableAuditing]` on every service that takes a code or a proof. The limits are the `App.Otp.*` settings in `AppSettingProvider`. `IOtpAlert` writes to the log when half of the platform's hourly limit is used, or when few codes are verified.

In `Development`, the `Fake` provider sends nothing, and `GET /dev/inbox` shows its last messages with their codes. The endpoint does not exist in other environments.

## Solution structure

| Project | Role | Contains |
| --- | --- | --- |
| `Nabda.Core` | **Models** | Entities, domain services, permissions, settings, localization texts |
| `Nabda.Application` | **Services** | Application services and DTOs |
| `Nabda.Web.Core` | **API** | Shared web code: controllers, token authentication, API generation |
| `Nabda.Web.Host` | **Front end** | The Angular client in `src/`, plus API startup and configuration |
| `Nabda.EntityFrameworkCore` | Database | `NabdaDbContext`, migrations, custom repositories, seed data |
| `Nabda.Migrator` | Tool | Console app that migrates the host database and all tenant databases |
| `Nabda.Tests` | Tests | Integration tests for application services |

Where new code goes:

- A new model goes in `Nabda.Core`, and also needs a `DbSet` and a migration in `Nabda.EntityFrameworkCore`.
- Services in `Nabda.Application` become API endpoints automatically. Add a controller in `Nabda.Web.Core` only for things that are not application services, such as `TokenAuthController`.

## Calling the API

Every application service is published at `/api/services/app/<Service>/<Method>`, without the `AppService` and `Async` suffixes. `UserAppService.GetAllAsync` becomes `GET /api/services/app/User/GetAll`.

The method name prefix sets the HTTP verb:

| Prefix | Verb |
| --- | --- |
| `Get` | GET |
| `Put`, `Update` | PUT |
| `Delete`, `Remove` | DELETE |
| `Patch` | PATCH |
| `Create`, `Insert`, `Post`, anything else | POST |

To sign in, post `userNameOrEmailAddress` and `password` to `/api/TokenAuth/Authenticate`, then send the returned `accessToken` as `Authorization: Bearer <token>`. Tokens last one day. Add an `Abp.TenantId` header to sign in to a tenant (the `Default` tenant is 1); without it, you sign in as a host user.

Responses are wrapped in an envelope with `success`, `result` and `error`. Use `[DontWrapResult]` to turn that off for a class or method.

## Adding a feature

This example adds tenant-specific products with create, read, update and delete endpoints. `Product` is only an illustration and is not part of the codebase.

**1. Entity**, in `Nabda.Core/Products/Product.cs`:

```csharp
using Abp.Domain.Entities;
using Abp.Domain.Entities.Auditing;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Products;

public class Product : FullAuditedEntity, IMustHaveTenant
{
    public const int MaxNameLength = 128;

    public int TenantId { get; set; }

    [Required]
    [StringLength(MaxNameLength)]
    public string Name { get; set; }
}
```

**2. Table**: add a `DbSet` to `NabdaDbContext` (with `using Nabda.Products;`), then create a migration.

```csharp
public DbSet<Product> Products { get; set; }
```

```bash
dotnet ef migrations add Added_Products --project src/Nabda.EntityFrameworkCore --startup-project src/Nabda.EntityFrameworkCore
dotnet run --project src/Nabda.Migrator
```

**3. Permission**: add the constant to `PermissionNames`, and register it in `NabdaAuthorizationProvider`.

```csharp
public const string Pages_Products = "Pages.Products";
```

```csharp
context.CreatePermission(PermissionNames.Pages_Products, L("Products"), multiTenancySides: MultiTenancySides.Tenant);
```

Add the display text to `Nabda.Core/Localization/SourceFiles/Nabda.xml`, and to the other language files as needed:

```xml
<text name="Products" value="Products" />
```

Seeding grants the new permission to the Admin role of the `Default` tenant. For other existing tenants, grant it on their roles page.

**4. DTOs**, in `Nabda.Application/Products/Dto/`:

```csharp
using Abp.Application.Services.Dto;
using Abp.AutoMapper;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Products.Dto;

[AutoMap(typeof(Product))]
public class ProductDto : EntityDto
{
    [Required]
    [StringLength(Product.MaxNameLength)]
    public string Name { get; set; }
}

[AutoMapTo(typeof(Product))]
public class CreateProductDto
{
    [Required]
    [StringLength(Product.MaxNameLength)]
    public string Name { get; set; }
}

public class PagedProductResultRequestDto : PagedResultRequestDto
{
    public string Keyword { get; set; }
}
```

**5. Application service**, in `Nabda.Application/Products/`:

```csharp
using Abp.Application.Services;
using Abp.Authorization;
using Abp.Domain.Repositories;
using Abp.Extensions;
using Abp.Linq.Extensions;
using Nabda.Authorization;
using Nabda.Products.Dto;
using System.Linq;

namespace Nabda.Products;

public interface IProductAppService
    : IAsyncCrudAppService<ProductDto, int, PagedProductResultRequestDto, CreateProductDto, ProductDto>
{
}

[AbpAuthorize(PermissionNames.Pages_Products)]
public class ProductAppService
    : AsyncCrudAppService<Product, ProductDto, int, PagedProductResultRequestDto, CreateProductDto, ProductDto>,
      IProductAppService
{
    public ProductAppService(IRepository<Product> repository) : base(repository)
    {
        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    protected override IQueryable<Product> CreateFilteredQuery(PagedProductResultRequestDto input)
    {
        return Repository.GetAll()
            .WhereIf(!input.Keyword.IsNullOrWhiteSpace(), x => x.Name.Contains(input.Keyword));
    }
}
```

The endpoints now exist under `/api/services/app/Product/`, with no controller or DI registration.

**6. Test**, in `Nabda.Tests/Products/`. Tests start signed in as the `Default` tenant's admin.

```csharp
using Nabda.Products;
using Nabda.Products.Dto;
using Shouldly;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Tests.Products;

public class ProductAppService_Tests : NabdaTestBase
{
    private readonly IProductAppService _productAppService;

    public ProductAppService_Tests()
    {
        _productAppService = Resolve<IProductAppService>();
    }

    [Fact]
    public async Task Should_Create_And_Filter()
    {
        await _productAppService.CreateAsync(new CreateProductDto { Name = "Stethoscope" });

        var output = await _productAppService.GetAllAsync(new PagedProductResultRequestDto { Keyword = "Steth" });

        output.TotalCount.ShouldBe(1);
    }
}
```

**7. Angular client**: with the API running, run `refresh.bat` from `src/Nabda.Web.Host/nswag` to regenerate the TypeScript service proxies.

## ABP conventions

Each heading links to the full documentation.

### [Modules](https://aspnetboilerplate.com/Pages/Documents/Module-System) and [configuration](https://aspnetboilerplate.com/Pages/Documents/Startup-Configuration)

- Each project has one `AbpModule` class and lists the modules it needs in `[DependsOn]`.
- Configure ABP in `PreInitialize`, register services in `Initialize`, and resolve services from `PostInitialize` onward.
- Replace a built-in service with `Configuration.ReplaceService<TService, TImplementation>()`.

### [Dependency injection](https://aspnetboilerplate.com/Pages/Documents/Dependency-Injection)

- Repositories, domain services, application services and controllers are registered automatically.
- For other classes, implement `ITransientDependency` or `ISingletonDependency`.
- The class name must end with the interface name: `ProductAppService` for `IProductAppService`.

### [Entities](https://aspnetboilerplate.com/Pages/Documents/Entities)

- Derive from `Entity` (`int` key) or `Entity<TKey>`.
- `CreationAuditedEntity`, `AuditedEntity` and `FullAuditedEntity` fill in who changed a row and when.
- `FullAuditedEntity` also adds soft delete: deleted rows stay in the table and are filtered out of queries.

### [Repositories](https://aspnetboilerplate.com/Pages/Documents/Repositories) and [EF Core](https://aspnetboilerplate.com/Pages/Documents/Entity-Framework-Core)

- Inject `IRepository<TEntity>` or `IRepository<TEntity, TKey>`; every entity in the `DbContext` has one.
- `Get` throws when nothing is found, while `FirstOrDefault` returns null.
- For custom queries, put the interface in `Nabda.Core` and derive the implementation from `NabdaRepositoryBase`. Keep business rules out of repositories.

### [Domain services](https://aspnetboilerplate.com/Pages/Documents/Domain-Services)

- Put rules that span entities in a class derived from `DomainService`, usually named `...Manager`.
- They work with entities, not DTOs, and are called from application services.

### [Application services](https://aspnetboilerplate.com/Pages/Documents/Application-Services) and [DTOs](https://aspnetboilerplate.com/Pages/Documents/Data-Transfer-Objects)

- Derive from `NabdaAppServiceBase`, or from `AsyncCrudAppService` for standard CRUD.
- Accept and return DTOs, never entities.
- [Map objects](https://aspnetboilerplate.com/Pages/Documents/Object-To-Object-Mapping) with `ObjectMapper`. Use `[AutoMap]` attributes for simple cases and an AutoMapper `Profile` otherwise, as in `UserMapProfile`.

### [Validation](https://aspnetboilerplate.com/Pages/Documents/Validating-Data-Transfer-Objects)

- Input DTOs are validated before the method runs, using data annotations.
- Implement `ICustomValidate` for other rules, and `IShouldNormalize` to set defaults after validation.

### [Unit of work](https://aspnetboilerplate.com/Pages/Documents/Unit-Of-Work)

- Each application service method is one transaction. It commits on success and rolls back on an exception.
- Changes to loaded entities are saved without calling `Update`.
- Call `CurrentUnitOfWork.SaveChangesAsync()` when you need a generated Id before the method ends.

### [Authorization](https://aspnetboilerplate.com/Pages/Documents/Authorization) and [permissions](https://aspnetboilerplate.com/Pages/Documents/Zero/Permission-Management)

- `[AbpAuthorize("Permission")]` requires a permission, and `[AbpAuthorize]` only a signed-in user.
- **Services without the attribute are open to anonymous callers.**
- In code, use `PermissionChecker.IsGrantedAsync`. A permission set directly on a user overrides their roles.

### [Multi-tenancy](https://aspnetboilerplate.com/Pages/Documents/Multi-Tenancy) and [data filters](https://aspnetboilerplate.com/Pages/Documents/Data-Filters)

- Use `IMustHaveTenant` for data that always belongs to a tenant, and `IMayHaveTenant` for data the host can own too. Queries are then limited to the current tenant.
- Switch tenant with `using (CurrentUnitOfWork.SetTenantId(id))`.
- Turn a filter off with `using (CurrentUnitOfWork.DisableFilter(AbpDataFilters.SoftDelete))`.
- Filters do not replace permission checks.

### [Session](https://aspnetboilerplate.com/Pages/Documents/Abp-Session)

- `AbpSession.UserId` and `AbpSession.TenantId` identify the caller, and are null when not set.
- Use the session in application services and above, not in the domain layer.

### [Exceptions](https://aspnetboilerplate.com/Pages/Documents/Handling-Exceptions)

- Throw `UserFriendlyException` for messages the user should see. Other exceptions are logged and returned as a generic error.

### [Settings](https://aspnetboilerplate.com/Pages/Documents/Setting-Management) and [features](https://aspnetboilerplate.com/Pages/Documents/Feature-Management)

- Define settings in `AppSettingProvider` and read them with `SettingManager`. A user value overrides the tenant value, which overrides the application value.
- Features switch functionality or limits per edition or tenant. None are defined yet.

### [Localization](https://aspnetboilerplate.com/Pages/Documents/Localization)

- Texts are in `Nabda.Core/Localization/SourceFiles`, with English in `Nabda.xml`. Read them with `L("Key")`.
- [Database texts](https://aspnetboilerplate.com/Pages/Documents/Zero/Language-Management) are enabled and can override the files.

### [Events](https://aspnetboilerplate.com/Pages/Documents/EventBus-Domain-Events)

- Handle events with `IEventHandler<TEvent>` plus `ITransientDependency`.
- ABP raises entity events itself: `EntityCreatingEventData<T>` runs before the commit and can cancel it by throwing, while `EntityCreatedEventData<T>` runs after.

### [Background jobs and workers](https://aspnetboilerplate.com/Pages/Documents/Background-Jobs-And-Workers)

- Derive jobs from `AsyncBackgroundJob<TArgs>` plus `ITransientDependency`, and queue them with `IBackgroundJobManager.EnqueueAsync`.
- Pass Ids rather than entities as arguments. Failed jobs are retried for up to two days.
- Use `PeriodicBackgroundWorkerBase` for recurring work.

### [Caching](https://aspnetboilerplate.com/Pages/Documents/Caching)

- Use `ICacheManager`. Entries expire after 60 minutes without use by default.
- Cache DTO-like items, not entities, and include the tenant in the key for tenant data.

### [Audit logging](https://aspnetboilerplate.com/Pages/Documents/Audit-Logging) and [logging](https://aspnetboilerplate.com/Pages/Documents/Logging)

- Application service calls are recorded with their parameters, including anonymous calls in this project.
- Put `[DisableAuditing]` on passwords and other sensitive DTO properties.
- Write logs through the `Logger` property. Output is set in the `log4net*.config` files.

### [Notifications](https://aspnetboilerplate.com/Pages/Documents/Notification-System) and [SignalR](https://aspnetboilerplate.com/Pages/Documents/SignalR-AspNetCore-Integration)

- Send notifications with `INotificationPublisher.PublishAsync`. They reach connected clients through the `/signalr` hub.

### More documentation

- [Full documentation index](https://aspnetboilerplate.com/Pages/Documents)
- [ASP.NET Core integration](https://aspnetboilerplate.com/Pages/Documents/AspNet-Core)
- [Module Zero overview](https://aspnetboilerplate.com/Pages/Documents/Zero/Overall)
- [Angular startup template](https://aspnetboilerplate.com/Pages/Documents/Zero/Startup-Template-Angular), the template this project came from

## Known issues

- `test/Nabda.Web.Tests` does not compile, because it references a `Nabda.Web.Mvc` project that is not in this repository. It is not part of `Nabda.sln`.
- The scripts in `build/`, the `docker/mvc` setup and `rename.ps1` refer to folders that do not exist here.
- `Nabda.Web.Core` and `Nabda.Web.Host` are limited to C# 7.2 by `LangVersion`.

## Screenshots

![Dashboard](_screenshots/ui-home.png)
![User creation](_screenshots/ui-user-create-modal.png)
![Login](_screenshots/ui-login.png)

## License

[MIT](LICENSE)
