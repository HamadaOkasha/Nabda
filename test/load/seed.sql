-- Turns a database with one invented clinic into one with @Clinics clinics and a year of invented appointments.
-- Only for a database that is called NabdaLoad. All names and phone numbers are made up.
SET NOCOUNT ON; SET XACT_ABORT ON; SET QUOTED_IDENTIFIER ON; SET ANSI_NULLS ON;
IF DB_NAME() <> 'NabdaLoad' THROW 50000, 'Run this only in the database NabdaLoad.', 1;

DECLARE @Clinics int = 500, @PatientsPerClinic int = 200, @PerDay int = 7, @K int = 100000;
DECLARE @Doctor int = (SELECT MIN(Id) FROM Doctors), @Tenant int, @User bigint;
SELECT @Tenant = TenantId, @User = UserId FROM Doctors WHERE Id = @Doctor;

SELECT TOP (@Clinics - 1) N = CAST(ROW_NUMBER() OVER (ORDER BY (SELECT 1)) AS int) INTO #N FROM sys.all_columns a, sys.all_columns b;

-- Each copy has the IDs of the first clinic plus N * @K, so what points at a copied row is moved by the same amount
DECLARE @Copy TABLE (Ordinal int IDENTITY, Name sysname, Filter nvarchar(400));
INSERT @Copy (Name, Filter) VALUES
    ('AbpUsers', 'Id = @User'), ('AbpTenants', 'Id = @Tenant'), ('AbpUserAccounts', 'UserId = @User'),
    ('AbpRoles', 'TenantId = @Tenant'), ('AbpUserRoles', 'UserId = @User'),
    ('Doctors', 'Id = @Doctor'), ('DoctorApplications', 'DoctorId = @Doctor'), ('DoctorDocuments', 'DoctorId = @Doctor'),
    ('DoctorSettings', 'TenantId = @Tenant'), ('Branches', 'TenantId = @Tenant'), ('Services', 'TenantId = @Tenant'),
    ('ServiceBranches', 'TenantId = @Tenant'), ('ProcedureRequirements', 'TenantId = @Tenant'),
    ('ScheduleSessions', 'TenantId = @Tenant'), ('PlatformPayments', 'DoctorId = @Doctor'),
    ('Subscriptions', 'TenantId = @Tenant'),
    ('SubscriptionPeriods', 'SubscriptionId IN (SELECT Id FROM Subscriptions WHERE TenantId = @Tenant)');

DECLARE @Name sysname, @Filter nvarchar(400), @Columns nvarchar(max), @Values nvarchar(max), @Sql nvarchar(max);
SELECT @Sql = STRING_AGG(CAST('ALTER TABLE ' + Name + ' NOCHECK CONSTRAINT ALL;' AS nvarchar(max)), ' ') FROM @Copy; EXEC (@Sql);

