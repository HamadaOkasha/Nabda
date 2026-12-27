using Abp.Application.Services.Dto;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Dto;

public class PagedRequestDto : PagedResultRequestDto
{
    [Range(1, NabdaConsts.MaxPageSize)]
    public override int MaxResultCount { get; set; } = DefaultMaxResultCount;
}

/// <summary>A change that stops new bookings.</summary>
public class ConfirmChangeDto : EntityDto
{
    /// <summary>How many coming appointments the caller has seen and accepts the change for.</summary>
    public int ConfirmedAppointmentCount { get; set; }
}
