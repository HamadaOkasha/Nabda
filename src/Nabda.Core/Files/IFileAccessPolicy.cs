using Abp.Dependency;
using System.Threading.Tasks;

namespace Nabda.Files;

/// <summary>
/// Decides who may download files of one category. A category without a policy is closed to everyone.
/// The class name must end with "FileAccessPolicy" to be registered.
/// </summary>
public interface IFileAccessPolicy : ITransientDependency
{
    FileCategory Category { get; }

    /// <summary>Files of another tenant are refused before a tenant user gets here.</summary>
    Task<bool> CanReadAsync(StoredFile file, long userId, int? tenantId);
}
