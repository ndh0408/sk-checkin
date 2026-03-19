using SKCheckin.Application.Common;
using SKCheckin.Application.Features.Users.DTOs;

namespace SKCheckin.Application.Features.Users;

public interface IUserService
{
    Task<PagedResult<UserListDto>> GetAllAsync(int page = 1, int pageSize = 20, string? search = null);
    Task<Result<UserListDto>> GetByIdAsync(Guid id);
    Task<Result<UserListDto>> CreateAsync(CreateUserRequest request);
    Task<Result> UpdateAsync(Guid id, UpdateUserRequest request);
    Task<Result> DeleteAsync(Guid id);
}
