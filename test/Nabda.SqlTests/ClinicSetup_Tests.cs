using Abp.Domain.Entities;
using Abp.Domain.Uow;
using Abp.EntityFrameworkCore;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization.Users;
using Nabda.Branches;
using Nabda.Data;
using Nabda.Doctors;
using Nabda.EntityFrameworkCore;
using Nabda.FollowUps;
using Nabda.Geography;
using Nabda.MultiTenancy;
using Nabda.Scheduling;
using Nabda.Services;
using Nabda.Specialties;
using Nabda.Subscriptions;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.SqlTests;

public class ClinicSetup_Tests : NabdaSqlTestBase
{
    public ClinicSetup_Tests(SqlTestFixture fixture)
        : base(fixture)
    {
    }

    [Fact]
    public async Task Times_Read_From_The_Database_Should_Be_Utc_And_Fit_The_Slot_Calculator()
    {
        var owner = await CreateSetupAsync(paid: true);

        var request = await ActAsync(owner, async context =>
        {
            var session = await context.ScheduleSessions.AsNoTracking().Include(s => s.Breaks).Include(s => s.Services)
                .SingleAsync(s => s.Id == owner.Session.Id);
            session.CreationTime.Kind.ShouldBe(DateTimeKind.Utc);

            // As a query for bookings would read them: a projection, and a nullable column
            var times = await context.ScheduleSessions.Where(s => s.Id == session.Id)
                .Select(s => new { s.CreationTime, Nullable = (DateTime?)s.CreationTime })
                .SingleAsync();
            times.CreationTime.Kind.ShouldBe(DateTimeKind.Utc);
            times.Nullable.Value.Kind.ShouldBe(DateTimeKind.Utc);

            return new SlotRequest
            {
                Branch = new SlotBranch(owner.Branch.Id, true, true),
                Service = new SlotService(owner.Service.Id, 20, 0, true, true, new[] { owner.Branch.Id }),
                Sessions = new[] { session },
                Exceptions = await context.ScheduleExceptions.AsNoTracking()
                    .Where(e => e.OwnerDoctorId == owner.DoctorId).ToListAsync(),
                Bookings = new[]
                {
                    new SlotBooking(session.Id, new DateOnly(2030, 1, 7), times.CreationTime, times.Nullable, false)
                },
                NowUtc = times.CreationTime,
                Channel = SlotChannel.Clinic
            };
        });

        var monday = new DateOnly(2030, 1, 7);
        Should.NotThrow(() => SlotCalculator.GetSlots(request, monday, monday));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_Row_Should_Not_Refer_To_Another_Doctors_Row(bool paid)
    {
        var theirs = await CreateSetupAsync(paid);
        var mine = await CreateSetupAsync(paid);
        var theirBareService = await ActAsync(theirs, async context =>
        {
            var service = NewService(theirs);
            context.Add(service);
            await context.SaveChangesAsync();
            return service.Id;
        });

        var links = new Func<object>[]
        {
            () => new ServiceBranch { ServiceId = theirs.Service.Id, BranchId = mine.Branch.Id },
            () => new ServiceBranch { ServiceId = mine.Service.Id, BranchId = theirs.Branch.Id },
            () => new ProcedureRequirement { Id = theirBareService },
            () => new FollowUpPolicy { Id = theirBareService, MaxCount = 1, ValidityDays = 1, DurationMinutes = 5 },
            () => new FollowUpPolicyBranch { ServiceId = mine.Service.Id, BranchId = theirs.Branch.Id },
            () => NewSession(theirs.Branch.Id),
            () => new ScheduleBreak { ScheduleSessionId = theirs.Session.Id, StartTime = At(10), EndTime = At(11) },
            () => new SessionService { ScheduleSessionId = theirs.Session.Id, ServiceId = mine.Service.Id },
            () => new SessionService { ScheduleSessionId = mine.Session.Id, ServiceId = theirs.Service.Id },
            () => NewException(e => e.BranchId = theirs.Branch.Id),
            () => NewException(e => e.ScheduleSessionId = theirs.Session.Id)
        };

        foreach (var link in links)
        {
            var row = link();
            var exception = await Should.ThrowAsync<DbUpdateException>(() => AddAsync(mine, row));
            exception.InnerException.ShouldBeOfType<SqlException>().Number.ShouldBe(547, row.GetType().Name);
        }
    }

    [Fact]
    public async Task Provisioning_Should_Move_Every_Owned_Table_To_The_Clinic_At_Once()
    {
        var owner = await CreateSetupAsync(paid: false);
        var tenantId = await CreateTenantAsync();

        var moved = await InUnitOfWorkAsync(async () =>
        {
            var unitOfWork = Resolve<IUnitOfWorkManager>().Current;
            using (unitOfWork.SetTenantId(tenantId))
            {
                var context = await ContextAsync();
                (await context.Doctors.SingleAsync(d => d.Id == owner.DoctorId)).TenantId = tenantId;
                await unitOfWork.SaveChangesAsync();
                await Resolve<IOwnedRowsMover>().MoveToCurrentTenantAsync(owner.DoctorId);

                return (await OwnedRowsAsync(context, owner.DoctorId)).ToDictionary(t => t.Key, t => t.Value.Count);
            }
        });

        // A new owned table must be added to the setup of this test
        moved.Where(t => t.Value == 0).Select(t => t.Key.Name).ShouldBeEmpty();

        var clinic = owner with { TenantId = tenantId };
        var seen = await ActAsync(clinic, async context =>
            (await OwnedRowsAsync(context, owner.DoctorId, filtered: true)).ToDictionary(t => t.Key, t => t.Value.Count));
        seen.ShouldBe(moved);
    }

    [Fact]
    public async Task Database_Should_Refuse_Values_Out_Of_Range()
    {
        var owner = await CreateSetupAsync(paid: true);

        await ShouldFailOnAsync("CK_Services_DurationMinutes", owner, NewService(owner, s => s.DurationMinutes = 4));
        await ShouldFailOnAsync("CK_Services_DurationMinutes", owner, NewService(owner, s => s.DurationMinutes = 481));
        await ShouldFailOnAsync("CK_Services_BufferMinutes", owner, NewService(owner, s => s.BufferMinutes = 121));
        await ShouldFailOnAsync("CK_Services_Price", owner, NewService(owner, s => s.Price = -1));
        await ShouldFailOnAsync("CK_Services_DepositAmount", owner, NewService(owner, s => s.DepositAmount = 100.01m));
        await AddAsync(owner, NewService(owner, s =>
        {
            s.DurationMinutes = 480;
            s.BufferMinutes = 120;
            s.DepositAmount = s.Price;
        }));

        ScheduleSession Session(Action<ScheduleSession> change)
        {
            var session = NewSession(owner.Branch.Id);
            change(session);
            return session;
        }

        await ShouldFailOnAsync("CK_ScheduleSessions_Times", owner, Session(s => s.EndTime = s.StartTime));
        await ShouldFailOnAsync("CK_ScheduleSessions_ValidTo", owner, Session(s => s.ValidTo = s.ValidFrom.AddDays(-1)));
        await ShouldFailOnAsync("CK_ScheduleSessions_SlotMinutes", owner, Session(s => s.SlotMinutes = 4));
        await ShouldFailOnAsync("CK_ScheduleSessions_SlotMinutes", owner, Session(s => s.SlotMinutes = 241));
        await ShouldFailOnAsync("CK_ScheduleSessions_Capacity", owner, Session(s => s.Capacity = 5));
        await ShouldFailOnAsync("CK_ScheduleSessions_Capacity", owner, Session(s => s.Mode = ScheduleMode.Hybrid));
        await ShouldFailOnAsync("CK_ScheduleSessions_ClinicReservedSlots", owner, Session(s =>
        {
            s.Mode = ScheduleMode.Hybrid;
            s.Capacity = 5;
            s.ClinicReservedSlots = 6;
        }));
        await AddAsync(owner, Session(s =>
        {
            s.Mode = ScheduleMode.DailyCapacity;
            s.SlotMinutes = 0;
            s.Capacity = 5;
            s.ClinicReservedSlots = 5;
        }));

        await ShouldFailOnAsync("CK_ScheduleExceptions_Dates", owner, NewException(e => e.ToDate = e.FromDate.AddDays(-1)));
        await ShouldFailOnAsync("CK_ScheduleExceptions_Times", owner, NewException(e => e.StartTime = At(9)));

        await ShouldFailOnAsync("CK_DoctorSettings_CancellationDeadlineHours", owner,
            new DoctorSettings { CancellationDeadlineHours = 49 });
        await ShouldFailOnAsync("CK_DoctorSettings_NotNegative", owner, new DoctorSettings { MinNoticeMinutes = -1 });
    }

    [Fact]
    public async Task Database_Should_Keep_Links_And_Clinic_Settings_Unique()
    {
        var owner = await CreateSetupAsync(paid: true);
        ServiceBranch Branch() => new() { ServiceId = owner.Service.Id, BranchId = owner.Branch.Id };
        SessionService Session() => new() { ScheduleSessionId = owner.Session.Id, ServiceId = owner.Service.Id };

        await ShouldFailOnAsync("IX_ServiceBranches_ServiceId_BranchId", owner, Branch());
        await ShouldFailOnAsync("IX_SessionServices_ScheduleSessionId_ServiceId", owner, Session());

        // A removed link can be added again
        await ActAsync(owner, async context =>
        {
            context.RemoveRange(await context.ServiceBranches.ToListAsync());
            context.RemoveRange(await context.SessionServices.ToListAsync());
            return true;
        });
        await AddAsync(owner, Branch());
        await AddAsync(owner, Session());

        await AddAsync(owner, new DoctorSettings());
        await ShouldFailOnAsync("IX_DoctorSettings_TenantId", owner, new DoctorSettings());
    }

    private record Setup(int DoctorId, int? TenantId, Branch Branch, Service Service, ScheduleSession Session);

    private record FakeDoctor(int? DoctorId) : ICurrentDoctor;

    /// <summary>A doctor with one row or more in every owned table, before or after payment.</summary>
    private async Task<Setup> CreateSetupAsync(bool paid)
    {
        var name = "d" + Guid.NewGuid().ToString("N");
        int? tenantId = paid ? await CreateTenantAsync() : null;

        var (doctorId, geoUnitId) = await InUnitOfWorkAsync(async () =>
        {
            var context = await ContextAsync();
            var user = new User
            {
                UserName = name, NormalizedUserName = name.ToUpperInvariant(), Name = "Test", Surname = "Doctor",
                EmailAddress = name + "@test.invalid", NormalizedEmailAddress = (name + "@TEST.INVALID").ToUpperInvariant(),
                Password = "not-used"
            };
            var specialty = new Specialty { NameAr = name, NameEn = name, NormalizedName = name };
            var geoUnit = new GeoUnit { Level = GeoLevel.Markaz, NameAr = name, NameEn = name, NormalizedName = name };
            context.AddRange(user, specialty, geoUnit);
            await context.SaveChangesAsync();

            var doctor = new Doctor
            {
                UserId = user.Id, TenantId = tenantId, Slug = name, FullName = name, NormalizedName = name,
                SpecialtyId = specialty.Id
            };
            context.Add(doctor);
            await context.SaveChangesAsync();

            return (doctor.Id, geoUnit.Id);
        });

        var owner = new Setup(doctorId, tenantId, null, null, null);
        return await ActAsync(owner, async context =>
        {
            var branch = Own(owner, new Branch { Name = "b", Address = "a", GeoUnitId = geoUnitId });
            var service = NewService(owner);
            context.AddRange(branch, service);
            await context.SaveChangesAsync();

            var session = Own(owner, NewSession(branch.Id));
            context.Add(session);
            context.Add(Own(owner, new ServiceBranch { ServiceId = service.Id, BranchId = branch.Id }));
            context.Add(Own(owner, new ProcedureRequirement { Id = service.Id }));
            context.Add(Own(owner, new FollowUpPolicy { Id = service.Id, MaxCount = 1, ValidityDays = 1, DurationMinutes = 5 }));
            context.Add(Own(owner, new FollowUpPolicyBranch { ServiceId = service.Id, BranchId = branch.Id }));
            await context.SaveChangesAsync();

            context.Add(Own(owner, new ScheduleBreak { ScheduleSessionId = session.Id, StartTime = At(10), EndTime = At(11) }));
            context.Add(Own(owner, new SessionService { ScheduleSessionId = session.Id, ServiceId = service.Id }));
            context.Add(Own(owner, NewException(e =>
            {
                e.BranchId = branch.Id;
                e.ScheduleSessionId = session.Id;
            })));

            return owner with { Branch = branch, Service = service, Session = session };
        });
    }

    private static TEntity Own<TEntity>(Setup owner, TEntity row)
        where TEntity : IHasOwnerDoctor
    {
        row.OwnerDoctorId = owner.DoctorId;
        row.TenantId = owner.TenantId;
        return row;
    }

    private static Service NewService(Setup owner, Action<Service> change = null)
    {
        var service = Own(owner, new Service
        {
            NameAr = "s", Type = ServiceType.Procedure, Price = 100, DurationMinutes = 5
        });
        change?.Invoke(service);
        return service;
    }

    private static ScheduleSession NewSession(int branchId)
    {
        return new ScheduleSession
        {
            BranchId = branchId, DayOfWeek = DayOfWeek.Monday, StartTime = At(9), EndTime = At(13), SlotMinutes = 20,
            ValidFrom = new DateOnly(2030, 1, 1)
        };
    }

    private static ScheduleException NewException(Action<ScheduleException> change)
    {
        var exception = new ScheduleException { FromDate = new DateOnly(2030, 2, 1), ToDate = new DateOnly(2030, 2, 2) };
        change(exception);
        return exception;
    }

    private static TimeOnly At(int hour) => new(hour, 0);

    private async Task ShouldFailOnAsync(string constraint, Setup owner, object row)
    {
        var exception = await Should.ThrowAsync<DbUpdateException>(() => AddAsync(owner, row));
        exception.InnerException.Message.ShouldContain(constraint);
    }

    /// <summary>Adds the row as this doctor or clinic, whose it becomes.</summary>
    private Task<bool> AddAsync(Setup owner, object row)
    {
        return ActAsync(owner, context =>
        {
            switch (row)
            {
                case IHasOwnerDoctor owned:
                    Own(owner, owned);
                    break;
                case IClinicData clinic:
                    clinic.TenantId = owner.TenantId.Value;
                    break;
            }

            context.Add(row);
            return Task.FromResult(true);
        });
    }

    private Task<T> ActAsync<T>(Setup owner, Func<NabdaDbContext, Task<T>> work)
    {
        return InUnitOfWorkAsync(async () =>
        {
            var unitOfWork = Resolve<IUnitOfWorkManager>().Current;
            using (unitOfWork.SetTenantId(owner.TenantId))
            {
                var context = await ContextAsync();
                context.CurrentDoctor = new FakeDoctor(owner.TenantId == null ? owner.DoctorId : null);

                var result = await work(context);
                await unitOfWork.SaveChangesAsync();
                return result;
            }
        });
    }

    private static async Task<Dictionary<Type, List<IHasOwnerDoctor>>> OwnedRowsAsync(
        NabdaDbContext context, int doctorId, bool filtered = false)
    {
        var load = typeof(ClinicSetup_Tests).GetMethod(nameof(LoadAsync), BindingFlags.NonPublic | BindingFlags.Static);
        var result = new Dictionary<Type, List<IHasOwnerDoctor>>();
        var types = context.Model.GetEntityTypes().Select(t => t.ClrType)
            .Where(t => typeof(IHasOwnerDoctor).IsAssignableFrom(t) && t.Assembly == typeof(Branch).Assembly);

        foreach (var type in types)
        {
            result[type] = await (Task<List<IHasOwnerDoctor>>)load.MakeGenericMethod(type)
                .Invoke(null, new object[] { context, doctorId, filtered });
        }

        return result;
    }

    private static async Task<List<IHasOwnerDoctor>> LoadAsync<TEntity>(NabdaDbContext context, int doctorId, bool filtered)
        where TEntity : class, IHasOwnerDoctor
    {
        var set = filtered ? context.Set<TEntity>() : context.Set<TEntity>().IgnoreQueryFilters();

        return (await set.ToListAsync()).Cast<IHasOwnerDoctor>().Where(r => r.OwnerDoctorId == doctorId).ToList();
    }

    private Task<int> CreateTenantAsync()
    {
        var name = "t" + Guid.NewGuid().ToString("N");

        return InUnitOfWorkAsync(async () =>
        {
            var context = await ContextAsync();
            var tenant = new Tenant(name, name);
            context.Add(tenant);
            await context.SaveChangesAsync();
            return tenant.Id;
        });
    }

    private Task<NabdaDbContext> ContextAsync()
    {
        return Resolve<IDbContextProvider<NabdaDbContext>>().GetDbContextAsync();
    }
}
