using Abp.Domain.Entities;
using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Domain.Uow;
using Abp.Runtime.Session;
using Abp.Runtime.Validation;
using Abp.Timing;
using Microsoft.EntityFrameworkCore;
using Nabda.Doctors;
using Nabda.Locking;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Transactions;

namespace Nabda.Bookings;

/// <summary>
/// The only way to take a time: two requests for overlapping times run one after the other, so that the second sees
/// what the first saved.
/// </summary>
/// <remarks>
/// <para>
/// Call it outside a transaction: it opens its own, and repeats the work in a new one after a deadlock. So the work
/// reads everything it decides on again, without tracking, creates its entities itself and has no effects outside the
/// database.
/// </para>
/// <para>
/// The locks are <see cref="AppLockNames.Doctor"/>, shared, which changes of the doctor's setup take exclusively, and
/// then one for each date of <see cref="BookingDates.For"/>, earliest first.
/// </para>
/// </remarks>
public class BookingTransaction : DomainService
{
    public const int MaxDeadlockRetries = 3;

    public static readonly TimeSpan LockTimeout = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan RecordLifetime = TimeSpan.FromDays(1);

    // Follows the call, so that the queue, bookings and payments need not pass it on
    private static readonly AsyncLocal<Replay> CurrentReplay = new();

    private readonly IAppLock _appLock;
    private readonly IBookingGate _gate;
    private readonly IDatabaseErrors _errors;
    private readonly IRepository<IdempotencyRecord, long> _records;
    private readonly IRepository<Doctor> _doctors;

    public IAbpSession AbpSession { get; set; } = NullAbpSession.Instance;

    public BookingTransaction(
        IAppLock appLock,
        IBookingGate gate,
        IDatabaseErrors errors,
        IRepository<IdempotencyRecord, long> records,
        IRepository<Doctor> doctors)
    {
        _appLock = appLock;
        _gate = gate;
        _errors = errors;
        _records = records;
        _doctors = doctors;
        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    public static string DateLockName(int tenantId, DateOnly date)
    {
        return string.Create(CultureInfo.InvariantCulture, $"Booking:{tenantId}:{date:yyyy-MM-dd}");
    }

    /// <param name="isTaken">
    /// A cheap look, outside the transaction, that refuses early. The work must check again.
    /// </param>
    /// <exception cref="BookingRefusedException">The time is taken, or the request should be sent again.</exception>
    public Task<T> RunAsync<T>(
        int doctorId,
        IReadOnlyCollection<DateOnly> dates,
        Func<BookingContext, Task<T>> work,
        Func<Task<bool>> isTaken = null)
    {
        return RunCoreAsync(doctorId, dates, work, isTaken, null);
    }

    /// <summary>
    /// Like <see cref="RunAsync{T}"/>, but once for each key: a repeated request gets the first result and does nothing.
    /// </summary>
    /// <returns>What the work returned, for this request or the one it repeats.</returns>
    public Task<string> RunOnceAsync(
        IdempotentRequest request,
        int doctorId,
        IReadOnlyCollection<DateOnly> dates,
        Func<BookingContext, Task<string>> work,
        Func<Task<bool>> isTaken = null)
    {
        if (request.Key == Guid.Empty)
        {
            // A client that forgot to choose one would share it with every other such client
            throw new AbpValidationException("An idempotency key cannot be empty.");
        }

        var tenantId = GetTenantId();
        var key = new RecordKey(
            string.Create(CultureInfo.InvariantCulture, $"{tenantId}:{request.Operation}"),
            request.Key,
            SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(request.Body, request.Body.GetType())));

        return RunCoreAsync(doctorId, dates, work, isTaken, key);
    }

    /// <summary>
    /// Like <see cref="RunAsync{T}"/>, but alone: no booking of the doctor runs meanwhile, so every date counts as locked.
    /// For what changes many dates at once.
    /// </summary>
    public Task<T> RunExclusiveAsync<T>(int doctorId, Func<BookingContext, Task<T>> work)
    {
        return RunCoreAsync(doctorId, null, work, null, null);
    }

