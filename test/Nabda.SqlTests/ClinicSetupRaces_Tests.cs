using Abp.Application.Services.Dto;
using Abp.Authorization;
using Abp.Domain.Repositories;
using Abp.Domain.Uow;
using Abp.EntityFrameworkCore;
using Abp.Runtime.Session;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization.Users;
using Nabda.Branches;
using Nabda.Branches.Dto;
using Nabda.Doctors;
using Nabda.Dto;
using Nabda.EntityFrameworkCore;
using Nabda.EntityFrameworkCore.Seed.Host;
using Nabda.Geography;
using Nabda.Locking;
using Nabda.MultiTenancy;
using Nabda.Scheduling;
using Nabda.Scheduling.Dto;
using Nabda.Services;
using Nabda.Services.Dto;
using Nabda.Specialties;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.SqlTests;

/// <summary>The limits, locks and links of branches and services, on a real database.</summary>
public class ClinicSetupRaces_Tests : NabdaSqlTestBase
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(60);

    public ClinicSetupRaces_Tests(SqlTestFixture fixture)
        : base(fixture)
    {
    }

    [Fact]
    public async Task Parallel_Creates_Should_Not_Pass_The_Limit()
    {
        var doctor = await CreateApplicantAsync();

        var creates = await RunWhileLockedAsync(AppLockNames.Doctor(doctor.DoctorId), 20,
            () => ActAsync(doctor, () => CreateBranchAsync(doctor)));

        var errors = await ErrorsAsync(creates);
        errors.Count.ShouldBe(15);
        errors.ShouldAllBe(e => e is UserFriendlyException);
        (await ActAsync(doctor, () => Resolve<IBranchAppService>().GetAllAsync(new PagedRequestDto())))
            .TotalCount.ShouldBe(5);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Parallel_Overlapping_Sessions_Should_Leave_One(bool paid)
    {
        var doctor = await CreateApplicantAsync(paid);
        var branchId = (await ActAsync(doctor, () => CreateBranchAsync(doctor))).Id;
        CreateSessionDto Session(int startHour) => new()
        {
            BranchId = branchId, DayOfWeek = DayOfWeek.Monday, StartTime = new TimeOnly(startHour, 0),
            EndTime = new TimeOnly(1, 0), SlotMinutes = 20, OnlineBookingEnabled = true,
            ValidFrom = new DateOnly(2030, 1, 1), ServiceIds = new List<int>(),
            Breaks = new List<BreakDto> { new() { StartTime = new TimeOnly(23, 0), EndTime = new TimeOnly(0, 10) } }
        };

        var next = 10;
        var creates = await RunWhileLockedAsync(AppLockNames.Doctor(doctor.DoctorId), 8, () => ActAsync(doctor,
            () => Resolve<IScheduleSessionAppService>().CreateAsync(Session(Interlocked.Increment(ref next)))));

        var errors = await ErrorsAsync(creates);
        errors.Count.ShouldBe(7);
        errors.ShouldAllBe(e => e is UserFriendlyException);
        var sessions = await ActAsync(doctor, () => Resolve<IScheduleSessionAppService>().GetAllAsync(new GetSessionsDto()));
        var session = sessions.Items.ShouldHaveSingleItem();
        session.Breaks.ShouldHaveSingleItem().EndTime.ShouldBe(new TimeOnly(0, 10));

        // The queries of leave run on a real database too
        await ActAsync(doctor, async () =>
        {
            var exceptions = Resolve<IScheduleExceptionAppService>();
            (await exceptions.CreateAsync(new CreateScheduleExceptionDto
            {
                FromDate = new DateOnly(2030, 1, 7), ToDate = new DateOnly(2030, 1, 7), ScheduleSessionId = session.Id
            })).Saved.ShouldBeTrue();
            var leave = (await exceptions.GetAllAsync(new GetScheduleExceptionsDto { From = new DateOnly(2030, 1, 7) }))
                .Items.ShouldHaveSingleItem();
            await exceptions.DeleteAsync(new EntityDto(leave.Id));
            await Resolve<IScheduleSessionAppService>().DeleteAsync(new EntityDto(session.Id));
        });
    }

    [Fact]
    public async Task A_Change_That_Waited_While_The_Doctor_Paid_Should_Be_Refused()
    {
        var doctor = await CreateApplicantAsync();
        var tenantId = await CreateTenantAsync();
        var changes = new Func<Task>[]
        {
            () => CreateBranchAsync(doctor),
            () => Resolve<IServiceAppService>().CreateAsync(NewService()),
            () => Resolve<IScheduleExceptionAppService>().CreateAsync(new CreateScheduleExceptionDto
            {
                FromDate = new DateOnly(2030, 1, 7), ToDate = new DateOnly(2030, 1, 7)
            })
        };

        // As provisioning would: under the doctor's exclusive lock
        var next = 0;
        var waiting = await RunWhileLockedAsync(
            AppLockNames.Doctor(doctor.DoctorId),
            changes.Length,
            () => ActAsync(doctor, changes[Interlocked.Increment(ref next) - 1]),
            async () =>
            {
                (await Resolve<IRepository<Doctor>>().GetAsync(doctor.DoctorId)).TenantId = tenantId;
            });

        var errors = await ErrorsAsync(waiting);
        errors.Count.ShouldBe(3);
        errors.ShouldAllBe(e => e is AbpAuthorizationException);
        await InUnitOfWorkAsync(async () =>
        {
            var context = await ContextAsync();
            (await context.Branches.IgnoreQueryFilters().CountAsync(b => b.OwnerDoctorId == doctor.DoctorId))
                .ShouldBe(0);
            (await context.Services.IgnoreQueryFilters().CountAsync(s => s.OwnerDoctorId == doctor.DoctorId))
                .ShouldBe(0);
        });
    }

    [Fact]
    public async Task A_Branch_Should_Not_Be_Created_In_An_Area_That_Is_Being_Deleted()
    {
        var doctor = await CreateApplicantAsync();

        var create = await RunAgainstAsync(
            async () => await Resolve<GeoUnitManager>().DeleteAsync(
                await Resolve<IRepository<GeoUnit>>().GetAsync(doctor.GeoUnitId)),
            () => ActAsync(doctor, () => CreateBranchAsync(doctor)));

        await Should.ThrowAsync<UserFriendlyException>(create);
        (await ActAsync(doctor, () => Resolve<IBranchAppService>().GetAllAsync(new PagedRequestDto())))
            .TotalCount.ShouldBe(0);
    }

    [Fact]
    public async Task An_Area_Should_Not_Be_Deleted_While_A_Branch_Is_Being_Created_In_It()
    {
        var doctor = await CreateApplicantAsync();

        var delete = await RunAgainstAsync(
            () => ActAsync(doctor, () => CreateBranchAsync(doctor)),
            () => InUnitOfWorkAsync(async () => await Resolve<GeoUnitManager>().DeleteAsync(
                await Resolve<IRepository<GeoUnit>>().GetAsync(doctor.GeoUnitId))));

        await Should.ThrowAsync<UserFriendlyException>(delete);
    }

    [Fact]
    public async Task Deleting_A_Branch_Should_Delete_Its_Sessions_And_Keep_Their_Services()
    {
        var doctor = await CreateApplicantAsync();
        var branchId = (await ActAsync(doctor, () => CreateBranchAsync(doctor))).Id;
        var serviceId = (await ActAsync(doctor, () => Resolve<IServiceAppService>().CreateAsync(NewService()))).Id;
        await ActAsync(doctor, () => InUnitOfWorkAsync(async () =>
        {
            var session = new ScheduleSession
            {
                OwnerDoctorId = doctor.DoctorId, BranchId = branchId, StartTime = new TimeOnly(9, 0),
                EndTime = new TimeOnly(13, 0), SlotMinutes = 20, ValidFrom = new DateOnly(2030, 1, 1)
            };
            session.Services.Add(new SessionService { OwnerDoctorId = doctor.DoctorId, ServiceId = serviceId });
            (await ContextAsync()).Add(session);
        }));

        await ActAsync(doctor, () => Resolve<IBranchAppService>().DeleteAsync(new EntityDto(branchId)));

        await InUnitOfWorkAsync(async () =>
        {
            var context = await ContextAsync();
            (await context.ScheduleSessions.IgnoreQueryFilters().SingleAsync(s => s.OwnerDoctorId == doctor.DoctorId))
                .IsDeleted.ShouldBeTrue();
            (await context.SessionServices.IgnoreQueryFilters().SingleAsync(l => l.OwnerDoctorId == doctor.DoctorId))
                .IsDeleted.ShouldBeFalse();
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Platform_Staff_Should_Learn_Whether_A_Doctor_Has_A_Published_Branch(bool paid)
    {
        var doctor = await CreateApplicantAsync(paid);
        var other = await CreateApplicantAsync(paid);
        var branchId = (await ActAsync(doctor, () => CreateBranchAsync(doctor))).Id;
        TestCurrentDoctor.Id.Value = null;
        Task<bool> HasBranchAsync(Owner owner) => InUnitOfWorkAsync(
            () => new PublishedBranchCheck(Resolve<IRepository<Branch>>(), Resolve<IUnitOfWorkManager>()).HasPublishedBranchAsync(owner.DoctorId));
        async Task SetAsync(bool published, bool active) => await ActAsync(doctor, () => InUnitOfWorkAsync(async () =>
        {
            var branch = await (await ContextAsync()).Branches.SingleAsync(b => b.Id == branchId);
            branch.IsPublished = published;
            branch.IsActive = active;
        }));

        await SetAsync(published: false, active: true);
        (await HasBranchAsync(doctor)).ShouldBeFalse();
        await SetAsync(published: true, active: false);
        (await HasBranchAsync(doctor)).ShouldBeFalse();
        await SetAsync(published: true, active: true);
        (await HasBranchAsync(doctor)).ShouldBeTrue();
        (await HasBranchAsync(other)).ShouldBeFalse();
    }

    [Fact]
    public async Task A_Unit_Should_Not_Be_Placed_Under_One_That_Is_Being_Deleted()
    {
        var doctor = await CreateApplicantAsync(); // For a markaz of its own
        var name = "v" + Guid.NewGuid().ToString("N");

        var create = await RunAgainstAsync(
            async () => await Resolve<GeoUnitManager>().DeleteAsync(
                await Resolve<IRepository<GeoUnit>>().GetAsync(doctor.GeoUnitId)),
            () => InUnitOfWorkAsync(
                async () => await Resolve<GeoUnitManager>().CreateAsync(GeoLevel.Village, doctor.GeoUnitId, name, name)));

        await Should.ThrowAsync<UserFriendlyException>(create);
        (await InUnitOfWorkAsync(() => Resolve<IRepository<GeoUnit>>().CountAsync(u => u.ParentId == doctor.GeoUnitId)))
            .ShouldBe(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Removing_A_Parent_Should_Leave_The_Links_Of_Loaded_Children(bool paid)
    {
        var doctor = await CreateApplicantAsync(paid);
        var branchId = (await ActAsync(doctor, () => CreateBranchAsync(doctor))).Id;
        var serviceId = (await ActAsync(doctor, () => Resolve<IServiceAppService>().CreateAsync(NewService()))).Id;
        await ActAsync(doctor, () => Resolve<IServiceAppService>().SetBranchesAsync(
            new SetServiceBranchesDto { Id = serviceId, BranchIds = new List<int> { branchId } }));

        var sessionId = await ActAsync(doctor, () => InUnitOfWorkAsync(async () =>
        {
            var session = new ScheduleSession
            {
                OwnerDoctorId = doctor.DoctorId, TenantId = doctor.TenantId, BranchId = branchId,
                StartTime = new TimeOnly(9, 0), EndTime = new TimeOnly(13, 0), SlotMinutes = 20,
                ValidFrom = new DateOnly(2030, 1, 1)
            };
            session.Breaks.Add(new ScheduleBreak
            {
                OwnerDoctorId = doctor.DoctorId, TenantId = doctor.TenantId,
                StartTime = new TimeOnly(10, 0), EndTime = new TimeOnly(11, 0)
            });
            session.Services.Add(new SessionService
            {
                OwnerDoctorId = doctor.DoctorId, TenantId = doctor.TenantId, ServiceId = serviceId
            });
            var context = await ContextAsync();
            context.Add(session);
            await context.SaveChangesAsync();
            context.Add(new ScheduleException
            {
                OwnerDoctorId = doctor.DoctorId, TenantId = doctor.TenantId, BranchId = branchId,
                ScheduleSessionId = session.Id, FromDate = new DateOnly(2030, 2, 1), ToDate = new DateOnly(2030, 2, 1)
            });
            return session.Id;
        }));

        // Each parent is removed while the rows that refer to it are tracked
        async Task RemoveAsync<TEntity>(int id)
            where TEntity : class, Abp.Domain.Entities.IEntity<int>
        {
            await ActAsync(doctor, () => InUnitOfWorkAsync(async () =>
            {
                var context = await ContextAsync();
                (await context.ScheduleExceptions.ToListAsync()).ShouldNotBeEmpty();
                (await context.ScheduleBreaks.ToListAsync()).ShouldNotBeEmpty();
                (await context.SessionServices.ToListAsync()).ShouldNotBeEmpty();
                (await context.ServiceBranches.ToListAsync()).ShouldNotBeEmpty();
                await Resolve<IRepository<TEntity>>().DeleteAsync(id);
            }));
        }

        await RemoveAsync<ScheduleSession>(sessionId);
        await RemoveAsync<Service>(serviceId);
        await RemoveAsync<Branch>(branchId);

        await InUnitOfWorkAsync(async () =>
        {
            var context = await ContextAsync();
            var exception = await context.ScheduleExceptions.IgnoreQueryFilters()
                .SingleAsync(e => e.OwnerDoctorId == doctor.DoctorId);
            exception.BranchId.ShouldBe(branchId);
            exception.ScheduleSessionId.ShouldBe(sessionId);
            (await context.ScheduleBreaks.IgnoreQueryFilters().SingleAsync(b => b.OwnerDoctorId == doctor.DoctorId))
                .ScheduleSessionId.ShouldBe(sessionId);
            (await context.SessionServices.IgnoreQueryFilters().SingleAsync(l => l.OwnerDoctorId == doctor.DoctorId))
                .ServiceId.ShouldBe(serviceId);
            (await context.Branches.IgnoreQueryFilters().SingleAsync(b => b.Id == branchId)).IsDeleted.ShouldBeTrue();
        });
    }

    private record Owner(long UserId, int? TenantId, int DoctorId, int GeoUnitId);

    /// <summary>A doctor who has not paid, or the doctor user of a new clinic, with an area of their own.</summary>
    private async Task<Owner> CreateApplicantAsync(bool paid = false)
    {
        var name = "d" + Guid.NewGuid().ToString("N");
        int? tenantId = paid ? await CreateTenantAsync() : null;

        return await InUnitOfWorkAsync(async () =>
        {
            var context = await ContextAsync();
            new DefaultLanguagesCreator(context).Create(); // The messages of refusals need one
            var user = new User
            {
                TenantId = tenantId, UserType = paid ? UserType.Doctor : UserType.Applicant, UserName = name,
                Name = "Test", Surname = "Doctor", EmailAddress = name + "@test.invalid", Password = "not-used",
                IsActive = true
            };
            user.SetNormalizedNames();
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
            if (paid)
            {
                foreach (var permission in new[] { "Clinic.Branches", "Clinic.Services", "Clinic.Schedule" })
                {
                    context.UserPermissions.Add(new Abp.Authorization.Users.UserPermissionSetting
                    {
                        TenantId = tenantId, UserId = user.Id, Name = permission, IsGranted = true
                    });
                }
            }

            await context.SaveChangesAsync();

            return new Owner(user.Id, tenantId, doctor.Id, geoUnit.Id);
        });
    }

    private async Task<int> CreateTenantAsync()
    {
        var name = "t" + Guid.NewGuid().ToString("N");

        return await InUnitOfWorkAsync(async () =>
        {
            var context = await ContextAsync();
            var tenant = new Tenant(name, name);
            context.Add(tenant);
            await context.SaveChangesAsync();
            return tenant.Id;
        });
    }

    private async Task<T> ActAsync<T>(Owner owner, Func<Task<T>> work)
    {
        TestCurrentDoctor.Id.Value = owner.TenantId == null ? owner.DoctorId : null;
        using (Resolve<IAbpSession>().Use(owner.TenantId, owner.UserId))
        {
            return await work();
        }
    }

    private Task ActAsync(Owner owner, Func<Task> work)
    {
        return ActAsync(owner, async () =>
        {
            await work();
            return true;
        });
    }

    private Task<BranchDto> CreateBranchAsync(Owner owner)
    {
        return Resolve<IBranchAppService>().CreateAsync(
            new CreateBranchDto { Name = "b", Address = "a", GeoUnitId = owner.GeoUnitId });
    }

    private static CreateServiceDto NewService()
    {
        return new CreateServiceDto
        {
            NameAr = "كشف", Type = ServiceType.Consultation, Price = 100, DurationMinutes = 20
        };
    }

    /// <summary>
    /// Holds the lock until all the requests wait for it, does the holder's work, and lets them go together.
    /// </summary>
    private async Task<Task[]> RunWhileLockedAsync(
        string lockName, int count, Func<Task> request, Func<Task> holderWork = null)
    {
        Task[] requests = null;
        await InUnitOfWorkAsync(async () =>
        {
            await Resolve<IAppLock>().AcquireAsync(lockName);
            requests = Enumerable.Range(0, count).Select(_ => RunApart(request)).ToArray();
            await WaitForWaitersAsync(count, requests);
            if (holderWork != null)
            {
                await holderWork();
            }
        });

        return requests;
    }

    /// <summary>
    /// Runs the second request while the first one's transaction is still open, until it waits, then commits the first.
    /// </summary>
    private async Task<Func<Task>> RunAgainstAsync(Func<Task> first, Func<Task> second)
    {
        Task other = null;
        await InUnitOfWorkAsync(async () =>
        {
            await first();
            other = RunApart(second);
            await WaitForWaitersAsync(1, other);
        });

        return () => other.WaitAsync(Deadline);
    }

    /// <summary>Outside the unit of work of the caller.</summary>
    private static Task RunApart(Func<Task> work)
    {
        using (ExecutionContext.SuppressFlow())
        {
            return Task.Run(work);
        }
    }

    private async Task WaitForWaitersAsync(int count, params Task[] requests)
    {
        var dbContextProvider = Resolve<IDbContextProvider<NabdaDbContext>>();
        for (var i = 0; await SqlAppLock.CountWaitingAsync(dbContextProvider) < count; i++)
        {
            // A request that ends without the lock would never be counted
            requests.Any(r => r.IsCompleted).ShouldBeFalse("a request did not wait for the lock");
            i.ShouldBeLessThan(400);
            await Task.Delay(20);
        }
    }

    private static async Task<List<Exception>> ErrorsAsync(Task[] requests)
    {
        await Task.WhenAny(Task.WhenAll(requests), Task.Delay(Deadline));
        requests.ShouldAllBe(r => r.IsCompleted);

        return requests.Where(r => r.IsFaulted).Select(r => r.Exception.InnerException).ToList();
    }

    private Task<NabdaDbContext> ContextAsync()
    {
        return Resolve<IDbContextProvider<NabdaDbContext>>().GetDbContextAsync();
    }
}
