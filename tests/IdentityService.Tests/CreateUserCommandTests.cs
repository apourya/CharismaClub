using Xunit;
using FluentAssertions;
using Charisma.IdentityService.Application.Users;
using System.Threading;
using System.Threading.Tasks;

public class CreateUserCommandTests
{
    [Fact]
    public async Task Should_Fail_When_Email_Is_Invalid()
    {
        var handler = new CreateUserHandler(/* dependencies mocked */);
        var command = new CreateUserCommand(
            Email: "invalid-email",
            DisplayName: "Test User",
            Password: "Password123!",
            Locale: "en-US",
            Metadata: null,
            IdempotencyKey: "test-key"
        );
        var result = await handler.Handle(command, CancellationToken.None);
        result.IsSuccess.Should().BeFalse();
        result.Error.Code.Should().Be("ERR_INVALID_EMAIL");
    }

    // Add more tests for success, duplicate, etc.
}
