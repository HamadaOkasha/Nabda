# Nabda: Database Design for Release 1

**Status:** Approved on 26 December 2026
**Stack:** ASP.NET Boilerplate 10.5.2, EF Core 9, SQL Server
**Scope:** Phases 1 to 13, and medical records, follow-ups, emergency absence, notifications and offline work of Release 2. Section 9 has what exists for Release 2.

"Spec 5.4" refers to the Master Specification v2.6. Decisions D1 to D9 are in [Technical_Audit_and_Architecture.md](Technical_Audit_and_Architecture.md).

## 1. Who can see each table

Every table has exactly one of these types. Choose it before writing the entity.

| Type | Meaning | Entity interface | Who sees rows by default |
|---|---|---|---|
| **Platform** | Belongs to Nabda | None | Any code that queries it, so access goes through one manager class with permission checks |
| **Owned** | Created by a doctor, possibly before payment | `IHasOwnerDoctor` | Before payment, only that doctor. After payment, only that clinic |
| **Clinic** | Exists only after payment | `IClinicData` | Only that clinic |

### Why ABP's own filters are not enough

1. **`IMustHaveTenant` alone exposes every clinic's data to users without a tenant.** ABP turns that filter off when there is no current tenant. In Nabda, patients and unpaid doctors have no tenant. A test confirmed that a query from such a user returned two clinics' appointments.
2. **`IMayHaveTenant` alone mixes unpaid doctors together**, because all their rows have a null `TenantId`.

Two extra filters fix this. The code below was run in a trial copy of the project: 9 new tests passed, along with the 4 existing ones.

**In `Nabda.Core`:**

```csharp
public static class NabdaDataFilters
{
    public const string OwnerDoctor = "OwnerDoctor";
    public const string ClinicData = "ClinicData";
    public const string AssignOwnerToClinic = "AssignOwnerToClinic"; // Off by default, see the write guard
}

/// <summary>Data a doctor can create before a tenant exists.</summary>
public interface IHasOwnerDoctor : IMayHaveTenant
{
    int OwnerDoctorId { get; set; }
}

/// <summary>Data that belongs to one clinic. Never visible without a tenant.</summary>
public interface IClinicData : IMustHaveTenant
{
}

public interface ICurrentDoctor
{
    int? DoctorId { get; }
}
```

**In `NabdaCoreModule.PreInitialize`:**

```csharp
Configuration.UnitOfWork.RegisterFilter(NabdaDataFilters.OwnerDoctor, true);
Configuration.UnitOfWork.RegisterFilter(NabdaDataFilters.ClinicData, true);
Configuration.UnitOfWork.RegisterFilter(NabdaDataFilters.AssignOwnerToClinic, false);
Clock.Provider = ClockProviders.Utc;
Configuration.UnitOfWork.IsolationLevel = System.Transactions.IsolationLevel.ReadCommitted;
```

**In `NabdaDbContext`:**

```csharp
public ICurrentDoctor CurrentDoctor { get; set; }

public int? CurrentOwnerDoctorId => CurrentDoctor?.DoctorId;

public bool IsOwnerDoctorFilterEnabled =>
    CurrentUnitOfWorkProvider?.Current?.IsFilterEnabled(NabdaDataFilters.OwnerDoctor) != false;

public bool IsClinicDataFilterEnabled =>
    CurrentUnitOfWorkProvider?.Current?.IsFilterEnabled(NabdaDataFilters.ClinicData) != false;

protected override Expression<Func<TEntity, bool>> CreateFilterExpression<TEntity>(ModelBuilder modelBuilder)
{
    var expression = base.CreateFilterExpression<TEntity>(modelBuilder);

    if (typeof(IHasOwnerDoctor).IsAssignableFrom(typeof(TEntity)))
    {
        Expression<Func<TEntity, bool>> ownerFilter = e =>
            !IsOwnerDoctorFilterEnabled
            || (((IHasOwnerDoctor)e).TenantId != null && ((IHasOwnerDoctor)e).TenantId == CurrentTenantId)
            || (((IHasOwnerDoctor)e).TenantId == null && ((IHasOwnerDoctor)e).OwnerDoctorId == CurrentOwnerDoctorId);

        expression = expression == null ? ownerFilter : CombineExpressions(expression, ownerFilter);
    }

    if (typeof(IClinicData).IsAssignableFrom(typeof(TEntity)))
    {
        Expression<Func<TEntity, bool>> clinicFilter = e =>
            !IsClinicDataFilterEnabled || ((IClinicData)e).TenantId == CurrentTenantId;

        expression = expression == null ? clinicFilter : CombineExpressions(expression, clinicFilter);
    }

    return expression;
}
```

