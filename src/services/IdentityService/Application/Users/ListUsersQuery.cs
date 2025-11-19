using Charisma.Common;
using Charisma.IdentityService.Infrastructure;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Charisma.IdentityService.Application.Users;

public sealed record ListUsersQuery(
    int Page = 1,
    int PageSize = 20,
    string? Status = null) : IRequest<Result<PagedUsersDto>>;

public sealed record PagedUsersDto(int Page, int PageSize, int Total, IReadOnlyCollection<UserDto> Items);

public sealed class ListUsersHandler : IRequestHandler<ListUsersQuery, Result<PagedUsersDto>>
{
    private readonly IdentityServiceDbContext _dbContext;

    public ListUsersHandler(IdentityServiceDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<Result<PagedUsersDto>> Handle(ListUsersQuery request, CancellationToken cancellationToken)
    {
        var query = _dbContext.Users.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(request.Status))
        {
            query = request.Status switch
            {
                "banned" => query.Where(x => x.IsBanned),
                "active" => query.Where(x => !x.IsBanned && !x.IsSoftDeleted),
                _ => query
            };
        }

        var total = await query.CountAsync(cancellationToken);
        var skip = (request.Page - 1) * request.PageSize;
        var items = await query.OrderByDescending(x => x.CreatedAt)
            .Skip(skip)
            .Take(request.PageSize)
            .Select(x => new UserDto(
                x.Id,
                x.Email!,
                x.DisplayName,
                x.Locale,
                x.EmailConfirmed,
                x.MfaEnabled,
                x.PhotoUrl,
                Array.Empty<string>(),
                x.CreatedAt))
            .ToListAsync(cancellationToken);

        return Result<PagedUsersDto>.Success(new PagedUsersDto(request.Page, request.PageSize, total, items));
    }
}


