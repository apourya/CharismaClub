using Xunit;
using FluentAssertions;
using Charisma.IdentityService.Application.Users;
using System.Threading;
using System.Threading.Tasks;

public class GetUserByIdQueryTests
{
    [Fact]
    public async Task Should_Fail_When_User_Not_Found()
    {
        var handler = new GetUserByIdHandler(/* dependencies mocked */);
        var query = new GetUserByIdQuery(Guid.NewGuid());
        var result = await handler.Handle(query, CancellationToken.None);
        result.IsSuccess.Should().BeFalse();
        result.Error.Code.Should().Be("ERR_USER_NOT_FOUND");
    }
}
