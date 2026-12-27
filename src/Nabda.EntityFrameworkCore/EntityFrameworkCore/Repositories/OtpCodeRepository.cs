using Abp.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Nabda.Otp;
using System;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;

namespace Nabda.EntityFrameworkCore.Repositories;

public class OtpCodeRepository : NabdaRepositoryBase<OtpCode, long>, IOtpCodeRepository
{
    public OtpCodeRepository(IDbContextProvider<NabdaDbContext> dbContextProvider)
        : base(dbContextProvider)
    {
    }

    public async Task<DateTime?> GetNthNewestTimeAsync(Expression<Func<OtpCode, bool>> filter, DateTime since, int n)
    {
        var context = await GetContextAsync();

        return await context.OtpCodes
            .Where(filter)
            .Where(c => c.CreationTime > since)
            .OrderByDescending(c => c.CreationTime)
            .Skip(n - 1)
            .Select(c => (DateTime?)c.CreationTime)
            .FirstOrDefaultAsync();
    }

    public async Task<DateTime?> GetNthNewestMessageTimeAsync(
        Expression<Func<OtpCode, bool>> filter, DateTime since, int n)
    {
        var context = await GetContextAsync();
        var codes = context.OtpCodes.Where(filter);

        return await codes.Where(c => c.CreationTime > since).Select(c => c.CreationTime)
            .Concat(codes.Where(c => c.SmsBackupAt > since).Select(c => c.SmsBackupAt.Value))
            .OrderByDescending(time => time)
            .Skip(n - 1)
            .Select(time => (DateTime?)time)
            .FirstOrDefaultAsync();
    }

    public async Task<bool> TryClaimSmsBackupAsync(long id, DateTime now, DateTime expiresAtLeast, int maxAttempts)
    {
        var context = await GetContextAsync();

        return await context.OtpCodes
            .Where(c => c.Id == id && c.SmsBackupAt == null && c.VerifiedAt == null
                && c.ExpiresAt >= expiresAtLeast && c.Attempts < maxAttempts)
            .ExecuteUpdateAsync(setters => setters.SetProperty(c => c.SmsBackupAt, now)) == 1;
    }

    public async Task<bool> TryCountAttemptAsync(
        Guid publicId, string phone, OtpPurpose purpose, DateTime now, int maxAttempts)
    {
        var context = await GetContextAsync();

        return await context.OtpCodes
            .Where(c => c.PublicId == publicId && c.Phone == phone && c.Purpose == purpose
                && c.VerifiedAt == null && c.ExpiresAt > now && c.Attempts < maxAttempts)
            .ExecuteUpdateAsync(setters => setters.SetProperty(c => c.Attempts, c => c.Attempts + 1)) == 1;
    }

    public async Task<bool> TryMarkVerifiedAsync(long id, DateTime now, byte[] proofHash, DateTime proofExpiresAt)
    {
        var context = await GetContextAsync();

        return await context.OtpCodes
            .Where(c => c.Id == id && c.VerifiedAt == null)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(c => c.VerifiedAt, now)
                .SetProperty(c => c.ProofHash, proofHash)
                .SetProperty(c => c.ProofExpiresAt, proofExpiresAt)) == 1;
    }

    public async Task<bool> TryConsumeAsync(byte[] proofHash, OtpPurpose purpose, DateTime now)
    {
        var context = await GetContextAsync();

        return await context.OtpCodes
            .Where(c => c.ProofHash == proofHash && c.Purpose == purpose
                && c.ConsumedAt == null && c.ProofExpiresAt > now)
            .ExecuteUpdateAsync(setters => setters.SetProperty(c => c.ConsumedAt, now)) == 1;
    }
}
