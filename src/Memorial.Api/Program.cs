using System.Net;
using System.Security.Authentication;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;
using System.Threading.RateLimiting;
using Memorial.Api.Infrastructure.Health;
using Memorial.Api.Infrastructure.Logging;
using Memorial.Api.Infrastructure.Maintenance;
using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Infrastructure.Security;
using Memorial.Api.Modules.Catalog.Application;
using Memorial.Api.Modules.Catalog.Infrastructure;
using Memorial.Api.Modules.Gamification.Application;
using Memorial.Api.Modules.Gamification.Infrastructure;
using Memorial.Api.Modules.Identity.Application;
using Memorial.Api.Modules.Identity.Domain;
using Memorial.Api.Modules.Identity.Infrastructure;
using Memorial.Api.Modules.Media.Application;
using Memorial.Api.Modules.Media.Infrastructure;
using Memorial.Api.Modules.Moderation.Application;
using Memorial.Api.Modules.Moderation.Application.Copyright;
using Memorial.Api.Modules.Publishing.Application;
using Memorial.Api.Modules.Reading.Application;
using Memorial.Api.Modules.Recommendations.Application;
using Memorial.Api.Shared.Cryptography;
using Memorial.Api.Shared.Email;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Logging.AddJsonConsole(options => options.IncludeScopes = true);
builder.WebHost.ConfigureKestrel(options =>
{
    options.ConfigureHttpsDefaults(httpsOptions =>
    {
        httpsOptions.SslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13;
    });
});

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException("ConnectionStrings:DefaultConnection is not configured.");
}

builder.Services.AddDbContext<MemorialDbContext>(options =>
{
    options.UseNpgsql(connectionString);
    options.UseSnakeCaseNamingConvention();
});

builder.Services.Configure<IdentityOptions>(options =>
{
    options.Password.RequiredLength = 15;
    options.Password.RequiredUniqueChars = 1;
    options.Password.RequireDigit = false;
    options.Password.RequireUppercase = false;
    options.Password.RequireLowercase = false;
    options.Password.RequireNonAlphanumeric = false;
    options.User.RequireUniqueEmail = true;
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
    options.Lockout.AllowedForNewUsers = true;
    options.SignIn.RequireConfirmedEmail = true;
});

builder.Services.AddIdentityCore<ApplicationUser>()
    .AddRoles<IdentityRole<Guid>>()
    .AddEntityFrameworkStores<MemorialDbContext>()
    .AddSignInManager()
    .AddDefaultTokenProviders()
    .AddClaimsPrincipalFactory<AppUserClaimsPrincipalFactory>();

builder.Services.AddScoped<IPasswordHasher<ApplicationUser>, Argon2PasswordHasher>();
builder.Services.AddScoped<IPasswordValidator<ApplicationUser>, CommonPasswordValidator>();
builder.Services.AddScoped<SessionIdAccessor>();
builder.Services.AddScoped<AuthSessionService>();
builder.Services.AddScoped<AuthEmailService>();
builder.Services.AddScoped<OneTimeTokenService>();

builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme)
    .AddIdentityCookies();

var cookieSecurePolicy = Enum.TryParse<CookieSecurePolicy>(
    builder.Configuration["Security:CookieSecurePolicy"],
    ignoreCase: true,
    out var configuredSecurePolicy)
    ? configuredSecurePolicy
    : CookieSecurePolicy.SameAsRequest;

builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = "Memorial.Auth";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = cookieSecurePolicy;
    options.Cookie.Path = "/";
    options.ExpireTimeSpan = TimeSpan.FromDays(30);
    options.SlidingExpiration = true;
    options.LoginPath = "/api/v1/auth/login";
    var identityValidatePrincipal = options.Events.OnValidatePrincipal;
    options.Events.OnValidatePrincipal = async context =>
    {
        if (identityValidatePrincipal is not null)
        {
            await identityValidatePrincipal(context);
        }
        else
        {
            await SecurityStampValidator.ValidatePrincipalAsync(context);
        }

        await CookieSessionValidation.ValidateAsync(context);
    };
    options.Events.OnRedirectToLogin = context =>
    {
        if (context.Request.Path.StartsWithSegments("/api"))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        }

        context.Response.Redirect(context.RedirectUri);
        return Task.CompletedTask;
    };
    options.Events.OnRedirectToAccessDenied = context =>
    {
        if (context.Request.Path.StartsWithSegments("/api"))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        }

        context.Response.Redirect(context.RedirectUri);
        return Task.CompletedTask;
    };
});

builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-XSRF-TOKEN";
    options.Cookie.Name = "XSRF-TOKEN";
    options.Cookie.HttpOnly = false;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = cookieSecurePolicy;
    options.Cookie.Path = "/";
});

