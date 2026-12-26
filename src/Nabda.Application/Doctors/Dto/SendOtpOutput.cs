using System;

namespace Nabda.Doctors.Dto;

public class SendOtpOutput
{
    /// <summary>Passed to VerifyOtp. Null if a limit stopped the message.</summary>
    public Guid? Reference { get; set; }

    /// <summary>False also when sending failed: the code still works if the message arrives.</summary>
    public bool Sent { get; set; }

    public int ResendAfterSeconds { get; set; }
}
