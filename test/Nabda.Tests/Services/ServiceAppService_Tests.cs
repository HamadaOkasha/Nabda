using Abp.Application.Services.Dto;
using Abp.Authorization;
using Abp.Domain.Entities;
using Abp.Runtime.Validation;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization;
using Nabda.Authorization.Users;
using Nabda.Branches;
using Nabda.Branches.Dto;
using Nabda.Dto;
using Nabda.Scheduling;
using Nabda.Services;
using Nabda.Services.Dto;
using Nabda.Tests.Branches;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Tests.Services;

public class ServiceAppService_Tests : ClinicSetupTestBase
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_Doctor_Should_Manage_Their_Services(bool paid)
    {
        ActAsOwner(paid);
        var first = await CreateBranchAsync();
        var second = await CreateBranchAsync();

        var service = await Service.CreateAsync(Input(s => s.NameAr = " كشف "));
        service.NameAr.ShouldBe("كشف");
        service.IsActive.ShouldBeTrue();
        service.BookingEnabled.ShouldBeTrue();
        service.BranchIds.ShouldBeEmpty();

        var updated = await Service.UpdateAsync(Update(service.Id, s =>
        {
            s.Price = 250.5m;
            s.DurationMinutes = 30;
            s.BufferMinutes = 10;
        }));
        updated.Price.ShouldBe(250.5m);
        updated.DurationMinutes.ShouldBe(30);
        updated.BufferMinutes.ShouldBe(10);

        (await SetBranchesAsync(service.Id, first, second, second)).Saved.ShouldBeTrue();
        UsingDbContext(c => c.ServiceBranches.IgnoreQueryFilters().Select(l => l.TenantId).Distinct().ToList())
            .ShouldBe(new[] { AbpSession.TenantId });
        UsingDbContext(c => c.Services.IgnoreQueryFilters().Single().TenantId).ShouldBe(AbpSession.TenantId);
        (await GetAsync(service.Id)).BranchIds.ShouldBe(new[] { first, second });
        await SetBranchesAsync(service.Id, second);
        (await GetAsync(service.Id)).BranchIds.ShouldBe(new[] { second });
        await SetBranchesAsync(service.Id, first, second); // A removed link can be added again
        (await Service.GetAllAsync(new PagedRequestDto())).Items.Single().BranchIds.ShouldBe(new[] { first, second });

        (await Service.DeactivateAsync(new ConfirmChangeDto { Id = service.Id })).Saved.ShouldBeTrue();
        (await GetAsync(service.Id)).IsActive.ShouldBeFalse();
        await Service.ActivateAsync(new EntityDto(service.Id));
        (await GetAsync(service.Id)).IsActive.ShouldBeTrue();

        // A deleted branch no longer offers the service
        await Resolve<IBranchAppService>().DeleteAsync(new EntityDto(first));
        (await GetAsync(service.Id)).BranchIds.ShouldBe(new[] { second });

        await Service.DeleteAsync(new EntityDto(service.Id));
        (await Service.GetAllAsync(new PagedRequestDto())).TotalCount.ShouldBe(0);
        UsingDbContext(null, c => c.ServiceBranches.Count(l => !l.IsDeleted)).ShouldBe(0);
    }

    [Fact]
    public async Task Values_Out_Of_Range_Should_Be_Refused()
    {
        ActAsNewApplicant();
        var bad = new Action<CreateServiceDto>[]
        {
            s => s.Price = -1,
            s => s.Price = 1.005m,
            s => s.Price = Nabda.Services.Service.MaxPrice + 1,
            s => s.DurationMinutes = 4,
            s => s.DurationMinutes = 481,
            s => s.BufferMinutes = -1,
            s => s.BufferMinutes = 121,
            s => s.PaymentPolicy = PaymentPolicy.Deposit,
            s => { s.PaymentPolicy = PaymentPolicy.Full; s.Price = 0; },
            s => { s.PaymentPolicy = PaymentPolicy.Full; s.DepositAmount = 10; },
            s => { s.PaymentPolicy = PaymentPolicy.Deposit; s.DepositAmount = 0; },
            s => { s.PaymentPolicy = PaymentPolicy.Deposit; s.DepositAmount = 1.005m; },
            s => { s.PaymentPolicy = PaymentPolicy.Deposit; s.DepositAmount = s.Price + 1; },
            s => s.DepositAmount = 10
        };

        foreach (var change in bad)
        {
            await Should.ThrowAsync<UserFriendlyException>(() => Service.CreateAsync(Input(change)));
        }

        await Should.ThrowAsync<AbpValidationException>(() => Service.CreateAsync(Input(s => s.NameAr = " ")));
        await Should.ThrowAsync<AbpValidationException>(() => Service.CreateAsync(Input(s => s.Type = 0)));
        var id = (await Service.CreateAsync(Input(s => s.BookingEnabled = false))).Id;
        await Should.ThrowAsync<AbpValidationException>(
            () => Service.UpdateAsync(Update(id, s => s.BookingEnabled = null)));
        (await GetAsync(id)).BookingEnabled.ShouldBeFalse();

        await Service.CreateAsync(Input(s =>
        {
            s.Price = 0;
            s.DurationMinutes = 480;
            s.BufferMinutes = 120;
        }));
    }

    [Fact]
    public async Task A_Procedure_Should_Keep_What_It_Asks()
    {
        ActAsNewApplicant();
        var bad = new Action<ProcedureRequirementDto>[]
        {
            r => (r.MinAge, r.MaxAge) = (30, 20),
            r => r.Gender = Gender.Female,
            r => (r.Gender, r.GenderReason) = (Gender.Female, " ")
        };
        foreach (var change in bad)
        {
            await Should.ThrowAsync<UserFriendlyException>(() => Service.CreateAsync(Input(s => Ask(s, change))));
        }

        await Should.ThrowAsync<AbpValidationException>(
            () => Service.CreateAsync(Input(s => Ask(s, r => r.MaxAge = 121))));
        await Should.ThrowAsync<AbpValidationException>(
            () => Service.CreateAsync(Input(s => Ask(s, r => r.Preparation = new string('x', 1001)))));

        var made = await Service.CreateAsync(Input(s => Ask(s, r =>
        {
            (r.MinAge, r.Gender, r.GenderReason) = (18, Gender.Female, " reason ");
            (r.ReferralRequired, r.Preparation, r.RequiredTests) = (true, "صيام 6 ساعات", " ");
        })));
        var asked = made.Requirements;
        (asked.MinAge, asked.MaxAge, asked.Gender, asked.GenderReason).ShouldBe((18, null, Gender.Female, "reason"));
        (asked.ReferralRequired, asked.Preparation, asked.RequiredTests).ShouldBe((true, "صيام 6 ساعات", null));

        // A gender that is taken away takes its reason with it
        await Service.UpdateAsync(Update(made.Id, s => Ask(s, r => (r.MaxAge, r.GenderReason) = (60, "left"))));
        asked = (await GetAsync(made.Id)).Requirements;
        (asked.MinAge, asked.MaxAge, asked.Gender, asked.GenderReason, asked.Preparation).ShouldBe((null, 60, null, null, null));

        // Not a procedure any more, and one again
        (await Service.UpdateAsync(Update(made.Id, s => s.Requirements = new ProcedureRequirementDto { MinAge = 5 })))
            .Requirements.ShouldBeNull();
        (await Service.UpdateAsync(Update(made.Id, s => Ask(s, r => r.MinAge = 7)))).Requirements.MinAge.ShouldBe(7);
    }

    [Fact]
    public async Task Coming_Appointments_Should_Be_Confirmed_Before_A_Service_Stops_And_Keep_It_From_Being_Deleted()
    {
        ActAsNewApplicant();
        var first = await CreateBranchAsync();
        var second = await CreateBranchAsync();
        var id = (await Service.CreateAsync(Input())).Id;
        await SetBranchesAsync(id, first, second);
        Appointments.Rows.Add((first, id, 3));
        Appointments.Rows.Add((second, id + 1, 4)); // Another service's

        var unlinked = await SetBranchesAsync(id, second);
        unlinked.Saved.ShouldBeFalse();
        unlinked.AffectedAppointmentIds.ShouldBe(new long[] { 3 });
        (await GetAsync(id)).BranchIds.ShouldBe(new[] { first, second });
        var deactivated = await Service.DeactivateAsync(new ConfirmChangeDto { Id = id });
        deactivated.Saved.ShouldBeFalse();
        (await GetAsync(id)).IsActive.ShouldBeTrue();
        await Should.ThrowAsync<UserFriendlyException>(() => Service.DeleteAsync(new EntityDto(id)));

        // Removing a link without appointments needs no confirmation
        (await SetBranchesAsync(id, first)).Saved.ShouldBeTrue();
        (await Service.SetBranchesAsync(new SetServiceBranchesDto
        {
            Id = id, BranchIds = new List<int>(), ConfirmedAppointmentCount = 1
        })).Saved.ShouldBeTrue();
        (await Service.DeactivateAsync(new ConfirmChangeDto { Id = id, ConfirmedAppointmentCount = 1 }))
            .Saved.ShouldBeTrue();
        (await GetAsync(id)).IsActive.ShouldBeFalse();
    }

    [Fact]
    public async Task Deleting_A_Service_Should_Not_Open_A_Session_To_Every_Service()
    {
        ActAsNewApplicant();
        var branchId = await CreateBranchAsync();
        var serviceId = (await Service.CreateAsync(Input())).Id;
        var doctorId = CurrentDoctor.DoctorId.Value;
        UsingDbContext(null, c =>
        {
            c.CurrentDoctor = CurrentDoctor;
            var session = new ScheduleSession
            {
                OwnerDoctorId = doctorId, BranchId = branchId, StartTime = new TimeOnly(9, 0),
                EndTime = new TimeOnly(10, 0), SlotMinutes = 20, ValidFrom = new DateOnly(2030, 1, 1)
            };
            session.Services.Add(new SessionService { OwnerDoctorId = doctorId, ServiceId = serviceId });
            c.Add(session);
        });

        await Service.DeleteAsync(new EntityDto(serviceId));

        UsingDbContext(null, c =>
        {
            c.CurrentDoctor = CurrentDoctor;
            return c.SessionServices.Count();
        }).ShouldBe(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Another_Doctors_Service_Or_Branch_Should_Not_Be_Found(bool paid)
    {
        ActAsNewApplicant();
        var theirBranch = await CreateBranchAsync();
        var theirs = (await Service.CreateAsync(Input())).Id;
        ActAsOwner(paid);
        var mine = (await Service.CreateAsync(Input())).Id;

        var id = new EntityDto(theirs);
        await NotFoundAsync(() => Service.GetAsync(id));
        await NotFoundAsync(() => Service.UpdateAsync(Update(theirs)));
        await NotFoundAsync(() => Service.ActivateAsync(id));
        await NotFoundAsync(() => Service.DeactivateAsync(new ConfirmChangeDto { Id = theirs }));
        await NotFoundAsync(() => SetBranchesAsync(theirs));
        await NotFoundAsync(() => SetBranchesAsync(mine, theirBranch));
        await NotFoundAsync(() => Service.DeleteAsync(id));
        (await Service.GetAllAsync(new PagedRequestDto())).Items.Single().Id.ShouldBe(mine);
    }

    [Theory]
    [InlineData(UserType.Patient, null)]
    [InlineData(UserType.PlatformStaff, null)]
    [InlineData(UserType.Receptionist, 1)] // Without the permission
    public async Task Others_Should_Be_Refused(UserType userType, int? tenantId)
    {
        var (_, doctorId) = AddDoctor(UserType.Applicant, tenantId);
        ActAs(AddUser(userType, tenantId), tenantId, doctorId);

        var id = new EntityDto(1);
        await RefusedAsync(() => Service.GetAllAsync(new PagedRequestDto()));
        await RefusedAsync(() => Service.GetAsync(id));
        await RefusedAsync(() => Service.CreateAsync(Input()));
        await RefusedAsync(() => Service.UpdateAsync(Update(1)));
        await RefusedAsync(() => Service.ActivateAsync(id));
        await RefusedAsync(() => Service.DeactivateAsync(new ConfirmChangeDto { Id = 1 }));
        await RefusedAsync(() => SetBranchesAsync(1));
        await RefusedAsync(() => Service.DeleteAsync(id));
    }

    [Fact]
    public async Task A_Receptionist_With_Appointments_View_Should_Only_Read()
    {
        ActAsOwner(paid: true);
        var id = (await Service.CreateAsync(Input())).Id;
        AbpSession.UserId = AddUser(UserType.Receptionist, 1, PermissionNames.Clinic_Appointments_View);

        (await GetAsync(id)).Id.ShouldBe(id);
        await RefusedAsync(() => Service.DeleteAsync(new EntityDto(id)));
    }

    private IServiceAppService Service => Resolve<IServiceAppService>();

    private void ActAsOwner(bool paid)
    {
        if (!paid)
        {
            ActAsNewApplicant();
            return;
        }

        LoginAsDefaultTenantAdmin();
        AddDoctor(UserType.Doctor, 1);
    }

    private async Task<int> CreateBranchAsync()
    {
        return (await Resolve<IBranchAppService>().CreateAsync(
            new CreateBranchDto { Name = "b", Address = "a", GeoUnitId = MarkazId() })).Id;
    }

    private Task<ServiceDto> GetAsync(int id)
    {
        return Service.GetAsync(new EntityDto(id));
    }

    private Task<Nabda.Bookings.ChangeResult> SetBranchesAsync(int id, params int[] branchIds)
    {
        return Service.SetBranchesAsync(new SetServiceBranchesDto { Id = id, BranchIds = branchIds.ToList() });
    }

    private static void Ask(ServiceInputDto service, Action<ProcedureRequirementDto> change)
    {
        service.Type = ServiceType.Procedure;
        service.Requirements = new ProcedureRequirementDto();
        change(service.Requirements);
    }

    private static CreateServiceDto Input(Action<CreateServiceDto> change = null)
    {
        var input = new CreateServiceDto
        {
            NameAr = "كشف", Type = ServiceType.Consultation, Price = 200, DurationMinutes = 15
        };
        change?.Invoke(input);
        return input;
    }

    private static UpdateServiceDto Update(int id, Action<UpdateServiceDto> change = null)
    {
        var input = new UpdateServiceDto
        {
            Id = id, NameAr = "كشف", Type = ServiceType.Consultation, Price = 200, DurationMinutes = 15,
            BookingEnabled = true
        };
        change?.Invoke(input);
        return input;
    }

    private static Task NotFoundAsync(Func<Task> action)
    {
        return Should.ThrowAsync<EntityNotFoundException>(action);
    }

    private static Task RefusedAsync(Func<Task> action)
    {
        return Should.ThrowAsync<AbpAuthorizationException>(action);
    }
}
