using System.Net;
using System.Security.Cryptography;
using System.Text;
using AspNetCoreRateLimit;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Prometheus;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Serilog;
using SKCheckin.Application;
using SKCheckin.Application.Common;
using SKCheckin.Infrastructure;
using SKCheckin.Infrastructure.Security;
using SKCheckin.Web.Middleware;

var builder = WebApplication.CreateBuilder(args);

// Serilog — absolute log path (resolve from content root to avoid CWD drift)
var logsPath = Path.Combine(builder.Environment.ContentRootPath, "logs", "log-.txt");
var telegramBot = builder.Configuration["Telegram:BotToken"];
var telegramChat = builder.Configuration["Telegram:ChatId"];
Log.Logger = new LoggerConfiguration()
    .ReadFrom.Configuration(builder.Configuration)
    .Enrich.FromLogContext()
    .Enrich.WithProperty("Application", "SKCheckin")
    .WriteTo.Console()
    .WriteTo.File(logsPath,
        rollingInterval: RollingInterval.Day,
        retainedFileCountLimit: 30,
        fileSizeLimitBytes: 50 * 1024 * 1024, // 50MB per file
        rollOnFileSizeLimit: true,
        outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] [{RequestId}] {Message:lj} {Exception}{NewLine}")
    // Telegram alerting sink — no-op if bot/chat not configured (local dev stays silent).
    // Only Error/Fatal get sent; 30s cool-down per message prevents flood.
    .WriteTo.Sink(new SKCheckin.Infrastructure.Logging.TelegramSink(telegramBot, telegramChat))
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

// Redis — distributed cache + SignalR backplane (shared with other services on same host)
var redisConnectionString = builder.Configuration["Redis:ConnectionString"];
if (!string.IsNullOrWhiteSpace(redisConnectionString))
{
    builder.Services.AddStackExchangeRedisCache(options =>
    {
        options.Configuration = redisConnectionString;
        options.InstanceName = "sk-checkin:";
    });
}
else
{
    builder.Services.AddDistributedMemoryCache();
}