    /// <summary>
    /// Runs work that calls this class, for something that was done earlier. It must open one transaction, not more.
    /// </summary>
    public async Task<T> ReplayAsync<T>(Replay replay, Func<Task<T>> work)
    {
        if (CurrentReplay.Value != null)
        {
            throw new InvalidOperationException("One replay cannot run inside another.");
        }

        CurrentReplay.Value = replay; // Ends with this method
        return await work();
    }

    /// <summary>Reads as the current clinic, before or after a booking. What is read may change at once.</summary>
    public Task<T> ReadAsync<T>(Func<Task<T>> read)
    {
        return InUnitOfWorkAsync(GetTenantId(), false, read);
    }

    /// <param name="dates">Null for all of them.</param>
    private async Task<T> RunCoreAsync<T>(
        int doctorId,
        IReadOnlyCollection<DateOnly> dates,
        Func<BookingContext, Task<T>> work,
        Func<Task<bool>> isTaken,
        RecordKey key)
    {
        if (UnitOfWorkManager.Current?.Options.IsTransactional == true)
        {
            throw new InvalidOperationException("A booking opens its own transaction: disable the unit of work of the caller.");
        }

        if (dates?.Count == 0)
        {
            throw new ArgumentException("A booking locks at least one date.", nameof(dates));
        }

        var tenantId = GetTenantId();
        var ordered = dates?.Distinct().OrderBy(d => d).ToList();

        // Before the quick check, which would find the time taken by the request that is being repeated.
        var first = await FindResultAsync<T>(tenantId, key);
        if (first.Found)
        {
            return first.Result;
        }

        using var entry = await _gate.EnterAsync(doctorId, ordered ?? new List<DateOnly>()) ?? throw Refuse(BookingRefusal.TryAgain);

        if (isTaken != null && CurrentReplay.Value == null && await LooksTakenAsync(tenantId, isTaken))
        {
            first = await FindResultAsync<T>(tenantId, key);
            return first.Found ? first.Result : throw Refuse(BookingRefusal.SlotTaken);
        }

        for (var retries = 0; ; retries++)
        {
            try
            {
                return await InUnitOfWorkAsync(tenantId, true, () => LockAndRunAsync(tenantId, doctorId, ordered, work, key));
            }
            catch (Exception exception) when (_errors.IsDeadlock(exception))
            {
                if (retries == MaxDeadlockRetries)
                {
                    Logger.Warn("A booking gave up after repeated deadlocks.", exception);
                    throw Refuse(BookingRefusal.TryAgain);
                }
            }
            catch (TimeoutException exception)
            {
                Logger.Warn("A booking could not get its locks.", exception);
                throw Refuse(BookingRefusal.TryAgain);
            }
            catch (Exception exception) when (
                _errors.IsDuplicate(exception, BookingIndexes.AppointmentSlot) ||
                _errors.IsDuplicate(exception, BookingIndexes.IdempotencyKey))
            {
                // Another request committed first, possibly this same one.
                first = await FindResultAsync<T>(tenantId, key);
                return first.Found ? first.Result : throw Refuse(BookingRefusal.SlotTaken);
            }
        }
    }

    private async Task<T> LockAndRunAsync<T>(
        int tenantId,
        int doctorId,
        IReadOnlyList<DateOnly> dates,
        Func<BookingContext, Task<T>> work,
        RecordKey key)
    {
        if (dates == null)
        {
            await _appLock.AcquireAsync(AppLockNames.Doctor(doctorId), LockTimeout);
        }
        else
        {
            await _appLock.AcquireSharedAsync(AppLockNames.Doctor(doctorId), LockTimeout);
        }

        foreach (var date in dates ?? Array.Empty<DateOnly>())
        {
            await _appLock.AcquireAsync(DateLockName(tenantId, date), LockTimeout);
        }

        var now = Clock.Now;

        // Ties the doctor of the rows to the tenant of the rows, which no foreign key can.
        if (!await (await _doctors.GetAllAsync()).AnyAsync(d => d.Id == doctorId && d.TenantId == tenantId))
        {
            throw new EntityNotFoundException(typeof(Doctor), doctorId);
        }

        var recorded = await ReadResultAsync<T>(key);
        if (recorded.Found)
        {
            return recorded.Result;
        }

        var context = new BookingContext(tenantId, doctorId, now, dates, Refuse, CurrentReplay.Value);
        T result;
        try
        {
            result = await work(context);
            if (context.Replay?.SaveResult != null)
            {
                await context.Replay.SaveResult(result);
            }
        }
        finally
        {
            context.Close();
        }

        if (key != null)
        {
            await _records.InsertAsync(new IdempotencyRecord
            {
                Scope = key.Scope,
                Key = key.Key,
                RequestHash = key.Hash,
                ResultReference = (string)(object)result,
                ExpiresAt = now + RecordLifetime
            });
        }

        return result;
    }

