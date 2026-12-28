using Abp.Dependency;
using Abp.Domain.Repositories;
using Microsoft.EntityFrameworkCore;
using Nabda.Bookings;
using Nabda.Medical.Dto;
using System.Collections.Generic;
using System.Linq;

namespace Nabda.Medical;

/// <summary>A visit with the version of it that counts.</summary>
public class MedicalVisitRow
{
    public MedicalVisit Visit { get; set; }

    public MedicalVisitVersion Version { get; set; }

    public Appointment Appointment { get; set; }

    public MedicalVisitDto ToDto(IReadOnlyDictionary<int, string> branches)
    {
        var dto = new MedicalVisitDto
        {
            Id = Visit.Id,
            AppointmentId = Appointment.Id,
            Date = Appointment.LocalDate,
            BranchName = branches.GetValueOrDefault(Appointment.BranchId),
            ServiceName = Appointment.ServiceName,
            VersionNumber = Visit.VersionNumber,
            IsVoided = Visit.IsVoided,
            VoidReason = Version.VoidReason
        };
        MedicalVisitReader.Fill(dto, Version);

        return dto;
    }
}

public class MedicalVisitReader : ITransientDependency
{
    private readonly IRepository<MedicalVisit, long> _visits;
    private readonly IRepository<MedicalVisitVersion, long> _versions;
    private readonly IRepository<Appointment, long> _appointments;

    public MedicalVisitReader(
        IRepository<MedicalVisit, long> visits,
        IRepository<MedicalVisitVersion, long> versions,
        IRepository<Appointment, long> appointments)
    {
        _visits = visits;
        _versions = versions;
        _appointments = appointments;
    }

    /// <summary>Of the current clinic. Nothing is tracked.</summary>
    public IQueryable<MedicalVisitRow> GetCurrent()
    {
        return from visit in _visits.GetAll().AsNoTracking()
            join version in _versions.GetAll().AsNoTracking()
                on new { visit.Id, visit.VersionNumber } equals new { Id = version.MedicalVisitId, version.VersionNumber }
            join appointment in _appointments.GetAll().AsNoTracking() on visit.AppointmentId equals appointment.Id
            select new MedicalVisitRow { Visit = visit, Version = version, Appointment = appointment };
    }

    public static void Fill(MedicalVisitTextDto dto, MedicalVisitVersion version)
    {
        dto.Complaint = version.Complaint;
        dto.Diagnosis = version.Diagnosis;
        dto.Notes = version.Notes;
        dto.Treatment = version.Treatment;
        dto.Medicines = MedicalVisitManager.ReadMedicines(version.MedicinesJson)
            .Select(m => new MedicineDto { Name = m.Name, Instructions = m.Instructions }).ToList();
        dto.Recommendations = version.Recommendations;
        dto.RecommendedFollowUpDate = version.RecommendedFollowUpDate;
    }
}
