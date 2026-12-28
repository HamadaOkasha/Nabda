using Abp.Application.Services.Dto;
using Abp.Auditing;
using Abp.Authorization;
using Abp.Domain.Repositories;
using Abp.Domain.Uow;
using Abp.Linq.Extensions;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Auditing.Dto;
using Nabda.Authorization;
using Nabda.Authorization.Users;
using Nabda.Timing;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Auditing;

/// <summary>
/// What the employees of Nabda did. What happens inside a clinic is left out, because the platform must not tell which
/// patient sees which doctor, and so are the parameters of a call.
/// </summary>
[AbpAuthorize(PermissionNames.Platform_AuditLogs)]
public class AuditLogAppService : NabdaAppServiceBase, IAuditLogAppService
{
    private readonly IRepository<AuditLog, long> _logs;
    private readonly IRepository<SensitiveAccessLog, long> _access;
    private readonly IRepository<User, long> _users;

    public AuditLogAppService(
        IRepository<AuditLog, long> logs, IRepository<SensitiveAccessLog, long> access, IRepository<User, long> users)
    {
        _logs = logs;
        _access = access;
        _users = users;
    }

    public async Task<PagedResultDto<StaffActionDto>> GetStaffActionsAsync(GetAuditLogsInput input)
    {
        var (start, end) = GetPeriod(input);
        using var deletedToo = CurrentUnitOfWork.DisableFilter(AbpDataFilters.SoftDelete);
        var query =
            from log in _logs.GetAll().AsNoTracking()
            join user in Staff(input) on log.UserId equals user.Id
            where log.TenantId == null && log.ExecutionTime >= start && log.ExecutionTime < end
            select new { log, user.UserName, user.IsDeleted };

        var count = await query.CountAsync();
        var items = await query.OrderByDescending(l => l.log.ExecutionTime).ThenByDescending(l => l.log.Id).PageBy(input)
            .Select(l => new StaffActionDto
            {
                Id = l.log.Id,
                Time = l.log.ExecutionTime,
                UserName = l.UserName,
                IsUserDeleted = l.IsDeleted,
                Service = l.log.ServiceName,
                Method = l.log.MethodName,
                IpAddress = l.log.ClientIpAddress,
                Failed = l.log.Exception != null && l.log.Exception != ""
            })
            .ToListAsync();
        foreach (var item in items)
        {
            item.Service = item.Service?.Split('.').Last();
        }

        return new PagedResultDto<StaffActionDto>(count, items);
    }

    /// <summary>Which documents of doctors they opened.</summary>
    public async Task<PagedResultDto<FileAccessDto>> GetFileAccessAsync(GetAuditLogsInput input)
    {
        var (start, end) = GetPeriod(input);
        using var deletedToo = CurrentUnitOfWork.DisableFilter(AbpDataFilters.SoftDelete);
        var query =
            from log in _access.GetAll().AsNoTracking()
            join user in Staff(input) on log.UserId equals user.Id
            where log.TenantId == null && log.CreationTime >= start && log.CreationTime < end
            select new { log, user.UserName, user.IsDeleted };

        var count = await query.CountAsync();
        var items = await query.OrderByDescending(l => l.log.Id).PageBy(input)
            .Select(l => new FileAccessDto
            {
                Id = l.log.Id,
                Time = l.log.CreationTime,
                UserName = l.UserName,
                IsUserDeleted = l.IsDeleted,
                Action = l.log.Action,
                EntityType = l.log.EntityType,
                EntityId = l.log.EntityId
            })
            .ToListAsync();

        return new PagedResultDto<FileAccessDto>(count, items);
    }

    /// <summary>Also those who have left: what they did stays.</summary>
    private IQueryable<User> Staff(GetAuditLogsInput input)
    {
        var name = input.UserName?.Trim();

        return _users.GetAll().AsNoTracking()
            .Where(u => u.TenantId == null && u.UserType == UserType.PlatformStaff)
            .WhereIf(!string.IsNullOrEmpty(name), u => u.UserName.Contains(name));
    }

    private (DateTime Start, DateTime End) GetPeriod(GetAuditLogsInput input)
    {
        if (input.From.Year < 2020 || input.To.Year > 2100 || input.To < input.From
            || input.To.DayNumber - input.From.DayNumber >= GetAuditLogsInput.MaxDays)
        {
            throw new UserFriendlyException(L("AuditPeriodWrong", GetAuditLogsInput.MaxDays));
        }

        return (EgyptTime.ToUtcBoundary(input.From.ToDateTime(TimeOnly.MinValue)),
            EgyptTime.ToUtcBoundary(input.To.AddDays(1).ToDateTime(TimeOnly.MinValue)));
    }
}
