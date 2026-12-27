using Abp.Domain.Repositories;
using Abp.Domain.Uow;
using Abp.Localization;
using Nabda.Authorization.Users;
using Nabda.Notifications;
using Nabda.Outbox;
using System;
using System.Globalization;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Nabda.Authorization.Login;

/// <summary>Tells the owner of a phone that a password was changed, without saying which account or how.</summary>
public class PasswordChangedNotification : IOutboxHandler
{
    public const string Type = "PasswordChanged";

    private readonly IRepository<User, long> _userRepository;
    private readonly NotificationManager _notifications;
    private readonly ILocalizationManager _localization;
    private readonly IUnitOfWorkManager _unitOfWorkManager;

    public record Payload(long UserId, int? TenantId, string Language);

    public PasswordChangedNotification(
        IRepository<User, long> userRepository,
        NotificationManager notifications,
        ILocalizationManager localization,
        IUnitOfWorkManager unitOfWorkManager)
    {
        _userRepository = userRepository;
        _notifications = notifications;
        _localization = localization;
        _unitOfWorkManager = unitOfWorkManager;
    }

    public string EventType => Type;

    public async Task HandleAsync(long messageId, string payloadJson, CancellationToken cancellationToken)
    {
        if (await _notifications.WasSentToPhoneAsync(messageId))
        {
            return;
        }

        var payload = JsonSerializer.Deserialize<Payload>(payloadJson);
        User user;
        using (_unitOfWorkManager.Current.SetTenantId(payload.TenantId))
        {
            user = await _userRepository.FirstOrDefaultAsync(payload.UserId);
        }

        // The account can be gone by now.
        if (user?.PhoneNumber == null)
        {
            return;
        }

        var text = _localization.GetString(
            NabdaConsts.LocalizationSourceName, "PasswordChangedMessage", CultureInfo.GetCultureInfo(payload.Language));

        await _notifications.SendToPhoneAsync(
            user.PhoneNumber,
            text,
            new MessageTemplate(Type, payload.Language, Array.Empty<TemplateValue>()),
            messageId,
            cancellationToken,
            payload.TenantId);
    }
}
