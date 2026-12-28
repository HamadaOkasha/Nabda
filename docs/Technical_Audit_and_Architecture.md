# Nabda: Technical Audit and Architecture

**Date:** 26 December 2026
**Covers:** Phase 1 of the Project Master Specification v2.6 (sections 27, 30, 31 and 33)
**Status:** D1 to D8 decided. D9 is waiting for the legal adviser
**Next documents:** [Database_Design.md](Database_Design.md) and [Development_Plan.md](Development_Plan.md)

This document records what is in the repository today, what must change before feature work starts, and the proposed architecture. Section numbers written as "spec 5.4" refer to the Master Specification.

## 1. Decisions

D1 was decided against the recommendation in section 3: **Nabda stays on ASP.NET Boilerplate**. D2 to D8 were approved as recommended.

| # | Question | Decision |
|---|---|---|
| D1 | Stay on ASP.NET Boilerplate or move to ABP.IO | **Stay on Boilerplate.** Upgrade to ABP 10.5.2, .NET 10 and Angular 21. EF Core 9 and AutoMapper 14 are accepted risks. See section 3 |
| D2 | The Basic plan sells visit records and follow-ups (spec 17.3), but both are in Release 2 (phases 15 and 16) | Remove them from the plans sold with Release 1, and add them when they ship |
| D3 | Can a completed follow-up produce another follow-up? (spec 14.5) | No. Every follow-up links to the original appointment, and the allowed count is measured there |
| D4 | Follow-up validity and recommended date | Validity runs from the day the original visit was completed. The recommended date is advice only and must fall inside the validity period when the doctor enters it |
| D5 | Refund method | Use the original payment method where possible, otherwise cash with a signed receipt. Every refund is recorded with who did it and when |
| D6 | Wallets and transfers in Release 1? Spec 30 leaves this open, but phase 12 is in Release 1 | Yes, with manual receipt review. No payment gateway yet |
| D7 | Length of the temporary hold | 10 minutes to finish OTP. If a transfer is required, 30 minutes to upload the receipt, after which the slot stays reserved until the clinic reviews it |
| D8 | Existing appointments when a subscription expires | Clinics can view, complete, cancel and refund them. No new appointments from any source until renewal |
| D9 | How long patient files are kept after a doctor leaves | **Open.** Ask the legal adviser. Delete nothing until this is answered |

Suggested as out of scope for Release 1: electronic prescriptions, stock management, annual plans and discounts, and a payment gateway.

Two items can be removed from the spec's open list. The conditions for publishing a doctor's page are already defined in spec 5.4 and 5.5, and the technology versions are answered below.

## 2. Audit results

### 2.1 Versions

| Item | Spec | Found | Vendor support |
|---|---|---|---|
| Framework | ABP "Classic" | ASP.NET Boilerplate 10.2.0 | Fixes promised until 12 May 2026 |
| .NET | Unknown | .NET 9 | Ended 10 November 2026 |
| ORM | Entity Framework 6 | EF Core 9.0.5 | Ended 10 November 2026 |
| Client | Unknown | Angular 19.2 | No longer supported |
| Database | SQL Server | SQL Server provider for EF Core | Server version not checked |

**No layer of the current stack has a remaining support commitment.** Sources are listed in section 8.

### 2.2 What works

- The solution builds with no errors, and all 4 existing tests pass.
- Multi-tenancy is on. Users, roles, permissions, editions, settings, background jobs and audit logs come with the framework.
- Application services are published as APIs automatically, and the client's API code is generated from them.
- There are no business entities, so nothing needs migrating.
- The client's production build succeeds when its packages are installed with Yarn.

### 2.3 Problems to fix

**Critical: fix before any real data or shared environment**

| Problem | Where | Action |
|---|---|---|
| The project is not under version control | Repository root has no `.git` | Create a private repository. Remove the secrets below before the first commit |
| Passwords are written to the audit log in plain text when a user changes or resets one | `ChangePasswordDto`, `ResetPasswordDto` | Exclude those properties from auditing |
| Secrets are stored in source: token signing key, encryption pass phrase, and a database password | `appsettings.json`, `NabdaConsts.cs`, `appsettings.Staging.json`, `docker/ng/docker-compose.yml` | Move them to environment variables or a secret store, and replace any that were ever used |
| New tenants get an administrator with a fixed default password | `TenantAppService.cs`, `User.DefaultPassword` | Do not use this path for doctors. Remove the default |
| A user without a tenant can read every clinic's rows, because ABP turns off its `IMustHaveTenant` filter for them. Patients and unpaid doctors are such users | ABP behaviour, confirmed by a test | Use the filters in [Database_Design.md](Database_Design.md), section 1 |
| Anyone can register a user in any active tenant by sending its ID | `AccountAppService.Register` | Remove it. Doctors and patients need their own registration flows |
| AutoMapper 14.0.0 has three high-severity denial-of-service advisories | Installed through ABP | See section 3 |

