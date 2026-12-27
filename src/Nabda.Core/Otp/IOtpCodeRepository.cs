using Abp.Domain.Repositories;
using System;
using System.Linq.Expressions;
using System.Threading.Tasks;

namespace Nabda.Otp;

/// <summary>The changes are single conditional updates, so that parallel requests cannot both succeed.</summary>
public interface IOtpCodeRepository : IRepository<OtpCode, long>
{
    /// <returns>
    /// The creation time of the <paramref name="n"/>th newest matching code made after
    /// <paramref name="since"/>, or null if there are fewer.
    /// </returns>
    Task<DateTime?> GetNthNewestTimeAsync(Expression<Func<OtpCode, bool>> filter, DateTime since, int n);

    /// <returns>False if the code is unknown, expired, already verified or out of attempts.</returns>
    Task<bool> TryCountAttemptAsync(Guid publicId, string phone, OtpPurpose purpose, DateTime now, int maxAttempts);

    /// <returns>False if another request verified it first.</returns>
    Task<bool> TryMarkVerifiedAsync(long id, DateTime now, byte[] proofHash, DateTime proofExpiresAt);

    /// <returns>False if the proof is unknown, expired, used or for another purpose.</returns>
    Task<bool> TryConsumeAsync(byte[] proofHash, OtpPurpose purpose, DateTime now);
}
