using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Domain.Uow;
using Abp.Timing;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Bookings;
using Nabda.Locking;
using Nabda.Patients;
using Nabda.Text;
using Nabda.Timing;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Privacy;

public class PersonalDataRequestManager : DomainService
{
    private readonly IRepository<PersonalDataRequest, long> _requests;
    private readonly IRepository<Patient, long> _patients;
    private readonly IRepository<PatientConsent, long> _consents;
    private readonly IAppLock _appLock;

    public PersonalDataRequestManager(
        IRepository<PersonalDataRequest, long> requests,
        IRepository<Patient, long> patients,
        IRepository<PatientConsent, long> consents,
        IAppLock appLock)
    {
        _requests = requests;
        _patients = patients;
        _consents = consents;
        _appLock = appLock;
        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    /// <summary>
    /// One open request of a kind for each person: a second press answers with the first one. A withdrawal by the patient
    /// counts at once, each time they ask, and nobody has to agree to it.
    /// </summary>
    /// <param name="phone">Normalized.</param>
    /// <param name="userId">The signed-in patient, or null if an employee writes it down.</param>
    [UnitOfWork(isTransactional: true)]
    public virtual async Task<PersonalDataRequest> CreateAsync(
        PersonalDataRequestKind kind, string fullName, string phone, string details, long? userId)
    {
        await _appLock.AcquireAsync(AppLockNames.PatientPhone(phone), BookingTransaction.LockTimeout);
        var now = Clock.Now;
        if (kind == PersonalDataRequestKind.WithdrawConsent)
        {
            if (userId != null)
            {
                await WithdrawAsync(userId, phone, fullName, now);
            }
            else if (!await (await GetPeopleAsync(null, phone, fullName)).AnyAsync())
            {
                throw new UserFriendlyException(L("DataRequestPersonNotFound"));
            }
        }

        // A family can share one number, and the name tells them apart
        var name = ArabicText.Normalize(fullName);
        var open = (await _requests.GetAllListAsync(r =>
                r.Phone == phone && r.Kind == kind && r.UserId == userId && r.ClosedAt == null))
            .Find(r => userId != null || ArabicText.Normalize(r.FullName) == name);
        if (open != null)
        {
            return open;
        }

        var request = new PersonalDataRequest
        {
            Kind = kind,
            FullName = fullName,
            Phone = phone,
            Details = string.IsNullOrWhiteSpace(details) ? null : details.Trim(),
            UserId = userId,
            CreationTime = now,
            DueOn = WorkingDays.Add(EgyptTime.Today(now), PersonalDataRequest.WorkingDaysToAnswer)
        };
        await _requests.InsertAsync(request);

        return request;
    }

    [UnitOfWork(isTransactional: true)]
    public virtual async Task CloseAsync(long id, string answer, long userId)
    {
        var request = await _requests.GetAsync(id);
        if (request.ClosedAt != null)
        {
            throw new UserFriendlyException(L("AlreadyHandled"));
        }

        request.ClosedAt = Clock.Now;
        request.ClosedByUserId = userId;
        request.Answer = answer.Trim();
        if (request.Kind == PersonalDataRequestKind.WithdrawConsent)
        {
            await WithdrawAsync(request.UserId, request.Phone, request.FullName, request.CreationTime);
        }
    }

    /// <summary>The proof that they had agreed stays, with the time that they changed their mind.</summary>
    private async Task WithdrawAsync(long? userId, string phone, string fullName, DateTime askedAt)
    {
        var people = await GetPeopleAsync(userId, phone, fullName);
        // What they agreed to after they had asked is a new consent
        var consents = await (await _consents.GetAllAsync())
            .Where(c => c.WithdrawnAt == null && c.CreationTime <= askedAt && people.Any(p => p.Id == c.PatientId))
            .ToListAsync();
        foreach (var consent in consents)
        {
            consent.WithdrawnAt = Clock.Now;
        }
    }

    private async Task<IQueryable<Patient>> GetPeopleAsync(long? userId, string phone, string fullName)
    {
        var name = ArabicText.Normalize(fullName);

        return (await _patients.GetAllAsync()).Where(p =>
            userId == null ? p.Phone == phone && p.NormalizedName == name : p.UserId == userId);
    }
}
