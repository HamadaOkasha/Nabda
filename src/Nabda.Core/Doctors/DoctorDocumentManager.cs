using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Domain.Uow;
using Abp.Timing;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Files;
using Nabda.Notifications;
using Nabda.Timing;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Doctors;

/// <summary>A doctor's uploads: documents and the optional photo. Replaced files are kept.</summary>
public class DoctorDocumentManager : DomainService
{
    /// <summary>In <see cref="UploadLimitDays"/> days, so that one account cannot fill the disk.</summary>
    public const int MaxFilesPerDoctor = 100;
    public const int UploadLimitDays = 30;

    private readonly DoctorApplicationManager _applicationManager;
    private readonly DoctorStatusManager _statusManager;
    private readonly StoredFileManager _storedFileManager;
    private readonly IRepository<DoctorDocument, long> _documents;
    private readonly IRepository<StoredFile, Guid> _files;

    public DoctorDocumentManager(
        DoctorApplicationManager applicationManager,
        DoctorStatusManager statusManager,
        StoredFileManager storedFileManager,
        IRepository<DoctorDocument, long> documents,
        IRepository<StoredFile, Guid> files)
    {
        _applicationManager = applicationManager;
        _statusManager = statusManager;
        _storedFileManager = storedFileManager;
        _documents = documents;
        _files = files;

        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    /// <summary>
    /// Adds a document waiting for review. It takes the place of one of its type that still waits; an accepted one
    /// stays in force until the new one is accepted.
    /// </summary>
    public Task<DoctorDocument> UploadAsync(
        long userId, DocumentType type, Stream content, string number, DateOnly? expiryDate)
    {
        if (!Enum.IsDefined(type))
        {
            throw new UserFriendlyException(L("DocumentTypeRequired"));
        }

        number = string.IsNullOrWhiteSpace(number) ? null : number.Trim();
        // Normalizing can make it longer: one Arabic character may stand for several letters
        if (number?.Length > DoctorDocument.MaxNumberLength ||
            LicenseNumbers.Normalize(number)?.Length > LicenseNumbers.MaxLength)
        {
            throw new UserFriendlyException(L("DocumentNumberTooLong", DoctorDocument.MaxNumberLength));
        }

        if (DoctorDocument.NeedsNumberAndExpiry(type))
        {
            // A number of punctuation only is no number.
            if (LicenseNumbers.Normalize(number) == null)
            {
                throw new UserFriendlyException(L("DocumentNumberRequired"));
            }

            if (expiryDate == null)
            {
                throw new UserFriendlyException(L("DocumentExpiryDateRequired"));
            }
        }

        if (expiryDate < EgyptTime.Today(Clock.Now))
        {
            throw new UserFriendlyException(L("DocumentAlreadyExpired"));
        }

        return _applicationManager.ChangeAsync(userId, async (doctor, application) =>
        {
            var file = await SaveFileAsync(content, FileCategory.DoctorDocument, doctor, userId);

            var waiting = await _documents.FirstOrDefaultAsync(d =>
                d.DoctorId == doctor.Id && d.Type == type && d.Status == DocumentStatus.Pending);
            if (waiting != null)
            {
                _statusManager.Change(waiting, DocumentStatus.Superseded);
                // First, because the database allows one waiting document of a type.
                await UnitOfWorkManager.Current.SaveChangesAsync();
            }

            var document = new DoctorDocument
            {
                DoctorId = doctor.Id,
                Type = type,
                FileId = file.Id,
                Number = number,
                ExpiryDate = expiryDate
            };
            await _documents.InsertAndGetIdAsync(document);
            if (application.IsPublished)
            {
                // Before that, the whole application is reviewed at once
                await _applicationManager.TellPlatformAsync(doctor.Id, Notices.DocumentToReview);
            }

            return document;
        });
    }

    public Task<Guid> SetPhotoAsync(long userId, Stream content)
    {
        return _applicationManager.ChangeAsync(userId, async (doctor, application) =>
        {
            var file = await SaveFileAsync(content, FileCategory.ProfileImage, doctor, userId);
            doctor.ProfileImageId = file.Id;

            return file.Id;
        });
    }

    public Task RemovePhotoAsync(long userId)
    {
        return _applicationManager.ChangeAsync(userId, (doctor, application) =>
        {
            doctor.ProfileImageId = null;
            return Task.FromResult(true);
        });
    }

    /// <summary>For a file of any category. The caller has the lock of the application.</summary>
    internal async Task<StoredFile> SaveFileAsync(Stream content, FileCategory category, Doctor doctor, long userId)
    {
        var since = Clock.Now.AddDays(-UploadLimitDays);
        if (await _files.GetAll().CountAsync(f => f.OwnerDoctorId == doctor.Id && f.CreationTime >= since) >= MaxFilesPerDoctor)
        {
            throw new UserFriendlyException(L("TooManyUploads"));
        }

        // Platform files: no tenant, also after the doctor has one.
        return await _storedFileManager.SaveAsync(
            content, category, new StoredFileOwner { OwnerDoctorId = doctor.Id, UploadedBy = userId });
    }
}
