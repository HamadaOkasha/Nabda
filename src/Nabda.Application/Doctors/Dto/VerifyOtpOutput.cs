namespace Nabda.Doctors.Dto;

public class VerifyOtpOutput
{
    /// <summary>Passed to Register. Valid for a short time, once.</summary>
    public string Proof { get; set; }
}
