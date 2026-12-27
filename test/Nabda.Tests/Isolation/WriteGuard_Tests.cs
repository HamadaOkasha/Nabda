using Abp;
using Abp.Domain.Uow;
using Microsoft.EntityFrameworkCore;
using Nabda.Data;
using Nabda.EntityFrameworkCore;
using Shouldly;
using System;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Tests.Isolation;

public class WriteGuard_Tests : IsolationTestBase
{
    private const string Seeded = "/10/unpaid-10 /11/unpaid-11 1/12/tenant-1 2/13/tenant-2 1/a1 2/a2";

    [Theory]
    [InlineData(1, 2)]
    [InlineData(null, 2)]
    [InlineData(null, 1)]
    public async Task Should_Refuse_Insert_Of_Clinic_Data_For_Another_Tenant(int? currentTenantId, int rowTenantId)
    {
        await ShouldBeRefusedAsync(currentTenantId, null, context =>
        {
            context.Add(new SampleAppointment { TenantId = rowTenantId, Note = "new" });
            return Task.CompletedTask;
        });
    }

    [Theory]
    [InlineData(1)]
    [InlineData(null)]
    public async Task Should_Refuse_Update_And_Delete_Of_Another_Clinics_Data(int? currentTenantId)
    {
        await ShouldBeRefusedAsync(currentTenantId, null, async context =>
            (await AppointmentAsync(context, "a2")).Note = "changed");

        await ShouldBeRefusedAsync(currentTenantId, null, async context =>
            context.Remove(await AppointmentAsync(context, "a2")));
    }

    [Fact]
    public async Task Should_Refuse_Tenant_Change_Of_Clinic_Data()
    {
        await ShouldBeRefusedAsync(1, null, async context =>
            (await AppointmentAsync(context, "a1")).TenantId = 2);

        // Not even the opt-out for owned rows allows it
        await ShouldBeRefusedAsync(2, null, async context =>
            (await AppointmentAsync(context, "a1")).TenantId = 2, NabdaDataFilters.AssignOwnerToClinic);
    }

    [Fact]
    public async Task Clinic_Should_Write_Its_Own_Rows()
    {
        await ActAsAsync(1, null, async (_, context) =>
        {
            context.Add(new SampleAppointment { Note = "a3" }); // ABP fills the TenantId
            (await AppointmentAsync(context, "a1")).Note = "a1-changed";
            context.Remove(await BranchAsync(context, "tenant-1"));
        });

        (await StoredRowsAsync()).ShouldBe("/10/unpaid-10 /11/unpaid-11 2/13/tenant-2 1/a1-changed 2/a2 1/a3");
    }

    [Fact]
    public async Task SetTenantId_Should_Decide_Which_Clinic_Data_Is_Writable()
    {
        await Should.ThrowAsync<AbpException>(() => ActAsAsync(1, null, async (unitOfWork, context) =>
        {
            using (unitOfWork.SetTenantId(null))
            {
                context.Add(new SampleAppointment { TenantId = 1, Note = "new" });
                await context.SaveChangesAsync();
            }
        }));

        await ActAsAsync(null, null, async (unitOfWork, context) =>
        {
            using (unitOfWork.SetTenantId(2))
            {
                context.Add(new SampleAppointment { Note = "a3" });
                await context.SaveChangesAsync();
            }
        });

        (await StoredRowsAsync()).ShouldBe(Seeded + " 2/a3");
    }

    [Theory]
    [InlineData(null, 11, null, 10)] // another doctor's row
    [InlineData(null, null, null, 10)] // not a doctor
    [InlineData(1, 10, null, 10)] // inside a clinic
    [InlineData(1, null, 2, 13)] // another clinic's row
    [InlineData(null, 13, 2, 13)] // a clinic's row, without a tenant
    public async Task Should_Refuse_Insert_Of_Owned_Row(int? tenantId, int? doctorId, int? rowTenantId, int rowOwnerId)
    {
        await ShouldBeRefusedAsync(tenantId, doctorId, context =>
        {
            context.Add(new SampleBranch { TenantId = rowTenantId, OwnerDoctorId = rowOwnerId, Name = "new" });
            return Task.CompletedTask;
        });
    }

    [Theory]
    [InlineData(null, 11, "unpaid-10")]
    [InlineData(1, null, "tenant-2")]
    public async Task Should_Refuse_Update_And_Delete_Of_Owned_Row(int? tenantId, int? doctorId, string name)
    {
        // The filters are off, as for a reviewer: reading such a row does not allow writing it
        await ShouldBeRefusedAsync(tenantId, doctorId, async context =>
            (await BranchAsync(context, name, ignoreFilters: true)).Name = "changed");

        await ShouldBeRefusedAsync(tenantId, doctorId, async context =>
            context.Remove(await BranchAsync(context, name, ignoreFilters: true)));
    }

    [Fact]
    public async Task Doctor_Should_Write_Own_Unpaid_Rows()
    {
        await ActAsAsync(null, 10, async (_, context) =>
        {
            context.Add(new SampleBranch { OwnerDoctorId = 10, Name = "second" });
            (await BranchAsync(context, "unpaid-10")).Name = "renamed";
        });

        await ActAsAsync(null, 11, async (_, context) => context.Remove(await BranchAsync(context, "unpaid-11")));

        (await StoredRowsAsync()).ShouldBe("/10/renamed 1/12/tenant-1 2/13/tenant-2 /10/second 1/a1 2/a2");
    }