**Important: fix during the foundation phases**

- Audit logging saves the inputs of every service call, including anonymous ones. Without changes, diagnoses, phone numbers and OTP codes would be copied into the audit table.
- Database transactions default to `READ UNCOMMITTED`, which can read uncommitted data. Turning on `READ_COMMITTED_SNAPSHOT` (spec 23.1) does not change this. The default isolation level must be set to `READ COMMITTED`.
- Services are open to anonymous callers unless marked otherwise. Add a test that fails when a service has neither an authorization attribute nor an explicit anonymous one.
- Users cannot change their own password or language without the user-management permission. Receptionists would be blocked.
- There is no rate limiting, health check or HTTPS redirection, and Swagger is always on.
- Arabic is listed as a language but has no translation file. The default language is English, and the client has no right-to-left support.
- The client uses template-driven forms, while the spec asks for reactive forms.
- log4net has moderate-severity advisories.
- The README's `npm install` fails on a version conflict, and `package-lock.json` is empty. Only `yarn.lock` works. Keep one package manager and correct the README.
- The client's runtime packages have 32 reported advisories, 20 of them high severity.
- The client's production settings still point to `localhost`.
- After login, a user with the users permission is sent to a route that does not exist (`/app/admin/users`).
- The Dockerfile uses .NET 8 images for a .NET 9 project and has no Node.js step for the client build. There is no CI pipeline.
- `Nabda.Web.Tests` does not compile, and `build/`, `docker/mvc` and `rename.ps1` point to missing folders.

## 3. Framework decision (D1)

An upgrade was tried on a separate copy of the project.

| Trial | Result |
|---|---|
| ABP 10.5.2 (3 December 2026) on .NET 10, with EF Core 9 | Builds, and all 4 tests pass |
| The same with EF Core 10 | Builds, but fails at startup because ABP 10.5.2 is not compatible with it |
| Security advisories after the upgrade | The three AutoMapper advisories remain. ABP 10.5.2 still depends on AutoMapper 14.0.0, and the fixes start at 15.1.4 |

| | Stay on ASP.NET Boilerplate | Move to ABP.IO 11 |
|---|---|---|
| .NET | 10, supported to November 2028 | 11, supported to November 2028 |
| EF Core | Held at 9, unsupported | 11, supported to November 2028 |
| Framework | Packages are still released for the vendor's commercial product, with no commitment to open-source users | Active development. The vendor recommends it for new projects |
| Outbox | Must be built | Included, needs setup |
| Cost now | Small upgrade | Regenerate the solution, learn different conventions, and rewrite the technology sections of the spec |
| Cost later | A full migration with live patient data | Regular version upgrades |

**Recommendation at the time of the audit: move to ABP.IO.** The decision was to stay (section 1), so the upgrade path below applies. Nabda will hold medical records for years, and staying means launching on an unsupported data layer with known advisories. The cost of moving is lowest today and grows with every phase.

Staying is workable if the team's experience with Boilerplate matters more. In that case, upgrade to ABP 10.5.2, .NET 10 and Angular 21 (the version `abp-ng2-module` 13 requires), record EF Core 9 and AutoMapper 14 as accepted risks, and plan the migration.

ABP.IO has not been tried with this project. Before committing, generate a sample solution and confirm four things: the free edition includes the Angular client, right-to-left layout works, a custom data filter can separate unpaid doctors (section 4.2), and the booking lock works inside its transactions (section 4.5).

The rest of this document applies to either choice, except where noted.

## 4. Architecture

### 4.1 Overview

One backend application with clear internal modules, one SQL Server database, a public site built with Razor Pages, and an Angular portal.

```text
Patients ──► Public site (server-rendered) ──┐
                                             ├──► API ──► SQL Server
Doctors, reception, ──► Portal (installable, │     │
platform admins         offline later) ──────┘     ├──► Private file storage
                                                   ├──► Background worker ──► SMS, email, WhatsApp
                                                   └──► Redis (when a second API server is added)
```

