using Abp.Configuration.Startup;
using Abp.Dependency;
using Abp.Timing;
using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Nabda.Offline;

/// <param name="Signature">Of <see cref="DeviceSecrets.GetSignedText"/>, in Base64.</param>
public record DeviceProof(Guid DeviceId, string Challenge, string Signature);

/// <summary>
/// What the server and a registered browser share. Nothing is stored: everything comes from the passphrase of the
/// server, so changing that locks the devices until their users set a new PIN online.
/// </summary>
public class DeviceSecrets : ITransientDependency
{
    /// <summary>Also covers a clock of the device that is wrong: it never makes a time itself.</summary>
    public static readonly TimeSpan ChallengeLifetime = TimeSpan.FromMinutes(10);

    private readonly IAbpStartupConfiguration _configuration;

    public DeviceSecrets(IAbpStartupConfiguration configuration)
    {
        _configuration = configuration;
    }

    /// <summary>To be signed by the device within <see cref="ChallengeLifetime"/>.</summary>
    public string CreateChallenge()
    {
        var time = new DateTimeOffset(Clock.Now).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);

        return $"{time}.{Sign("Nabda.DeviceChallenge", time)}";
    }

    /// <param name="userId">Who uses it now, or 0 if nobody is signed in.</param>
    public static string GetSignedText(Guid deviceId, long userId, string challenge)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{deviceId:D}|{userId}|{challenge}");
    }

    /// <summary>A P-256 key, and no other.</summary>
    public static bool IsPublicKey(string text)
    {
        try
        {
            using var key = Import(text);

            return key.ExportParameters(false).Curve.Oid.Value == ECCurve.NamedCurves.nistP256.Oid.Value;
        }
        catch (Exception exception) when (exception is FormatException or CryptographicException)
        {
            return false;
        }
    }

    public bool IsValid(DeviceProof proof, string publicKey, long userId)
    {
        if (!IsFresh(proof.Challenge))
        {
            return false;
        }

        try
        {
            using var key = Import(publicKey);

            return key.VerifyData(
                Encoding.UTF8.GetBytes(GetSignedText(proof.DeviceId, userId, proof.Challenge)),
                Convert.FromBase64String(proof.Signature),
                HashAlgorithmName.SHA256);
        }
        catch (Exception exception) when (exception is FormatException or CryptographicException)
        {
            return false;
        }
    }

    /// <summary>
    /// Opens what one user has saved on one device, if their PIN is lost. The same each time, so it is given only to that
    /// device, with the user's password.
    /// </summary>
    public string GetRecoveryKey(Guid deviceId, long userId)
    {
        return Convert.ToBase64String(HMACSHA256.HashData(
            GetKey("Nabda.OfflineRecovery"),
            Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{deviceId:D}|{userId}"))));
    }

    private bool IsFresh(string challenge)
    {
        var parts = (challenge ?? "").Split('.');
        if (parts.Length != 2 ||
            !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var time) ||
            !CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(parts[1]), Encoding.UTF8.GetBytes(Sign("Nabda.DeviceChallenge", parts[0]))))
        {
            return false;
        }

        return new DateTimeOffset(Clock.Now).ToUnixTimeSeconds() - time <= ChallengeLifetime.TotalSeconds;
    }

    private string Sign(string purpose, string text)
    {
        return Convert.ToHexString(HMACSHA256.HashData(GetKey(purpose), Encoding.UTF8.GetBytes(text)));
    }

    private byte[] GetKey(string purpose)
    {
        return HKDF.DeriveKey(
            HashAlgorithmName.SHA256,
            Encoding.UTF8.GetBytes(_configuration.Settings.SettingEncryptionConfiguration.DefaultPassPhrase),
            SHA256.HashSizeInBytes,
            info: Encoding.UTF8.GetBytes(purpose));
    }

    private static ECDsa Import(string publicKey)
    {
        var key = ECDsa.Create();
        try
        {
            key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(publicKey), out _);
            return key;
        }
        catch
        {
            key.Dispose();
            throw;
        }
    }
}