    [Fact]
    public async Task Should_Refuse_Owner_And_Tenant_Change_Of_Owned_Row()
    {
        await ShouldBeRefusedAsync(null, 10, async context =>
            (await BranchAsync(context, "unpaid-10")).OwnerDoctorId = 11);

        await ShouldBeRefusedAsync(null, 10, async context =>
            (await BranchAsync(context, "unpaid-10")).TenantId = 1);

        await ShouldBeRefusedAsync(1, null, async context =>
            (await BranchAsync(context, "tenant-1")).TenantId = null);
    }

    [Fact]
    public async Task Opt_Out_Should_Only_Move_Unpaid_Rows_Into_A_Tenant()
    {
        const string optOut = NabdaDataFilters.AssignOwnerToClinic;

        await ShouldBeRefusedAsync(1, null, async context =>
            (await BranchAsync(context, "tenant-1")).TenantId = 2, optOut);

        await ShouldBeRefusedAsync(1, null, async context =>
            (await BranchAsync(context, "tenant-1")).TenantId = null, optOut);

        await ShouldBeRefusedAsync(null, 10, async context =>
        {
            var branch = await BranchAsync(context, "unpaid-10");
            branch.TenantId = 1;
            branch.OwnerDoctorId = 11;
        }, optOut);

        await ShouldBeRefusedAsync(null, 11, async context =>
            (await BranchAsync(context, "unpaid-10", ignoreFilters: true)).Name = "changed", optOut);

        await ActAsAsync(null, null, async (unitOfWork, context) =>
        {
            using (unitOfWork.DisableFilter(NabdaDataFilters.OwnerDoctor))
            using (unitOfWork.EnableFilter(optOut))
            {
                var branch = await BranchAsync(context, "unpaid-10");

                using (unitOfWork.SetTenantId(3))
                {
                    branch.TenantId = 3;
                    await context.SaveChangesAsync();
                }
            }
        });

        (await StoredRowsAsync()).ShouldBe(Seeded.Replace("/10/unpaid-10", "3/10/unpaid-10"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(1)]
    public async Task Opt_Out_Should_Not_Move_A_Row_Into_Another_Tenant_Than_The_Current_One(int? currentTenantId)
    {
        await ShouldBeRefusedAsync(currentTenantId, 10, async context =>
        {
            var branch = await BranchAsync(context, "unpaid-10", ignoreFilters: true);
            branch.TenantId = 2;
        }, NabdaDataFilters.AssignOwnerToClinic);
    }

    [Fact]
    public async Task Entity_Attached_With_A_Made_Up_Tenant_Should_Change_Nothing()
    {
        var foreignId = await ActAsAsync(2, null, async (_, context) => (await AppointmentAsync(context, "a2")).Id);

        await Should.ThrowAsync<Exception>(() => ActAsAsync(1, null, (_, context) =>
        {
            context.Update(new SampleAppointment { Id = foreignId, TenantId = 1, Note = "stolen" });
            return Task.CompletedTask;
        }));

        await Should.ThrowAsync<Exception>(() => ActAsAsync(1, null, (_, context) =>
        {
            context.Remove(new SampleAppointment { Id = foreignId, TenantId = 1 });
            return Task.CompletedTask;
        }));

        (await StoredRowsAsync()).ShouldBe(Seeded);
    }

    [Fact]
    public async Task Should_Refuse_A_Cascade_Delete_Of_Another_Clinics_Data()
    {
        var groupId = await ActAsAsync(2, null, async (_, context) =>
        {
            var group = context.Add(new SampleGroup()).Entity;
            await context.SaveChangesAsync();
            (await AppointmentAsync(context, "a2")).GroupId = group.Id;
            return group.Id;
        });

        await ShouldBeRefusedAsync(1, null, async context =>
        {
            await AppointmentAsync(context, "a2"); // tracked, so EF deletes it with its group
            context.Remove(await context.Set<SampleGroup>().SingleAsync(g => g.Id == groupId));
        });
    }

    private async Task ShouldBeRefusedAsync(int? tenantId, int? doctorId, Func<NabdaDbContext, Task> change, string enabledFilter = null)
    {
        var exception = await Should.ThrowAsync<AbpException>(() => ActAsAsync(tenantId, doctorId, async (unitOfWork, context) =>
        {
            using var filter = enabledFilter == null ? null : unitOfWork.EnableFilter(enabledFilter);
            await change(context);
            await context.SaveChangesAsync();
        }));

        exception.Message.ShouldStartWith("Cannot save Sample");
        (await StoredRowsAsync()).ShouldBe(Seeded);
    }

    private static Task<SampleAppointment> AppointmentAsync(NabdaDbContext context, string note)
    {
        return context.Set<SampleAppointment>().IgnoreQueryFilters().SingleAsync(a => a.Note == note);
    }

    private static Task<SampleBranch> BranchAsync(NabdaDbContext context, string name, bool ignoreFilters = false)
    {
        var branches = context.Set<SampleBranch>();

        return (ignoreFilters ? branches.IgnoreQueryFilters() : branches).SingleAsync(b => b.Name == name);
    }
}
