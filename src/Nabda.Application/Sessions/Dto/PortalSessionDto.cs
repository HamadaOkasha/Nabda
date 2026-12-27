namespace Nabda.Sessions.Dto;

public class PortalSessionDto
{
    public string AccessToken { get; set; }

    public string EncryptedAccessToken { get; set; }

    public int ExpireInSeconds { get; set; }

    public long UserId { get; set; }

    public string UserType { get; set; }
}
