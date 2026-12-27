namespace Nabda.Data;

public static class NabdaDataFilters
{
    public const string OwnerDoctor = "OwnerDoctor";

    public const string ClinicData = "ClinicData";

    /// <summary>
    /// Off by default: while enabled on a unit of work (for tenant provisioning), a change saved inside that scope may
    /// move an <see cref="IHasOwnerDoctor"/> row from no tenant to the current tenant, and nothing else is relaxed.
    /// </summary>
    public const string AssignOwnerToClinic = "AssignOwnerToClinic";
}
