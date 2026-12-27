using Abp.Configuration.Startup;
using Abp.Dependency;
using System;
using System.Security.Cryptography;
using System.Text;

namespace Nabda.Bookings;

/// <summary>
/// The secret that lets a patient act on their hold. Only its hash is stored, and it is derived from the hold's
/// <see cref="AppointmentHold.PublicId"/>, so that a repeated request can be answered with the same token.
/// </summary>
public class HoldTokens : ITransientDependency
{
    private readonly IAbpStartupConfiguration _configuration;

    public HoldTokens(IAbpStartupConfiguration configuration)
    {
        _configuration = configuration;
    }

    /// <summary>Store <see cref="Authorization.Login.SecretToken.Hash"/> of it.</summary>
    public string Create(Guid publicId)
    {
        var key = HKDF.DeriveKey(
            HashAlgorithmName.SHA256,
            Encoding.UTF8.GetBytes(_configuration.Settings.SettingEncryptionConfiguration.DefaultPassPhrase),
            SHA256.HashSizeInBytes,
            info: Encoding.UTF8.GetBytes("Nabda.HoldToken"));

        return Convert.ToHexString(HMACSHA256.HashData(key, publicId.ToByteArray()));
    }
}