// Rate Limiting
// NOTE: AspNetCoreRateLimit uses IMemoryCache but does not set Size per entry.
// Setting global SizeLimit here would break rate limiting. Instead, we rely on
// TTL-based cleanup (ExpirationScanFrequency) + per-cache scoped limits are
// enforced in services via absolute expiration.
builder.Services.AddMemoryCache(options =>
{
    options.ExpirationScanFrequency = TimeSpan.FromMinutes(2);
});
builder.Services.Configure<IpRateLimitOptions>(options =>
{
    options.EnableEndpointRateLimiting = true;
    options.StackBlockedRequests = false;
    // AspNetCoreRateLimit lower-cases the request key before matching, so all rule
    // endpoints MUST be lowercase or they will silently never fire.
    options.GeneralRules = new List<RateLimitRule>
    {
        new() { Endpoint = "post:/auth/login", Period = "1m", Limit = 5 },
        new() { Endpoint = "post:/auth/setpassword", Period = "1m", Limit = 5 },
        new() { Endpoint = "post:/auth/forgotpassword", Period = "1m", Limit = 3 },
        new() { Endpoint = "post:/auth/resetpassword", Period = "1m", Limit = 5 },
        new() { Endpoint = "post:/api/checkin/scan", Period = "1s", Limit = 10 },
        new() { Endpoint = "post:/api/checkin/manual", Period = "1s", Limit = 5 },
        new() { Endpoint = "post:/api/checkin/undo", Period = "1m", Limit = 20 },
        new() { Endpoint = "post:/api/guests/import", Period = "1m", Limit = 5 },
        new() { Endpoint = "post:/api/guests/import-preview", Period = "1m", Limit = 10 },
        new() { Endpoint = "post:/api/guests/import-dry-run", Period = "1m", Limit = 10 },
        new() { Endpoint = "post:/api/guests/generate-qr", Period = "1m", Limit = 10 },
        new() { Endpoint = "post:/api/guests/walk-in", Period = "1m", Limit = 30 },
        new() { Endpoint = "post:/api/guests/bulk-delete", Period = "1m", Limit = 3 },
        new() { Endpoint = "post:/api/guests/bulk-cancel", Period = "1m", Limit = 3 },
        new() { Endpoint = "post:/api/guests/bulk-update-group", Period = "1m", Limit = 5 },
        new() { Endpoint = "post:/api/guests/cancel", Period = "1m", Limit = 20 },
        new() { Endpoint = "post:/api/guests/update-seat", Period = "1s", Limit = 5 },
        new() { Endpoint = "get:/api/guests/not-checked-in", Period = "1m", Limit = 60 },
        new() { Endpoint = "get:/api/guests/by-event", Period = "1m", Limit = 120 },
        new() { Endpoint = "get:/api/guests/qr-image", Period = "1m", Limit = 60 },
        // Export endpoints: hard cap to defend against full-event ZIP/Excel DoS.
        new() { Endpoint = "post:/guests/exportguests", Period = "5m", Limit = 5 },
        new() { Endpoint = "post:/guests/downloadallqr", Period = "5m", Limit = 3 },
        new() { Endpoint = "post:/guests/exportcheckinreport", Period = "5m", Limit = 5 },
        // Search & audit (cookie-authed, expensive on DB).
        new() { Endpoint = "get:/api/search", Period = "1m", Limit = 60 },
        new() { Endpoint = "get:/api/audit", Period = "1m", Limit = 30 },
        new() { Endpoint = "get:/api/audit/export", Period = "5m", Limit = 5 },
        new() { Endpoint = "get:/api/audit/entity/*", Period = "1m", Limit = 60 },
        new() { Endpoint = "get:/api/audit/my", Period = "1m", Limit = 60 },
        new() { Endpoint = "get:/api/admin/trash", Period = "1m", Limit = 30 },
        new() { Endpoint = "post:/api/admin/trash/restore", Period = "1m", Limit = 10 },
        // Event metadata reads.
        new() { Endpoint = "get:/api/events", Period = "1m", Limit = 120 },
        new() { Endpoint = "get:/api/events/*/users", Period = "1m", Limit = 60 },
        new() { Endpoint = "get:/api/events/*/users/available", Period = "1m", Limit = 60 },
        new() { Endpoint = "post:/api/events/*/users", Period = "1m", Limit = 30 },
        new() { Endpoint = "delete:/api/events/*/users/*", Period = "1m", Limit = 30 },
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
    options.Events.OnValidatePrincipal = async context =>
    {
        // Absolute session timeout: 8 hours for non-persistent cookies, 30 days for
        // remember-me. Tying it to the persistence flag avoids the prior contradiction
        // where remember-me cookies persisted on disk for 30 days but principal got
        // rejected at hour 8 anyway.
        var issuedUtc = context.Properties.IssuedUtc;
        var maxAge = (context.Properties.IsPersistent ? TimeSpan.FromDays(30) : TimeSpan.FromHours(8));
        if (issuedUtc.HasValue && DateTimeOffset.UtcNow - issuedUtc.Value > maxAge)
        {
            context.RejectPrincipal();
            return;
        }

        var userIdClaim = context.Principal?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        if (!Guid.TryParse(userIdClaim, out var userId))
        {
            context.RejectPrincipal();
            return;
        }

        // Pull only the columns we need to validate the session — avoids hot-path PII
        // reads. Project + AsNoTracking keeps the auth check fast under load.
        try
        {
            var db = context.HttpContext.RequestServices.GetRequiredService<SKCheckin.Infrastructure.Data.AppDbContext>();
            var snapshot = await db.Users.AsNoTracking()
                .Where(u => u.Id == userId)
                .Select(u => new { u.IsActive, u.IsDeleted, u.SecurityStamp })
                .FirstOrDefaultAsync();
            if (snapshot == null || !snapshot.IsActive || snapshot.IsDeleted)
            {
                context.RejectPrincipal();
                await Microsoft.AspNetCore.Authentication.AuthenticationHttpContextExtensions
                    .SignOutAsync(context.HttpContext, Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationDefaults.AuthenticationScheme);
                return;
            }
            // SecurityStamp claim issued at login must still match the DB row. Logout,
            // ChangePassword, and ResetPassword all rotate the DB stamp, so any cookie
            // issued before that moment fails this check on its next request.
            var stampClaim = context.Principal?.FindFirst("sks")?.Value;
            if (!string.IsNullOrEmpty(snapshot.SecurityStamp) &&
                !string.Equals(stampClaim, snapshot.SecurityStamp, StringComparison.Ordinal))
            {
                context.RejectPrincipal();
                await Microsoft.AspNetCore.Authentication.AuthenticationHttpContextExtensions
                    .SignOutAsync(context.HttpContext, Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationDefaults.AuthenticationScheme);
            }
        }
        catch (Exception ex)
        {
            // Fail-closed on DB errors. Earlier the catch path didn't exist and an
            // exception was swallowed by the cookie handler, leaving stale-deactivated
            // users in. Reject the principal so the request goes through unauthenticated.
            Log.Error(ex, "Cookie OnValidatePrincipal: DB validation failed; rejecting principal.");
            context.RejectPrincipal();
        }
    };
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
        ? CookieSecurePolicy.SameAsRequest
        : CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Strict;
    // __Host- prefix requires Secure + Path=/ + no Domain (production only; dev uses plain name for http)
    options.Cookie.Name = builder.Environment.IsDevelopment() ? "SKAuth" : "__Host-SKAuth";
    options.Cookie.Path = "/";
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
    options.AddPolicy(PolicyNames.SuperAdmin, p => p.RequireRole("Admin"));
    // QuanLy: Admin + Quản lý (tạo/sửa sự kiện)
    options.AddPolicy(PolicyNames.OrgOwner,   p => p.RequireRole("Admin", "QuanLy"));
    // OrgMember: Admin + Quản lý + Đối tác (quản lý khách, xem báo cáo)
    options.AddPolicy(PolicyNames.OrgMember,  p => p.RequireRole("Admin", "QuanLy", "DoiTac"));
    // Scanner: tất cả 4 role đều quét QR được
    options.AddPolicy(PolicyNames.Scanner,    p => p.RequireRole("Admin", "QuanLy", "DoiTac", "NhanVien"));
});

// CORS
builder.Services.AddCors(options =>
{
    options.AddPolicy("Default", policy =>
    {
        var origins = builder.Configuration.GetSection("AllowedOrigins").Get<string[]>();
        // Startup safety: wildcard origins not allowed when credentials are enabled
        if (origins != null && origins.Any(o => o.Contains("*")))
            throw new InvalidOperationException("CORS: Wildcard origins are not allowed with credentials. Specify exact origins in AllowedOrigins.");

        if (origins != null && origins.Length > 0)
            policy.WithOrigins(origins);
        else if (builder.Environment.IsDevelopment())
            policy.SetIsOriginAllowed(_ => true);
        else
            policy.WithOrigins("https://localhost");

        policy.AllowAnyMethod().AllowAnyHeader().AllowCredentials();
    });
});

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new Microsoft.OpenApi.Models.OpenApiInfo { Title = "SKCheckin API", Version = "v1" });
});

