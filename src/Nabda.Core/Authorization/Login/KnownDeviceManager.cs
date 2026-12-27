using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Timing;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization.Users;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Authorization.Login;

/// <summary>
/// The devices that may fail on their own count. The caller holds the locks of the accounts.
/// </summary>
public class KnownDeviceManager : DomainService
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(180);

    private readonly IRepository<KnownDevice, long> _deviceRepository;

    public KnownDeviceManager(IRepository<KnownDevice, long> deviceRepository)
    {
        _deviceRepository = deviceRepository;
    }

    /// <summary>
    /// For before the locks are held. It loads nothing: a row read now would be handed out again, with its old
    /// count, by the read after the locks.
    /// </summary>
    public async Task<bool> IsKnownAsync(string token, IReadOnlyCollection<long> userIds)
    {
        if (string.IsNullOrEmpty(token))
        {
            return false;
        }

        var hash = SecretToken.Hash(token);
        var now = Clock.Now;

        return await (await _deviceRepository.GetAllAsync())
            .AnyAsync(d => d.TokenHash == hash && userIds.Contains(d.UserId) && d.ExpiresAt > now);
    }

    /// <returns>By user ID, the accounts the cookie is known to.</returns>
    public async Task<Dictionary<long, KnownDevice>> FindAsync(string token, IReadOnlyCollection<User> users)
    {
        if (string.IsNullOrEmpty(token) || users.Count == 0)
        {
            return new Dictionary<long, KnownDevice>();
        }

        var hash = SecretToken.Hash(token);
        var ids = users.Select(u => u.Id).ToList();
        var now = Clock.Now;
        var devices = await (await _deviceRepository.GetAllAsync())
            .Where(d => d.TokenHash == hash && ids.Contains(d.UserId) && d.ExpiresAt > now)
            .ToListAsync();

        return devices
            .Where(d => d.SecurityStampHash == SecretToken.Hash(users.First(u => u.Id == d.UserId).SecurityStamp))
            .ToDictionary(d => d.UserId);
    }

    /// <summary>Counts a wrong password of a known device, and forgets the device at the limit.</summary>
    public async Task CountFailureAsync(KnownDevice device, int limit)
    {
        if (++device.FailedCount >= limit)
        {
            await _deviceRepository.DeleteAsync(device);
        }
    }

    /// <summary>
    /// Remembers the browser for the accounts that just signed in. It gets a new secret every time, so that an
    /// old copy of the cookie, or one that someone else put there, stops working.
    /// </summary>
    /// <param name="oldToken">What the browser sent. Its other accounts stay known under the new secret.</param>
    /// <returns>The new secret.</returns>
    public async Task<string> RememberAsync(string oldToken, IReadOnlyCollection<User> users)
    {
        var token = SecretToken.Create();
        var hash = SecretToken.Hash(token);
        var oldHash = string.IsNullOrEmpty(oldToken) ? null : SecretToken.Hash(oldToken);
        var ids = users.Select(u => u.Id).ToList();
        var now = Clock.Now;

        var devices = await (await _deviceRepository.GetAllAsync())
            .Where(d => d.TokenHash == oldHash || (ids.Contains(d.UserId) && d.ExpiresAt <= now))
            .ToListAsync();

        var kept = new Dictionary<long, KnownDevice>();
        foreach (var device in devices)
        {
            if (device.ExpiresAt <= now)
            {
                await _deviceRepository.DeleteAsync(device);
                continue;
            }

            device.TokenHash = hash;
            kept[device.UserId] = device;
        }

        foreach (var user in users)
        {
            if (!kept.TryGetValue(user.Id, out var device))
            {
                device = new KnownDevice { UserId = user.Id, TokenHash = hash, CreationTime = now };
                await _deviceRepository.InsertAsync(device);
            }

            device.SecurityStampHash = SecretToken.Hash(user.SecurityStamp);
            device.ExpiresAt = now + Lifetime;
            device.FailedCount = 0;
        }

        await CurrentUnitOfWork.SaveChangesAsync();

        return token;
    }
}
