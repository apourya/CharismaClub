using Xunit;
using FluentAssertions;
using Charisma.IdentityService.Application.Users;
using System.Threading;
using System.Threading.Tasks;

public class UploadUserProfilePhotoCommandTests
{
    [Fact]
    public async Task Should_Fail_When_Photo_Too_Large()
    {
        var handler = new UploadUserProfilePhotoHandler(/* dependencies mocked */);
        var command = new UploadUserProfilePhotoCommand(
            UserId: Guid.NewGuid(),
            File: new byte[6 * 1024 * 1024], // 6MB
            FileName: "photo.png",
            MimeType: "image/png"
        );
        var result = await handler.Handle(command, CancellationToken.None);
        result.IsSuccess.Should().BeFalse();
        result.Error.Code.Should().Be("ERR_PROFILE_PHOTO_TOO_LARGE");
    }
}
