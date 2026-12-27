using Nabda.Data;
using System.Threading;

namespace Nabda.SqlTests;

/// <summary>The doctor in the token of the running test, if it sets one.</summary>
public class TestCurrentDoctor : ICurrentDoctor
{
    public static readonly AsyncLocal<int?> Id = new();

    public int? DoctorId => Id.Value;
}
