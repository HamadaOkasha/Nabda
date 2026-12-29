# Nabda: Development Plan for Release 1

**Audience:** developers working on Nabda
**Read first:** [README](../README.md) for framework conventions, [Database_Design.md](Database_Design.md) for tables and data isolation, and [Technical_Audit_and_Architecture.md](Technical_Audit_and_Architecture.md) for the reasons behind the design.

Phases 1 to 4 are broken into tasks that can start now. Phases 5 to 13 list scope and the acceptance criteria that matter most. Break each into tasks when the phase before it is nearly finished.

**Build order:** the trial release in section 9 comes first. It takes parts of phases 4 to 13. Phase numbers have not changed, so branch names and task IDs stay valid.

## 1. Decisions in force

| Topic | Decision |
|---|---|
| Framework | Stay on ASP.NET Boilerplate. Upgrade to ABP 10.5.2, .NET 10 and Angular 21 |
| Accepted risks | EF Core 9 is out of support, and AutoMapper 14.0.0 has three high-severity advisories with no fixed version that ABP uses. Review both before launch |
| Business model | Doctors pay a monthly subscription. Choose features that win or keep a subscription, and keep the running cost per doctor low |
| Launch order | A trial release for 3 to 5 doctors first, then the rest of Release 1. See section 9 |
| Languages | Arabic and English only |
| Messages | WhatsApp first, with SMS as the backup |
| Public site | ASP.NET Core Razor Pages in `Nabda.Web.Host`, with the rest of the front end. Angular is for the portal only |
| Plans | Visit records are part of a plan, and files in them are for higher plans. Follow-ups are part of a plan too (D2). The platform can turn each of them off for a plan |
| Payments | Cash, wallets and InstaPay with manual receipt review. No payment gateway |
| Booking hold | 10 minutes to finish OTP. 30 minutes to upload a receipt when a transfer is required |
| Expired subscription | Existing appointments can be completed, cancelled and refunded. No new ones from any source |
| Refunds | Original method where possible, otherwise cash with a signed receipt |
| Patient file retention | **Open.** Waiting for the legal adviser. Do not build automatic deletion |

Questions still open, and what to use meanwhile, are in [Open_Decisions.md](Open_Decisions.md).

## 2. Rules for every task

These rules apply to the screens and code that already exist as well as to everything built from now on. When you change an old screen that breaks a rule, fix it in the same task.

**A task is done when:**

- The acceptance criteria are met, with automated tests for the rules.
- CI passes: build, tests, client build and lint.
- New texts exist in Arabic and English, and screens work right-to-left.
- Texts that users see say "doctor", never "tenant". Code keeps the name `Tenant`, because the framework uses it. A doctor's place of work can still be called a clinic.
- Screens work on phones, tablets and computers. See "All devices" below.
- New entities have a data type (Platform, Owned or Clinic) and an isolation test.
- Someone else has reviewed the change.

**Backend**

- Put code where it belongs: models in `Nabda.Core`, services in `Nabda.Application`, API code in `Nabda.Web.Core`, and the front end in `Nabda.Web.Host`. See the README.
- Every application service has `[AbpAuthorize]` or an explicit `[AbpAllowAnonymous]`.
- Rules live in `...Manager` domain services, not in application services.
- Every list is paged, with a maximum page size of 100.
- Put `[DisableAuditing]` on services that handle patient data, OTP, passwords or payments. Log the action with `SensitiveAccessLogs` instead.
- Never call SMS, email or other external services inside a transaction.
- Get the time from `Clock`, never `DateTime.Now`.
- Do not use AutoMapper on types that refer to themselves, such as `GeoUnits` or `Patients`. The open advisories concern deep recursion.

**Client**

- Use reactive forms, generated service proxies, and logical CSS properties (`margin-inline-start`, not `margin-left`).
- Hiding a button is for convenience only. The server always checks the permission.
- Every link in the side menu has a favorite star. Links added to the menu's route list get it without extra code.

**Forms and tables**

The README section "Adding a screen" has an example to copy.

