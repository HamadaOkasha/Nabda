using Abp.Auditing;
using Abp.Domain.Repositories;
using Abp.Domain.Uow;
using Abp.Notifications;
using Nabda.Authorization.Login;
using Nabda.Bookings;
using Nabda.Data;
using Nabda.Notifications;
using Nabda.PublicPages;
using Shouldly;
using System;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.SqlTests;

public class OldRecordsCleaner_Tests : DoctorSqlTestBase
{
    public OldRecordsCleaner_Tests(SqlTestFixture fixture)
        : base(fixture)
    {
    }

    [Fact]
    public async Task Should_Delete_Only_What_Has_Expired()
    {
        var now = DateTime.UtcNow;
        var scope = Guid.NewGuid().ToString("N");
        var family = Guid.NewGuid();
        var doctorId = (await DoctorAsync(await CreateDoctorAsync())).Id;
        await InUnitOfWorkAsync(async () =>
        {
            foreach (var expiresAt in new[] { now.AddMinutes(-1), now.AddHours(1) })
            {
                await Resolve<IRepository<IdempotencyRecord, long>>().InsertAsync(new IdempotencyRecord
                {
                    Scope = scope, Key = Guid.NewGuid(), RequestHash = new byte[32], ResultReference = "1", ExpiresAt = expiresAt
                });
                await Resolve<IRepository<LoginTicket, long>>().InsertAsync(new LoginTicket
                {
                    TokenHash = SecretToken.Hash(Guid.NewGuid().ToString()), AllowedAccounts = scope, ExpiresAt = expiresAt
                });
            }

            foreach (var endedAt in new[] { now - OldRecordsCleaner.SessionsKept.Add(TimeSpan.FromHours(1)), now.AddDays(-1) })
            {
                await Resolve<IRepository<RefreshToken, long>>().InsertAsync(new RefreshToken
                {
                    UserId = ReviewerId, FamilyId = family, TokenHash = SecretToken.Hash(Guid.NewGuid().ToString()),
                    SecurityStampHash = scope, FamilyExpiresAt = endedAt, ExpiresAt = endedAt
                });
            }

            foreach (var closedAt in new DateTime?[] { now - OldRecordsCleaner.ReportsKept.Add(TimeSpan.FromHours(1)), now, null })
            {
                await Resolve<IRepository<PageReport, long>>().InsertAsync(
                    new PageReport { DoctorId = doctorId, Reason = PageReportReason.Offensive, ClosedAt = closedAt });
            }

            foreach (var time in new[] { now - OldRecordsCleaner.LogsKept.Add(TimeSpan.FromHours(1)), now.AddDays(-30) })
            {
                await Resolve<IRepository<AuditLog, long>>().InsertAsync(
                    new AuditLog { ExecutionTime = time, ServiceName = scope, MethodName = "Test" });
                // Of a clinic
                await Resolve<IRepository<AuditLog, long>>().InsertAsync(
                    new AuditLog { ExecutionTime = time, ServiceName = scope, MethodName = "Test", TenantId = 1 });
                await Resolve<IRepository<NotificationLog, long>>().InsertAsync(new NotificationLog
                {
                    CreationTime = time, AttemptedAt = time, Channel = NotificationChannel.Sms, Provider = "Fake", MaskedPhone = scope
                });
            }
        });

        var user = Random.Shared.NextInt64(1L << 40);
        var notices = Resolve<UserNotices>();
        foreach (var days in new[] { 91, 89 })
        {
            var id = Random.Shared.NextInt64(1L << 40, 1L << 50);
            await notices.SendAsync(id, Notices.For(PatientMessage.Confirmed), null, new[] { user }, new NoticeData(days.ToString()));
        }

        await InUnitOfWorkAsync(async () =>
        {
            foreach (var row in await Resolve<IRepository<UserNotificationInfo, Guid>>().GetAllListAsync(n => n.UserId == user))
            {
                var notice = await Resolve<IRepository<TenantNotificationInfo, Guid>>().GetAsync(row.TenantNotificationId);
                notice.CreationTime = row.CreationTime = now.AddDays(-int.Parse(NoticeData.Parse(notice.Data).Number));
            }
        });

        await Resolve<OldRecordsCleaner>().RunAsync();

        (await notices.GetAsync(new Abp.UserIdentifier(null, user), true, 0, 10)).Items.Single().Data.Number.ShouldBe("89");

        await InUnitOfWorkAsync(async () =>
        {
            (await Resolve<IRepository<IdempotencyRecord, long>>().GetAllListAsync(r => r.Scope == scope))
                .Single().ExpiresAt.ShouldBeGreaterThan(now);
            (await Resolve<IRepository<LoginTicket, long>>().GetAllListAsync(t => t.AllowedAccounts == scope))
                .Single().ExpiresAt.ShouldBeGreaterThan(now);
            (await Resolve<IRepository<RefreshToken, long>>().GetAllListAsync(t => t.FamilyId == family)).Count.ShouldBe(1);
            (await Resolve<IRepository<PageReport, long>>().GetAllListAsync(r => r.DoctorId == doctorId)).Count.ShouldBe(2);
            using (Resolve<IUnitOfWorkManager>().Current.DisableFilter(AbpDataFilters.MayHaveTenant))
            {
                (await Resolve<IRepository<AuditLog, long>>().GetAllListAsync(l => l.ServiceName == scope))
                    .Select(l => l.TenantId).ShouldBe(new int?[] { null, 1 }, ignoreOrder: true);
            }

            (await Resolve<IRepository<NotificationLog, long>>().GetAllListAsync(l => l.MaskedPhone == scope)).Count.ShouldBe(1);
        });
    }
}