builder.Services.AddControllersWithViews(options =>
    {
        // Auto-validate antiforgery on all unsafe HTTP methods. JS already attaches
        // the RequestVerificationToken header; before this, no [ApiController]
        // endpoint actually validated it (CSRF protection rested on SameSite alone).
        // [IgnoreAntiforgeryToken] can be applied per-action for Bearer-only paths.
        options.Filters.Add(new Microsoft.AspNetCore.Mvc.AutoValidateAntiforgeryTokenAttribute());
    })
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());
    })
    .ConfigureApiBehaviorOptions(options =>
    {
        options.SuppressModelStateInvalidFilter = true;
    });
var signalRBuilder = builder.Services.AddSignalR();
if (!string.IsNullOrWhiteSpace(redisConnectionString))
{
    signalRBuilder.AddStackExchangeRedis(redisConnectionString, options =>
    {
        options.Configuration.ChannelPrefix = StackExchange.Redis.RedisChannel.Literal("sk-checkin-signalr");
    });
}
builder.Services.AddAntiforgery(options =>
{
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Strict;
    // __Host- prefix prevents subdomain cookie fixation (matches __Host-SKAuth pattern).
    // Dev runs over HTTP and __Host- requires Secure, so plain name only there.
    options.Cookie.Name = builder.Environment.IsDevelopment() ? "X-CSRF" : "__Host-X-CSRF";
    options.Cookie.Path = "/";
});

// Data Protection — persist keys so cookies survive app restarts.
// CRITICAL: encrypt keys at rest. Without ProtectKeysWith*, anyone with disk read
// (DBA, backup operator, leaked dev clone) forges __Host-SKAuth + antiforgery cookies.
var dpKeysPath = builder.Configuration["DataProtection:KeysPath"] ?? "data-protection-keys";
var dpBuilder = builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(dpKeysPath))
    .SetApplicationName("SKCheckin");