- Every form uses `FORM_IMPORTS` and `(validSubmit)`. The save button is disabled only while saving, so that pressing it shows what is wrong and moves to the first field with a problem.
- Every field has `abp-validation-summary`, which shows its error under it. Required fields have the `required` class, which adds the red star. Every text field has a length limit. `yarn check:forms` fails the build otherwise.
- Every rule exists on both sides, in the form and in the input DTO, with a specific message in Arabic and English. Every input string has `[StringLength]`, every `Sorting` has `[AllowedSorting]`, and a page holds at most 100 rows. A test enforces this.
- Every table extends `PagedListingComponentBase` and uses `app-table-filter`, the placeholder rows and `app-pulse-loader`. It shows "No data" only after the last request returns.
- Filters are kept in the page address, so that refresh, back and shared links keep them. Never put patient data there.

**All devices**

These rules apply to the portal and the public site.

- Check each screen at 320, 375, 768, 1024 and 1440 pixels wide, in Arabic and English, and with a phone on its side.
- The page never scrolls sideways, and every action can be reached without scrolling sideways.
- Lists are shown as cards on phones, not as wide tables.
- On touch screens, buttons and links are at least 44 pixels high, and text in form fields is at least 16 pixels, so that iPhones do not zoom in.
- Nothing depends on hovering with a mouse.
- Design the public site and booking for phones first. Design the reception screen and daily queue for tablets and computers first, but keep them usable on a phone.

**Tests**

- `Nabda.Tests` uses an in-memory database, which cannot test locks, indexes or SQL. Booking, payments and provisioning also need tests against a real SQL Server (task F-06).
- Use invented data only. No real patient data in any environment before the conditions in spec 25.1 are met.

## 3. Permissions

| Side | Permissions |
|---|---|
| Platform | `Platform.Dashboard`, `Platform.Doctors`, `Platform.Doctors.ReviewLicense`, `Platform.Doctors.Approve`, `Platform.Doctors.Hide`, `Platform.Tenants`, `Platform.Plans`, `Platform.Payments`, `Platform.Payments.Confirm`, `Platform.Refunds`, `Platform.Specialties`, `Platform.Geography`, `Platform.Reports`, `Platform.AuditLogs`, `Platform.Settings`, `Platform.NotificationTemplates`, `Platform.Monitoring`, `Platform.Privacy` |
| Clinic, doctor only | `Clinic.Settings`, `Clinic.Branches`, `Clinic.Services`, `Clinic.Schedule`, `Clinic.Staff`, `Clinic.Subscription`, `Clinic.Reports`, `Clinic.Payments.Refund`, `Clinic.Medical.Edit` |
| Clinic, can be given to receptionists | `Clinic.Appointments.View`, `.Create`, `.Edit`, `.Confirm`, `.Cancel`, `Clinic.Patients.View`, `.Edit`, `Clinic.Medical.View`, `Clinic.Payments.View`, `Clinic.Payments.Verify`, `Clinic.Queue` |

- The clinic roles are Doctor and Receptionist. The Receptionist role starts with no permissions, and the doctor grants them per person.
- Patients and applicants have no permissions. Their services check `UserType` and work only on the signed-in person's own data.
- No platform permission gives access to patient details. `Platform.Privacy` shows only the name and phone of someone who asked about their data.

## 4. Phase 1: Foundation

| ID | Task | Acceptance criteria | Needs |
|---|---|---|---|
| F-01 | Create a private Git repository, after removing secrets from source | The signing key, pass phrase and connection strings come from user secrets or environment variables. A search of the first commit finds none. The app refuses to start outside Development if any is missing. All old values are replaced | |
| F-02 | Upgrade the backend: `net10.0`, `Abp.*` 10.5.2, EF Core packages 9.0.18, Docker images 10.0 | Builds, and existing tests pass. The migrator runs on an empty SQL Server database. The two accepted risks are recorded in the repository | F-01 |
| F-03 | Use Yarn only. Delete the empty `package-lock.json` and correct the README | A clean clone installs with `yarn install --frozen-lockfile` and builds | F-01 |
| F-04 | Upgrade the client to Angular 20, then 21, with `abp-ng2-module` 13 and matching PrimeNG and ngx-bootstrap versions | Production build works. Login, users, roles and tenants screens work. High-severity advisories in runtime packages are fixed or listed with a reason | F-03 |
| F-05 | CI on every pull request | Runs backend build, tests, client build, lint and a dependency check. A failure blocks merging | F-02, F-03 |
| F-06 | Add a test project that runs against SQL Server | Creates and removes its own database. One sample test proves that two requests for the same lock run one after the other | F-02 |
| F-07 | Fix the inherited security problems | Passwords never reach the audit log. Anonymous `Register` is removed. The default password is removed. Users can change their own password and language without the users permission. Swagger is off in production | F-02 |
| F-08 | Add health checks, HTTPS redirection and rate limiting | Limits are configurable per endpoint group. Exceeding one returns 429 | F-02 |
| F-09 | Remove template leftovers: `Nabda.Web.Tests`, `build/`, `docker/mvc`, `rename.ps1` | Solution, tests and Docker build still work | F-05 |

