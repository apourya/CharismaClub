using Charisma.IdentityService.Application.Users;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Charisma.Common;
using Charisma.IdentityService.Models;

namespace Charisma.IdentityService.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class UsersController : ControllerBase
    {
        private readonly ISender _sender;

        public UsersController(ISender sender)
        {
            _sender = sender;
        }

        [HttpPost]
        public async Task<IActionResult> CreateUser([FromBody] CreateUserRequest request)
        {
            if (!Request.Headers.TryGetValue("Idempotency-Key", out var idempotencyKey))
            {
                return BadRequest(new { code = "ERR_IDEMPOTENCY_REQUIRED", message = "Missing idempotency-key header" });
            }

            var command = new CreateUserCommand(
                request.Email,
                request.Password,
                request.DisplayName,
                request.Locale ?? "en-US",
                idempotencyKey.ToString(),
                Request.Headers.TryGetValue("Correlation-Id", out var correlation) ? correlation.ToString() : null,
                "self-service"
            );

            var result = await _sender.Send(command);

            return result.IsSuccess
                ? CreatedAtAction(nameof(GetUserById), new { userId = result.Value!.UserId }, result.Value)
                : Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
        }

        [HttpGet("{userId:guid}")]
        public async Task<IActionResult> GetUserById(Guid userId)
        {
            var result = await _sender.Send(new GetUserByIdQuery(userId));
            return result.IsSuccess
                ? Ok(result.Value)
                : Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
        }
    }
}
