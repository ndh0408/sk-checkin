using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SKCheckin.Application.Contracts.Services;
using SKCheckin.Application.Features.Auth;
using SKCheckin.Application.Features.Checkins;
using SKCheckin.Application.Features.Dashboard;
using SKCheckin.Application.Features.Events;
using SKCheckin.Application.Features.Export;
using SKCheckin.Application.Features.Guests;
using SKCheckin.Application.Features.Templates;
using SKCheckin.Application.Features.Users;
using SKCheckin.Domain.Interfaces;
using SKCheckin.Infrastructure.Data;
using SKCheckin.Infrastructure.Data.Repositories;
using SKCheckin.Infrastructure.Security;
using SKCheckin.Infrastructure.Services;

namespace SKCheckin.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        // Database
        services.AddDbContext<AppDbContext>(options =>
            options.UseNpgsql(configuration.GetConnectionString("DefaultConnection"),
                b => b.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName)));

        // JWT Settings
        services.Configure<JwtSettings>(configuration.GetSection("JwtSettings"));

        // Repositories
        services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
        services.AddScoped<IEventRepository, EventRepository>();
        services.AddScoped<IGuestRepository, GuestRepository>();
        services.AddScoped<ICheckinRepository, CheckinRepository>();
        services.AddScoped<ITemplateRepository, TemplateRepository>();
        services.AddScoped<IAuditLogRepository, AuditLogRepository>();
        services.AddScoped<IEventUserRepository, EventUserRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();

        // Services
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IEventService, EventService>();
        services.AddScoped<IGuestService, GuestService>();
        services.AddScoped<ICheckinService, CheckinService>();
        services.AddScoped<ITemplateService, TemplateService>();
        services.AddScoped<IExportService, ExportService>();
        services.AddScoped<IDashboardService, DashboardService>();
        services.AddScoped<IUserService, UserService>();
        services.AddScoped<IQrCodeService, QrCodeService>();
        services.AddScoped<IFileStorageService, FileStorageService>();
        services.AddScoped<ICurrentUserService, CurrentUserService>();
        services.AddScoped<IEventAuthorizationService, EventAuthorizationService>();

        services.AddHttpContextAccessor();

        return services;
    }
}