- **Public site:** search, doctor pages, booking, and patient accounts. It is separate so that search engines can read doctor pages and patients download less code. It uses ASP.NET Core Razor Pages in `Nabda.Web.Host` (decided 27 December 2026), so it needs no extra project or Node.js server.
- **Portal:** doctor, reception and platform administration. Only this application gets offline mode.
- **Hosting:** all parts, including backups, must be inside Egypt (spec 25.1).

### 4.2 Data ownership

| Level | Data | Protected by |
|---|---|---|
| Platform | Plans, specialties, geography, public directory, patient identity, consents | Permissions. Patients see only their own records |
| Unpaid doctor | Branches, services, procedures, schedules (`TenantId` is null) | Owner filter on `OwnerDoctorId` |
| Clinic | Appointments, clinic patients, medical records, queue, payments, staff | Tenant filter |

Rules:

1. **Unpaid doctors need their own filter.** Their rows all have a null `TenantId`, so the tenant filter treats them as one group. A second global filter must compare `OwnerDoctorId` with the current doctor and return nothing when there is no current doctor. Only the licence review service may turn it off.
2. **All tenants share one database.** The template allows a separate database per tenant. Remove that option, because tenant creation must complete in one transaction.
3. **Never trust the tenant ID from the client.** For signed-in users it comes from the token. Anonymous callers can send any value, so public services must work out the clinic from the doctor's page or booking number.
4. **The public directory is a separate table** holding only publishable data, updated when a doctor's data changes. Search never reads clinic tables.
5. **Patients see bookings across clinics through one dedicated service** that always filters by the signed-in patient. No other service may turn off the tenant filter.

### 4.3 Accounts and login

The spec moves the doctor's account from the platform to a new tenant after payment, but does not say how login finds the right tenant. Proposed flow:

1. The public site and the portal have separate login endpoints, so one phone number can belong to both a patient and a doctor.
2. Portal users enter a phone number or email and a password. The server finds matching active accounts and checks the password.
3. If one account matches, the user is signed in to that clinic. If several match, for example a receptionist working for two doctors, the user chooses. Clinic names are never shown before the password is verified.
4. After payment, the doctor keeps the same password. The old platform account is disabled and its existing sessions stop working.

Tokens currently last one day. Use short-lived access tokens with revocable refresh tokens, so that a suspended user or lost device loses access quickly.

### 4.4 Creating a tenant after payment

Confirming a payment queues one job. The job runs these steps in a single transaction:

1. Lock the doctor's application, and stop if a tenant already exists for it.
2. Create the tenant with the paid plan, and its roles and permissions.
3. Create the doctor's clinic account and disable the platform account.
4. Set `TenantId` on the doctor's existing branches, services, procedures and schedules. IDs and the public link do not change.
5. Create the subscription as `PendingApproval`, and queue the notification.

A unique constraint on `DoctorApplicationId` guarantees one tenant per application. The template's existing tenant creation cannot be reused: it runs database migrations outside the transaction and sets a default password.

### 4.5 Booking

Availability is calculated on request. Only the server confirms a booking, in one short transaction:

1. Lock the doctor and day with `sp_getapplock`, owned by the transaction.
2. Check again: eligibility, schedule, leave, overlaps in all branches, capacity and holds.
3. Save the appointment, close the hold, and save the outbox message.
4. Commit, which releases the lock.

Supporting rules:

- **A filtered unique index** on doctor, date and start time covers active appointments that have a fixed time.
- **Requests that cannot succeed must fail before waiting for the lock.** In the 200-request test (spec 3.6), if every request took the lock in turn, each would have about 25 ms before the last one passed the 5-second limit. A quick check for a taken slot avoids this.
- **After a deadlock, repeat the whole operation** in a new transaction, up to 3 times.
- **One service decides whether a doctor can be booked** and returns the reason if not. The page message, the booking button and the booking API all use it, covering the seven conditions in spec 5.4.
- **Time:** store the clinic's local date and time as well as UTC. Schedules are in Egypt time, which changes for daylight saving.

### 4.6 Messages and background work

- A message is saved in the same transaction as the change that caused it, then sent by a worker.
- Jobs carry record IDs only, never OTP codes, phone numbers or medical text.
- On ABP.IO, use the built-in outbox. On Boilerplate, jobs are saved in the caller's transaction, but two servers can pick up the same job. Run one worker only, or add an outbox table with row locking.
- SMS, WhatsApp and email sit behind one interface. WhatsApp is used first, with a local SMS provider as the backup (decided 27 December 2026).