**Write guard.** Filters only cover reads, so `SaveChanges` checks every added, changed or deleted row:

- `IClinicData`: the row belongs to the current tenant, and its `TenantId` does not change.
- `IHasOwnerDoctor`: the same tenant rules, the owner does not change, and a row with no tenant is written only by its own doctor.
- `IAppendOnly` rows are added only, never changed or deleted.
- The one exception: while tenant provisioning has `AssignOwnerToClinic` enabled on its unit of work, an owned row may move from no tenant to the current tenant.
- `ExecuteUpdate`, `ExecuteDelete`, ABP's `BatchUpdateAsync` and `BatchDeleteAsync`, and raw SQL are not checked (the batch methods also skip our filters).

**Time.** `Clock` uses UTC: timestamps are stored, compared and returned by the API in UTC (values end in `Z`). Use `Clock.Now`, never `DateTime.Now`.

Rules for using them:

- Never use `IMustHaveTenant` directly on a Nabda entity. Use `IClinicData`.
- Besides the public pages below, only three places may turn off a filter: the licence review service (`OwnerDoctor`), the patient's own bookings service (`ClinicData`, always with a `PatientId` condition) and the branches' geography usage check (`OwnerDoctor` and ABP's `MayHaveTenant`, returning only whether a unit is in use, so that platform staff cannot delete a used one).
- `PhoneBookings` turns off `ClinicData` and ABP's `MustHaveTenant` for the limits of one phone number in all clinics. Only counts leave it, and the clinic of an appointment whose number and phone the patient gave.
- The public doctor page and public booking find the doctor from the page link, then switch to that clinic with `SetTenantId`. `PublicDoctorFinder` turns off `OwnerDoctor` and ABP's `MayHaveTenant` to ask which doctors have a published branch, and returns only doctors. `PublicDoctorAppService` turns off `OwnerDoctor`, because a visitor is no doctor and an unpaid doctor has no clinic yet; every query names the doctor.
- Keep ABP's `UseAbpQueryCompiler` option on. It writes ABP's own filters into the SQL, so that the clinic indexes are used. Our two filters must stay query parameters, because its cache key does not include them.
- Raw SQL bypasses all filters, so it must include the tenant condition itself.
- Every ID a client sends is loaded through a filtered repository before it is saved on a row.
- A link between two clinic tables is a composite foreign key on (`TenantId`, `Id`), so a row cannot point into another clinic.

## 2. General conventions

| Topic | Rule |
|---|---|
| Keys | `int` for setup data, `long` for growing tables such as appointments and patients, `Guid` for files |
| Base class | `FullAuditedEntity` for business data. `CreationAuditedEntity` for history and logs, which are never edited |
| Money | `decimal(10,2)`, Egyptian pounds |
| Statuses | `byte` enums with explicit numbers. Never renumber them, because indexes depend on the values |
| Appointment time | `LocalDate` (`date`) and `StartTime` (`time(0)`) in Egypt time, plus `StartUtc`. Other timestamps are UTC |
| Time zone | `Egypt Standard Time`, which handles daylight saving |
| Phone | International format, for example `+201001234567`, in `varchar(20)` |
| Arabic search | A `NormalizedName` column with unified alef, taa marbuta and yaa, and no diacritics |
| Concurrent edits | `RowVersion` on appointments, payments and queue entries |
| Clinic indexes | Start with `TenantId` |
| Deleting | Soft delete. Foreign keys use `Restrict`, not cascade |

## 3. Accounts

ABP users are used for everyone. `User` gets one new column, `UserType`: PlatformStaff = 1, Applicant = 2, Patient = 3, Doctor = 4, Receptionist = 5.

ABP requires a unique username and a unique email within the platform. Patients and unpaid doctors are both platform users, so the same person could not be both. Therefore:

- `UserName` is the type and phone number, for example `p.201001234567` for a patient and `d.201001234567` for an applicant. Users never see it. They log in with their phone number.
- `EmailAddress` holds a generated placeholder. The real, optional email is stored on `Doctors` or `Patients`.

| Table | Type | Main columns | Rules |
|---|---|---|---|
| `RefreshTokens` | Platform | UserId, TokenHash, ExpiresAt, RevokedAt, DeviceName | Unique `TokenHash`. Store the hash only |
| `OtpCodes` | Platform | Phone, Purpose, ReferenceId, CodeHash, CodeSeed, ExpiresAt, Attempts, SmsBackupAt, ConsumedAt, ClientIp, ClientNetwork | Index (Phone, Purpose, CreationTime). `ClientNetwork` is the /48 of an IPv6 address, for its own hourly limit. Store the hash of the code, and the seed that gives it only with the pass phrase. `SmsBackupAt` allows one SMS backup |

## 4. Doctors and onboarding

```mermaid
erDiagram
    Doctors ||--|| DoctorApplications : has
    Doctors ||--o{ DoctorDocuments : uploads
    Doctors ||--o{ DoctorProfileChanges : requests
    Doctors ||--o| DoctorDirectoryProfiles : "published as"
    Doctors }o--|| Specialties : "practises"
    DoctorApplications ||--o{ PlatformPayments : "paid by"
    DoctorApplications |o--o| AbpTenants : "becomes"
    AbpTenants ||--o| Subscriptions : has
    AbpEditions ||--o{ Subscriptions : "priced by"
    StoredFiles ||--o{ DoctorDocuments : stores
```

| Table | Type | Main columns | Rules |
|---|---|---|---|
| `Specialties` | Platform | NameAr, NameEn, IsActive, SortOrder | |
| `GeoUnits` | Platform | ParentId, Level, NameAr, NameEn, IsActive | One table for all six levels in spec 8 (country to area), so new governorates need no schema change |
| `Doctors` | Platform | UserId, TenantId, Slug, FullName, NormalizedName, SpecialtyId, RequestedTitle, ApprovedTitle, YearsOfExperience, Qualifications, Bio, ContactEmail, ProfileImageId, LicenseNumber, SyndicateNumber, AccountStatus, VerificationStatus, HiddenAt, HiddenReason | Unique `Slug`. Unique `LicenseNumber` where not null and not deleted. Unique `UserId`. Unique `TenantId` where not null |
| `DoctorSlugs` | Platform, append only | DoctorId, Slug | Unique `Slug`. Every page link a doctor has had. An old one redirects and is never given to another doctor |
| `DoctorApplications` | Platform | DoctorId, Status, EditionId, AgreementVersion, AgreementAcceptedAt, RejectReason, TenantId | Unique `DoctorId`. Unique `TenantId` where not null |
| `DoctorDocuments` | Platform | DoctorId, Type, FileId, Number, ExpiryDate, Status, ReviewedBy, ReviewedAt, RejectReason | Index `ExpiryDate` for the 60, 30 and 7 day reminders |
| `DoctorProfileChanges` | Platform | DoctorId, NewName, NewSpecialtyId, NewLicenseNumber, NewTitle, Status, ReviewedBy | The old values stay public until approval (spec 5.5). One pending request per doctor |
| `DoctorDirectoryProfiles` (not built: comes with search, and until then the page reads the tables above) | Platform | DoctorId (key), Slug, DisplayName, NormalizedName, SpecialtyId, Title, ImageId, IsVisible, CanBook, BlockReason | Public search reads this and `DirectoryLocations` only |
| `DirectoryLocations` | Platform | DoctorId, BranchId, GeoUnitId, GovernorateId, MarkazId | Index (MarkazId, DoctorId) |
| `ProfileReports` | Platform | DoctorId, Reason, Details, Status | Visitors can report a page (spec 6.4) |
| `StoredFiles` | Platform | Id (Guid), Category, TenantId, OwnerDoctorId, UploadedBy, ContentType, Size, Sha256, StoragePath | Downloads are checked by category. The path is never sent to the client |

`Doctors` is a Platform table on purpose: the platform team, the public page and the doctor all need the same row. Doctors only reach it through `ICurrentDoctor`.

**Application status**

```mermaid
stateDiagram-v2
    [*] --> Draft
    Draft --> LicenseReview : asks to publish
    LicenseReview --> Published : licence accepted
    LicenseReview --> LicenseRejected : licence rejected
    LicenseRejected --> LicenseReview : fixed and resent
    Published --> PaymentUnderReview : receipt uploaded
    PaymentUnderReview --> Published : receipt rejected
    Published --> Provisioning : payment recorded by staff
    PaymentUnderReview --> Provisioning : payment confirmed
    Provisioning --> Completed : tenant created
```

## 5. Plans, subscriptions and platform payments

| Table | Type | Main columns | Rules |
|---|---|---|---|
| `AbpEditions` (`SubscriptionPlan`) | Platform | Extends ABP `Edition`: NameAr, MonthlyPrice, IsActive, SortOrder | Limits are ABP features, not columns. A plan is taken off sale, never deleted |
| `Subscriptions` | Platform | TenantId, PlanId, State, PeriodStart, PeriodEnd, AnchorDay, RowVersion | Unique `TenantId`. Index (State, PeriodEnd). Expired is not a state: `PeriodEnd` is compared with today, so nothing depends on a job |
| `SubscriptionPeriods` | Platform | SubscriptionId, PaymentId, PlanId, StartDate, EndDate | Append only. Unique `PaymentId`: a payment extends the time once |
| `PlatformPayments` | Platform | DoctorId, PlanId, Months, Method, ReferenceNumber, Amount, ExpectedAmount, PaidOn, Note | Append only. Unique ReferenceNumber, whatever the method, stored without spaces and separators. Recorded by staff, by hand or by confirming a request |
| `PaymentRequests` | Platform | DoctorId, PlanId, Months, Method, ReferenceNumber, Amount, PaidOn, ReceiptFileId, Status, ReviewedAt, ReviewedByUserId, RejectReason, PaymentId, RowVersion | What a doctor says they transferred. Unique DoctorId while pending: one waits at a time. Unique `PaymentId` |
| `PlatformRefunds` | Platform | PlatformPaymentId, Amount, Method, ReferenceNumber, RefundedOn, Note | Append only. Only after a final rejection, always the whole payment, and one for each payment. Unique ReferenceNumber |

Recording the first payment and creating the clinic are one transaction, so a clinic exists completely or not at all and there is no job to retry. The doctor's own account moves to the clinic, with the same phone and password, and all its sessions end.

Rows of the clinic setup have a foreign key (`OwnerDoctorId`, `TenantId`) to `Doctors`, written as SQL in the migration, so a paid row can only belong to the doctor of that clinic.

ABP `Tenant` gets a `DoctorApplicationId` column, unique where not null. This guarantees one tenant per application even if payment is confirmed twice.

Features: `Nabda.MaxBranches`, `Nabda.MaxReceptionists`, `Nabda.AdvancedReports`, `Nabda.AdvancedProcedures`. Release 2 has `Nabda.MedicalRecords`, `Nabda.MedicalAttachments` and `Nabda.FollowUps` (D2).

A subscription starts as `PendingApproval` when the tenant is created. Doctors with no tenant have no subscription row, and the API reports them as `PendingPayment`.

## 6. Clinic setup

```mermaid
erDiagram
    Doctors ||--o{ Branches : owns
    Doctors ||--o{ Services : offers
    Branches ||--o{ ServiceBranches : has
    Services ||--o{ ServiceBranches : "offered at"
    Services ||--o| ProcedureRequirements : needs
    Branches ||--o{ ScheduleSessions : opens
    ScheduleSessions ||--o{ ScheduleBreaks : has
    ScheduleSessions ||--o{ SessionServices : limits
    Services ||--o{ SessionServices : "available in"
    Doctors ||--o{ ScheduleExceptions : "is away"
    GeoUnits ||--o{ Branches : locates
```

All **Owned** tables have `OwnerDoctorId` and a nullable `TenantId`. Payment only fills in `TenantId`; IDs do not change.

| Table | Type | Main columns | Rules |
|---|---|---|---|
| `Branches` | Owned | Name, Address, GeoUnitId, Latitude, Longitude, Phone, IsActive, InactiveReason, IsPublished | `InactiveReason` separates the doctor's choice from a plan limit |
| `Services` | Owned | NameAr, NameEn, Description, Type, Price, DurationMinutes, PaymentPolicy, DepositAmount, NeedsApproval, BookingEnabled, IsActive | |
| `ProcedureRequirements` | Owned | ServiceId (key), MinAge, MaxAge, Gender, GenderReason, ReferralRequired, Preparation, RequiredDocuments, RequiredTests | Only for procedures |
| `ServiceBranches` | Owned | ServiceId, BranchId | Unique pair |
| `ScheduleSessions` | Owned | BranchId, DayOfWeek, StartTime, EndTime, Mode, SlotMinutes, Capacity, ClinicReservedSlots, OnlineBookingEnabled, ValidFrom, ValidTo | An extra session is a row where `ValidFrom` equals `ValidTo`. Sessions of one doctor must not overlap, in any branch |
| `ScheduleBreaks` | Owned | ScheduleSessionId, StartTime, EndTime | Inside the session |
| `SessionServices` | Owned | ScheduleSessionId, ServiceId | No rows means all services of the branch |
| `ScheduleExceptions` | Owned | FromDate, ToDate, StartTime, EndTime, BranchId, Type, Reason | Leave or closure. A null branch means all branches |
| `DoctorSettings` | Clinic | AutoConfirm, MinNoticeMinutes, MaxDaysAhead, CancellationDeadlineHours (default 6, range 0 to 48), KeepDepositAfterDeadline, LateAfterMinutes (default 15), BookingPaused | Created with the tenant. One row per clinic |
| `ClinicPaymentAccounts` | Clinic | Method, AccountNumber, AccountName, IsActive, MonthlyLimit | The wallet and InstaPay details shown to patients, while active and below the limit of the month. What an account received is summed from `AppointmentPayments`. Missing from the spec |

Schedule modes: **Duration** gives each patient a start time. **DailyCapacity** gives a session without a start time. **Hybrid** gives start times and also limits the total.

## 7. Patients and booking

```mermaid
erDiagram
    Patients ||--o{ TenantPatients : "known to clinic as"
    Patients ||--o{ PatientConsents : gives
    Patients |o--o{ Patients : "guardian of"
    TenantPatients ||--o{ Appointments : books
    Branches ||--o{ Appointments : at
    Services ||--o{ Appointments : for
    ScheduleSessions ||--o{ Appointments : in
    Appointments ||--o{ AppointmentStatusHistories : logs
    AppointmentHolds |o--o| Appointments : "becomes"
    Appointments ||--o| QueueEntries : "waits in"
    QueueEntries ||--o{ QueueStatusHistories : logs
    Appointments ||--o{ AppointmentPayments : "paid by"
    AppointmentPayments ||--o{ PaymentVerificationLogs : logs
    AppointmentPayments ||--o{ PaymentRefunds : returns
```

| Table | Type | Main columns | Rules |
|---|---|---|---|
| `Patients` | Platform | UserId, FullName, NormalizedName, Phone, PhoneVerifiedAt. Later, with the first screen that needs them: DateOfBirth, Gender, Email, GuardianPatientId | Index (Phone, NormalizedName). **Not** unique, because families share numbers. A booking finds the patient by phone and name, under a lock on the phone |
| Consent texts | Files | `Nabda.Core/Patients/Consents`, with the version in `ConsentText` | Never edited after publishing: a new text is a new version |
| `PatientConsents` | Platform | PatientId, TextVersion, Channel (code or paper), Phone, WithdrawnAt. Later: PaperFileId | One for each booking the patient agreed in, saved with the patient in the transaction of the booking. It names no clinic |
| `PersonalDataRequests` | Platform | PatientId, Type, Status, DueDate, ClosedAt | Six working days to respond |
| `DataBreachIncidents` | Platform | DetectedAt, Description, AuthorityNotifiedAt, PeopleNotifiedAt | |
| `TenantPatients` | Clinic | PatientId, PatientNumber, FullName, NormalizedName, AdminNotes | Unique (TenantId, PatientId) and (TenantId, PatientNumber) |
| ~~`ClinicCounters`~~ | | | Not built: `PatientNumber` is the last number plus one, under a lock for each clinic |
| `AppointmentHolds` | Clinic | BranchId, ServiceId, ScheduleSessionId, LocalDate, StartTime, EndTime, Phone, TokenHash, ExpiresAt, AppointmentId | Index (TenantId, LocalDate, ExpiresAt) |
| `Appointments` | Clinic | See below | See below |
| `AppointmentStatusHistories` | Clinic | AppointmentId, Action, FromStatus, ToStatus, OldStart, NewStart, Reason, ActorType | Append only |
| `QueueEntries` | Clinic | AppointmentId, BranchId, ScheduleSessionId, QueueDate, QueueNumber, Status, CheckInTime, CalledTime, StartTime, EndTime, SkippedTime, IsUrgent, UrgentReason, SkipCount, RowVersion | Unique `AppointmentId`. Unique (TenantId, QueueDate, ScheduleSessionId, QueueNumber): a session belongs to one branch. Unique `TenantId` where status is InConsultation |
| `QueueStatusHistories` | Clinic | QueueEntryId, FromStatus, ToStatus | Append only |
| `AppointmentCharges` | Clinic | AppointmentId, Description, Amount, VoidedAt, VoidedByUserId, VoidReason, RowVersion | What was added to the price. Never deleted: a mistake is voided. `Appointments.ExtraCharges` is the sum of the others |
| `AppointmentPayments` | Clinic | AppointmentId, Method, PaymentAccountId (null if not known), Amount, Status (Waiting, Accepted, Rejected), ReferenceNumber, ReceiptFileId, SentBy, RejectReason, RowVersion | Unique (TenantId, Method, ReferenceNumber) where accepted. No Type column: the amount, the price and `DepositDue` say it |
| ~~`PaymentReceipts`~~ | | | Not built: a payment has one receipt, and another receipt is another payment |
| `PaymentVerificationLogs` | Clinic | AppointmentPaymentId, FromStatus, ToStatus, Reason | Append only |
| `PaymentRefunds` | Clinic | AppointmentPaymentId, Amount, Method, ReferenceNumber, Reason | Append only. Total refunds cannot exceed the payment, checked under the booking lock. The clinic keeps the paper that a patient signs for cash |

Clinic staff never query `Patients` directly. They start from `TenantPatients`, so they cannot see or search patients of other clinics.

### Appointments

| Column | Notes |
|---|---|
| Number | Eight random characters without look-alikes such as 0 and O. Unique across the platform. Random, so numbers cannot be guessed |
| TenantPatientId | Foreign key with TenantId. The person, in all clinics, is `TenantPatients.PatientId` |
| Language | Of the messages to the patient |
| BranchId, ServiceId, ScheduleSessionId | |
| LocalDate, StartTime, EndTime, StartUtc | Times are null for daily capacity and walk-in bookings |
| Status | Pending = 0, Confirmed = 1, ReschedulingPending = 2, Completed = 3, CancelledByDoctor = 4, CancelledByPatient = 5, NoShow = 6 |
| PaymentStatus | Unpaid, PendingVerification, PartiallyPaid, Paid, PartiallyRefunded, Refunded |
| Source, Type | Online, Reception or WalkIn. Regular, or FollowUp in Release 2 |
| UsesReservedSlot | Counts against `ClinicReservedSlots` |
| ServiceName, Price, Duration, CancellationDeadlineHours, KeepDeposit, Requirements | Copies taken at booking time. Later changes by the doctor do not affect them. Requirements is JSON with what the procedure asked and what the patient answered. Also on the hold, where it is checked |
| ContactedAt, ContactedByUserId | Who told the patient that the doctor will be away. Cleared when the appointment moves |
| DepositDue, KeepDeposit | What the patient had to transfer when they booked, and whether it is kept after the deadline. Also on the hold with CancellationDeadlineHours, so that nothing changes after they read it |
| ConfirmWhenPaid | The clinic confirms by itself, so accepting the payment confirms the appointment |
| KeepsPayment | Set when it is cancelled for the patient after the deadline and `KeepDeposit` applies. Otherwise the clinic owes the money back |
| RescheduleCount, RemindedAt, FollowUpRemindedAt, OriginalAppointmentId, RowVersion | |

**Last line of defence against double booking.** This index was tested on SQL Server 2022: it rejected a duplicate, and allowed cancelled bookings and bookings without a time.

```sql
CREATE UNIQUE INDEX UX_Appointments_Slot
ON Appointments (TenantId, StartUtc)
WHERE StartUtc IS NOT NULL AND IsDeleted = 0 AND Status IN (0, 1, 3);
```

It is on `StartUtc` because the local hour repeats when daylight saving ends.

It does not include a doctor column because each tenant is one doctor. It only catches identical start times. Overlaps are caught by the check inside the lock.

Other indexes: (TenantId, LocalDate, Status), (TenantId, TenantPatientId, LocalDate), (PatientId, LocalDate).

### Two differences from the spec

1. **No `Rescheduled` status.** A rescheduled appointment keeps its row and number, so the patient's tracking link still works. It returns to Confirmed, and the old time is kept in the history.
2. **`PartiallyPaid` is added.** The spec allows deposits and partial payments, but its status list cannot express them.

### Booking lock

Creating or extending a hold, confirming, rescheduling and walk-in booking all run in `BookingTransaction`, which takes these application locks in its transaction, in this order:

| Lock | Mode | Purpose |
|---|---|---|
| `Doctor:{DoctorId}` | Shared | Changes of the doctor's setup take it exclusive, so that no booking runs meanwhile |
| `Booking:{TenantId}:{yyyy-MM-dd}` (`BookingTransaction.DateLockName`) | Exclusive | One per date: the session date and every Egypt date the blocked time touches, earliest first |

Each waits at most 5 seconds; then nothing is saved and the patient is asked to try again. A deadlock repeats the work in a new transaction. Rescheduling passes the dates of both times. The locks are released on commit.

## 8. Messages and reliability

| Table | Type | Main columns | Rules |
|---|---|---|---|
| `OutboxMessages` | Platform | TenantId, EventType, PayloadJson, NextAttemptAt, Attempts, LockedUntil, ProcessedAt, LastError | Index `NextAttemptAt` where not processed. The payload holds IDs only |
| `NotificationTemplates` | Platform | EventType, Channel, Language, Body, IsActive | No medical information or specialty in SMS or WhatsApp |
| `NotificationLogs` | Platform | OutboxMessageId, TenantId, Channel, Provider, MaskedPhone, Status, ProviderMessageId, Cost | Unique (OutboxMessageId, Channel) stops repeat sending. `TenantId` records the clinic |
| `IdempotencyRecords` | Platform | Scope, Key, RequestHash, ResultReference, ExpiresAt | Unique (Scope, Key) |
| `SensitiveAccessLogs` | Platform | UserId, TenantId, EntityType, EntityId, Action | Append only. Used for documents and patient data, and later for medical records |
| `PersonalDataRequests` | Platform | UserId, FullName, Phone, Kind, Details, DueOn, ClosedAt, Answer | Index (ClosedAt, DueOn). Names no clinic |
| `DataBreachIncidents` | Platform | DiscoveredAt, Description, AffectedPeople, Measures, AuthorityToldAt, PeopleToldAt, ClosedAt | The deadlines are computed: 72 hours, then 3 working days |

`NotificationTemplates` holds only the texts that platform staff have replaced. The defaults are in the language files.

OTP messages are the exception to the outbox. The code is sent directly after the transaction commits, because the code is not stored.

## 9. Release 2

### Medical records

| Table | Type | Main columns | Rules |
|---|---|---|---|
| `MedicalRecords` | Clinic | TenantPatientId, VersionNumber | One for each patient of the clinic |
| `MedicalRecordVersions` | Clinic | MedicalRecordId, VersionNumber, History, ChronicDiseases, Allergies, CurrentMedications, Notes | Append only |
| `MedicalVisits` | Clinic | AppointmentId, TenantPatientId, VersionNumber, IsVoided | One for each appointment, from the moment that the patient is with the doctor |
| `MedicalVisitVersions` | Clinic | MedicalVisitId, VersionNumber, Complaint, Diagnosis, Notes, Treatment, MedicinesJson, Recommendations, RecommendedFollowUpDate, IsVoided, VoidReason | Append only |
| `MedicalAttachments` | Clinic | TenantPatientId, MedicalVisitId, FileId, Title, RemovedAt, RemovedReason | A removed file stays stored, and nobody can open it |

- `TenantPatients` gets DateOfBirth, Gender, Address, OtherPhone and a RowVersion. The mobile number stays in `Patients`, because it belongs to the patient.
- Saving never overwrites: it adds a version. It sends the version that was on the screen, and is refused if another one counts by now. The lock is `Medical:{TenantPatientId}`.
- Each reading and change is written to `SensitiveAccessLogs`. The text is never in the ordinary audit log.
- What the plan includes limits writing only. What is already written stays readable.

### Prepared for the later phases


- **Follow-ups:** a follow-up is an appointment with `Type` FollowUp and `OriginalAppointmentId`, which a check constraint keeps together.
  - `FollowUpPolicies` (one for each service, same id) and `FollowUpPolicyBranches`: what the doctor allows. No branches means all of them.
  - `FollowUpEntitlements` (one for each completed visit): number, last day, price, duration and payment as they were on that day. Later changes of the policy do not touch them.
  - The number used is counted from the appointments under a lock on the original appointment, and is not stored.
- **Notifications in the portal and the patient's account:** in ABP's `AbpTenantNotifications` (one row for each message, with its kind and data but no text) and `AbpUserNotifications` (one row for each reader). The ID of the first comes from the outbox message, so the same message is written once. Rows of patients and platform staff have no `TenantId`. Rows are deleted after 90 days.
- **Emergency absence:** from one moment to another, unlike `ScheduleExceptions`, whose times repeat on each date. An appointment it touches becomes `ReschedulingPending` and holds no time.
  - `EmergencyClosureEvents`: reason, start, end, the end as first recorded, and whether it was cancelled. `EmergencyClosureTargets`: its branches or sessions. None means everything.
  - `EmergencyClosureAppointments`: one row for each appointment it touched, with the old place, when the patient was told, the outcome, who decided and the new place. An appointment has at most one open row, which a unique index keeps. The patient's answer of the spec (EmergencyPatientResponses) is in this row, because there is only one.
  - `EmergencyRescheduleOffers`: the times suggested to the patient. Rows are only added.
  - Recording takes the doctor's lock alone, so no booking can come in between. Bookings share that lock.
- **Offline:** the browser keeps its own encrypted copy. The server keeps which browsers may, and what each of them sent.
  - `RegisteredDevices`: a browser of the clinic, with its public key, status, branch, the code in front of its queue numbers, and whether it may book. Only one approved device of a branch may. `PackageIssuedAt`, `LastContactAt` and `PendingCount` tell whether it may be working without internet now; `IgnoredCount` is the part of the pending work that the doctor does not want to wait for.
  - `SyncOperations`: one row for each thing that was done offline, append only. The ID that the device gave it is unique, so the same work sent again is not done again. It is written in the transaction of the change itself.
  - `SyncConflicts`: what could not be applied, with all that was sent, until someone decides. `IsMedical` marks what only those who may read records see.
  - `QueueEntries.OfflineNumber`: the number that a patient got from a device offline, starting with the code of the device. It is shown as F1001 instead of `QueueNumber`.

## 10. Build order

Each group is one migration, reviewed before the next begins.

| Group | Tables | Phase |
|---|---|---|
| 1 | `UserType`, RefreshTokens, OtpCodes, StoredFiles, OutboxMessages, NotificationTemplates, NotificationLogs, IdempotencyRecords, SensitiveAccessLogs, Specialties, GeoUnits | 2 and 3 |
| 2 | Doctors, DoctorApplications, DoctorDocuments, DoctorProfileChanges | 4 |
| 3 | Branches, Services, ProcedureRequirements, ServiceBranches | 5 and 6 |
| 4 | ScheduleSessions, ScheduleBreaks, SessionServices, ScheduleExceptions, DoctorSettings, AppointmentHolds, Appointments, AppointmentStatusHistories | 7 |
| 5 | DoctorDirectoryProfiles, DirectoryLocations, ProfileReports | 8 |
| 6 | `AbpEditions` plan columns, Subscriptions, SubscriptionPeriods, PlatformPayments, PaymentRequests, `Tenant.DoctorApplicationId`, PlatformRefunds | 9 |
| 7 | Patients, TenantPatients and PatientConsents (built with guest booking). Later: PersonalDataRequests, DataBreachIncidents | 11 |
| 8 | ClinicPaymentAccounts, AppointmentPayments, PaymentVerificationLogs, PaymentRefunds | 12 |
| 9 | QueueEntries and QueueStatusHistories (built with the reception) | 13 |
| 10 | MedicalRecords, MedicalRecordVersions, MedicalVisits, MedicalVisitVersions, MedicalAttachments, and the new columns of TenantPatients | 15 |
| 11 | FollowUpPolicies, FollowUpPolicyBranches, FollowUpEntitlements | 16 |
| 12 | EmergencyClosureEvents, EmergencyClosureTargets, EmergencyClosureAppointments, EmergencyRescheduleOffers | 17 |
| 13 | AppointmentCharges, and Appointments.ExtraCharges | 21 |
