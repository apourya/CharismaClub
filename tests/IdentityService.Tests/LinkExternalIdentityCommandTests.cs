using Xunit;
using FluentAssertions;
using Charisma.IdentityService.Application.Users;
using System.Threading;
using System.Threading.Tasks;

public class LinkExternalIdentityCommandTests
{
    [Fact]
    public async Task Should_Fail_When_ExternalIdentity_AlreadyLinked()
    {
        var handler = new LinkExternalIdentityHandler(/* dependencies mocked */);
        var command = new LinkExternalIdentityCommand(
            UserId: Guid.NewGuid(),
            Provider: "google",
            ExternalId: "1234567890",
            IdToken: "id-token"
        );
        // Simulate already linked
        var result = await handler.Handle(command, CancellationToken.None);
        result.IsSuccess.Should().BeFalse();
        result.Error.Code.Should().Be("ERR_EXTERNAL_IDENTITY_CONFLICT");
    }
}
