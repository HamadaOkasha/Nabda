using Nabda.Notifications;
using Shouldly;
using System;
using System.Net.Mail;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Tests.Notifications;

public class SmtpNotificationSender_Tests
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(30);

    private static SmtpNotificationSender Sender(FakeSmtpServer server, bool enableSsl)
    {
        return new SmtpNotificationSender(new NotificationSettings
        {
            IsDevelopment = true,
            Smtp = new SmtpSettings
            {
                Host = "127.0.0.1",
                Port = server.Port,
                DefaultFromAddress = "no-reply@example.com",
                EnableSsl = enableSsl
            }
        });
    }

    [Fact]
    public async Task Should_Send_The_Message_Over_Smtp()
    {
        using var server = new FakeSmtpServer();

        var result = await Sender(server, enableSsl: false).SendAsync(
            new NotificationMessage("mona@example.com", "A subject", "The body"), CancellationToken.None)
            .WaitAsync(Deadline);
        await server.Session.WaitAsync(Deadline);

        server.Received.ShouldContain("RCPT TO:<mona@example.com>");
        server.Received.ShouldContain("MAIL FROM:<no-reply@example.com>");
        server.Received.ShouldContain("Subject: ");
        server.Received.ShouldContain(result.ProviderMessageId);
        server.Received.ShouldContain(Convert.ToBase64String(Encoding.UTF8.GetBytes("The body")));
    }

    [Fact]
    public async Task The_Key_Should_Be_The_Message_Id()
    {
        using var server = new FakeSmtpServer();

        var result = await Sender(server, enableSsl: false).SendAsync(
            new NotificationMessage("mona@example.com", "A subject", "The body", "outbox-7-email"), CancellationToken.None)
            .WaitAsync(Deadline);
        await server.Session.WaitAsync(Deadline);

        result.ProviderMessageId.ShouldBe("<outbox-7-email@nabda>");
        server.Received.ShouldContain("Message-ID: <outbox-7-email@nabda>");
    }

    [Fact]
    public async Task With_Tls_Should_Send_Nothing_To_A_Server_That_Does_Not_Offer_It()
    {
        using var server = new FakeSmtpServer();

        await Should.ThrowAsync<SmtpException>(() => Sender(server, enableSsl: true).SendAsync(
            new NotificationMessage("mona@example.com", "A subject", "The body"), CancellationToken.None)
            .WaitAsync(Deadline));

        server.Received.ShouldNotContain("RCPT TO");
        server.Received.ShouldNotContain("DATA");
    }
}