DECLARE tables CURSOR LOCAL FAST_FORWARD FOR SELECT Name, Filter FROM @Copy ORDER BY Ordinal;
OPEN tables; FETCH NEXT FROM tables INTO @Name, @Filter;
WHILE @@FETCH_STATUS = 0
BEGIN
    SELECT @Columns = STRING_AGG(CAST(QUOTENAME(c.name) AS nvarchar(max)), ','),
           @Values = STRING_AGG(CAST(CASE
               WHEN @Name = 'AbpUsers' AND c.name = 'PhoneNumber' OR @Name = 'AbpUsers' AND c.name LIKE '%UserName' OR @Name = 'AbpUserAccounts' AND c.name = 'UserName'
                   THEN IIF(c.name = 'PhoneNumber', '''+2012''', IIF(c.name LIKE 'Normalized%', '''D.2012''', '''d.2012''')) + ' + RIGHT(''00000000'' + CAST(n.N AS varchar(9)), 8)'
               WHEN c.name IN ('EmailAddress', 'NormalizedEmailAddress') THEN 'CONCAT(''load'', n.N, ''@test.invalid'')'
               WHEN @Name = 'AbpTenants' AND c.name = 'TenancyName' OR @Name = 'Doctors' AND c.name = 'Slug' THEN 'CONCAT(''load-'', n.N)'
               WHEN @Name = 'Doctors' AND c.name = 'LicenseNumber' THEN 'CONCAT(''LOAD'', n.N)'
               WHEN @Name = 'Doctors' AND c.name = 'SpecialtyId' THEN '(SELECT Id FROM Specialties WHERE IsActive = 1 ORDER BY Id OFFSET n.N % 20 ROWS FETCH NEXT 1 ROWS ONLY)'
               WHEN @Name = 'Branches' AND c.name = 'GeoUnitId' THEN '(SELECT Id FROM GeoUnits WHERE [Level] = 3 AND IsActive = 1 ORDER BY Id OFFSET n.N % 9 ROWS FETCH NEXT 1 ROWS ONLY)'
               WHEN c.name = 'ReferenceNumber' THEN 'NULL'
               WHEN c.is_identity = 1 OR c.name = 'TenantId' OR @Name = 'ProcedureRequirements' AND c.name = 'ServiceId' OR k.Moves = 1
                    OR c.name IN ('RoleId', 'PaymentId') OR @Name = 'AbpUserAccounts' AND c.name = 'UserId'
                   THEN 't.' + QUOTENAME(c.name) + ' + n.N * @K'
               ELSE 't.' + QUOTENAME(c.name) END AS nvarchar(max)), ',')
    FROM sys.columns c JOIN sys.types y ON y.user_type_id = c.user_type_id
    OUTER APPLY (SELECT TOP 1 Moves = 1 FROM sys.foreign_key_columns f JOIN @Copy r ON r.Name = OBJECT_NAME(f.referenced_object_id)
        WHERE f.parent_object_id = c.object_id AND f.parent_column_id = c.column_id
          AND c.name NOT IN ('CreatorUserId', 'LastModifierUserId', 'DeleterUserId')) k
    WHERE c.object_id = OBJECT_ID(@Name) AND y.name <> 'timestamp' AND c.is_computed = 0;

    SET @Sql = IIF(OBJECTPROPERTY(OBJECT_ID(@Name), 'TableHasIdentity') = 1, 'SET IDENTITY_INSERT ' + @Name + ' ON; ', '')
        + 'INSERT ' + @Name + ' (' + @Columns + ') SELECT ' + @Values + ' FROM ' + @Name + ' t CROSS JOIN #N n WHERE t.' + @Filter + ';'
        + IIF(OBJECTPROPERTY(OBJECT_ID(@Name), 'TableHasIdentity') = 1, ' SET IDENTITY_INSERT ' + @Name + ' OFF;', '');
    EXEC sp_executesql @Sql, N'@User bigint, @Tenant int, @Doctor int, @K int', @User, @Tenant, @Doctor, @K;
    FETCH NEXT FROM tables INTO @Name, @Filter;
END;
CLOSE tables;

-- Checks every copied row
SELECT @Sql = STRING_AGG(CAST('ALTER TABLE ' + Name + ' WITH CHECK CHECK CONSTRAINT ALL;' AS nvarchar(max)), ' ') FROM @Copy; EXEC (@Sql);
INSERT DoctorSlugs (DoctorId, Slug, CreationTime) SELECT Id, Slug, SYSUTCDATETIME() FROM Doctors WHERE Slug LIKE 'load-%';

-- Patients of the copies
SELECT TOP (@PatientsPerClinic) P = CAST(ROW_NUMBER() OVER (ORDER BY (SELECT 1)) AS int) INTO #P FROM sys.all_columns;
SET IDENTITY_INSERT Patients ON;
INSERT Patients (Id, CreationTime, FullName, NormalizedName, Phone)
SELECT n.N * @K + p.P, SYSUTCDATETIME(), CONCAT(N'مريض ', p.P, N' تجريبي'), CONCAT(N'مريض ', p.P, N' تجريبي'), '+2015' + RIGHT('00000000' + CAST(n.N * 1000 + p.P AS varchar(9)), 8)
FROM #N n CROSS JOIN #P p;
SET IDENTITY_INSERT Patients OFF; SET IDENTITY_INSERT TenantPatients ON;
INSERT TenantPatients (Id, TenantId, PatientId, PatientNumber, CreationTime, FullName, NormalizedName)
SELECT Id, @Tenant + Id / @K * @K, Id, Id % @K, CreationTime, FullName, NormalizedName FROM Patients WHERE Id > @K;
SET IDENTITY_INSERT TenantPatients OFF;

