namespace Nabda;

public class NabdaConsts
{
    public const string LocalizationSourceName = "Nabda";

    public const string ConnectionStringName = "Default";

    public const bool MultiTenancyEnabled = true;

    public const string ConnectionStringKey = "ConnectionStrings:" + ConnectionStringName;

    public const string EncryptionPassPhraseKey = "Encryption:PassPhrase";

    public const string JwtSecurityKeyKey = "Authentication:JwtBearer:SecurityKey";

    public const int MinSecretLength = 32;
}
