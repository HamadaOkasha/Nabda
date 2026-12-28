using Abp.Dependency;
using Abp.Domain.Entities;
using Abp.Domain.Repositories;
using Abp.Localization;
using Nabda.Bookings;
using Nabda.Locking;
using Nabda.Patients;
using System;
using System.Threading.Tasks;

namespace Nabda.Medical;

/// <summary>Changes of what is known about one patient run one after the other.</summary>
public class MedicalLock : ITransientDependency
{
    private readonly IAppLock _appLock;
    private readonly IRepository<TenantPatient, long> _patients;
    private readonly ILocalizationManager _localization;

    public MedicalLock(IAppLock appLock, IRepository<TenantPatient, long> patients, ILocalizationManager localization)
    {
        _appLock = appLock;
        _patients = patients;
        _localization = localization;
    }

    /// <summary>Until the transaction ends.</summary>
    /// <exception cref="EntityNotFoundException">The clinic has no such patient.</exception>
    public async Task TakeAsync(long tenantPatientId)
    {
        if (await _patients.CountAsync(p => p.Id == tenantPatientId) == 0)
        {
            throw new EntityNotFoundException(typeof(TenantPatient), tenantPatientId);
        }

        try
        {
            await _appLock.AcquireAsync(AppLockNames.Medical(tenantPatientId), BookingTransaction.LockTimeout);
        }
        catch (TimeoutException)
        {
            throw new BookingRefusedException(
                BookingRefusal.TryAgain, _localization.GetString(NabdaConsts.LocalizationSourceName, "PleaseTryAgain"));
        }
    }

    internal static string Clean(string text)
    {
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }
}