`yarn lint` did not finish when it was tried during the audit. Find out why in F-05 before making it a required check.

F-04 has not been tried. If a package blocks Angular 21, stop at the highest version that works and record why.

## 5. Phase 2: Data isolation

| ID | Task | Acceptance criteria | Needs |
|---|---|---|---|
| T-01 | Add the two data filters and the `READ COMMITTED` setting from Database Design section 1 | All nine cases from the trial are automated tests: an unpaid doctor sees only their own rows, a user with no doctor sees none, a clinic sees only its own, a reviewer sees unpaid doctors only, a user without a tenant sees no clinic data, and so on | F-02 |
| T-02 | `ICurrentDoctor`, read from the login token | Returns null for patients, staff and background jobs. It cannot be set from a header or query string | T-01, T-04 |
| T-03 | Guard tests over all code | Fail if a service has no authorization attribute, or a Nabda entity uses `IMustHaveTenant` directly, or an entity has no declared data type | T-01 |
| T-04 | Separate logins for the portal and patients, with refresh tokens | Access tokens last 15 minutes. Refresh tokens can be revoked and are replaced on use. A person with several clinics chooses after the password is verified. A wrong password never reveals whether an account or clinic exists | F-07 |
| T-05 | Remove per-tenant databases | The connection string field is gone from the API and screens. The migrator handles one database | F-02 |
| T-06 | Permissions and roles from section 3 | A test covers every permission. Receptionists start with none | F-07 |
| T-07 | Forgotten password by phone code, and protection against deliberate lockout | A new password ends all sessions of the account. No answer shows whether a phone has an account. Wrong passwords typed by a stranger do not lock the owner out on their own device | T-04, P-04 |

## 6. Phase 3: Platform foundation

OTP and file storage were moved here because doctor registration depends on them.

| ID | Task | Acceptance criteria | Needs |
|---|---|---|---|
| P-01 | Arabic as the default language, with right-to-left layout | A new visitor sees Arabic, right-to-left. Switching to English changes direction. CI fails if a text exists in only one language | F-04 |
| P-02 | Outbox and worker | A rolled-back transaction sends nothing. With two workers running, each message is sent once. Failures retry with increasing delays, then raise an alert | F-06 |
| P-03 | Notification providers: one interface, one local SMS provider, email, and a fake for development | Changing provider needs configuration only. Logs show masked phone numbers and the cost | P-02 |
| P-04 | OTP service | Six digits, valid for 5 minutes, 5 attempts, single use, and tied to one phone and purpose. Resend after 60 seconds, at most 5 per phone per hour. Only the hash is stored. The code never appears in logs | P-03, F-08 |
| P-05 | Private file storage | Accepts JPG, PNG and PDF up to 5 MB, checked by content. Files are outside the web folder and downloaded only through a permission check, which is logged | F-02 |
| P-06 | Specialties management | Arabic and English names. A specialty in use can be deactivated but not deleted | T-06, P-01 |
| P-07 | Geography management with Qena data | The nine centres in spec 1.2 and their villages are loaded. Adding a governorate needs no code change | T-06, P-01 |
| P-08 | WhatsApp provider, with SMS as the backup | See the notes below the table | P-03, P-04 |

The OTP and file limits above are proposed values. Keep them in settings.

**P-08 is done when:**

