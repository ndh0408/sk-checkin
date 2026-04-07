using System.Net;
using System.Security.Cryptography;
using System.Text;
using AspNetCoreRateLimit;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Serilog;
using SKCheckin.Application;
using SKCheckin.Infrastructure;
using SKCheckin.Infrastructure.Security;
using SKCheckin.Web.Middleware;

var builder = WebApplication.CreateBuilder(args);

// Serilog
Log.Logger = new LoggerConfiguration()
    .ReadFrom.Configuration(builder.Configuration)
    .Enrich.FromLogContext()
    .WriteTo.Console()
    .WriteTo.File("logs/log-.txt", rollingInterval: RollingInterval.Day, retainedFileCountLimit: 30)
    .CreateLogger();

builder.Host.UseSerilog();

// DI
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

// Response compression
builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
    options.Providers.Add<BrotliCompressionProvider>();
    options.Providers.Add<GzipCompressionProvider>();
    options.MimeTypes = ResponseCompressionDefaults.MimeTypes.Concat(new[] { "application/json", "text/html" });
});
builder.Services.Configure<BrotliCompressionProviderOptions>(options => options.Level = System.IO.Compression.CompressionLevel.Fastest);
builder.Services.Configure<GzipCompressionProviderOptions>(options => options.Level = System.IO.Compression.CompressionLevel.SmallestSize);

// Rate Limiting
builder.Services.AddMemoryCache();
builder.Services.Configure<IpRateLimitOptions>(options =>
{
    options.EnableEndpointRateLimiting = true;
    options.StackBlockedRequests = false;
    options.GeneralRules = new List<RateLimitRule>
    {
        new() { Endpoint = "POST:/Auth/Login", Period = "1m", Limit = 5 },
        new() { Endpoint = "POST:/Auth/SetPassword", Period = "1m", Limit = 5 },
        new() { Endpoint = "POST:/api/checkin/scan", Period = "1s", Limit = 10 },
        new() { Endpoint = "POST:/api/guests/import", Period = "1m", Limit = 5 },
        new() { Endpoint = "POST:/api/guests/generate-qr", Period = "1m", Limit = 10 },
        new() { Endpoint = "*", Period = "1m", Limit = 300 }
    };
});
builder.Services.AddSingleton<IIpPolicyStore, MemoryCacheIpPolicyStore>();
builder.Services.AddSingleton<IRateLimitCounterStore, MemoryCacheRateLimitCounterStore>();
builder.Services.AddSingleton<IRateLimitConfiguration, RateLimitConfiguration>();
builder.Services.AddSingleton<IProcessingStrategy, AsyncKeyLockProcessingStrategy>();
builder.Services.AddInMemoryRateLimiting();

// Authentication - Cookie for MVC + JWT for API
var jwtSettings = builder.Configuration.GetSection("JwtSettings");
var jwtSecret = jwtSettings["Secret"];
if (string.IsNullOrWhiteSpace(jwtSecret))
    throw new InvalidOperationException("JwtSettings:Secret is not configured. Set via environment variable 'JwtSettings__Secret'.");
var secretKey = Encoding.UTF8.GetBytes(jwtSecret);

builder.Services.AddAuthentication(options =>
{
    options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = CookieAuthenticationDefaults.AuthenticationScheme;
})
.AddCookie(options =>
{
    options.LoginPath = "/Auth/Login";
    options.LogoutPath = "/Auth/Logout";
    options.AccessDeniedPath = "/Auth/AccessDenied";
    options.ExpireTimeSpan = TimeSpan.FromMinutes(60);
    options.SlidingExpiration = true;
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
        ? CookieSecurePolicy.SameAsRequest
        : CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.Name = "__SK_Auth";
})
.AddJwtBearer(JwtBearerDefaults.AuthenticationScheme, options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = jwtSettings["Issuer"],
        ValidAudience = jwtSettings["Audience"],
        IssuerSigningKey = new SymmetricSecurityKey(secretKey)
    };
});

