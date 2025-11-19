using Xunit;
using FluentAssertions;
using Charisma.IdentityService.Application.Users;
using System.Threading;
using System.Threading.Tasks;

public class AssignRoleCommandTests
{
    [Fact]
    public async Task Should_Fail_When_User_Not_Found()
    {
        var handler = new AssignRoleHandler(/* dependencies mocked */);
        var command = new AssignRoleCommand(Guid.NewGuid(), "admin");
        var result = await handler.Handle(command, CancellationToken.None);
        result.IsSuccess.Should().BeFalse();
        result.Error.Code.Should().Be("ERR_USER_NOT_FOUND");
    }
}