### 4.7 Medical data and files

- Turn off input logging for medical, patient, OTP and payment services. Record the action and record ID instead.
- Keep a separate access log for medical records, covering reads, changes and exports. If the log entry cannot be saved, the record is not shown.
- Store files outside the database and the public web folder. Every download goes through a permission check and is logged.
- Check file type by content, limit size, and generate the stored file name.
- Encrypt the database, files and backups. Confirm that the chosen SQL Server edition supports database encryption.

### 4.8 Plans and limits

Use the framework's editions and features. Each plan is an edition, and limits such as branches and receptionists are feature values. The platform admin can change them without code changes (spec 17.7), and no separate `SubscriptionPlanFeatures` table is needed.

### 4.9 Arabic

- Arabic is the default language, and right-to-left is the default layout from the first screen.
- Search uses a normalised copy of names, so that أحمد and احمد, or فاطمة and فاطمه, return the same results.
- Phone numbers are stored in one international format.

## 5. Changes to the entity list (spec 22)

[Database_Design.md](Database_Design.md) is the final list and replaces this table where they differ.

| Entity in the spec | Proposal |
|---|---|
| `SubscriptionPlanFeatures`, `PlatformSettings` | Use framework features and settings |
| `StaffPermissions`, `ReceptionistAccounts` | Use framework users, roles and permissions |
| `DoctorServices` | Remove. Each tenant has one doctor, so services already belong to that doctor |
| `FollowUpAppointments` | Use `Appointments` with a type and `OriginalAppointmentId` |
| `MedicalPrescriptions` | Leave out until prescriptions are in scope |
| `Countries` | Add. It appears in spec 8 but not in spec 22 |
| `ServiceBranches` | Add, to link services to branches (spec 7.2) |
| `MedicalRecordAccessLogs` | Add, for spec 25.1 |

## 6. Changes to the phase order (spec 27)

The spec says no phase depends on a later one. These do:

| Problem | Change |
|---|---|
| Doctor registration (phase 4) needs OTP, which is in phase 11 | Move OTP to phase 3 |
| Doctor registration needs secure file upload, which is in no phase | Add file storage to phase 3 |
| Phase 4 delivers doctor approval, but final approval comes after payment (phase 9) | Phase 4 delivers the licence check only. Final approval moves to phase 9 |
| Emergency absence is in Release 2, so Release 1 has no process for a doctor's sudden absence | Release 1 blocks the period and lists affected appointments. Staff contact patients manually. Phase 17 adds the messages and the patient's choice |

Also remove the stray line "إنشاء Tenant" at the end of phase 20, and replace the EF6 references in spec 2.1, 10.9, 23.1 and 31.

## 7. Next steps

Follow [Development_Plan.md](Development_Plan.md), starting with task F-01.

The legal work in spec 25.1 (company registration, PDPC licence, data protection officer and hosting in Egypt) should start now. It must be complete before any real patient data is entered.

## 8. How this was checked

**Run:** backend build, tests and dependency check on the current code. The client build, its dependency check, and the upgrade trials in section 3 ran on separate copies. No source file in the project was changed.

**Read:** the repository, and the ABP 10.2 source code for transaction, audit, tenant and background job behaviour. The password logging problem was found by reading the code and was not reproduced.

**Not checked:** client linting (it did not finish on this machine) and client tests, the application running against SQL Server, performance, ABP.IO with this project, and whether the secrets in the source are in use anywhere.

**Support dates, read on 26 December 2026:**

- [ASP.NET Boilerplate end of support](https://aspnetboilerplate.com/EndOfSupport)
- [.NET support policy](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core)
- [EF Core releases](https://learn.microsoft.com/en-us/ef/core/what-is-new/)
- [Angular releases](https://angular.dev/reference/releases)
- [ABP.IO release notes](https://abp.io/docs/latest/release-info/release-notes)
- AutoMapper advisories: [GHSA-rvv3-g6hj-g44x](https://github.com/advisories/GHSA-rvv3-g6hj-g44x), [GHSA-gpwp-5797-mjff](https://github.com/advisories/GHSA-gpwp-5797-mjff), [GHSA-6vhm-j9h7-f9gh](https://github.com/advisories/GHSA-6vhm-j9h7-f9gh)
