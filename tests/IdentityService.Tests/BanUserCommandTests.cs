using Xunit;
using FluentAssertions;
using Charisma.IdentityService.Application.Users;
using System.Threading;
using System.Threading.Tasks;

public class BanUserCommandTests
{
    [Fact]
    public async Task Should_Fail_When_User_Not_Found()
    {
        var handler = new BanUserHandler(/* dependencies mocked */);
        var command = new BanUserCommand(Guid.NewGuid(), "reason", null);
        var result = await handler.Handle(command, CancellationToken.None);
        result.IsSuccess.Should().BeFalse();
        result.Error.Code.Should().Be("ERR_USER_NOT_FOUND");
    }
}