    /// <summary>A deadlock counts as "not taken": the work looks again, inside the locks.</summary>
    private async Task<bool> LooksTakenAsync(int tenantId, Func<Task<bool>> isTaken)
    {
        try
        {
            return await InUnitOfWorkAsync(tenantId, false, isTaken);
        }
        catch (Exception exception) when (_errors.IsDeadlock(exception))
        {
            return false;
        }
    }

    private async Task<(bool Found, T Result)> FindResultAsync<T>(int tenantId, RecordKey key)
    {
        if (key == null)
        {
            return default;
        }

        for (var retries = 0; ; retries++)
        {
            try
            {
                return await InUnitOfWorkAsync(tenantId, false, () => ReadResultAsync<T>(key));
            }
            catch (Exception exception) when (_errors.IsDeadlock(exception))
            {
                if (retries == MaxDeadlockRetries)
                {
                    Logger.Warn("A booking gave up after repeated deadlocks.", exception);
                    throw Refuse(BookingRefusal.TryAgain);
                }
            }
        }
    }

    /// <summary>A key is only used with <see cref="RunOnceAsync"/>, where the result is a string.</summary>
    private async Task<(bool Found, T Result)> ReadResultAsync<T>(RecordKey key)
    {
        if (key == null)
        {
            return default;
        }

        var record = await (await _records.GetAllAsync())
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Scope == key.Scope && r.Key == key.Key);

        if (record == null)
        {
            return default;
        }

        if (!record.RequestHash.AsSpan().SequenceEqual(key.Hash))
        {
            throw Refuse(BookingRefusal.KeyReused);
        }

        return (true, (T)(object)record.ResultReference);
    }

    private async Task<T> InUnitOfWorkAsync<T>(int tenantId, bool isTransactional, Func<Task<T>> work)
    {
        using var unitOfWork = UnitOfWorkManager.Begin(new UnitOfWorkOptions
        {
            Scope = TransactionScopeOption.RequiresNew,
            IsTransactional = isTransactional,
            IsolationLevel = isTransactional ? System.Transactions.IsolationLevel.ReadCommitted : null
        });

        using (UnitOfWorkManager.Current.SetTenantId(tenantId))
        {
            var result = await work();
            await unitOfWork.CompleteAsync();

            return result;
        }
    }

    private int GetTenantId()
    {
        var tenantId = UnitOfWorkManager.Current != null ? UnitOfWorkManager.Current.GetTenantId() : AbpSession.TenantId;

        return tenantId ?? throw new InvalidOperationException("A booking needs the clinic's tenant.");
    }

    private BookingRefusedException Refuse(BookingRefusal refusal)
    {
        // Written out, so that the test of the texts sees each key
        var message = refusal switch
        {
            BookingRefusal.SlotTaken => L("BookingSlotTaken"),
            BookingRefusal.TryAgain => L("BookingTryAgain"),
            BookingRefusal.KeyReused => L("BookingKeyReused"),
            BookingRefusal.NotAvailable => L("BookingNotAvailable"),
            BookingRefusal.HoldExpired => L("BookingHoldExpired"),
            BookingRefusal.PhoneNotVerified => L("BookingPhoneNotVerified"),
            BookingRefusal.TooManyHolds => L("BookingTooManyHolds"),
            BookingRefusal.TooManyBookings => L("BookingTooManyBookings"),
            BookingRefusal.ChangeNotAllowed => L("BookingChangeNotAllowed"),
            _ => throw new ArgumentOutOfRangeException(nameof(refusal), refusal, null)
        };

        return new BookingRefusedException(refusal, message);
    }

    private record RecordKey(string Scope, Guid Key, byte[] Hash);
}