if (OperatingSystem.IsWindows())
{
    dpBuilder.ProtectKeysWithDpapi(protectToLocalMachine: true);
}
else
{
    // On non-Windows, require an explicit certificate path. Refuse to fall back to
    // unencrypted-on-disk keys silently in any environment.
    var dpCertPath = builder.Configuration["DataProtection:CertificatePath"];
    var dpCertPassword = builder.Configuration["DataProtection:CertificatePassword"];
    if (!string.IsNullOrWhiteSpace(dpCertPath) && File.Exists(dpCertPath))
    {
        dpBuilder.ProtectKeysWithCertificate(new System.Security.Cryptography.X509Certificates.X509Certificate2(dpCertPath, dpCertPassword));
    }
    else if (!builder.Environment.IsDevelopment())
    {
        throw new InvalidOperationException(
            "DataProtection: ProtectKeysWith* is mandatory in non-Development. " +
            "Set DataProtection:CertificatePath (PFX) or run on Windows for DPAPI.");
    }
}
builder.Services.AddScoped<SKCheckin.Web.Filters.EventAccessFilter>();
builder.Services.AddScoped<SKCheckin.Web.Filters.IdempotencyFilter>();
builder.Services.AddScoped<SKCheckin.Application.Contracts.Services.IRealtimeNotificationService, SKCheckin.Web.Services.SignalRNotificationService>();

// Health checks
var healthChecks = builder.Services.AddHealthChecks()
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

// Redis health check (only if Redis configured)
if (!string.IsNullOrWhiteSpace(redisConnectionString))
{
    healthChecks.AddRedis(redisConnectionString, name: "redis", failureStatus: Microsoft.Extensions.Diagnostics.HealthChecks.HealthStatus.Degraded);
}

// Request size limits & server hardening
builder.WebHost.ConfigureKestrel(options =>
{
    options.Limits.MaxRequestBodySize = 20 * 1024 * 1024; // 20MB
    options.AddServerHeader = false; // Suppress "Server: Kestrel" header
    // Explicit timeouts so slow connections don't hold Kestrel threads indefinitely.
    // Import wizard uploads large Excel files on event-day wifi — 5 min is generous.
    options.Limits.KeepAliveTimeout = TimeSpan.FromMinutes(5);
    options.Limits.RequestHeadersTimeout = TimeSpan.FromMinutes(2);
});

var app = builder.Build();

// Validate JWT configuration on startup. Run in ALL environments — the previous
// dev-only bypass let a committed weak dev key (≥32 chars but well-known) be used in
// staging environments that ran with ASPNETCORE_ENVIRONMENT=Development.
var jwtSettingsValidation = app.Services.GetRequiredService<IOptions<JwtSettings>>().Value;
jwtSettingsValidation.Validate();

// Validate connection string
var connStr = app.Configuration.GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(connStr) || connStr.Contains("OVERRIDE_VIA"))
{
    if (!app.Environment.IsDevelopment())
        throw new InvalidOperationException(
            "Database connection string is not configured. Set via environment variable 'ConnectionStrings__DefaultConnection'.");
}

