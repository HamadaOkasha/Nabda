using Nabda.Patients;
using System;
using System.Collections.Generic;

namespace Nabda.PublicPages.Dto;

/// <summary>A patient who is signed in.</summary>
public class PatientAccountDto
{
    public long UserId { get; set; }

    /// <summary>Changes with the password, so that a browser that keeps the old one is signed out.</summary>
    public string StampHash { get; set; }

    public string FullName { get; set; }

    public string Phone { get; set; }
}

public class RegisterPatientDto
{
    public string Proof { get; set; }

    public string FullName { get; set; }

    public string Password { get; set; }

    /// <summary>The version of the <see cref="ConsentText"/> that they agreed to.</summary>
    public string ConsentVersion { get; set; }
}

public class AccountBookingsDto
{
    public const int PageSize = 10;

    public int TotalCount { get; set; }

    public List<AccountBooking> Items { get; set; }

    public int PageCount => Math.Max(1, (TotalCount + PageSize - 1) / PageSize);
}
