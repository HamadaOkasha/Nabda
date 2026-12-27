using System;

namespace Nabda.Data;

/// <summary>
/// Data that belongs to Nabda itself: neither <see cref="IHasOwnerDoctor"/> nor <see cref="IClinicData"/>, so no filter
/// protects it.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class PlatformDataAttribute : Attribute
{
}
