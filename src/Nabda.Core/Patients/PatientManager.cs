using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Bookings;
using Nabda.Locking;
using Nabda.Services;
using Nabda.Text;
using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Nabda.Patients;

/// <summary>Who an appointment is for, as they or the reception wrote it.</summary>
/// <param name="ConsentVersion">The <see cref="ConsentText"/> that the patient read and agreed to.</param>
/// <param name="Language">For the messages about the appointment: "ar" or "en".</param>
/// <param name="Answers">For a procedure that the reception books. Online they are given with the hold.</param>
public record PatientDetails(
    string FullName, string ConsentVersion, string Language = "ar", PatientAnswers Answers = null);

/// <summary>Finds or adds the patient of a booking. Nothing is saved without their consent.</summary>
public class PatientManager : DomainService
{
    private const int MinLetters = 3;

    private readonly IAppLock _appLock;
    private readonly IRepository<Patient, long> _patients;
    private readonly IRepository<PatientConsent, long> _consents;
    private readonly IRepository<TenantPatient, long> _tenantPatients;

    public PatientManager(
        IAppLock appLock,
        IRepository<Patient, long> patients,
        IRepository<PatientConsent, long> consents,
        IRepository<TenantPatient, long> tenantPatients)
    {
        _appLock = appLock;
        _patients = patients;
        _consents = consents;
        _tenantPatients = tenantPatients;
        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    /// <exception cref="UserFriendlyException">The name is missing, too long or has no letters.</exception>
    public string CleanName(string name)
    {
        var clean = Regex.Replace(name ?? "", @"[\s\p{C}]+", " ").Trim();
        // The normalized form of a few characters is longer
        if (Math.Max(clean.Length, ArabicText.Normalize(clean).Length) > Patient.MaxNameLength || clean.Count(char.IsLetter) < MinLetters)
        {
            throw new UserFriendlyException(L("PatientNameInvalid"));
        }

        return clean;
    }

    /// <summary>
    /// The person with this phone and name as a patient of the context's clinic, with a new record of their consent.
    /// </summary>
    /// <param name="phone">Normalized.</param>
    /// <returns>The ID of the <see cref="TenantPatient"/>.</returns>
    public async Task<long> RegisterAsync(
        BookingContext context, string phone, PatientDetails details, ConsentChannel channel)
    {
        await LockAsync(phone, details);
        var name = CleanName(details.FullName);
        var normalizedName = ArabicText.Normalize(name);
        var known = await FindCorrectedAsync(phone, normalizedName);
        if (known != null)
        {
            await AddConsentAsync(await _patients.GetAsync(known.PatientId), context.Now, phone, details, channel);

            return known.Id;
        }

        var patient = await AgreeAsync(context.Now, phone, details, channel);

        return await GetTenantPatientIdAsync(context.TenantId, patient.Id, name, normalizedName);
    }

    /// <summary>The person with this phone and name, with a new record of their consent. Call it in a transaction.</summary>
    /// <param name="phone">Normalized.</param>
    internal async Task<Patient> AgreeAsync(DateTime now, string phone, PatientDetails details, ConsentChannel channel)
    {
        await LockAsync(phone, details);
        var name = CleanName(details.FullName);
        var normalizedName = ArabicText.Normalize(name);
        var patient = await (await _patients.GetAllAsync())
            .Where(p => p.Phone == phone && p.NormalizedName == normalizedName)
            .OrderBy(p => p.Id)
            .FirstOrDefaultAsync();
        if (patient == null)
        {
            patient = new Patient { FullName = name, NormalizedName = normalizedName, Phone = phone };
            await _patients.InsertAndGetIdAsync(patient);
        }

        await AddConsentAsync(patient, now, phone, details, channel);

        return patient;
    }

    private async Task LockAsync(string phone, PatientDetails details)
    {
        if (string.IsNullOrEmpty(details.ConsentVersion))
        {
            throw new UserFriendlyException(L("PatientConsentRequired"));
        }

        // Two bookings of a new patient, also in two clinics, must not add them twice
        await _appLock.AcquireAsync(AppLockNames.PatientPhone(phone), BookingTransaction.LockTimeout);
    }

    /// <summary>
    /// The clinic's patient with this phone and name as the clinic wrote it. It may have corrected the name, which the
    /// shared <see cref="Patient"/> does not know: without this a second, empty medical record would start.
    /// </summary>
    private async Task<TenantPatient> FindCorrectedAsync(string phone, string normalizedName)
    {
        return await (
            from mine in await _tenantPatients.GetAllAsync()
            join shared in await _patients.GetAllAsync() on mine.PatientId equals shared.Id
            where mine.NormalizedName == normalizedName && shared.Phone == phone
            orderby shared.NormalizedName == normalizedName descending, mine.Id
            select mine).FirstOrDefaultAsync();
    }

    private async Task AddConsentAsync(
        Patient patient, DateTime now, string phone, PatientDetails details, ConsentChannel channel)
    {
        if (channel == ConsentChannel.Code)
        {
            patient.PhoneVerifiedAt = now;
        }

        await _consents.InsertAsync(new PatientConsent
        {
            PatientId = patient.Id,
            TextVersion = details.ConsentVersion,
            Channel = channel,
            Phone = phone
        });
    }

    private async Task<long> GetTenantPatientIdAsync(
        int tenantId, long patientId, string name, string normalizedName)
    {
        var id = await (await _tenantPatients.GetAllAsync())
            .Where(p => p.PatientId == patientId).Select(p => p.Id).FirstOrDefaultAsync();
        if (id != 0)
        {
            return id;
        }

        await _appLock.AcquireAsync(AppLockNames.PatientNumbers(tenantId), BookingTransaction.LockTimeout);
        var last = await (await _tenantPatients.GetAllAsync()).MaxAsync(p => (int?)p.PatientNumber) ?? 0;

        return await _tenantPatients.InsertAndGetIdAsync(new TenantPatient
        {
            TenantId = tenantId, PatientId = patientId, PatientNumber = last + 1, FullName = name, NormalizedName = normalizedName
        });
    }
}
