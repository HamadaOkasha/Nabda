namespace Nabda.Users.Dto;

public class UnlockUserDto
{
    public long UserId { get; set; }

    /// <summary>The clinic of the account. Null for platform staff, applicants and patients.</summary>
    public int? TenantId { get; set; }
}
