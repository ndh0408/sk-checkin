using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SKCheckin.Application.Contracts.Services;
using SKCheckin.Application.Features.Admin;
using SKCheckin.Application.Features.Audit;
using SKCheckin.Application.Features.Auth;
using SKCheckin.Application.Features.Checkins;
using SKCheckin.Application.Features.Dashboard;
using SKCheckin.Application.Features.Events;
using SKCheckin.Application.Features.EventUsers;
using SKCheckin.Application.Features.Guests;
using SKCheckin.Application.Features.Users;
using SKCheckin.Domain.Interfaces;
using SKCheckin.Infrastructure.Data;
using SKCheckin.Infrastructure.Data.Interceptors;
using SKCheckin.Infrastructure.Data.Repositories;
using SKCheckin.Infrastructure.Security;
using SKCheckin.Infrastructure.Services;

namespace SKCheckin.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        // Auditing interceptor — auto-populates CreatedAt/CreatedBy/UpdatedAt/UpdatedBy/DeletedBy
        // and converts hard-delete → soft-delete on every SaveChanges. Scoped to match HttpContext.
        services.AddScoped<AuditingInterceptor>();

        // Database — connection pool sized for concurrent checkin load
        // Override via connection string:
        // "...;Maximum Pool Size=200;Minimum Pool Size=10;Connection Idle Lifetime=60"
        services.AddDbContext<AppDbContext>((sp, options) =>
            options
                .UseNpgsql(configuration.GetConnectionString("DefaultConnection"),
                    b =>
                    {
                        b.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName);
                        b.CommandTimeout(10); // 10s timeout — long-running queries should opt in explicitly
                    })
                .AddInterceptors(sp.GetRequiredService<AuditingInterceptor>()));

        // JWT Settings
        services.Configure<JwtSettings>(configuration.GetSection("JwtSettings"));

        // Repositories
        services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
        services.AddScoped<IEventRepository, EventRepository>();
        services.AddScoped<IGuestRepository, GuestRepository>();
        services.AddScoped<ICheckinRepository, CheckinRepository>();
        services.AddScoped<IAuditLogRepository, AuditLogRepository>();
        services.AddScoped<IEventUserRepository, EventUserRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();

        // Services
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IEventService, EventService>();
        services.AddScoped<IGuestService, GuestService>();
        services.AddScoped<ICheckinService, CheckinService>();
        services.AddScoped<IDashboardService, DashboardService>();
        services.AddScoped<IUserService, UserService>();
        services.AddScoped<IEmailService, EmailService>();
        services.AddScoped<IQrCodeService, QrCodeService>();
        services.AddScoped<IFileStorageService, FileStorageService>();
        services.AddScoped<ICurrentUserService, CurrentUserService>();
        services.AddScoped<IEventAuthorizationService, EventAuthorizationService>();
        services.AddScoped<IEventUserService, EventUserService>();
        services.AddScoped<IGuestExportService, GuestExportService>();
        services.AddScoped<IGuestImportService, GuestImportService>();
        services.AddScoped<IAdminStatsService, AdminStatsService>();
        services.AddScoped<IAuditService, AuditService>();
        // IRealtimeNotificationService registered in Web layer (depends on SignalR hubs)

        services.AddHttpContextAccessor();

        // Background services
        services.AddHostedService<EventAutoTransitionService>();
        services.AddHostedService<AuditCleanupService>();

        return services;
    }
}
