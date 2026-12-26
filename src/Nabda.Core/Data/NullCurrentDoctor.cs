namespace Nabda.Data;

/// <summary>For a DbContext made outside the application, such as by the EF tools: nobody is a doctor.</summary>
public class NullCurrentDoctor : ICurrentDoctor
{
    public int? DoctorId => null;
}
