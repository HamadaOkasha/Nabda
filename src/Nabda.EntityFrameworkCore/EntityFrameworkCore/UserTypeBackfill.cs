namespace Nabda.EntityFrameworkCore;

/// <summary>
/// Gives a type to the users that existed before <c>UserType</c>: users without a tenant are platform staff,
/// users with a tenant are doctors. The migration that adds the column runs it.
/// </summary>
public static class UserTypeBackfill
{
    public const string Sql = "UPDATE AbpUsers SET UserType = CASE WHEN TenantId IS NULL THEN 1 ELSE 4 END";
}
