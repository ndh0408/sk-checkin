using SKCheckin.Application.Common;
using SKCheckin.Application.Features.Dashboard.DTOs;

namespace SKCheckin.Application.Features.Dashboard;

public interface IDashboardService
{
    Task<Result<DashboardDto>> GetDashboardAsync(Guid eventId);
}
