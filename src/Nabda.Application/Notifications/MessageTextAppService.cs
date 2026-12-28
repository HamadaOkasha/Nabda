using Abp.Application.Services.Dto;
using Abp.Authorization;
using Abp.Domain.Repositories;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization;
using Nabda.Notifications.Dto;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Notifications;

/// <summary>
/// The texts of the SMS messages. The placeholders stay as they are: without a time or a link a message is of no use, and
/// an unknown one cannot be filled.
/// </summary>
[AbpAuthorize(PermissionNames.Platform_NotificationTemplates)]
public class MessageTextAppService : NabdaAppServiceBase, IMessageTextAppService
{
    private static readonly string[] Languages = { "ar", "en" };

    private readonly IRepository<NotificationTemplate> _templates;
    private readonly MessageTexts _texts;

    public MessageTextAppService(IRepository<NotificationTemplate> templates, MessageTexts texts)
    {
        _templates = templates;
        _texts = texts;
    }

    /// <summary>One list, because the number of messages is fixed.</summary>
    public async Task<ListResultDto<MessageTextDto>> GetAllAsync()
    {
        var changed = (await _templates.GetAll().AsNoTracking()
                .Where(t => t.Channel == NotificationChannel.Sms && t.IsActive).ToListAsync())
            .ToDictionary(t => (t.EventType, t.Language), t => t.Body);

        return new ListResultDto<MessageTextDto>((
            from name in MessageTexts.Names
            from language in Languages
            let text = _texts.GetDefault(name, CultureInfo.GetCultureInfo(language))
            select new MessageTextDto
            {
                Name = name,
                Language = language,
                Text = changed.GetValueOrDefault((name, language), text),
                DefaultText = text,
                Placeholders = NotificationTemplateRenderer.GetNames(text).Select(n => $"{{{n}}}").ToList()
            }).ToList());
    }

    public async Task UpdateAsync(UpdateMessageTextInput input)
    {
        var text = input.Text.Trim();
        CheckPlaceholders(GetDefault(input), text);
        var template = await FindAsync(input) ?? new NotificationTemplate
        {
            EventType = input.Name, Channel = NotificationChannel.Sms, Language = input.Language
        };
        template.Body = text;
        template.IsActive = true;
        await _templates.InsertOrUpdateAsync(template);
    }

    /// <summary>Back to the text that Nabda came with.</summary>
    public async Task ResetAsync(MessageTextInput input)
    {
        GetDefault(input);
        var template = await FindAsync(input);
        if (template != null)
        {
            await _templates.DeleteAsync(template);
        }
    }

    private Task<NotificationTemplate> FindAsync(MessageTextInput input)
    {
        return _templates.FirstOrDefaultAsync(t =>
            t.EventType == input.Name && t.Channel == NotificationChannel.Sms && t.Language == input.Language);
    }

    private string GetDefault(MessageTextInput input)
    {
        if (!MessageTexts.Names.Contains(input.Name))
        {
            throw new UserFriendlyException(L("RecordNotFound"));
        }

        return _texts.GetDefault(input.Name, CultureInfo.GetCultureInfo(input.Language));
    }

    private void CheckPlaceholders(string before, string after)
    {
        var expected = NotificationTemplateRenderer.GetNames(before).ToHashSet();
        if (!IsWhole(after, expected) || !expected.SetEquals(NotificationTemplateRenderer.GetNames(after)))
        {
            throw new UserFriendlyException(expected.Count == 0
                ? L("MessageTextNoPlaceholders")
                : L("MessageTextPlaceholders", string.Join(" ", expected.Select(n => $"{{{n}}}"))));
        }
    }

    // A brace that is not part of a placeholder would stop every message
    private static bool IsWhole(string text, IEnumerable<string> names)
    {
        try
        {
            NotificationTemplateRenderer.Render(text, names.ToDictionary(n => n, _ => "x"));
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