// Validate Redis connection at startup (warn if configured but unreachable)
if (!string.IsNullOrWhiteSpace(redisConnectionString))
{
    try
    {
        using var testConn = await StackExchange.Redis.ConnectionMultiplexer.ConnectAsync(redisConnectionString);
        if (testConn.IsConnected)
            Log.Information("Redis connected successfully at startup");
        else
            Log.Warning("Redis connection string configured but cannot connect - SignalR backplane and distributed cache will not function");
    }
    catch (Exception ex)
    {
        Log.Warning(ex, "Redis startup validation failed - SignalR backplane and distributed cache may not function");
    }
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

// Correlation ID enrichment — push HttpContext.TraceIdentifier into Serilog LogContext
app.Use(async (ctx, next) =>
{
    using (Serilog.Context.LogContext.PushProperty("RequestId", ctx.TraceIdentifier))
    using (Serilog.Context.LogContext.PushProperty("UserName", ctx.User?.Identity?.Name ?? "-"))
    {
        await next();
    }
});

// Global exception handler
app.UseMiddleware<GlobalExceptionMiddleware>();

// ForwardedHeaders — MUST be before UseHttpsRedirection for Cloudflare Tunnel.
// Trust ONLY the local Cloudflare Tunnel terminator (127.0.0.1) by default. Wider
// CIDRs (10/8, 172.16/12) would let any co-resident container spoof X-Forwarded-For
// and bypass IP-based rate limiting. Override via ForwardedHeaders:KnownProxies
// in appsettings if running behind an internal LB (cf docs).
var forwardedOpts = new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
    KnownNetworks =
    {
        new Microsoft.AspNetCore.HttpOverrides.IPNetwork(IPAddress.Parse("127.0.0.0"), 8),
        new Microsoft.AspNetCore.HttpOverrides.IPNetwork(IPAddress.Parse("::1"), 128)
    }
};
foreach (var p in builder.Configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? Array.Empty<string>())
{
    if (IPAddress.TryParse(p, out var ip)) forwardedOpts.KnownProxies.Add(ip);
}
app.UseForwardedHeaders(forwardedOpts);

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(c => c.SwaggerEndpoint("/swagger/v1/swagger.json", "SKCheckin API v1"));
}
else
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
    // Drop unpkg.com (was used by _ScannerLayout, now self-hosted via cdn.jsdelivr.net only).
    // connect-src reads the production WebSocket origin from config so staging works.
    var wsOrigin = builder.Configuration["DataProtection:WebSocketOrigin"]
        ?? builder.Configuration["WebSocketOrigin"]
        ?? "wss://checkin.gianguyen.cloud";
    context.Response.Headers.Append("Content-Security-Policy",
        $"default-src 'self'; script-src 'self' 'nonce-{nonce}' https://cdn.jsdelivr.net https://cdnjs.cloudflare.com; " +
        $"style-src 'self' 'unsafe-inline' https://cdn.jsdelivr.net https://fonts.googleapis.com; " +
        "font-src 'self' https://fonts.gstatic.com; " +
        "img-src 'self' data: blob:; " +
        "frame-src https://www.photopea.com; " +
        $"connect-src 'self' https://cdn.jsdelivr.net https://cdnjs.cloudflare.com {wsOrigin}{(app.Environment.IsDevelopment() ? " wss://localhost:*" : "")}; " +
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

// Static files BEFORE rate limit so /lib/* assets (CSS, JS, images) are served
// without consuming an IP rate-limit slot. UseRouting MUST come before
// UseIpRateLimiting so per-endpoint rules can resolve the route template.
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx =>
    {
        // Cache immutable assets (CSS, JS, fonts) aggressively — the Tailwind build output
        // and CDN URLs include content hashes, so a new deploy serves new URLs automatically.
        // Uploads (backgrounds) get a shorter cache because they can be replaced by admin.
        var path = ctx.File.PhysicalPath ?? "";
        if (path.Contains("uploads", StringComparison.OrdinalIgnoreCase))
            ctx.Context.Response.Headers.CacheControl = "public, max-age=86400"; // 1 day
        else
            ctx.Context.Response.Headers.CacheControl = "public, max-age=31536000, immutable"; // 1 year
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

// Endpoint-specific rate limiting requires UseRouting first so the rule matcher
// has the resolved route template. Previously placed before UseRouting → only the
// wildcard 300/min rule matched, defeating the per-endpoint quotas.
app.UseIpRateLimiting();

// Prometheus metrics — collects http_request_duration, in_flight_requests, received/sent bytes.
// Must sit between UseRouting and UseEndpoints so it sees the route template label.
app.UseHttpMetrics();
app.UseCors("Default");
app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(name: "default", pattern: "{controller=Home}/{action=Index}/{id?}");
app.MapControllers();

// /metrics endpoint — Prometheus scrape target. Admin-only so we don't leak internals publicly.
app.MapMetrics("/metrics").RequireAuthorization("SuperAdmin");

// SignalR hubs
app.MapHub<SKCheckin.Web.Hubs.CheckinHub>("/hubs/checkin");
app.MapHub<SKCheckin.Web.Hubs.DashboardHub>("/hubs/dashboard");

// Health checks — public liveness (for load balancers/Docker) + authed readiness (for ops)
app.MapHealthChecks("/health/live", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = _ => false // No checks — just confirms app is running
}).AllowAnonymous();

app.MapHealthChecks("/health/ready").RequireAuthorization("SuperAdmin");

// Graceful shutdown — drain in-flight requests before the process exits.
// NSSM sends a console close event which triggers IHostApplicationLifetime.ApplicationStopping.
// We log the shutdown so ops knows it was intentional (not a crash) in the Telegram alert feed.
var lifetime = app.Services.GetRequiredService<IHostApplicationLifetime>();
lifetime.ApplicationStopping.Register(() =>
{
    Log.Warning("Application shutting down — draining in-flight requests...");
    // Give Kestrel up to 10 seconds to finish in-flight requests.
    // NSSM AppStopMethodConsole is set to 10000ms — this must be ≤ that.
    Thread.Sleep(TimeSpan.FromSeconds(8));
    Log.Information("Shutdown drain complete.");
});
lifetime.ApplicationStopped.Register(() =>
{
    Log.Information("Application stopped.");
    Log.CloseAndFlush(); // Ensure all log sinks (including Telegram) flush before process exits.
});

app.Run();
