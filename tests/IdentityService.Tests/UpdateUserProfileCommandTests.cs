using Xunit;
using FluentAssertions;
using Charisma.IdentityService.Application.Users;
using System.Threading;
using System.Threading.Tasks;

public class UpdateUserProfileCommandTests
{
    [Fact]
    public async Task Should_Fail_When_DisplayName_Too_Short()
    {
        var handler = new UpdateUserProfileHandler(/* dependencies mocked */);
        var command = new UpdateUserProfileCommand(
            UserId: Guid.NewGuid(),
            DisplayName: "A",
            Locale: "en-US",
            Metadata: null
        );
        var result = await handler.Handle(command, CancellationToken.None);
        result.IsSuccess.Should().BeFalse();
        result.Error.Code.Should().Be("ERR_DISPLAYNAME_TOO_SHORT");
    }
}
