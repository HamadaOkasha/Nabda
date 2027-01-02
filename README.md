# Nabda

A multi-tenant ASP.NET Core (.NET 10) API with an Angular 21 client. It is built on [ASP.NET Boilerplate](https://aspnetboilerplate.com/Pages/Documents) (ABP) 10.5 with Module Zero, which supplies tenants, users, roles, permissions, settings, localization and audit logs.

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

   There is nothing else to set up. `ng serve` passes `/api`, `/AbpUserConfiguration` and `/signalr` on to <https://localhost:44144> (`proxy.conf.json`), so the client calls its own address. The refresh token cookie is `Secure` and `SameSite=Strict`: called directly at another scheme, the API would never get it back. Browsers accept a `Secure` cookie on `http://localhost`, but not on another host name over plain HTTP, so open the client as `localhost`.

Seeding creates an admin user for the host and another for the `Default` tenant (`admin`), both with the password from `App:InitialAdminPassword`. Set `App:InitialAdminUserName` (`App__InitialAdminUserName`) before the first start to name the host admin something that cannot be guessed; without it the name is `admin` and a warning is logged. It does not rename an existing account. Change it after the first sign-in. The admin of a tenant created later gets the `adminPassword` sent with that request.

User secrets and `appsettings.Development.json` are read only in the `Development` environment. In other environments, set these environment variables:

- `ConnectionStrings__Default`
- `Encryption__PassPhrase`
- `Authentication__JwtBearer__SecurityKey`
- `App__InitialAdminPassword` (only while admin users have to be created)

Set `DataProtection__KeysPath` too, to a folder that survives a restart and that all servers share. It holds the keys of the booking cookies: without it, a restart makes patients start an unconfirmed booking again. Only the account that runs the API may read it.

When deploying, turn on read committed snapshot for the database once (`ALTER DATABASE [<name>] SET READ_COMMITTED_SNAPSHOT ON WITH ROLLBACK IMMEDIATE;`), so that reading does not wait for writing. The SQL tests run with it. Booking does not depend on it.

`dotnet run` uses the launch profile, which sets `Development`. Outside `Development`, run the published Migrator, or use `dotnet run --no-launch-profile` with `ASPNETCORE_ENVIRONMENT` set.

Run the tests, which use an in-memory database:

```bash
dotnet test test/Nabda.Tests/Nabda.Tests.csproj
```

`test/Nabda.Tests/Architecture` guards rules over the whole code. It fails when a service or controller does not declare who may call it, when an entity has no data type (`IClinicData`, `IHasOwnerDoctor` or `[PlatformData]`), or when code bypasses data isolation or reads the system clock outside the allowlist in `SourceCode_Tests`.

Tests that need real locks, indexes or SQL are in `test/Nabda.SqlTests`. They create a temporary `NabdaTests_*` database on LocalDB and drop it afterwards. To use another server, set `NABDA_TEST_SQL` to a connection string without a database.

```bash
dotnet test test/Nabda.SqlTests/Nabda.SqlTests.csproj
```

Tests that start the whole API are in `test/Nabda.Api.Tests`, with the same database rules. They have their own project, and so their own process, because ABP keeps static state and the API reads its settings from environment variables.

```bash
dotnet test test/Nabda.Api.Tests/Nabda.Api.Tests.csproj
```

## CI

`.github/workflows/ci.yml` runs on every pull request and on pushes to `main` and to `phase-*` branches.

| Check | Fails when |
| --- | --- |
| `Backend build and tests` | The solution does not build, or `Nabda.Tests` or `Nabda.Web.Host.Tests` fail |
| `SQL Server tests` | `Nabda.SqlTests` or `Nabda.Api.Tests` fail against SQL Server 2022 |
| `Client lint and build` | The lock file is out of date, lint reports an error, or the production build fails |
| `Dependency audit` | A NuGet package (also transitive) or a runtime client package has a high or critical advisory. Accepted NuGet risks are listed in `Directory.Build.props` |
| `Docker images` | The compose file is invalid, or an image does not build. Nothing is pushed |

A failing check blocks a merge only after this is set up in GitHub. Do it after the workflow has run once, so that the check names can be selected.

1. In **Settings > Rules > Rulesets**, add a branch ruleset for `main` and set it to **Active**, with an empty bypass list.
2. Turn on **Require a pull request before merging**.
3. Turn on **Require status checks to pass**, add the five checks above, and turn on **Require branches to be up to date before merging**.
4. Turn on **Block force pushes** and **Restrict deletions**.

This works while the repository is public. On a free plan, GitHub does not enforce rulesets on private repositories.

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
| `RateLimiting:PasswordReset` | 10 per 60 s | Requests to `/api/PasswordReset` per client IP. |
| `RateLimiting:ChangePassword` | 10 per 60 s | Requests to `/api/services/app/Profile/ChangePassword` and `/api/services/app/User/ResetPassword` per client IP. |
| `RateLimiting:DoctorRegistration` | 20 per 60 s | Requests to `/api/services/app/DoctorRegistration` (anonymous) per client IP. Sending a code also has the OTP limits, and needs a CAPTCHA verifier: outside Development it is refused until a provider is added. |

For the IP limits, an IPv6 client is its /64 prefix. Behind a proxy that terminates TLS, set `App:KnownProxies`. Without it, requests are redirected in a loop, and all callers share the proxy's IP limit.

Each `RateLimiting` group has a `PermitLimit` and a `WindowSeconds`. A request over a limit gets status 429 with a `Retry-After` header. To add a group, add it in `RateLimitingConfigurer` and in the settings. Limits are counted in memory, so each instance of the API counts its own.

## Public site

The pages patients and search engines see are ASP.NET Core Razor Pages in `src/Nabda.Web.Host/Pages`, served by the API's own process, without Node.js. Arabic is under `/ar` and English under `/en`; `/` redirects to `/ar`.

`PublicSiteConfigurer` gives public requests a pipeline of their own, so that its headers, caching, limits and error pages do not reach the portal or the API, and no login is read there. A request is public when its path starts with `/ar`, `/en` or `/public`, is `/robots.txt`, or has no file extension and belongs to nothing else. An unknown public address is therefore a real 404, not the Angular client. **A new top-level path of the portal or the API (a client route, a mapped endpoint) must be added to `OtherPaths` there**; controllers are found by themselves. The client answers at `/app` and `/account`. Its `/` sends everyone on to the public site, at `publicSiteUrl` in `src/assets/appconfig*.json`; doctors and receptionists start at `/account/login`, which every public page links to. These links end in `?lang=`, and `page-direction.js` opens the portal in that language.

**Adding a page.** Put it under `Pages/`, without a language in its `@page` route: it is served under both languages. Derive its model from `PublicPageModel`, which gives the layout its title, description, canonical link and links between the languages. A page gets its data from application services and holds no business rules. Its texts go in both XML files in `Nabda.Core/Localization/SourceFiles`. The language comes from the address only, never from a cookie or the browser.

**Forms.** `FormTagHelpers` turns off the browser's own messages, which are not in the language of the page, and puts the cursor in the first wrong field. So the page model must check every required field and give each a text in `FieldErrors`, and the field needs `aria-invalid`.

**Patient accounts** (`Pages/Account`) use an encrypted cookie of their own, `nabda_account`, that only these pages read. It is checked against the user on every request, so a new password or a stopped account ends it at once. It opens nothing in the API.

**Design.** Phones first, with logical CSS properties in `wwwroot/public/site.css`. Touch targets are at least 44px high, form text at least 16px, and nothing depends on hover. The look follows the portal's (`src/shared/design.less`). The font, IBM Plex Sans Arabic, is served from `wwwroot/public/fonts`. The `Content-Security-Policy` allows no script at all and fonts from the site only, so there are no scripts, inline styles or external fonts.

**Indexing.** Only the `Production` environment may be indexed. In every other one, public responses have `X-Robots-Tag: noindex` and `robots.txt` disallows everything. `ASPNETCORE_ENVIRONMENT` is `Production` when it is not set, so set it on every test server.

| Setting | Default | Meaning |
| --- | --- | --- |
| `App:ServerRootAddress` | `https://localhost:44144/` | Where visitors reach the site. Canonical links are built from it, so set it on every server. In `Production` the API does not start while this, `App:ClientRootAddress` or `App:CorsOrigins` is missing, or one of them, `App:PortalOrigins` or `App:PatientOrigins` is on `localhost`. |
| `App:Contact:Phone`, `WhatsApp`, `Email` | empty | How visitors reach Nabda, on the contact page. Phone numbers with the country code. What is empty is not shown. The phone and WhatsApp that staff write under Platform settings > Contact links come first there. The footer shows only what staff wrote. |
| `RateLimiting:PatientAccounts` | 30 per 300 s | Forms sent on the patient account pages per client IP. |
| `RateLimiting:PageReports` | 20 per hour | Reports of a doctor's page per client IP. Phones on one mobile network can share an address. |
| `RateLimiting:Pages` | 120 per 60 s | Public page requests per client IP, counted apart from the API's limits. Files are not counted. |

## Working without internet

The reception and the doctor can go on with today's queue while the internet is down. The doctor approves the browser under **Offline > Offline devices**, each user sets a PIN there, and `/offline` opens the work.

- **The page itself** comes from Angular's service worker (`ngsw-config.json`, started by `src/offline-worker.js`), which is in production builds only: `yarn start` has none. It keeps the files of the portal and never an answer of the API. The web server must send `offline-worker.js`, `ngsw-worker.js`, `ngsw.json` and `index.html` with `Cache-Control: no-cache`, as `fast-nginx-default.conf` does, or browsers stay on an old version.
- **In the browser** (`src/shared/offline`), IndexedDB holds a package for each user, encrypted with a key that the PIN opens. `OfflineKeeper` replaces it every few minutes and after each change while the user works online. What is done offline is added to a list (`OfflineWork`) and never changes the package: the screen shows the package with the list played on top (`buildView`).
- **Sending.** `OfflineSyncAppService.PushOperations` takes the list in order and does each thing through the same managers as online, at the time it was done. A `SyncOperations` row is written in the same transaction, so a list that is sent twice counts once. What a rule refuses becomes a `SyncConflicts` row, and what depends on it waits too.
- **Adding something to do offline** needs an `OfflineOperationType`, its permission, limits and execution in `OfflineOperations`, its effect in `offline-view.ts`, a text `OfflineOperationType_*` in both languages, and a test in `Offline_Tests`.
- **To try it,** build the client for production, serve it over `https` or on `localhost`, then stop the server. The network switch of the browser's tools works too.

## Outbox

To do something outside the database after a change, such as sending a message, call `IOutbox.EnqueueAsync(eventType, payload)` in the same transaction as the change, and implement `IOutboxHandler` for that event type. The payload holds IDs only. A handler can get the same message twice, so it must use the message ID to avoid repeating its effect.

The API processes the outbox in the background. Set `App:OutboxWorkerEnabled` to `false` to turn that off. Failed messages are retried with doubling delays, controlled by the `App.Outbox.*` settings in `AppSettingProvider`. After the last attempt, `FailedAt` is set and `IOutboxAlert` writes an error log.

## Private files

Uploaded documents, images and receipts are stored on the API server's disk, and their details in the `StoredFiles` table. **Back up the folder together with the database**: each is useless without the other. All instances of the API need the same folder. [docs/Operations.md](docs/Operations.md) has the scripts for this, and the rest of running Nabda in production.

Files are encrypted on the disk (`FileCipher`) with a key made from `Encryption:PassPhrase`. **Do not change or lose the pass phrase once there are files**: they cannot be opened without it, from a backup either.

| Setting | Default | Meaning |
| --- | --- | --- |
| `FileStorage:RootPath` | In `Development`, `Nabda/Files` in the user's local application data. Otherwise none | Full path of the folder. The API does not start without it outside `Development`, or if it is inside the content folder or web root. |
| `App.Files.MaxSizeBytes` (application setting, in the database) | 5242880 (5 MB) | The largest accepted file. |

Only JPG, PNG and PDF are accepted (profile images: JPG or PNG), recognized by their content. There is no general upload endpoint: services call `StoredFileManager.SaveAsync`. Signed-in users download with `GET /api/files/{id}`, which is allowed only by the `IFileAccessPolicy` of the file's category, and is recorded in `SensitiveAccessLogs`. A category without a policy is closed; none has one yet.

## Docker

The API and the client are separate images. `docker/ng/docker-compose.yml` builds both from source and serves the client on http://localhost:4144 and the API on http://localhost:44144. It runs over plain HTTP, for local use only.

Set these variables, then run `docker compose up -d --build` in `docker/ng`. The database must already be migrated, and reachable from the container.

| Variable | Value |
| --- | --- |
| `NABDA_DB_CONNECTION` | SQL Server connection string |
| `NABDA_JWT_KEY` | Signing key, at least 32 characters |
| `NABDA_ENCRYPTION_PASSPHRASE` | Pass phrase for encrypted settings and uploaded files. Never change it once there is data |
| `NABDA_INITIAL_ADMIN_PASSWORD` | Password of the admin users that seeding creates |

The API listens on port 8080 in its container and runs without root rights. Uploaded files are kept in the `host-files` volume, at `FileStorage__RootPath`. The client reads the addresses in `docker/ng/appconfig.json`.

## Notifications

`NotificationManager` sends WhatsApp messages, SMS and email, and keeps one `NotificationLogs` row per message and channel with the masked recipient, the provider, the cost and the clinic. For a message caused by a change, derive a handler from `NotificationOutboxHandler`: it fills the `NotificationTemplates` row of its event type, channel and language (`{Name}` placeholders), and sends once per outbox message. OTP codes are sent directly, after the transaction has committed.

For a message to a phone, use `SendToPhoneAsync`, or give the handler's `Notification` the `WhatsApp` channel. It sends by WhatsApp, and by SMS if WhatsApp refuses, times out or is `Disabled`. WhatsApp takes an approved template, not free text: the message carries `MessageTemplate` (the event type, the language and the values in text order), and the sender maps the name to the approved one. The SMS text comes from the `Sms` template. If SMS is `Disabled`, the outbox retries WhatsApp. Once an SMS has been started for an outbox message, it is not sent by WhatsApp again.

The API checks these settings at startup. Set them with environment variables such as `Notifications__Email__Smtp__Password`, or user secrets in `Development`; never put a password in `appsettings.json`.

| Setting | Meaning |
| --- | --- |
| `Notifications:WhatsApp:Provider` | `Disabled` or `Fake`. No real WhatsApp provider has been chosen yet. |
| `Notifications:Sms:Provider` | `Disabled` or `Fake`. No real SMS provider has been chosen yet. |
| `Notifications:Email:Provider` | `Smtp`, `Disabled` or `Fake`. |
| `Notifications:Email:Smtp:Host`, `Port` | The SMTP server. The port is 587 unless set. |
| `Notifications:Email:Smtp:UserName`, `Password` | Leave empty for a server without sign-in. |
| `Notifications:Email:Smtp:FromAddress`, `FromName` | The sender. |
| `Notifications:Email:Smtp:EnableSsl` | `true` unless set. STARTTLS; implicit TLS (port 465) is not supported. `false` is allowed only in `Development`. |

`Fake` sends nothing, and is used when no provider is set in `Development`. Outside `Development` it is refused, and a missing or unknown value stops startup.

`Disabled` lets the API start without a provider: it logs a warning at startup, and every send of that channel fails. **With WhatsApp and SMS both disabled, no code can be sent, so nothing that needs an OTP code works**, until a real provider has been added. It is never the default.

### In the portal and the patient's account

`UserNotices` keeps what the bell of the portal and the notifications page of a patient's account show. To tell the staff something, add a kind to `Notices` with the permissions that its readers need and its text as `Notice_<kind>`, and enqueue a `StaffNotice` in the same transaction as the change. Messages to patients and doctors are shown there too, without more code. A notice holds no names or phone numbers of patients. Notices are deleted after 90 days.

To add a provider, implement `INotificationSender` in a class in `Nabda.Core`: return its `Channel`, a `Provider` name and, from `SendAsync`, the provider's message ID and cost. Read its settings in `NotificationSettings.Read` and check them in `EnsureConfigured`, then put the name in the configuration. It is registered automatically.

## One-time codes

`OtpManager` sends six-digit codes by WhatsApp, with SMS as the backup, and checks them. It does not look at accounts and has no endpoint of its own.

1. `RequestAsync(phone, purpose)` gives a reference. Call it outside a transaction: on an app service use `[UnitOfWork(IsDisabled = true)]`.
2. `VerifyAsync(reference, phone, purpose, code)` gives a proof, or null.
3. `ConsumeAsync(proof, purpose)`, inside the transaction of the next step, gives the verified phone, or null. A rollback leaves the proof usable.

If WhatsApp refuses or does not answer in 5 seconds, the same code is sent by SMS. When a WhatsApp message was accepted but did not arrive, `SendBySmsAsync(reference, phone, purpose)` sends it by SMS after the resend wait, if it has attempts left and at least 60 seconds to live. There is at most one SMS backup per code, and the expiry is not extended. Only a hash of the code is stored, so the code is derived from a random seed with a key from the encryption pass phrase. The hourly limit of a phone and the address limits count codes. The resend wait, the daily limit of a phone, the platform limits and the half-used alert count messages, so backups too.

`POST /api/PasswordReset/SendCodeBySms` does this for a forgotten password. Every refusal has the same answer. `RequestCode` returns `channel` and `canSendBySms`.

Put `[DisableAuditing]` on every service that takes a code or a proof. The limits are the `App.Otp.*` settings in `AppSettingProvider`. `IOtpAlert` writes to the log when half of the platform's hourly limit is used, or when few codes are verified.

In `Development`, the `Fake` provider sends nothing, and `GET /dev/inbox` shows its last messages with their codes. The endpoint does not exist in other environments.

## Solution structure

| Project | Role | Contains |
| --- | --- | --- |
| `Nabda.Core` | **Models** | Entities, domain services, permissions, settings, localization texts |
| `Nabda.Application` | **Services** | Application services and DTOs |
| `Nabda.Web.Core` | **API** | Shared web code: controllers, token authentication, API generation |
| `Nabda.Web.Host` | **Front end** | The Angular client in `src/`, the public site in `Pages/`, plus API startup and configuration |
| `Nabda.EntityFrameworkCore` | Database | `NabdaDbContext`, migrations, custom repositories, seed data |
| `Nabda.Migrator` | Tool | Console app that migrates and seeds the database |
| `Nabda.Tests` | Tests | Application services, and the guard rules in `Architecture` |
| `Nabda.Web.Host.Tests` | Tests | HTTPS, proxies and rate limits |
| `Nabda.SqlTests` | Tests | Locks, indexes and SQL, on a real SQL Server |
| `Nabda.Api.Tests` | Tests | The whole API, on a real SQL Server |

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

Sign in with `POST /api/TokenAuth/PortalLogin`: `login` is a phone number, or the user name or email of platform staff, and `password`. When the password fits several accounts, the answer lists them with a `ticket`; send it to `SelectClinic` with the chosen `accountId`. Patients use `PatientLogin`. Send the returned `accessToken` as `Authorization: Bearer <token>`. It lasts 15 minutes. The tenant comes from the token, never from the request.

The login also sets the refresh token as a cookie that scripts cannot read. `Refresh` trades it for a new one and an access token, and `Logout` ends the session. Both take `{"client":"portal"}` or `"patient"` and the `X-Nabda-Refresh` header, and are accepted only from the sites listed in `App:PortalOrigins` and `App:PatientOrigins`. In `Development` a missing list is `App:CorsOrigins`.

A forgotten password is set in three anonymous steps under `/api/PasswordReset`: `RequestCode` (`client` is `portal` or `patient`, and `phone`), `VerifyCode` (`client`, `reference`, `phone`, `code`) and `SetPassword` (`client`, `proof`, `newPassword`). A portal reset sets the password of every active doctor, receptionist and applicant account of the phone, and ends their sessions. There is no CAPTCHA provider yet, so `RequestCode` works only in Development. Platform staff are reset by another administrator.

A successful login also sets a device cookie (`nabda_dev_portal` or `nabda_dev_patient`, 180 days, `HttpOnly`). Wrong passwords from that browser are counted apart from everyone else's, so strangers cannot lock the owner out of it. The cookie gives no access; a password change makes it useless, and so do five wrong passwords sent with it. Platform staff with the users permission can end a lockout with `User/Unlock` (`userId`, and `tenantId` for a clinic account).

Responses are wrapped in an envelope with `success`, `result` and `error`. Use `[DontWrapResult]` to turn that off for a class or method.

## Adding a feature

This example adds tenant-specific products with create, read, update and delete endpoints. `Product` is only an illustration and is not part of the codebase.

**1. Entity**, in `Nabda.Core/Products/Product.cs`:

```csharp
using Abp.Domain.Entities.Auditing;
using Nabda.Data;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Products;

public class Product : FullAuditedEntity, IClinicData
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

Add the display text to `Nabda.Core/Localization/SourceFiles/Nabda.xml` and to `Nabda-ar.xml` beside it:

```xml
<text name="Products" value="Products" />
```

Add the Arabic text to `Nabda-ar.xml` too: the tests require English and Arabic for every permission.

- A clinic (tenant side) permission goes to the `Doctor` role of every clinic automatically, through `AppRoleConfig`. If receptionists may be given it, also add it to `ClinicPermissions.ForReceptionists`.
- A platform (host side) permission is granted to the host `Admin` role by seeding.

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

## Adding a screen

Every form and table follows the same rules, so that users get the same behaviour everywhere. Copy an existing one: the `roles` folder in `src/Nabda.Web.Host/src/app` is the smallest example.

**Forms**

```html
<form (validSubmit)="save()">
    <div class="form-group required">
        <label for="name">{{ 'Name' | localize }}</label>
        <input id="name" name="name" class="form-control" required maxChars="64"
            [(ngModel)]="item.name" #nameModel="ngModel" #nameEl />
        <abp-validation-summary [control]="nameModel" [controlEl]="nameEl"></abp-validation-summary>
    </div>
</form>
```

- Add `FORM_IMPORTS` from `@shared/forms/form-imports` to the component's `imports`. Reactive forms work the same way with `[formGroup]` and `formControlName`.
- `(validSubmit)` runs only when the form is valid. Otherwise it shows every error and moves to the first one, opening its tab. Do not disable the save button for an invalid form, only while saving: `<abp-modal-footer [saving]="saving">`.
- The `required` class adds the red star. `maxChars` shows a message; `maxlength` cuts the text silently, so it is not allowed.
- Put the same limits on the input DTO. The server's field errors appear under the matching field.
- For data a dialog must load first, use `injectDialogLoad()`, as `edit-role` does.
- Keep each form in its own `.html` file and run `yarn check:forms`. CI runs it too.

**Tables**

- Extend `PagedListingComponentBase` and write `fetch()`. It handles paging, sorting, filters, the loader and failed requests.
- Put `app-table-filter` above the table. Filters of one table only go inside that element, and their keys in `filterKeys`; the `users` table does this for roles.
- Filters are kept in the page address, so patient data must never be one of them.
- Give each `td` a `role="cell"` and a `data-label`, and the actions `td` the class `row-actions`. Phones show rows as cards with these labels.
- On the paged input DTO, limit `Keyword`, list the `[AllowedSorting]` fields and cap `MaxResultCount` at `NabdaConsts.MaxPageSize`. Tests fail otherwise.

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
- **Services without the attribute are open to anonymous callers.** Mark those with `[AbpAllowAnonymous]`, or a guard test fails.
- In code, use `PermissionChecker.IsGrantedAsync`. A permission set directly on a user overrides their roles.

### [Multi-tenancy](https://aspnetboilerplate.com/Pages/Documents/Multi-Tenancy) and [data filters](https://aspnetboilerplate.com/Pages/Documents/Data-Filters)

- Every Nabda entity has one data type ([Database Design](docs/Database_Design.md), section 1): `IClinicData` for one clinic's data, `IHasOwnerDoctor` for data a doctor can create before a tenant exists, or `[PlatformData]`, which no filter protects. Do not use `IMustHaveTenant` directly.
- Saving an `IClinicData` or `IHasOwnerDoctor` row of another tenant or doctor throws. Changes are saved when the unit of work completes, so call `SaveChangesAsync` inside a `SetTenantId` block. ABP does not fill the `TenantId` of `IHasOwnerDoctor` rows: set it yourself.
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

- Texts are in `Nabda.Core/Localization/SourceFiles`: Arabic (the default) in `Nabda-ar.xml`, English in `Nabda.xml`. Read them with `L("Key")`. A test fails when a key is missing in either file, or when the code uses a key that does not exist.
- The client is right-to-left in Arabic. Use logical CSS properties. After updating AdminLTE, run `yarn rtl:css` in `Nabda.Web.Host` and commit the result.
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

- Do not use `INotificationPublisher`. What is shown in the portal and in the account of a patient goes through `UserNotices`, which uses the same tables but writes each message only once. Connected clients hear of it through the `/signalr` hub.

### More documentation

- [Full documentation index](https://aspnetboilerplate.com/Pages/Documents)
- [ASP.NET Core integration](https://aspnetboilerplate.com/Pages/Documents/AspNet-Core)
- [Module Zero overview](https://aspnetboilerplate.com/Pages/Documents/Zero/Overall)
- [Angular startup template](https://aspnetboilerplate.com/Pages/Documents/Zero/Startup-Template-Angular), the template this project came from

## Known issues

- `Nabda.Web.Core` and `Nabda.Web.Host` are limited to C# 7.2 by `LangVersion`.

## Screenshots

![Dashboard](_screenshots/ui-home.png)
![User creation](_screenshots/ui-user-create-modal.png)
![Login](_screenshots/ui-login.png)

## License

[MIT](LICENSE)