-- Appointments from 330 days ago to 13 days ahead, in the morning session, from 8 o'clock
SELECT Date = DATEADD(day, v.D - 330, CAST(SYSUTCDATETIME() AS date)) INTO #D
FROM (SELECT TOP (344) D = CAST(ROW_NUMBER() OVER (ORDER BY (SELECT 1)) AS int) - 1 FROM sys.all_columns) v;
SELECT s.Id SessionId, s.DayOfWeek, s.BranchId INTO #S FROM ScheduleSessions s WHERE s.TenantId = @Tenant AND s.Mode = 0;
DECLARE @Service int, @ServiceName nvarchar(128), @Price decimal(18, 2);
SELECT TOP 1 @Service = Id, @ServiceName = NameAr, @Price = Price FROM Services WHERE TenantId = @Tenant AND Type = 1 ORDER BY Id;

DECLARE @From int = 1;
WHILE @From < @Clinics
BEGIN
    INSERT Appointments (Number, Status, PaymentStatus, Source, Type, ServiceName, DurationMinutes, BufferMinutes,
        CancellationDeadlineHours, KeepDeposit, RescheduleCount, CreationTime, IsDeleted, TenantId, DoctorId, BranchId, ServiceId,
        ScheduleSessionId, SessionDate, LocalDate, StartTime, EndTime, StartUtc, EndUtc, BlockedUntilUtc, UsesReservedSlot, Price,
        Language, TenantPatientId, ConfirmWhenPaid, DepositDue, KeepsPayment)
    SELECT 'L' + RIGHT('0000000' + CAST(((n.N * 344 + DATEDIFF(day, DATEADD(day, -330, CAST(SYSUTCDATETIME() AS date)), d.Date)) * @PerDay + i.I) AS varchar(9)), 7),
        CASE WHEN d.Date >= CAST(SYSUTCDATETIME() AS date) THEN 1 WHEN (n.N + i.I) % 12 = 0 THEN 6 ELSE 3 END,
        0, 1 + i.I % 2, 1, @ServiceName, 15, 0, 6, 0, 0, DATEADD(day, -3, u.StartUtc), 0,
        @Tenant + n.N * @K, @Doctor + n.N * @K, s.BranchId + n.N * @K, @Service + n.N * @K, s.SessionId + n.N * @K,
        d.Date, d.Date, CAST(l.Local AS time), CAST(DATEADD(minute, 15, l.Local) AS time),
        u.StartUtc, DATEADD(minute, 15, u.StartUtc), DATEADD(minute, 15, u.StartUtc), 0, @Price, 'ar',
        n.N * @K + 1 + (DATEDIFF(day, '2020-01-01', d.Date) * @PerDay + i.I) % @PatientsPerClinic, 0, 0, 0
    FROM #N n CROSS JOIN #D d
    CROSS JOIN (SELECT TOP (@PerDay) I = CAST(ROW_NUMBER() OVER (ORDER BY (SELECT 1)) AS int) - 1 FROM sys.all_columns) i
    JOIN #S s ON s.DayOfWeek = DATEDIFF(day, '1900-01-07', d.Date) % 7
    CROSS APPLY (SELECT DATEADD(minute, 480 + 15 * i.I, CAST(d.Date AS datetime2)) Local) l
    CROSS APPLY (SELECT CAST(l.Local AT TIME ZONE 'Egypt Standard Time' AT TIME ZONE 'UTC' AS datetime2) StartUtc) u
    WHERE n.N BETWEEN @From AND @From + 49;
    SET @From += 50;
END;
EXEC sp_updatestats;
SELECT Doctors = (SELECT COUNT(*) FROM Doctors), Patients = (SELECT COUNT(*) FROM Patients), Appointments = (SELECT COUNT(*) FROM Appointments);
