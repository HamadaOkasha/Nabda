using System;
using System.Security.Cryptography;
using System.Text;

namespace Nabda.Authorization.Login;

/// <summary>Random secrets that are given out once and stored only as a hash.</summary>
public static class SecretToken
{
    public const int HashLength = 64;

    public static string Create()
    {
        return Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    }

    public static string Hash(string value)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value ?? string.Empty)));
    }
}
