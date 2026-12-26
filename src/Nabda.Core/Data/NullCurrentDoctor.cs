using Abp.Dependency;

namespace Nabda.Data;

/// <summary>Nobody is a doctor until the ID is read from the login token (T-02).</summary>
public class NullCurrentDoctor : ICurrentDoctor, ITransientDependency
{
    public int? DoctorId => null;
}
