using Nabda.Sessions.Dto;

namespace Nabda.Doctors.Dto;

public class RegisterDoctorOutput
{
    /// <summary>Null if the account was created but not signed in: the doctor then signs in as usual.</summary>
    public PortalSessionDto Session { get; set; }
}
