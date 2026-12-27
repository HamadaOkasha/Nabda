namespace Nabda.Authorization.Login;

/// <summary>Claims of an access token that ABP does not define.</summary>
public static class NabdaClaimTypes
{
    public const string UserType = "nabda_user_type";

    /// <summary>Only in the tokens of doctors and applicants who have a doctor profile.</summary>
    public const string DoctorId = "nabda_doctor_id";
}
