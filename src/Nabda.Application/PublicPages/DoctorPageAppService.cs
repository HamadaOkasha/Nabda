using Abp.Authorization;
using Abp.Domain.Repositories;
using Nabda.Authorization;
using Nabda.Doctors;
using Nabda.PublicPages.Dto;
using QRCoder;
using System;
using System.Threading.Tasks;

namespace Nabda.PublicPages;

/// <summary>
/// The link of a doctor's own page, also before payment. <see cref="DoctorAccess"/> says who, with the permission of the
/// branches: a page is what the doctor sets up, and never for receptionists.
/// </summary>
[AbpAuthorize]
public class DoctorPageAppService : NabdaAppServiceBase, IDoctorPageAppService
{
    // Of a printed card: about 800 pixels wide
    private const int PixelsPerModule = 20;

    private readonly DoctorAccess _doctorAccess;
    private readonly DoctorSlugManager _slugManager;
    private readonly PublicDoctorFinder _finder;
    private readonly IRepository<Doctor> _doctors;
    private readonly PublicSiteAddress _site;

    public DoctorPageAppService(
        DoctorAccess doctorAccess,
        DoctorSlugManager slugManager,
        PublicDoctorFinder finder,
        IRepository<Doctor> doctors,
        PublicSiteAddress site)
    {
        _doctorAccess = doctorAccess;
        _slugManager = slugManager;
        _finder = finder;
        _doctors = doctors;
        _site = site;
    }

    public async Task<DoctorPageDto> GetAsync()
    {
        var doctorId = await _doctorAccess.CheckAsync(PermissionNames.Clinic_Branches);

        return await ToDtoAsync(doctorId, (await _doctors.GetAsync(doctorId)).Slug);
    }

    public async Task<DoctorPageDto> ChangeSlugAsync(ChangeSlugInput input)
    {
        var doctorId = await _doctorAccess.CheckForChangeAsync(PermissionNames.Clinic_Branches);

        return await ToDtoAsync(doctorId, await _slugManager.ChangeAsync(doctorId, input.Slug));
    }

    private async Task<DoctorPageDto> ToDtoAsync(int doctorId, string slug)
    {
        var url = _site.Root + PublicSiteAddress.DoctorPath("ar", slug);
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(url, QRCodeGenerator.ECCLevel.M);
        using var code = new PngByteQRCode(data);

        return new DoctorPageDto
        {
            Slug = slug,
            Url = url,
            IsPublic = await _finder.HasPageAsync(doctorId),
            QrCode = Convert.ToBase64String(code.GetGraphic(PixelsPerModule))
        };
    }
}
