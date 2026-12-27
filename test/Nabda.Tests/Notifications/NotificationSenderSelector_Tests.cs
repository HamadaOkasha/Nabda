using Abp;
using Castle.Core.Logging;
using Castle.MicroKernel.Registration;
using NSubstitute;
using Microsoft.Extensions.Configuration;
using Nabda.Notifications;
using Shouldly;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Tests.Notifications;

public class NotificationSenderSelector_Tests : NabdaTestBase
{
    private NotificationSenderSelector Selector(bool isDevelopment, params (string Key, string Value)[] values)
    {
        var configured = new Dictionary<string, string>();
        foreach (var (key, value) in values)
        {
            configured[key] = value;
        }

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(configured).Build();
        LocalIocManager.IocContainer.Register(Component.For<NotificationSettings>()
            .Instance(NotificationSettings.Read(configuration, isDevelopment)));

        return Resolve<NotificationSenderSelector>();
    }

    [Theory]
    [InlineData("Smtp", typeof(SmtpNotificationSender))]
    [InlineData("fake", typeof(FakeEmailSender))]
    public void Configuration_Should_Choose_The_Provider(string name, System.Type expected)
    {
        var selector = Selector(true, ("Notifications:Email:Provider", name));

        selector.Get(NotificationChannel.Email).ShouldBeOfType(expected);
    }

    [Fact]
    public void Development_Should_Use_The_Fake_When_Nothing_Is_Configured()
    {
        var selector = Selector(true);

        selector.EnsureConfigured();
        selector.Get(NotificationChannel.Sms).ShouldBeOfType<FakeSmsSender>();
        selector.Get(NotificationChannel.Email).ShouldBeOfType<FakeEmailSender>();
        selector.Get(NotificationChannel.WhatsApp).ShouldBeOfType<FakeWhatsAppSender>();
    }

    [Theory]
    [InlineData(null, "is missing")]
    [InlineData("Fake", "only in Development")]
    [InlineData("Nobody", "unknown provider")]
    public void Startup_Should_Fail_Outside_Development_Without_A_WhatsApp_Provider(string name, string problem)
    {
        var selector = Selector(false,
            ("Notifications:Sms:Provider", "Disabled"),
            ("Notifications:Email:Provider", "Disabled"),
            ("Notifications:WhatsApp:Provider", name));

        var message = Should.Throw<AbpInitializationException>(() => selector.EnsureConfigured()).Message;

        message.ShouldContain("Notifications:WhatsApp:Provider");
        message.ShouldContain(problem);
    }

    [Theory]
    [InlineData(null, "is missing")]
    [InlineData("Fake", "only in Development")]
    [InlineData("Nobody", "unknown provider")]
    [InlineData("Smtp", "unknown provider")] // An email provider cannot send SMS
    public void Startup_Should_Fail_Outside_Development_Without_A_Real_Provider(string name, string problem)
    {
        var selector = Selector(false, ("Notifications:Sms:Provider", name));

        var message = Should.Throw<AbpInitializationException>(() => selector.EnsureConfigured()).Message;

        message.ShouldContain("Notifications:Sms:Provider");
        message.ShouldContain(problem);
    }

    [Theory]
    [InlineData(NotificationChannel.Sms)]
    [InlineData(NotificationChannel.Email)]
    [InlineData(NotificationChannel.WhatsApp)]
    public async Task A_Disabled_Channel_Should_Start_With_One_Warning_And_Fail_Each_Send(NotificationChannel channel)
    {
        var selector = Selector(false,
            ("Notifications:Sms:Provider", "Disabled"),
            ("Notifications:Email:Provider", "disabled"),
            ("Notifications:WhatsApp:Provider", "Disabled"));
        var sender = (DisabledNotificationSender)selector.Get(channel);
        var logger = Substitute.For<ILogger>();
        sender.Logger = logger;

        selector.EnsureConfigured();
        for (var i = 0; i < 2; i++)
        {
            var exception = await Should.ThrowAsync<NotificationException>(() =>
                sender.SendAsync(new NotificationMessage("+201012345678", null, "text"), CancellationToken.None));
            exception.Message.ShouldContain("disabled");
        }

        logger.Received(1).Warn(Arg.Is<string>(line => line.Contains($"{channel} channel is disabled")));
    }

    [Fact]
    public void An_Unknown_Provider_Should_Fail_In_Development_Too()
    {
        var selector = Selector(true, ("Notifications:Sms:Provider", "Nobody"));

        Should.Throw<AbpInitializationException>(() => selector.EnsureConfigured());
    }

    [Theory]
    [InlineData(null, "no-reply@example.com", "true")]
    [InlineData("smtp.example.com", null, "true")]
    [InlineData("smtp.example.com", "no-reply@example.com", "false")]
    public void Smtp_Should_Need_A_Server_A_Sender_And_Tls_Outside_Development(string host, string from, string ssl)
    {
        var selector = Selector(false,
            ("Notifications:Email:Provider", "Smtp"),
            ("Notifications:Email:Smtp:Host", host),
            ("Notifications:Email:Smtp:FromAddress", from),
            ("Notifications:Email:Smtp:EnableSsl", ssl));

        Should.Throw<AbpInitializationException>(() => selector.Get(NotificationChannel.Email).EnsureConfigured());
    }

    [Fact]
    public void Tls_Should_Be_On_Unless_Turned_Off()
    {
        var selector = Selector(false,
            ("Notifications:Email:Provider", "Smtp"),
            ("Notifications:Email:Smtp:Host", "smtp.example.com"),
            ("Notifications:Email:Smtp:FromAddress", "no-reply@example.com"),
            ("Notifications:Email:Smtp:EnableSsl", "nonsense"));

        selector.Get(NotificationChannel.Email).EnsureConfigured();
        Resolve<NotificationSettings>().Smtp.EnableSsl.ShouldBeTrue();
    }
}