- Codes, confirmations and reminders are sent through WhatsApp templates approved by Meta, in Arabic and English.
- `NotificationMessage` can carry a template name and its values. WhatsApp does not accept free text for these messages, and today the message has only a `Body`.
- If WhatsApp refuses a code, it is sent by SMS. Many failures are only reported later, so after the resend wait the patient can also choose "send by SMS".
- A code sent by both channels is still one code, with one set of limits.
- Delivery reports update `NotificationLogs`, and their signature is checked.
- The log shows the channel and cost of each message, and which clinic it was for.
- Changing provider needs configuration only. Development keeps using the fake sender.

Start the WhatsApp Business account and template approval early, because they depend on Meta.

## 7. Phase 4: Doctor registration

| ID | Task | Acceptance criteria | Needs |
|---|---|---|---|
| D-01 | Registration with phone OTP | Creates a platform account and a Draft application, and no tenant. A person already registered as a patient can also register as a doctor | T-04, P-04 |
| D-02 | Applicant profile, documents and data processing agreement | The doctor sees only their own application. The photo is optional. The agreement version and time are saved. Documents cannot be opened by anyone else except reviewers | D-01, P-05, P-06 |
| D-03 | Request publishing | Refused, with the missing items listed, unless there is a name, specialty, licence, syndicate card, graduation certificate and accepted agreement. The branch condition is added in phase 5. A licence number used by another doctor is refused | D-02 |
| D-04 | Licence review screen | A reviewer accepts, or rejects with a reason. The doctor is notified and can resend. The reviewer and time are recorded | D-03, P-03 |
| D-05 | Changes after publishing | Changing name, specialty, title or licence number creates a request. The old values stay public until it is accepted | D-04 |
| D-06 | Document expiry | Reminders are sent 60, 30 and 7 days before, once each. On expiry, the status becomes RequiresUpdate and new bookings stop, while existing ones remain | D-04 |

**Services**

| Service | Methods | Access |
|---|---|---|
| `DoctorRegistration` | SendOtp, Register | Anonymous, rate limited |
| `DoctorApplication` | Get, UpdateProfile, UploadDocument, AcceptAgreement, RequestPublish, RequestChange | Applicant, own data only |
| `DoctorReview` | GetPending, GetDetails, AcceptLicense, RejectLicense, AcceptChange, RejectChange | `Platform.Doctors.ReviewLicense` |

**Outside this phase:** choosing a plan, paying, tenant creation and final approval are in phase 9.

## 8. Phases 5 to 13

| Phase | Scope | Acceptance criteria that matter most |
|---|---|---|
| 5. Branches | Create, edit, pause and publish branches | Before payment, the limit is that of the highest plan. After payment, it is the doctor's plan. Paused branches cannot be booked. Publishing now requires one branch |
| 6. Services | Services, prices, durations, procedures and their requirements, linked to branches | Requirements such as age are checked by the server at booking. Editing a service does not change existing appointments |
| 7. Scheduling | Sessions, breaks, leave, availability, holds and the booking lock | 200 simultaneous requests for one slot create exactly one appointment. Overlaps are refused across all branches. Expired holds free the slot. Reserved clinic slots never appear online |
| 8. Public site | Search, doctor pages, reporting a page | Pages appear only after licence review, and never by direct link before it. Every page shows the correct message from spec 6.4 when booking is off. Search ignores Arabic spelling variants. Search engines can read the pages. Tasks S-01 to S-06 are in section 9 |
| 9. Plans and tenants | Plans, receipt review, tenant creation, final approval, renewals, expiry and a monthly message allowance | Confirming payment twice creates one tenant. A failure at any step leaves no partial tenant and can be retried. IDs and the page link do not change. Final rejection records a full refund |
| 10. Staff | Receptionist accounts and permissions | Removing a permission takes effect within 15 minutes, or immediately if the account is disabled. The plan's receptionist limit is enforced |
| 11. Guest booking | Booking with OTP, consent, tracking, cancelling and rescheduling | No patient data is saved without consent. Repeating a request does not create a second booking. The deadline follows the policy copied at booking. Cancelling as a guest needs OTP. After three no-shows in 90 days, bookings need manual confirmation. One phone can hold at most 2 upcoming bookings across all doctors, and 1 per doctor per day. Limits per IP slow down scripts but are set high enough for patients who share a clinic or mobile network |
| 12. Payments | Deposits, receipts, review and refunds | Uploading a receipt never marks a payment as paid. A transfer reference is accepted once per clinic and method. Refunds cannot exceed the payment |
| 13. Dashboards | Doctor and reception dashboards, reports and the daily queue | Queue order follows spec 11.6, including late, walk-in and urgent patients. Only one patient is in consultation at a time. Finishing a visit updates the queue and the appointment together |

