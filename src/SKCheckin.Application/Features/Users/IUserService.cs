using SKCheckin.Application.Common;
using SKCheckin.Application.Features.Users.DTOs;

namespace SKCheckin.Application.Features.Users;

public interface IUserService
{
    Task<PagedResult<UserListDto>> GetAllAsync(int page = 1, int pageSize = 20, string? search = null, string? createdBy = null);
    Task<Result<UserListDto>> GetByIdAsync(Guid id);
    Task<Result<CreateUserResult>> CreateAsync(CreateUserRequest request);
    Task<Result> UpdateAsync(Guid id, UpdateUserRequest request);
    Task<Result> DeleteAsync(Guid id);
    Task<Result> SetPasswordAsync(SetPasswordRequest request);
    Task<Result<CreateUserResult>> ResendInvitationAsync(Guid userId);
    Task TrySendInvitationEmailAsync(string email, string fullName, string inviteUrl);
    Task<Result<UserListDto>> GetByEmailAsync(string email);
}
