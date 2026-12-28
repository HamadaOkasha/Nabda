using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using System.Threading.Tasks;

namespace Nabda.Services;

/// <summary>What the doctor writes about whom a procedure is for and what it needs.</summary>
/// <param name="GenderReason">The medical reason. Required with a gender, and patients read it.</param>
public record ProcedureDetails(
    int? MinAge,
    int? MaxAge,
    Gender? Gender,
    string GenderReason,
    bool ReferralRequired,
    string Preparation,
    string RequiredDocuments,
    string RequiredTests)
{
    public static ProcedureDetails Of(ProcedureRequirement row)
    {
        return new ProcedureDetails(
            row.MinAge, row.MaxAge, row.Gender, row.GenderReason, row.ReferralRequired, row.Preparation,
            row.RequiredDocuments, row.RequiredTests);
    }
}

/// <summary>What the patient, or the reception for them, answers. Only what the procedure asks is kept.</summary>
public record PatientAnswers(int? Age, Gender? Gender, bool HasReferral);

/// <summary>What a procedure asked when it was booked, and what was answered. An appointment keeps it as text.</summary>
public record BookedProcedure(ProcedureDetails Details, int? PatientAge, Gender? PatientGender)
{
    private static readonly JsonSerializerOptions Options = new()
    {
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All)
    };

    /// <returns>Null for an appointment of a service that asked nothing.</returns>
    public static BookedProcedure Parse(string text)
    {
        return text == null ? null : JsonSerializer.Deserialize<BookedProcedure>(text, Options);
    }

    public override string ToString() => JsonSerializer.Serialize(this, Options);
}

/// <summary>
/// The requirements of the procedures. Only a service of type <see cref="ServiceType.Procedure"/> has any: the row of
/// a service that is something else by now is not read.
/// </summary>
public class ProcedureRules : DomainService
{
    private readonly IRepository<ProcedureRequirement> _requirements;

    public ProcedureRules(IRepository<ProcedureRequirement> requirements)
    {
        _requirements = requirements;
        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    /// <returns>By the ID of the service. A service that asks nothing is left out.</returns>
    public async Task<Dictionary<int, ProcedureDetails>> GetAsync(IEnumerable<Service> services)
    {
        var ids = services.Where(s => s.Type == ServiceType.Procedure).Select(s => s.Id).ToList();
        if (ids.Count == 0)
        {
            return new Dictionary<int, ProcedureDetails>();
        }

        return (await (await _requirements.GetAllAsync()).AsNoTracking().Where(r => ids.Contains(r.Id)).ToListAsync())
            .ToDictionary(r => r.Id, ProcedureDetails.Of);
    }

    /// <summary>Replaces what the procedure asks. Appointments that are booked keep what they had.</summary>
    public async Task SetAsync(Service service, ProcedureDetails details)
    {
        if (service.Type != ServiceType.Procedure)
        {
            return;
        }

        details ??= new ProcedureDetails(null, null, null, null, false, null, null, null);
        if (details.MinAge is < 0 or > ProcedureRequirement.MaxPatientAge ||
            details.MaxAge is < 0 or > ProcedureRequirement.MaxPatientAge || details.MinAge > details.MaxAge)
        {
            throw new UserFriendlyException(L("ProcedureAgesInvalid", ProcedureRequirement.MaxPatientAge));
        }

        var reason = details.Gender == null ? null : Clean(details.GenderReason);
        if (details.Gender != null && (reason == null || !Enum.IsDefined(details.Gender.Value)))
        {
            throw new UserFriendlyException(L("ProcedureGenderReasonRequired"));
        }

        var row = await _requirements.FirstOrDefaultAsync(r => r.Id == service.Id);
        var isNew = row == null;
        row ??= new ProcedureRequirement
        {
            Id = service.Id, TenantId = service.TenantId, OwnerDoctorId = service.OwnerDoctorId
        };
        row.MinAge = details.MinAge;
        row.MaxAge = details.MaxAge;
        row.Gender = details.Gender;
        row.GenderReason = reason;
        row.ReferralRequired = details.ReferralRequired;
        row.Preparation = Clean(details.Preparation);
        row.RequiredDocuments = Clean(details.RequiredDocuments);
        row.RequiredTests = Clean(details.RequiredTests);
        if (isNew)
        {
            await _requirements.InsertAsync(row);
        }
    }

    /// <summary>Checks the patient against what the procedure asks now.</summary>
    /// <returns>For <see cref="Bookings.BookedSlot.Requirements"/>.</returns>
    /// <exception cref="UserFriendlyException">An answer is missing, or the procedure is not for this patient.</exception>
    public async Task<string> CheckAsync(Service service, PatientAnswers answers)
    {
        if (service.Type != ServiceType.Procedure)
        {
            return null;
        }

        if (!(await GetAsync(new[] { service })).TryGetValue(service.Id, out var details))
        {
            // Every procedure is saved with a row. Without it nobody knows whom it suits
            Logger.Error($"Procedure {service.Id} has no requirements row.");
            throw new UserFriendlyException(L("BookingNotAvailable"));
        }

        var asksAge = details.MinAge != null || details.MaxAge != null;
        if (asksAge)
        {
            if (answers?.Age is null or < 0 or > ProcedureRequirement.MaxPatientAge)
            {
                throw new UserFriendlyException(L("PatientAgeRequired"));
            }

            if (answers.Age < details.MinAge || answers.Age > details.MaxAge)
            {
                var (key, values) = DescribeAges(details.MinAge, details.MaxAge);
                throw new UserFriendlyException(L("PatientAgeNotAllowed", L(key, values)));
            }
        }

        if (details.Gender != null)
        {
            if (answers?.Gender == null || !Enum.IsDefined(answers.Gender.Value))
            {
                throw new UserFriendlyException(L("PatientGenderRequired"));
            }

            if (answers.Gender != details.Gender)
            {
                throw new UserFriendlyException(
                    L(details.Gender == Gender.Male ? "PatientGenderMenOnly" : "PatientGenderWomenOnly"));
            }
        }

        if (details.ReferralRequired && answers?.HasReferral != true)
        {
            throw new UserFriendlyException(L("PatientReferralRequired"));
        }

        return new BookedProcedure(details, asksAge ? answers.Age : null, details.Gender).ToString();
    }

    /// <returns>The text to show for the ages, and its values. At least one is given.</returns>
    public static (string Key, object[] Values) DescribeAges(int? min, int? max)
    {
        if (min != null && max != null)
        {
            return ("AgesFromTo", new object[] { min, max });
        }

        return min != null ? ("AgesFrom", new object[] { min }) : ("AgesUpTo", new object[] { max });
    }

    private static string Clean(string text)
    {
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }
}