Phase 13 also includes a simple process for sudden absence: block the period, list the affected appointments, and let staff mark each patient as contacted. Phase 17 adds the full one: patients are told at once and choose another time or a refund, and the doctor follows each decision.

The booking limits in phase 11 are proposed values. Keep them in settings.

## 9. Trial release

The goal is 3 to 5 trial doctors using Nabda every day, before the rest of Release 1 is built. What they use and what they ignore decides what comes next.

**What the trial must offer**

| Feature | Why a doctor pays for it |
|---|---|
| Booking page with a link and QR code | Their own patients book without calling |
| Reception screen for phone and walk-in patients | Used all day, so the subscription is kept |
| Daily queue | Less crowding and fewer arguments |
| Confirmations and reminders | Fewer missed visits |
| Protection from fake bookings | The doctor can trust online bookings |
| Monthly report | Shows what the subscription brings |

**Build order**

| Step | Work | From phase | Left for later |
|---|---|---|---|
| 1 | Doctor registration and licence review | 4 | |
| 2 | Branches and services with prices | 5, 6 | Procedures and their requirements |
| 3 | Scheduling, holds and the booking lock | 7 | |
| 4 | Clinic activation by hand: platform staff choose the plan and dates after payment outside the system | 9 | Choosing a plan online, receipt upload and review, renewals |
| 5 | Receptionist accounts | 10 | |
| 6 | Public doctor page with SEO, link and QR code (S-01 to S-03, S-05, S-06) | 8 | Search, and S-04 |
| 7 | WhatsApp with SMS backup (P-08), then guest booking with all its limits | 3, 11 | Patient accounts |
| 8 | Reception screen and daily queue | 13 | Other dashboards |
| 9 | Reminder before each appointment | 11 | |
| 10 | Monthly report: bookings by source, completed, cancelled and missed visits, and messages used | 13 | Other reports |

Steps can overlap where their needs allow. Deposits, receipts and refunds (phase 12) are not needed for the trial. A clinic without a transfer account shows "pay at the clinic" as before.

Activation by hand still creates the clinic through the same code that phase 9 will use, with a subscription and an end date. Expiry therefore works as decided in section 1, and trial doctors need no migration later.

**Status:** the code of steps 1 to 10 is written, with the portal screens for doctors, reception and platform staff. Search with S-04, the online payment of plans with renewals and plan changes, patients' deposits with receipts and refunds (phase 12), patient accounts, the other dashboards, the list of appointments when a doctor is away, final rejection with a full refund, and procedures with their requirements are written too. With them, the code of phases 1 to 13 is complete. Before the first trial doctor: connect the WhatsApp and SMS providers (they are replaced by a fake sender), restore a backup on another server together with the file folder, and meet the conditions of spec 25.1.

**Phase 21, clinic notes (29 December 2026):** extra charges on an appointment, procedures booked by the clinic only, the doctor refused as a patient of their own clinic, and a new home page. The rules are in sections 19, 21 and "Decided" of [Open_Decisions.md](Open_Decisions.md).

**Public site and SEO tasks**

| ID | Task | Acceptance criteria | Needs |
|---|---|---|---|
| S-01 | Public site with Razor Pages in `Nabda.Web.Host` | Runs in the same application as the API, without Node.js. The pages get their data from application services and contain no business rules. An unknown public address returns a real 404, not the Angular page. Arabic pages are under `/ar` and English under `/en`, each with the right direction. Only production can be indexed | P-01 |
| S-02 | Doctor page at `/ar/doctor/{slug}` | Name, specialty, branches, hours, prices and the booking button are in the HTML without JavaScript. Each page has its own title, description, canonical link, links between the two languages, share image and structured data that matches the visible text. A doctor who is not reviewed, or is hidden, returns 404. If a slug changes, the old link redirects permanently and is never given to another doctor | S-01, D-04 |
| S-03 | Sitemap and indexing rules | The sitemap lists only pages that can be indexed, and updates by itself. Booking, tracking and account pages are marked `noindex`, and `robots.txt` does not block them, because search engines must read the page to see the mark. No patient data appears in a URL or page title | S-02 |
| S-04 | Specialty and city pages, such as dentists in Qena city | Built from the specialties and geography tables. A page is indexed only when it has at least 3 doctors (a setting) | S-02 |
| S-05 | Page speed on phones | On a mid-range phone, the main content shows within 2.5 seconds. CI fails if the doctor page loses its title, description, canonical link or structured data | S-02 |
| S-06 | Link and QR code in the portal | The doctor can copy the page link and download a QR code for printing | S-02 |

