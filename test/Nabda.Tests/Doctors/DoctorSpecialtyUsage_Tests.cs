using Abp.Domain.Uow;
using Abp.UI;
using Nabda.Doctors;
using Nabda.Specialties;
using Shouldly;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Tests.Doctors;

public class DoctorSpecialtyUsage_Tests : NabdaTestBase
{
    [Theory]
    [InlineData(true, null, true)]
    [InlineData(false, ProfileChangeStatus.Pending, true)]
    [InlineData(false, ProfileChangeStatus.Rejected, false)]
    [InlineData(false, null, false)]
    public async Task A_Specialty_Used_By_A_Doctor_Should_Not_Be_Deleted(
        bool practised, ProfileChangeStatus? changeStatus, bool inUse)
    {
        LoginAsHostAdmin();
        var specialty = new Specialty { NameAr = "تجربة", NameEn = "Test", NormalizedName = "تجربه" };
        await UsingDbContextAsync(async context =>
        {
            context.Specialties.Add(specialty);
            await context.SaveChangesAsync();

            if (practised)
            {
                context.Doctors.Add(new Doctor
                {
                    Slug = "dr-test", FullName = "Test", NormalizedName = "test", SpecialtyId = specialty.Id
                });
            }

            if (changeStatus != null)
            {
                context.DoctorProfileChanges.Add(new DoctorProfileChange
                {
                    DoctorId = 1, NewSpecialtyId = specialty.Id, Status = changeStatus.Value
                });
            }
        });

        using var unitOfWork = Resolve<IUnitOfWorkManager>().Begin();
        var delete = () => Resolve<SpecialtyManager>().DeleteAsync(specialty);

        if (inUse)
        {
            await Should.ThrowAsync<UserFriendlyException>(delete);
        }
        else
        {
            await delete();
        }
    }
}
