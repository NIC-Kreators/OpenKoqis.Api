using OpenKoqis.Humans.Application.Dto;
using OpenKoqis.Humans.Application.Features.Users;
using OpenKoqis.Shared.Application.Dto;
using OpenKoqis.Shared.Kernel.Ids;

namespace OpenKoqis.Humans.Infrastructure.Persistence.ReadStores;

/// <summary>
/// <see cref="IUserReadStore"/> over <see cref="HumansDbContext"/>.
/// </summary>
internal sealed class UserReadStore(HumansDbContext dbContext) : IUserReadStore
{
    private readonly HumansDbContext _dbContext = dbContext;

    public Task<PaginatedResponseDto<UserDto>> GetUsers(UserFilter filter, PaginatedRequestDto pageRequest = default, CancellationToken ct = default)
        => throw new NotImplementedException();

    public Task<UserDto?> GetUserById(UserId id, CancellationToken ct = default)
        => throw new NotImplementedException();
}
