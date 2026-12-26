using Nabda.Notifications;
using Shouldly;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Tests.Notifications;

public class DevelopmentInbox_Tests : NabdaTestBase
{
    [Fact]
    public async Task The_Fake_Sender_Should_Keep_The_Last_Messages()
    {
        var sender = Resolve<FakeSmsSender>();

        for (var i = 0; i <= DevelopmentInbox.Capacity; i++)
        {
            await sender.SendAsync(new NotificationMessage("+201012345678", null, $"message {i}"), CancellationToken.None);
        }

        var messages = Resolve<DevelopmentInbox>().GetAll();
        messages.Length.ShouldBe(DevelopmentInbox.Capacity);
        messages.First().Body.ShouldBe("message 1");
        messages.Last().Body.ShouldBe($"message {DevelopmentInbox.Capacity}");
    }
}
