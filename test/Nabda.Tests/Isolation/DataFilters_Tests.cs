using Abp.Configuration.Startup;
using Abp.Domain.Uow;
using Nabda.Data;
using Shouldly;
using System.Threading.Tasks;
using System.Transactions;
using Xunit;

namespace Nabda.Tests.Isolation;

public class DataFilters_Tests : IsolationTestBase
{
    [Fact]
    public async Task Unpaid_Doctor_Should_See_Only_Own_Rows()
    {
        (await ActAsAsync(null, 10, (_, context) => BranchNamesAsync(context))).ShouldBe("unpaid-10");
        (await ActAsAsync(null, 11, (_, context) => BranchNamesAsync(context))).ShouldBe("unpaid-11");
    }

    [Fact]
    public async Task User_With_No_Doctor_Should_See_No_Owned_Rows()
    {
        (await ActAsAsync(null, null, (_, context) => BranchNamesAsync(context))).ShouldBe("");
    }

    [Fact]
    public async Task Clinic_Should_See_Only_Its_Own_Owned_Rows()
    {
        (await ActAsAsync(1, null, (_, context) => BranchNamesAsync(context))).ShouldBe("tenant-1");
    }

    [Theory]
    [InlineData(1, null, "tenant-1")]
    [InlineData(null, 10, "unpaid-10")]
    [InlineData(null, 12, "")] // Doctor 12 has paid: the row belongs to the clinic now
    [InlineData(null, null, "")]
    public async Task Owned_Rows_Should_Stay_Isolated_Without_The_MayHaveTenant_Filter(int? tenantId, int? doctorId, string expected)
    {
        var names = await ActAsAsync(tenantId, doctorId, async (unitOfWork, context) =>
        {
            using (unitOfWork.DisableFilter(AbpDataFilters.MayHaveTenant))
            {
                return await BranchNamesAsync(context);
            }
        });

        names.ShouldBe(expected);
    }

    [Fact]
    public async Task Reviewer_Should_See_Unpaid_Doctors_Only()
    {
        var names = await ActAsAsync(null, null, async (unitOfWork, context) =>
        {
            using (unitOfWork.DisableFilter(NabdaDataFilters.OwnerDoctor))
            {
                return await BranchNamesAsync(context);
            }
        });

        names.ShouldBe("unpaid-10,unpaid-11");
    }

    [Fact]
    public async Task User_Without_Tenant_Should_See_No_Clinic_Data()
    {
        (await ActAsAsync(null, null, (_, context) => NotesAsync(context))).ShouldBe("");
    }

    [Fact]
    public async Task Clinic_Should_See_Only_Its_Own_Clinic_Data()
    {
        (await ActAsAsync(1, null, (_, context) => NotesAsync(context))).ShouldBe("a1");
    }

    [Fact]
    public async Task Patient_Bookings_Should_Be_Able_To_Cross_Clinics()
    {
        var notes = await ActAsAsync(null, null, async (unitOfWork, context) =>
        {
            using (unitOfWork.DisableFilter(NabdaDataFilters.ClinicData))
            {
                return await NotesAsync(context);
            }
        });

        notes.ShouldBe("a1,a2");
    }

    [Fact]
    public async Task Public_Booking_Should_Be_Able_To_Switch_To_A_Clinic()
    {
        var notes = await ActAsAsync(null, null, async (unitOfWork, context) =>
        {
            using (unitOfWork.SetTenantId(1))
            {
                return await NotesAsync(context);
            }
        });

        notes.ShouldBe("a1");
    }

    [Fact]
    public void Isolation_Level_Should_Be_Read_Committed()
    {
        Resolve<IUnitOfWorkDefaultOptions>().IsolationLevel.ShouldBe(IsolationLevel.ReadCommitted);
    }

    [Fact]
    public async Task SetTenantId_Should_Decide_Which_Clinic_Data_Is_Visible()
    {
        await ActAsAsync(1, null, async (unitOfWork, context) =>
        {
            using (unitOfWork.SetTenantId(null))
            {
                (await NotesAsync(context)).ShouldBe("");
            }

            using (unitOfWork.SetTenantId(2))
            {
                (await NotesAsync(context)).ShouldBe("a2");
            }

            (await NotesAsync(context)).ShouldBe("a1");
        });
    }
}
