using Nabda.Doctors;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Nabda.PublicPages.Dto;

public class PublicSearchInput
{
    [StringLength(DoctorSearchWords.MaxTextLength)]
    public string Text { get; set; }

    public int? SpecialtyId { get; set; }

    /// <summary>A geographic unit of any level.</summary>
    public int? PlaceId { get; set; }

    [Range(1, MaxPage)]
    public int Page { get; set; } = 1;

    public const int MaxPage = 1000;
}

public class PublicSearchResultDto
{
    public int TotalCount { get; set; }

    public int PageCount { get; set; }

    public List<PublicDoctorSummaryDto> Doctors { get; set; }
}

/// <summary>A doctor in a list. The same rules as for <see cref="PublicDoctorDto"/>.</summary>
public class PublicDoctorSummaryDto
{
    public string Slug { get; set; }

    public string Name { get; set; }

    public string Specialty { get; set; }

    /// <summary>Only after the final review.</summary>
    public DoctorTitle? Title { get; set; }

    public int? YearsOfExperience { get; set; }

    public Guid? PhotoId { get; set; }

    public PublicBookingState BookingState { get; set; }

    /// <summary>Of each branch, from the smallest unit up to the governorate. No place twice.</summary>
    public List<List<string>> Places { get; set; }
}

/// <summary>A specialty or place that has doctors with a page, in the language of the request.</summary>
public class PublicListItemDto
{
    public int Id { get; set; }

    public string Name { get; set; }

    public string Slug { get; set; }

    public int DoctorCount { get; set; }
}

public class PublicPlaceDto : PublicListItemDto
{
    /// <summary>Under a governorate only.</summary>
    public List<PublicListItemDto> Markazes { get; set; }
}

/// <summary>What a visitor can choose from. It can be a few minutes old.</summary>
public class PublicDirectoryDto
{
    public List<PublicListItemDto> Specialties { get; set; }

    public List<PublicPlaceDto> Governorates { get; set; }
}

/// <summary>The doctors of a specialty, in one markaz or in all.</summary>
public class PublicDoctorListDto
{
    public PublicListItemDto Specialty { get; set; }

    /// <summary>Null for all places.</summary>
    public PublicListItemDto Place { get; set; }

    public PublicSearchResultDto Result { get; set; }

    /// <summary>False if there are too few doctors for search engines.</summary>
    public bool IsIndexable { get; set; }

    /// <summary>The places that have doctors of this specialty.</summary>
    public List<PublicListItemDto> Places { get; set; }
}

/// <summary>A list that search engines may show.</summary>
public class PublicListPageDto
{
    public string SpecialtySlug { get; set; }

    public string PlaceSlug { get; set; }
}
