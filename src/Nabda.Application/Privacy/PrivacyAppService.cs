using Abp.Application.Services.Dto;
using Abp.Authorization;
using Abp.Domain.Repositories;
using Abp.Linq.Extensions;
using Abp.Runtime.Session;
using Abp.Timing;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization;
using Nabda.Patients;
using Nabda.Privacy.Dto;
using Nabda.Timing;
using Nabda.Validation;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Privacy;

/// <summary>What the law asks of Nabda: answers to people about their data, and the record of leaks.</summary>
[AbpAuthorize(PermissionNames.Platform_Privacy)]
public class PrivacyAppService : NabdaAppServiceBase, IPrivacyAppService
{
    private readonly PersonalDataRequestManager _manager;
    private readonly PatientManager _patientManager;
    private readonly IRepository<PersonalDataRequest, long> _requests;
    private readonly IRepository<DataBreachIncident> _breaches;

    public PrivacyAppService(
        PersonalDataRequestManager manager,
        PatientManager patientManager,
        IRepository<PersonalDataRequest, long> requests,
        IRepository<DataBreachIncident> breaches)
    {
        _manager = manager;
        _patientManager = patientManager;
        _requests = requests;
        _breaches = breaches;
    }

    public async Task<PagedResultDto<PersonalDataRequestDto>> GetRequestsAsync(GetPersonalDataRequestsInput input)
    {
        var today = EgyptTime.Today(Clock.Now);
        var query = _requests.GetAll().AsNoTracking().Where(r => r.ClosedAt != null == input.Closed);
        var count = await query.CountAsync();
        query = input.Closed ? query.OrderByDescending(r => r.ClosedAt).ThenBy(r => r.Id) : query.OrderBy(r => r.DueOn).ThenBy(r => r.Id);
        var items = await query.PageBy(input).ToListAsync();

        return new PagedResultDto<PersonalDataRequestDto>(count, items.Select(r => new PersonalDataRequestDto
        {
            Id = r.Id,
            CreationTime = r.CreationTime,
            FullName = r.FullName,
            PhoneNumber = r.Phone,
            IsFromAccount = r.UserId != null,
            Kind = r.Kind,
            Details = r.Details,
            DueOn = r.DueOn,
            IsLate = r.ClosedAt == null && r.DueOn < today,
            ClosedAt = r.ClosedAt,
            Answer = r.Answer
        }).ToList());
    }

    public async Task CreateRequestAsync(CreatePersonalDataRequestInput input)
    {
        if (!PhoneNumbers.TryNormalize(input.PhoneNumber, out var phone))
        {
            throw new UserFriendlyException(L("InvalidPhoneNumber"));
        }

        await _manager.CreateAsync(input.Kind, _patientManager.CleanName(input.FullName), phone, input.Details, null);
    }

    public Task CloseRequestAsync(ClosePersonalDataRequestInput input)
    {
        return _manager.CloseAsync(input.Id, input.Answer, AbpSession.GetUserId());
    }

    public async Task<PagedResultDto<DataBreachDto>> GetBreachesAsync(GetDataBreachesInput input)
    {
        var query = _breaches.GetAll().AsNoTracking();
        var count = await query.CountAsync();
        var items = await query.OrderBy(b => b.ClosedAt != null).ThenByDescending(b => b.DiscoveredAt).ThenBy(b => b.Id)
            .PageBy(input).ToListAsync();

        return new PagedResultDto<DataBreachDto>(count, items.Select(b => new DataBreachDto
        {
            Id = b.Id,
            DiscoveredAt = b.DiscoveredAt,
            Description = b.Description,
            AffectedPeople = b.AffectedPeople,
            Measures = b.Measures,
            AuthorityDueAt = b.AuthorityDueAt,
            AuthorityToldAt = b.AuthorityToldAt,
            PeopleDueOn = b.PeopleDueOn,
            PeopleToldAt = b.PeopleToldAt,
            ClosedAt = b.ClosedAt
        }).ToList());
    }

    public async Task SaveBreachAsync(SaveDataBreachInput input)
    {
        CheckTimes(input);
        var breach = input.Id == 0 ? new DataBreachIncident() : await _breaches.GetAsync(input.Id);
        breach.DiscoveredAt = input.DiscoveredAt;
        breach.Description = input.Description.Trim();
        breach.AffectedPeople = input.AffectedPeople;
        breach.Measures = string.IsNullOrWhiteSpace(input.Measures) ? null : input.Measures.Trim();
        breach.AuthorityToldAt = input.AuthorityToldAt;
        breach.PeopleToldAt = input.PeopleToldAt;
        breach.ClosedAt = input.IsClosed ? breach.ClosedAt ?? Clock.Now : null;
        await _breaches.InsertOrUpdateAsync(breach);
    }

    private void CheckTimes(SaveDataBreachInput input)
    {
        var now = Clock.Now;
        var isWrong = input.DiscoveredAt > now || input.DiscoveredAt < new DateTime(2020, 1, 1)
            || input.AuthorityToldAt > now || input.AuthorityToldAt < input.DiscoveredAt
            || input.PeopleToldAt > now || input.PeopleToldAt < input.DiscoveredAt;
        if (isWrong)
        {
            throw new UserFriendlyException(L("BreachTimesWrong"));
        }
    }
}