Use one domain for all doctors, with no subdomain per doctor, so that every page strengthens the same site. Never promise a doctor a position in search results. Help each trial doctor add their Nabda link to their Google Business Profile, which is free.

**Costs to control**

- Messages are the main cost that grows with use. Each plan includes a monthly allowance, stored as a feature value, and the clinic sees how much is used.
- Do not send a message where a screen is enough. A receptionist booking needs no code.
- Start with one server and one database. Add Redis and a second server only when load requires it.
- Prefer what the framework includes over paid services or libraries.

**The trial can start when:**

- A patient can book from the doctor's page, and reception can handle that patient until the visit ends.
- The isolation tests and the 200-request booking test pass, and a backup has been restored once.
- The conditions in spec 25.1 are met. A trial with real patients uses real data, so these cannot wait for the full launch. Until then, show the system to doctors with invented data only.

**After the trial:** change Release 1 in the order trial doctors ask for, and then go through phase 20 (section 10). Visit records remain first in Release 2, because doctors are less likely to leave a system that holds their patient history.

## 10. Before launch

Phase 20 runs before Release 1 goes live.

- Security review, including attempts to reach another clinic's data by changing IDs.
- Load test against the targets in spec 3.6, using a year of invented data.
- Restore a backup on another server and check the data.
- Review the two accepted risks in section 1.

**Done on 28 December 2026, on a developer machine:**

| Check | Result |
|---|---|
| Security review of the source | No way found to reach another clinic's data by changing IDs. Seven findings fixed, two accepted: section 23 of [Open_Decisions.md](Open_Decisions.md). On a running API, 824 calls with the IDs of another clinic returned none of its data and changed nothing. No outside tester has tried yet |
| Load test, 500 clinics and 1.2 million appointments, 1,000 people | Reads 48 ms and bookings 78 ms for 95% of requests, after a fix. See [test/load](../test/load/README.md) |
| Backup and restore of that database | Restored in seconds. Same number of rows in all 83 tables, and no errors from `DBCC CHECKDB` |
| Private files (spec 25.1) | Uploaded files are encrypted on the disk. Files from before stay readable |
| Deployment, monitoring, backup and recovery | [Operations.md](Operations.md), with scripts for a backup and for a trial restore in `ops/`. Both were run on a test database with its files |
| Load test and simultaneous use, with the functions of Release 2 | 1,000 people without an error, after two fixes. 200 presses on one time give one booking. The target for reads has to be measured again at full speed, because this run was on battery: [test/load](../test/load/README.md) |
| Accepted risks | Still open. ABP 10.5.2 is the newest version, needs AutoMapper 14, and does not start with EF Core 10. EF Core 9 is on its newest patch, 9.0.23. No mapping refers to itself, which the AutoMapper advisories need |

**Left for the production server:** the same load test, a restore on another server together with the file folder, the security headers of the proxy, and the item below.

- All conditions in spec 25.1 are met: company, PDPC licence, data protection officer, hosting in Egypt, and approved legal texts.

## 11. Where to start

Section 9 sets the order after phase 3. Within phases 1 to 3:

1. **F-01** comes first, and nothing else should be merged before it.
2. **F-02** and **F-03** can then run in parallel, followed by F-04 to F-08.
3. **T-01** is the first design task. Every later table depends on it.
4. Approve [Database_Design.md](Database_Design.md) before the first migration in phase 2.

With two developers, one takes the backend (F-02, F-06, F-07, T-01) and the other the client (F-03, F-04, F-05, P-01).
