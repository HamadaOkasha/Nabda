using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Domain.Uow;
using Abp.Timing;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Patients;
using Nabda.Timing;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Privacy;

public class PersonalDataRequestManager : DomainService
{
    private readonly IRepository<PersonalDataRequest, long> _requests;
    private readonly IRepository<Patient, long> _patients;
    private readonly IRepository<PatientConsent, long> _consents;

    public PersonalDataRequestManager(
        IRepository<PersonalDataRequest, long> requests,
        IRepository<Patient, long> patients,
        IRepository<PatientConsent, long> consents)
    {
        _requests = requests;
        _patients = patients;
        _consents = consents;
        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    /// <summary>
    /// One open request of a kind for each phone: a second press answers with the first one. A withdrawal by the patient
    /// counts at once, and nobody has to agree to it.
    /// </summary>
    /// <param name="phone">Normalized.</param>
    /// <param name="userId">The signed-in patient, or null if an employee writes it down.</param>
    [UnitOfWork(isTransactional: true)]
    public virtual async Task<PersonalDataRequest> CreateAsync(
        PersonalDataRequestKind kind, string fullName, string phone, string details, long? userId)
    {
        var open = await _requests.FirstOrDefaultAsync(r =>
            r.Phone == phone && r.Kind == kind && r.UserId == userId && r.ClosedAt == null);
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
            CreationTime = Clock.Now,
            DueOn = WorkingDays.Add(EgyptTime.Today(Clock.Now), PersonalDataRequest.WorkingDaysToAnswer)
        };
        await _requests.InsertAsync(request);
        if (userId != null && kind == PersonalDataRequestKind.WithdrawConsent)
        {
            await WithdrawAsync(request);
        }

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
            await WithdrawAsync(request);
        }
    }

    /// <summary>The proof that they had agreed stays, with the time that they changed their mind.</summary>
    private async Task WithdrawAsync(PersonalDataRequest request)
    {
        var people = (await _patients.GetAllAsync()).Where(p =>
            request.UserId == null ? p.Phone == request.Phone : p.UserId == request.UserId);
        // What they agreed to after they had asked is a new consent
        var consents = await (await _consents.GetAllAsync())
            .Where(c => c.WithdrawnAt == null && c.CreationTime <= request.CreationTime && people.Any(p => p.Id == c.PatientId))
            .ToListAsync();
        foreach (var consent in consents)
        {
            consent.WithdrawnAt = Clock.Now;
        }
    }
}
