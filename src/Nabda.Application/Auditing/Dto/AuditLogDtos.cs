using Abp.Application.Services.Dto;
using Abp.Auditing;
using Nabda.Dto;
using System;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Auditing.Dto;

public class StaffActionDto : EntityDto<long>
{
    public DateTime Time { get; set; }

    public string UserName { get; set; }

    public bool IsUserDeleted { get; set; }

    /// <summary>Without the namespace, such as PlanAppService.</summary>
    public string Service { get; set; }

    public string Method { get; set; }

    public string IpAddress { get; set; }

    public bool Failed { get; set; }
}

public class FileAccessDto : EntityDto<long>
{
    public DateTime Time { get; set; }

    public string UserName { get; set; }

    public bool IsUserDeleted { get; set; }

    public string Action { get; set; }

    public string EntityType { get; set; }

    public string EntityId { get; set; }
}

public class GetAuditLogsInput : PagedRequestDto
{
    public const int MaxDays = 31;

    /// <summary>In Egypt.</summary>
    public DateOnly From { get; set; }

    /// <summary>In Egypt, that day included.</summary>
    public DateOnly To { get; set; }

    /// <summary>A part of the user name.</summary>
    [StringLength(NabdaConsts.MaxKeywordLength)]
    [DisableAuditing]
    public string UserName { get; set; }
}