builder.Services.AddAuthorization(options =>
{
    // Admin: toàn quyền hệ thống
    options.AddPolicy("SuperAdmin", p => p.RequireRole("Admin"));
    // QuanLy: Admin + Quản lý (tạo/sửa sự kiện)
    options.AddPolicy("OrgOwner",   p => p.RequireRole("Admin", "QuanLy"));
    // OrgMember: Admin + Quản lý + Đối tác (quản lý khách, xem báo cáo)
    options.AddPolicy("OrgMember",  p => p.RequireRole("Admin", "QuanLy", "DoiTac"));
    // Scanner: tất cả 4 role đều quét QR được
    options.AddPolicy("Scanner",    p => p.RequireRole("Admin", "QuanLy", "DoiTac", "NhanVien"));
});

// CORS
builder.Services.AddCors(options =>
{
    options.AddPolicy("Default", policy =>
    {
        var origins = builder.Configuration.GetSection("AllowedOrigins").Get<string[]>();
        if (origins != null && origins.Length > 0)
            policy.WithOrigins(origins);
        else if (builder.Environment.IsDevelopment())
            policy.SetIsOriginAllowed(_ => true);
        else
            policy.WithOrigins("https://localhost");

        policy.AllowAnyMethod().AllowAnyHeader().AllowCredentials();
    });
});

builder.Services.AddControllersWithViews()
    .ConfigureApiBehaviorOptions(options =>
    {
        options.SuppressModelStateInvalidFilter = true;
    });
builder.Services.AddSignalR();
builder.Services.AddAntiforgery(options =>
{
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Strict;
});

// Data Protection — persist keys so cookies survive app restarts
var dpKeysPath = builder.Configuration["DataProtection:KeysPath"] ?? "data-protection-keys";
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(dpKeysPath))
    .SetApplicationName("SKCheckin");
builder.Services.AddScoped<SKCheckin.Web.Filters.EventAccessFilter>();

// Health checks
builder.Services.AddHealthChecks()
    .AddDbContextCheck<SKCheckin.Infrastructure.Data.AppDbContext>()
    .AddCheck("disk_space", () =>
    {
        var uploadPath = builder.Configuration["FileStorage:UploadPath"] ?? "wwwroot/uploads";
        var fullPath = Path.GetFullPath(uploadPath);
        if (!Directory.Exists(fullPath))
        {
            return Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckResult.Degraded(
                $"Upload directory does not exist: {fullPath}");
        }
        var drive = new DriveInfo(Path.GetPathRoot(fullPath)!);
        var freeGb = drive.AvailableFreeSpace / (1024.0 * 1024 * 1024);
        return freeGb < 1
            ? Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckResult.Degraded($"Low disk space: {freeGb:F1} GB free")
            : Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckResult.Healthy($"Disk OK: {freeGb:F1} GB free");
    });

// Request size limits & server hardening
builder.WebHost.ConfigureKestrel(options =>
{
    options.Limits.MaxRequestBodySize = 20 * 1024 * 1024; // 20MB
    options.AddServerHeader = false; // Suppress "Server: Kestrel" header
});

var app = builder.Build();

// Validate JWT configuration on startup
var jwtSettingsValidation = app.Services.GetRequiredService<IOptions<JwtSettings>>().Value;
if (!app.Environment.IsDevelopment())
{
    jwtSettingsValidation.Validate();
}

// Validate connection string
var connStr = app.Configuration.GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(connStr) || connStr.Contains("OVERRIDE_VIA"))
{
    if (!app.Environment.IsDevelopment())
        throw new InvalidOperationException(
            "Database connection string is not configured. Set via environment variable 'ConnectionStrings__DefaultConnection'.");
}

// Auto migrate database (use --no-migrate to skip)
if (!args.Contains("--no-migrate"))
{
    try
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SKCheckin.Infrastructure.Data.AppDbContext>();
        db.Database.Migrate();
    }
    catch (Exception ex)
    {
        Log.Fatal(ex, "Database migration failed. Manual intervention required.");
        throw;
    }
}

// Global exception handler
app.UseMiddleware<GlobalExceptionMiddleware>();