builder.Services.AddAuthorizationBuilder()
    .AddPolicy(AuthorizationPolicies.ModerationPolicy, policy =>
        policy.RequireRole(MemorialRoles.Moderator, MemorialRoles.Admin)
            .AddRequirements(new RequireMfaRequirement()))
    .AddPolicy(AuthorizationPolicies.AdminOnly, policy =>
        policy.RequireRole(MemorialRoles.Admin)
            .AddRequirements(new RequireMfaRequirement()))
    .AddPolicy(AuthorizationPolicies.MemorialEditorOnly, policy =>
        policy.RequireRole(MemorialRoles.MemorialEditor, MemorialRoles.Admin)
            .AddRequirements(new RequireMfaRequirement()))
    .AddPolicy(AuthorizationPolicies.LegalReviewerOnly, policy =>
        policy.RequireRole(MemorialRoles.LegalReviewer, MemorialRoles.Admin)
            .AddRequirements(new RequireMfaRequirement()))
    .AddPolicy(AuthorizationPolicies.RequireConfirmedEmail, policy =>
        policy.RequireAuthenticatedUser().AddRequirements(new RequireConfirmedEmailRequirement()))
    .AddPolicy(AuthorizationPolicies.RequireMfa, policy =>
        policy.RequireAuthenticatedUser().AddRequirements(new RequireMfaRequirement()));
builder.Services.AddScoped<IAuthorizationHandler, RequireConfirmedEmailHandler>();
builder.Services.AddScoped<IAuthorizationHandler, RequireMfaHandler>();

var configuredGlobalPermitLimit = builder.Configuration.GetValue<int?>("RateLimiting:GlobalPermitLimit");
var globalPermitLimit = configuredGlobalPermitLimit ??
                        (builder.Environment.IsEnvironment("Testing")
                            ? 100_000
                            : builder.Environment.IsDevelopment() ? 600 : 300);
var globalWindow = TimeSpan.FromSeconds(builder.Configuration.GetValue("RateLimiting:GlobalWindowSeconds", 60));
var configuredAuthPermitLimit = builder.Configuration.GetValue<int?>("RateLimiting:AuthPermitLimit");
var authPermitLimit = configuredAuthPermitLimit ??
                      (builder.Environment.IsEnvironment("Testing")
                          ? 10_000
                          : builder.Environment.IsDevelopment() ? 30 : 20);
var authWindow = TimeSpan.FromMinutes(builder.Configuration.GetValue("RateLimiting:AuthWindowMinutes", 5));
var configuredAccountPermitLimit = builder.Configuration.GetValue<int?>("RateLimiting:AccountPermitLimit");
var accountPermitLimit = configuredAccountPermitLimit ??
                         (builder.Environment.IsEnvironment("Testing")
                             ? 10_000
                             : builder.Environment.IsDevelopment() ? 10 : 5);
var accountWindow = TimeSpan.FromMinutes(builder.Configuration.GetValue("RateLimiting:AccountWindowMinutes", 5));
builder.Services.AddSingleton(new AuthAccountRateLimiter(accountPermitLimit, accountWindow));
builder.Services.AddScoped<AuthAccountRateLimitFilter>();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = globalPermitLimit,
                Window = globalWindow,
                QueueLimit = 0,
                AutoReplenishment = true
            }));
    options.AddPolicy("auth", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = authPermitLimit,
            Window = authWindow,
            QueueLimit = 0,
            AutoReplenishment = true
        }));
    options.OnRejected = async (context, cancellationToken) =>
    {
        var retryAfter = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var leaseRetryAfter)
            ? leaseRetryAfter
            : authWindow;
        context.HttpContext.Response.Headers.RetryAfter = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds))
            .ToString(System.Globalization.CultureInfo.InvariantCulture);
        var problemDetailsService = context.HttpContext.RequestServices.GetRequiredService<IProblemDetailsService>();
        await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = context.HttpContext,
            ProblemDetails = new ProblemDetails
            {
                Status = StatusCodes.Status429TooManyRequests,
                Title = "Слишком много запросов.",
                Detail = "Повторите запрос после времени, указанного в Retry-After.",
                Extensions = { ["correlationId"] = context.HttpContext.TraceIdentifier }
            }
        });
    };
});

builder.Services.AddSingleton<CapturedEmailSink>();
builder.Services.AddSingleton<ICapturedEmailStore>(services => services.GetRequiredService<CapturedEmailSink>());
if (builder.Environment.IsDevelopment() || builder.Environment.IsEnvironment("Testing"))
{
    builder.Services.AddSingleton<IEmailSender>(services => services.GetRequiredService<CapturedEmailSink>());
}
else
{
    builder.Services.AddSingleton<IEmailSender, SmtpEmailSender>();
}

