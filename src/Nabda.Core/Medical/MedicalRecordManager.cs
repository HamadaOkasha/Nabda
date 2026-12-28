using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Domain.Uow;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Medical;

public record MedicalRecordText(
    string History, string ChronicDiseases, string Allergies, string CurrentMedications, string Notes);

public class MedicalRecordManager : DomainService
{
    private readonly MedicalLock _lock;
    private readonly IRepository<MedicalRecord, long> _records;
    private readonly IRepository<MedicalRecordVersion, long> _versions;

    public MedicalRecordManager(
        MedicalLock @lock, IRepository<MedicalRecord, long> records, IRepository<MedicalRecordVersion, long> versions)
    {
        _lock = @lock;
        _records = records;
        _versions = versions;
        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    /// <returns>The version that counts, or null if nothing has been written yet.</returns>
    public async Task<MedicalRecordVersion> FindAsync(long tenantPatientId)
    {
        return await (
                from record in await _records.GetAllAsync()
                where record.TenantPatientId == tenantPatientId
                join version in await _versions.GetAllAsync()
                    on new { record.Id, record.VersionNumber } equals new { Id = version.MedicalRecordId, version.VersionNumber }
                select version)
            .AsNoTracking().FirstOrDefaultAsync();
    }

    /// <summary>Adds a version. The earlier ones stay.</summary>
    /// <param name="seenVersion">Which one the doctor had on the screen, or 0.</param>
    /// <returns>The number of the version that counts now.</returns>
    [UnitOfWork(isTransactional: true)]
    public virtual async Task<int> SaveAsync(int tenantId, long tenantPatientId, int seenVersion, MedicalRecordText text)
    {
        await _lock.TakeAsync(tenantPatientId);
        var record = await _records.FirstOrDefaultAsync(r => r.TenantPatientId == tenantPatientId);
        if ((record?.VersionNumber ?? 0) != seenVersion)
        {
            throw new UserFriendlyException(L("MedicalChangedMeanwhile"));
        }

        var clean = new MedicalRecordText(
            MedicalLock.Clean(text.History), MedicalLock.Clean(text.ChronicDiseases), MedicalLock.Clean(text.Allergies),
            MedicalLock.Clean(text.CurrentMedications), MedicalLock.Clean(text.Notes));
        var last = await FindAsync(tenantPatientId);
        if (clean == new MedicalRecordText(
                last?.History, last?.ChronicDiseases, last?.Allergies, last?.CurrentMedications, last?.Notes))
        {
            return seenVersion;
        }

        if (record == null)
        {
            record = new MedicalRecord { TenantId = tenantId, TenantPatientId = tenantPatientId };
            await _records.InsertAndGetIdAsync(record);
        }

        record.VersionNumber++;
        await _versions.InsertAsync(new MedicalRecordVersion
        {
            TenantId = tenantId,
            MedicalRecordId = record.Id,
            VersionNumber = record.VersionNumber,
            History = clean.History,
            ChronicDiseases = clean.ChronicDiseases,
            Allergies = clean.Allergies,
            CurrentMedications = clean.CurrentMedications,
            Notes = clean.Notes
        });

        return record.VersionNumber;
    }
}