// ForwardedHeaders — MUST be before UseHttpsRedirection for Cloudflare Tunnel
app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
    KnownNetworks = {
        new Microsoft.AspNetCore.HttpOverrides.IPNetwork(IPAddress.Parse("127.0.0.1"), 8),
        new Microsoft.AspNetCore.HttpOverrides.IPNetwork(IPAddress.Parse("::1"), 128),
        new Microsoft.AspNetCore.HttpOverrides.IPNetwork(IPAddress.Parse("172.16.0.0"), 12), // Docker bridge networks
        new Microsoft.AspNetCore.HttpOverrides.IPNetwork(IPAddress.Parse("10.0.0.0"), 8)     // Docker overlay networks
    }
});

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

// Explicit HSTS header with 1-year max-age, includeSubDomains, preload
app.Use(async (ctx, next) =>
{
    if (!app.Environment.IsDevelopment())
    {
        ctx.Response.Headers.Append("Strict-Transport-Security", "max-age=31536000; includeSubDomains; preload");
    }
    await next();
});

app.UseHttpsRedirection();
app.UseResponseCompression();

// Security headers with CSP nonce
app.Use(async (context, next) =>
{
    var nonce = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16));
    context.Items["CspNonce"] = nonce;

    context.Response.Headers.Append("X-Content-Type-Options", "nosniff");
    context.Response.Headers.Append("X-Frame-Options", "SAMEORIGIN");
    context.Response.Headers.Append("Referrer-Policy", "strict-origin-when-cross-origin");
    context.Response.Headers.Append("Permissions-Policy", "camera=(self), microphone=(), geolocation=(), payment=()");
    context.Response.Headers.Append("Cross-Origin-Opener-Policy", "same-origin");
    context.Response.Headers.Append("Content-Security-Policy",
        $"default-src 'self'; script-src 'self' 'nonce-{nonce}' https://cdn.tailwindcss.com https://cdn.jsdelivr.net https://cdnjs.cloudflare.com https://unpkg.com; " +
        $"style-src 'self' 'unsafe-inline' https://cdn.tailwindcss.com https://fonts.googleapis.com; " +
        "font-src 'self' https://fonts.gstatic.com; " +
        "img-src 'self' data: blob:; " +
        "frame-src https://www.photopea.com; " +
        $"connect-src 'self' https://cdn.jsdelivr.net https://cdnjs.cloudflare.com wss://checkin.gianguyen.cloud{(app.Environment.IsDevelopment() ? " wss://localhost:*" : "")}; " +
        "form-action 'self'; " +
        "frame-ancestors 'self'; " +
        "base-uri 'self';");

    // Cache-Control for authenticated pages
    if (context.User?.Identity?.IsAuthenticated == true && !context.Request.Path.StartsWithSegments("/lib"))
    {
        context.Response.Headers.Append("Cache-Control", "no-store, no-cache, must-revalidate");
        context.Response.Headers.Append("Pragma", "no-cache");
    }

    await next();
});

app.UseIpRateLimiting();

// Serve static files but exclude uploads directory from direct access
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx =>
    {
        if (ctx.File.PhysicalPath != null &&
            ctx.File.PhysicalPath.Contains(Path.Combine("wwwroot", "uploads"), StringComparison.OrdinalIgnoreCase) &&
            !ctx.File.PhysicalPath.Contains(Path.Combine("uploads", "backgrounds"), StringComparison.OrdinalIgnoreCase))
        {
            ctx.Context.Response.StatusCode = 403;
            ctx.Context.Response.ContentLength = 0;
            ctx.Context.Response.Body = Stream.Null;
        }
    }
});
app.UseRouting();
app.UseCors("Default");
app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(name: "default", pattern: "{controller=Home}/{action=Index}/{id?}");
app.MapControllers();

// SignalR hubs
app.MapHub<SKCheckin.Web.Hubs.CheckinHub>("/hubs/checkin");
app.MapHub<SKCheckin.Web.Hubs.DashboardHub>("/hubs/dashboard");

// Health checks — public liveness (for load balancers/Docker) + authed readiness (for ops)
app.MapHealthChecks("/health/live", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = _ => false // No checks — just confirms app is running
}).AllowAnonymous();

app.MapHealthChecks("/health/ready").RequireAuthorization("SuperAdmin");

app.Run();