builder.Services.AddSingleton<IKekProvider, LocalKmsKekProvider>();
builder.Services.AddSingleton<IFieldEncryptionService, AesGcmFieldEncryptionService>();
builder.Services.AddSingleton<ILookupHashService, HmacLookupHashService>();

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Encoder = JavaScriptEncoder.Create(UnicodeRanges.All);
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
    });
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddOpenApi();
builder.Services.Configure<PublicSiteOptions>(builder.Configuration.GetSection(PublicSiteOptions.SectionName));
builder.Services.AddScoped<PublicCatalogService>();
builder.Services.AddScoped<PublicSeoService>();
builder.Services.AddScoped<IWorkAccessService, WorkAccessService>();
builder.Services.AddScoped<IRecommendationService, RecommendationService>();
builder.Services.AddScoped<IAchievementEngine, AchievementEngine>();
builder.Services.AddScoped<IPurchaseService, PurchaseService>();
builder.Services.AddScoped<INotificationWriter, NotificationWriter>();
builder.Services.AddScoped<IMoratoriumService, MoratoriumService>();
builder.Services.AddScoped<IWorkVisibilityIndexRebuilder, WorkVisibilityIndexRebuilder>();
builder.Services.AddScoped<IMoratoriumExpiryProcessor, MoratoriumExpiryProcessor>();
builder.Services.AddScoped<INotificationOutboxWriter, NotificationOutboxWriter>();
builder.Services.AddScoped<INotificationOutboxProcessor, NotificationOutboxProcessor>();
builder.Services.AddScoped<CopyrightIntakeService>();
builder.Services.AddScoped<CopyrightAccessService>();
builder.Services.AddScoped<CopyrightProjection>();
builder.Services.AddScoped<CopyrightCommandExecutor>();
builder.Services.AddScoped<CopyrightNotificationService>();
builder.Services.AddScoped<CopyrightStaffOperations>();
builder.Services.AddScoped<ICopyrightReinstatementProcessor, CopyrightReinstatementProcessor>();
if (!builder.Environment.IsEnvironment("Testing"))
{
    builder.Services.AddHostedService<MaintenanceBackgroundService>();
}

builder.Services.AddHealthChecks()
    .AddCheck<DbHealthCheck>("postgresql", tags: ["ready"]);

builder.Services.Configure<S3Options>(builder.Configuration.GetSection(S3Options.SectionName));
builder.Services.AddSingleton<IObjectStorage, S3ObjectStorage>();
builder.Services.Configure<MediaOptions>(builder.Configuration.GetSection(MediaOptions.SectionName));
builder.Services.AddScoped<IStorageCleanupProcessor, StorageCleanupProcessor>();
if (!builder.Environment.IsEnvironment("Testing"))
{
    builder.Services.AddHostedService<StorageCleanupBackgroundService>();
}

builder.Services.AddScoped<IStudioAuthorization, StudioAuthorization>();
builder.Services.AddScoped<IDeletionGuard, DeletionGuard>();
builder.Services.AddScoped<IDeletionRule, ActiveReviewDeletionRule>();
builder.Services.AddScoped<IDeletionRule, MoratoriumDeletionRule>();
builder.Services.AddScoped<IDeletionRule, CopyrightAndLegalHoldDeletionRule>();
builder.Services.AddScoped<IDeletionRule, SoldCopiesDeletionRule>();

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
    var configuredProxies = builder.Configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? [];
    foreach (var proxy in configuredProxies)
    {
        if (!IPAddress.TryParse(proxy, out var address))
        {
            throw new InvalidOperationException($"Invalid forwarded-header proxy address '{proxy}'.");
        }

        options.KnownProxies.Add(address);
    }

    if (configuredProxies.Length == 0)
    {
        options.KnownProxies.Add(IPAddress.Loopback);
        options.KnownProxies.Add(IPAddress.IPv6Loopback);
    }
});

var app = builder.Build();

if (app.Configuration.GetValue<bool>("ForwardedHeaders:Enabled"))
{
    app.UseForwardedHeaders();
}

app.UseMiddleware<CorrelationIdMiddleware>();
app.UseExceptionHandler();

if (app.Configuration.GetValue<bool>("Security:RequireHttps"))
{
    if (!app.Environment.IsDevelopment())
    {
        app.UseHsts();
    }

    app.UseHttpsRedirection();
}

app.UseRouting();
app.UseRateLimiter();
app.UseMiddleware<ApiAntiforgeryMiddleware>();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapHealthChecks("/health/live", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = _ => false
});
app.MapHealthChecks("/health/ready", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = registration => registration.Tags.Contains("ready")
});

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    await RoleSeeder.SeedAsync(app.Services);
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
    if (await db.Database.CanConnectAsync() &&
        !(await db.Database.GetPendingMigrationsAsync()).Any())
    {
        await PublicContentSeeder.SeedAsync(app.Services);
        await GamificationAndRecommendationsSeeder.SeedAsync(app.Services);
    }
}

app.Run();

public partial class Program;
