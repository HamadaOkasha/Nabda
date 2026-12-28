namespace Nabda;

public class NabdaConsts
{
    public const string LocalizationSourceName = "Nabda";

    /// <summary>Arabic. English is the only other language.</summary>
    public const string DefaultLanguage = "ar";

    public const string ConnectionStringName = "Default";

    public const bool MultiTenancyEnabled = true;

    public const string ConnectionStringKey = "ConnectionStrings:" + ConnectionStringName;

    public const string EncryptionPassPhraseKey = "Encryption:PassPhrase";

    public const string JwtSecurityKeyKey = "Authentication:JwtBearer:SecurityKey";

    public const int MinSecretLength = 32;

    /// <summary>Needed only when seeding has to create an admin user.</summary>
    public const string InitialAdminPasswordKey = "App:InitialAdminPassword";

    /// <summary>The user name of the first host admin. Optional.</summary>
    public const string InitialAdminUserNameKey = "App:InitialAdminUserName";

    /// <summary>The most rows one page of a list can hold.</summary>
    public const int MaxPageSize = 100;

    /// <summary>For every user, unless a tenant's password settings say otherwise.</summary>
    public const int MinPasswordLength = 8;

    public const int MaxKeywordLength = 256;

    public const int MaxSortingLength = 128;
}
