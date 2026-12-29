using Abp.Dependency;
using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Domain.Uow;
using Abp.UI;
using Nabda.Auditing;
using Nabda.Configuration;
using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Transactions;

namespace Nabda.Files;

public class StoredFileManager : DomainService
{
    /// <summary>Of a photo that visitors load on phones. The portal makes a photo smaller before it uploads it.</summary>
    public const int MaxProfileImageBytes = 1024 * 1024;

    private readonly IRepository<StoredFile, Guid> _fileRepository;
    private readonly IRepository<SensitiveAccessLog, long> _accessLogRepository;
    private readonly IFileStore _fileStore;
    private readonly IIocResolver _iocResolver;

    public StoredFileManager(
        IRepository<StoredFile, Guid> fileRepository,
        IRepository<SensitiveAccessLog, long> accessLogRepository,
        IFileStore fileStore,
        IIocResolver iocResolver)
    {
        _fileRepository = fileRepository;
        _accessLogRepository = accessLogRepository;
        _fileStore = fileStore;
        _iocResolver = iocResolver;
        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    /// <summary>
    /// Checks and stores an upload. The file is removed again if the unit of work does not commit.
    /// </summary>
    [UnitOfWork]
    public virtual async Task<StoredFile> SaveAsync(Stream stream, FileCategory category, StoredFileOwner owner)
    {
        if (!Enum.IsDefined(category))
        {
            throw new ArgumentOutOfRangeException(nameof(category));
        }

        var content = await ReadAsync(stream);
        var type = FileType.Detect(content);
        if (type == null || (category == FileCategory.ProfileImage && type == FileType.Pdf))
        {
            throw new UserFriendlyException(L("FileTypeNotAllowed"));
        }

        if (category == FileCategory.ProfileImage)
        {
            // It is shown to the public
            content = ImageCleaner.Clean(content) ?? throw new UserFriendlyException(L("ImageDamaged"));
            if (content.Length > MaxProfileImageBytes)
            {
                throw new UserFriendlyException(L("ProfileImageTooLarge", MaxProfileImageBytes / 1024));
            }
        }

        var id = Guid.NewGuid();
        var file = new StoredFile
        {
            Id = id,
            Category = category,
            TenantId = owner.TenantId,
            OwnerDoctorId = owner.OwnerDoctorId,
            UploadedBy = owner.UploadedBy,
            ContentType = type.ContentType,
            Size = content.Length,
            Sha256 = Convert.ToHexString(SHA256.HashData(content)),
            StoragePath = _fileStore.GetPath(id)
        };

        CurrentUnitOfWork.Failed += (_, _) => DeleteAfterRollback(file);
        await _fileStore.SaveAsync(file.StoragePath, content);
        await _fileRepository.InsertAsync(file);

        return file;
    }

    /// <summary>
    /// Opens a file for a signed-in user and records it in the sensitive access log.
    /// Returns null both for an unknown file and for one the user may not read.
    /// </summary>
    public async Task<StoredFileDownload> OpenForDownloadAsync(Guid id, long userId, int? tenantId)
    {
        // Its own unit of work, so the log is committed before anything is sent
        using var unitOfWork = UnitOfWorkManager.Begin(TransactionScopeOption.RequiresNew);

        var file = await _fileRepository.FirstOrDefaultAsync(id);
        if (file == null || !await CanReadAsync(file, userId, tenantId))
        {
            Logger.Warn($"Refused download of file {id} by user {userId} of tenant {tenantId}.");
            return null;
        }

        var content = await ReadAsync(file);
        await _accessLogRepository.InsertAsync(new SensitiveAccessLog
        {
            UserId = userId,
            TenantId = tenantId,
            EntityType = nameof(StoredFile),
            EntityId = file.Id.ToString(),
            Action = SensitiveAccessLog.Download
        });
        await unitOfWork.CompleteAsync();

        return new StoredFileDownload
        {
            Content = new MemoryStream(content, writable: false),
            ContentType = file.ContentType,
            FileName = $"file-{file.Id:N}.{FileType.FromContentType(file.ContentType).Extension}"
        };
    }

    /// <summary>
    /// Opens a doctor's photo for anyone. The caller has checked that it is public. It is not a sensitive file, so
    /// nothing is recorded.
    /// </summary>
    /// <returns>Null for a file that is not a whole picture.</returns>
    [UnitOfWork]
    public virtual async Task<StoredFileDownload> OpenPublicPhotoAsync(Guid id)
    {
        var file = await _fileRepository.SingleAsync(f => f.Id == id && f.Category == FileCategory.ProfileImage);

        // Again, because a photo can have been stored before photos were cleaned
        var clean = ImageCleaner.Clean(await ReadAsync(file));

        return clean == null
            ? null
            : new StoredFileDownload { Content = new MemoryStream(clean), ContentType = file.ContentType };
    }

    /// <summary>
    /// In memory: files are small, and nothing is sent before all of it is known to be what was saved. The cipher cannot
    /// tell that alone, because it lets through files from before they were closed.
    /// </summary>
    private async Task<byte[]> ReadAsync(StoredFile file)
    {
        var content = await _fileStore.ReadAsync(file.StoragePath);

        return Convert.ToHexString(SHA256.HashData(content)) == file.Sha256
            ? content
            : throw new CryptographicException($"File {file.Id} is not the one that was saved.");
    }

    private async Task<bool> CanReadAsync(StoredFile file, long userId, int? tenantId)
    {
        if (tenantId.HasValue && file.TenantId.HasValue && file.TenantId != tenantId)
        {
            return false;
        }

        var policies = _iocResolver.ResolveAll<IFileAccessPolicy>();
        try
        {
            // None, or two that may disagree: closed
            var matching = policies.Where(p => p.Category == file.Category).ToList();
            return matching.Count == 1 && await matching[0].CanReadAsync(file, userId, tenantId);
        }
        finally
        {
            foreach (var policy in policies)
            {
                _iocResolver.Release(policy);
            }
        }
    }

    /// <summary>Reads at most one byte over the limit, whatever length the stream claims.</summary>
    private async Task<byte[]> ReadAsync(Stream stream)
    {
        var maxSize = int.Parse(await SettingManager.GetSettingValueForApplicationAsync(AppSettingNames.MaxFileSizeBytes));

        var buffer = new byte[maxSize + 1];
        var length = await stream.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false);
        if (length == 0)
        {
            throw new UserFriendlyException(L("FileIsEmpty"));
        }

        if (length > maxSize)
        {
            throw new UserFriendlyException(L("FileIsTooLarge{0}", maxSize / (1024d * 1024d)));
        }

        return buffer[..length];
    }

    private void DeleteAfterRollback(StoredFile file)
    {
        try
        {
            _fileStore.Delete(file.StoragePath);
        }
        catch (Exception exception)
        {
            // Must not hide the error that caused the rollback
            Logger.Error($"File {file.Id} was left on disk after a rollback.", exception);
        }
    }
}
