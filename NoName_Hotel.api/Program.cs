using Asp.Versioning;
using HealthChecks.UI.Client;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using NoName_Hotel.api.Controllers.CachePolicies;
using NoName_Hotel.api.Handlers;
using NoName_Hotel.api.MiddleWare;
using NoName_Hotel.Application.Contracts;
using NoName_Hotel.Application.Contracts.AuthContracts;
using NoName_Hotel.Application.Mappers;
using NoName_Hotel.Application.Services;
using NoName_Hotel.Application.Services.AuthServices;
using NoName_Hotel.Common.Constants;
using NoName_Hotel.Common.JWT;
using NoName_Hotel.Infrastructure.Data;
using NoName_Hotel.Infrastructure.Repositories;
using NoName_Hotel.Infrastructure.Storage;
using NoName_Hotel.api.Filters;
using NoName_Hotel.Domain.Entities.Models;
using Serilog;
using Serilog.Events;
using System.Text;
using NoName_Hotel.api.RateLimiting;
using NoName_Hotel.api.Authentication;
using NoName_Hotel.Infrastructure.Authentication;
using NoName_Hotel.Infrastructure.Finance;


Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
    .MinimumLevel.Override("Microsoft.Hosting.Lifetime", LogEventLevel.Information)
    .MinimumLevel.Override("Microsoft.EntityFrameworkCore", LogEventLevel.Warning)
    .Enrich.FromLogContext()
    .WriteTo.Console()
    .WriteTo.File("Logs/log-.txt", rollingInterval: RollingInterval.Day)
    .CreateBootstrapLogger();

try
{

    Log.Information("Starting Api");

    // These operator switches have no values; don't feed them to the host's key/value parser.
    var builder = WebApplication.CreateBuilder(args.Where(arg => arg is not ("--email-verification-status"
        or "--activate-email-verification" or "--confirm-registration-stopped")).ToArray());

    builder.Host.UseSerilog((context, services, configuration) => configuration
        .ReadFrom.Configuration(context.Configuration)
        .ReadFrom.Services(services));

    // Add services to the container.

    var connectionString = builder.Configuration.GetConnectionString("NoName_HotelDbConnectionString");

    builder.Services.AddDbContextPool<NoName_hotel_DbContext>(options =>
    {
        options.UseSqlServer(connectionString, sqloptions =>
        {
            sqloptions.CommandTimeout(30);
            sqloptions.EnableRetryOnFailure(
                maxRetryCount: 3,
                maxRetryDelay: TimeSpan.FromSeconds(5),
                errorNumbersToAdd: null
                );
        });

        options.UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking);

    }, poolSize: 250);


    //builder.Services.AddIdentityCore<ApplicationUser>(options =>{ })
    //.AddRoles<IdentityRole>()
    //.AddEntityFrameworkStores<NoName_hotel_DbContext>()
    //.AddDefaultTokenProviders();
    builder.Services.AddIdentityApiEndpoints<ApplicationUser>(options =>
    {
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        options.User.RequireUniqueEmail = true;
    })
        .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<NoName_hotel_DbContext>()
    .AddTokenProvider<EmailConfirmationTokenProvider>("IGES.EmailConfirmation");
    builder.Services.AddScoped<IUserStore<ApplicationUser>, TrackingUserStore>();
    builder.Services.Configure<IdentityOptions>(options => options.Tokens.EmailConfirmationTokenProvider = "IGES.EmailConfirmation");
    builder.Services.AddOptions<EmailVerificationOptions>().Bind(builder.Configuration.GetSection("EmailVerification"))
        .Validate(o => o.TokenLifetimeHours is >= 1 and <= 168 && o.ResendCooldownSeconds is >= 30 and <= 3600
            && o.MaxEmailsPerHour is >= 1 and <= 10, "Email verification expiry or sending limits are outside supported bounds.")
        .ValidateOnStart();
    builder.Services.AddOptions<EmailConfirmationTokenOptions>().Configure<Microsoft.Extensions.Options.IOptions<EmailVerificationOptions>>(
        (o, configured) => o.TokenLifespan = TimeSpan.FromHours(configured.Value.TokenLifetimeHours));
    builder.Services.AddOptions<HotelMailLimits>().Bind(builder.Configuration.GetSection("HotelMail:Limits"))
        .Validate(o => o.DailyLimit > 0 && o.MonthlyLimit > 0 && o.MinimumIntervalSeconds >= 1,
            "Hotel mail budgets must be positive; the minimum interval must be at least one second.").ValidateOnStart();
    builder.Services.AddScoped<IEmailVerificationStore, EmailVerificationStore>();
    builder.Services.AddScoped<EmailVerificationService>();
    builder.Services.AddScoped<PasswordRecoveryService>();
    builder.Services.AddScoped<PasswordSecurityService>();
    builder.Services.AddScoped<GoogleAuthenticationService>();
    builder.Services.AddScoped<GoogleBrowserProtection>();
    builder.Services.AddScoped<IGoogleCredentialValidator, GoogleCredentialValidator>();
    builder.Services.Configure<PasswordRecoveryOptions>(builder.Configuration.GetSection("PasswordRecovery"));
    builder.Services.AddHostedService<PasswordRecoveryWorker>();
    builder.Services.AddOptions<GoogleAuthenticationOptions>().Bind(builder.Configuration.GetSection("GoogleAuthentication"))
        .Validate(o => !o.Enabled || (o.IsConfigured && o.AllowedOrigins.All(origin =>
            Uri.TryCreate(origin, UriKind.Absolute, out var uri) && string.IsNullOrEmpty(uri.UserInfo)
            && uri.AbsolutePath == "/" && uri.Query.Length == 0 && uri.Fragment.Length == 0
            && (uri.Scheme == "https" || (uri.Scheme == "http" && uri.IsLoopback)))),
            "Enabled Google authentication requires a web client ID and trusted HTTPS origins (HTTP loopback only in development).").ValidateOnStart();
    builder.Services.AddHttpClient<ResendMailClient>(client => client.Timeout = TimeSpan.FromSeconds(20))
        .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
    var protectionPath = builder.Configuration["DataProtection:KeysPath"];
    if (!string.IsNullOrWhiteSpace(protectionPath))
    {
        var protection = builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(protectionPath));
        if (OperatingSystem.IsWindows()) protection.ProtectKeysWithDpapi();
        // Deliberately retain the existing application discriminator; do not invalidate reset tokens.
    }

    builder.Services.AddHttpContextAccessor();

    builder.Services.AddOptions<JwtSettings>()
        .Bind(builder.Configuration.GetSection("JwtSettings"))
        .Validate(settings => !string.IsNullOrWhiteSpace(settings.key) && Encoding.UTF8.GetByteCount(settings.key) >= 32,
            "JWT signing key must contain at least 32 UTF-8 bytes. Configure user secrets or JwtSettings__key.")
        .Validate(settings => int.TryParse(settings.DurationInMinutes, out var minutes) && minutes > 0,
            "JWT duration must be a positive number of minutes.")
        .ValidateOnStart();

    builder.Services.AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultScheme = JwtBearerDefaults.AuthenticationScheme;
    })
        .AddJwtBearer()
        //.AddScheme<AuthenticationSchemeOptions, BaseAuthenticationHandler>(AuthenticationDefault.Basicscheme, _ => { });
        .AddScheme<AuthenticationSchemeOptions, ApiKeyAuthenticationHandler>(AuthenticationDefault.ApiKeyScheme, _ => { });


    builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
        .Configure<Microsoft.Extensions.Options.IOptions<JwtSettings>>((options, configured) =>
        {
            var settings = configured.Value;
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true, ValidateAudience = true, ValidateLifetime = true, ValidateIssuerSigningKey = true,
                ValidIssuer = settings.Issuer, ValidAudience = settings.Audience,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.key)),
                ClockSkew = TimeSpan.Zero
            };
            options.Events = new JwtBearerEvents
            {
                OnTokenValidated = async context =>
                {
                    var stamp = context.Principal?.FindFirst("security_stamp")?.Value;
                    var manager = context.HttpContext.RequestServices.GetRequiredService<UserManager<ApplicationUser>>();
                    var id = context.Principal?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
                    var user = id is null ? null : await manager.FindByIdAsync(id);
                    if (stamp is null)
                    {
                        // Preserve old sessions until THIS account changes credentials.
                        if (user is null || user.CredentialsChangedAtUtc is not null) context.Fail("The session has been revoked.");
                        return;
                    }
                    if (user is null || user.SecurityStamp != stamp)
                    {
                        context.Fail("The session has been revoked.");
                        return;
                    }

                    var verification = context.HttpContext.RequestServices.GetRequiredService<IEmailVerificationStore>();
                    if ((await verification.StatusAsync()).Active && !user.EmailConfirmed)
                    {
                        context.Fail("Email confirmation is required.");
                        return;
                    }

                    var sessionId = context.Principal?.FindFirst(BrowserSessionService.SessionIdClaim)?.Value;
                    var sessions = context.HttpContext.RequestServices.GetRequiredService<BrowserSessionService>();
                    if (sessionId is not null && (!Guid.TryParse(sessionId, out var sid)
                        || !await sessions.IsActiveAsync(sid, user.Id)))
                        context.Fail("The session has expired or been revoked.");
                }
            };
        });

    builder.Services.AddAuthorization();

    builder.Services.AddScoped<ICountriesService, CountriesService>();
    builder.Services.AddScoped<IHotelService, HotelService>();
    builder.Services.AddScoped<IUserServices, UserServices>();
    builder.Services.AddSingleton(TimeProvider.System);
    builder.Services.AddScoped<BrowserSessionService>();
    builder.Services.AddScoped<IApiKeyValidatorService, ApiKeyValidatorService>();
    builder.Services.AddScoped<IBookingService, BookingService>();
    builder.Services.AddScoped<IHotelRepository, HotelRepository>();
    // Phase 1 foundations only: no payment gateway, HTTP endpoints or financial workers.
    builder.Services.AddScoped<IFinancialPermissions, FinancialPermissions>();
    builder.Services.AddScoped<IFinancialSecrets, FinancialSecrets>();
    builder.Services.AddScoped<IDurableWorkStore, DurableWorkStore>();
    builder.Services.AddScoped<FinancialPostingService>();
    builder.Services.AddScoped<ReservationPolicyStore>();
    builder.Services.AddScoped<FinancialBalanceReader>();
    builder.Services.AddScoped<GuestCapabilityStore>();
    builder.Services.AddScoped<IBranchCatalogService, BranchCatalogService>();
    builder.Services.AddScoped<IPhotoStorage, LocalPhotoStorage>();
    builder.Services.AddScoped<AdministrationService>();
    builder.Services.AddScoped<IHotelMailSender, HotelMailSender>();
    builder.Services.AddScoped<CatalogCacheInvalidationFilter>();

    builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
    builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
        context.ProblemDetails.Extensions["traceId"] = context.HttpContext.TraceIdentifier);


    //builder.Services.AddAutoMapper(cfg => { }, Assembly.GetExecutingAssembly());
    builder.Services.AddAutoMapper(cfg =>
    {
        cfg.AddProfile<HotelMappingProfile>();
        cfg.AddProfile<CountryMappingProfile>();
        cfg.AddProfile<BookingMappingProfile>();
    });

    builder.Services.AddControllers()
        .AddNewtonsoftJson()
        .AddJsonOptions(configure =>
        {
            configure.JsonSerializerOptions.ReferenceHandler = System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles;
        });

    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen(options => options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "IGES Hotel and Suites API", Version = "v1",
        Description = "Branch selection, room availability, reservations and hospitality catalogues."
    }));
    //builder.Services.AddSwaggerGen(opt =>
    //{
    //    //api info
    //    opt.SwaggerDoc("v1", new OpenApiInfo
    //    {
    //        Version = "v1",
    //        Title = "NoName_Hotel Api",
    //        Description = "Api for managing hotels, countries and bookings",
    //        Contact = new OpenApiContact
    //        {
    //            Name = "Support Team",
    //            Email = "Support@Noname_hotel.com"
    //        },
    //        License = new OpenApiLicense
    //        {
    //            Name = "MIT License",
    //            Url = new Uri("https://opensource.org/licenses/MIT")
    //        }
    //    });

    //    opt.SwaggerDoc("v2", new OpenApiInfo
    //    {
    //        Version = "v2",
    //        Title = "NoName_Hotel Api",
    //        Description = "version 2 of the hotel api with enhances features"
    //    });


    //});

    //builder.Services.AddMemoryCache();    IN-MEMORY CACHING e.g RAM
    builder.Services.AddOutputCache(options =>
    {
        options.AddPolicy(CacheConstants.AuthenticatedUserCachingPolicy, builder =>
        {
            builder.AddPolicy<AuthenticatedUserCachingPolicy>()
            .SetCacheKeyPrefix(CacheConstants.AuthenticatedUserCachingPolicy)
            .Expire(TimeSpan.FromSeconds(CacheConstants.MediumDuration))
                .Tag(CacheConstants.CatalogTag);
        }, excludeDefaultPolicy: true);
    });

    builder.Services.AddHotelRateLimiting();

    builder.Services.AddHealthChecks()
        .AddCheck("self", () => HealthCheckResult.Healthy("Application is running"), tags: ["api"])
        .AddDbContextCheck<NoName_hotel_DbContext>(
             name: "database",
             failureStatus: HealthStatus.Unhealthy,
             tags: ["db", "sql"]);

    // Continuous database probes can prevent serverless SQL from auto-pausing.
    // Keep the polling dashboard local unless an operator explicitly enables it.
    var healthChecksUiEnabled = builder.Configuration.GetValue<bool?>("Monitoring:EnableHealthChecksUI")
        ?? builder.Environment.IsDevelopment();
    if (healthChecksUiEnabled)
    {
        builder.Services.AddHealthChecksUI(setup =>
        {
            setup.SetEvaluationTimeInSeconds(10);
            setup.MaximumHistoryEntriesPerEndpoint(50);
            setup.AddHealthCheckEndpoint("NoName_Hotel API", "/healths");
        }).AddInMemoryStorage();
    }

    builder.Services.AddApiVersioning(opt =>
    {
        opt.AssumeDefaultVersionWhenUnspecified = true;
        opt.DefaultApiVersion = new ApiVersion(1, 0);
        opt.ReportApiVersions = true;
        opt.ApiVersionReader = new UrlSegmentApiVersionReader();
    }).AddMvc().AddApiExplorer(opt =>
    {
        opt.GroupNameFormat = "'v'VVV";
        opt.SubstituteApiVersionInUrl = true;
    });

    var app = builder.Build();

    // Never invoked at startup or by an HTTP endpoint. Schema migration does NOT activate.
    if (args.Contains("--email-verification-status") || args.Contains("--activate-email-verification"))
    {
        using var scope = app.Services.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<IEmailVerificationStore>();
        if (args.Contains("--activate-email-verification"))
        {
            var expectedIndex = Array.IndexOf(args, "--expected-database");
            var db = scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>();
            if (!args.Contains("--confirm-registration-stopped") || expectedIndex < 0 || expectedIndex + 1 >= args.Length
                || !string.Equals(args[expectedIndex + 1], db.Database.GetDbConnection().Database, StringComparison.Ordinal))
                throw new InvalidOperationException("Activation requires --confirm-registration-stopped and --expected-database matching the configured database. Stop ALL old instances and account writers first.");
            if (!scope.ServiceProvider.GetRequiredService<EmailVerificationService>().IsConfigured)
                throw new InvalidOperationException("Configure the trusted frontend origin and email sender before activation.");
            var activated = await store.ActivateAsync();
            Console.WriteLine($"Email verification active since {activated.ActivatedAt:O}; legacy accounts changed: {activated.LegacyAccountsConfirmed}. Repeated activation never backfills again.");
        }
        else
        {
            var status = await store.StatusAsync();
            Console.WriteLine($"Email verification active: {status.Active}; activated: {status.ActivatedAt:O}; legacy accounts changed: {status.LegacyAccountsConfirmed}.");
        }
        return;
    }

    // Explicit operator command; never a web endpoint or an automatic startup grant.
    var grantIndex = Array.IndexOf(args, "--grant-system-admin");
    if (grantIndex >= 0)
    {
        if (grantIndex + 1 >= args.Length) throw new ArgumentException("Supply the email of an existing registered account after --grant-system-admin.");
        using var scope = app.Services.CreateScope();
        var manager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await manager.FindByEmailAsync(args[grantIndex + 1]) ?? throw new InvalidOperationException("Register this account before granting system administrator access.");
        var grant = await manager.AddToRoleAsync(user, RoleNames.Administrator);
        if (!grant.Succeeded) throw new InvalidOperationException(string.Join(" ", grant.Errors.Select(e => e.Description)));
        Log.Information("System administrator access granted to account {UserId}", user.Id);
        return;
    }

    app.UseExceptionHandler();

    app.UseSerilogRequestLogging(opt =>
    {
        opt.MessageTemplate = "HTTP {RequestMethod} {RequestPath} Responded {StatusCode} in {Elapsed:0.0000}ms ";

        opt.GetLevel = (httpContext, elapsed, ex) => ex != null
        ? LogEventLevel.Error
        : httpContext.Response.StatusCode >= 500
            ? LogEventLevel.Error
            : httpContext.Response.StatusCode >= 400
                 ? LogEventLevel.Warning
                 : LogEventLevel.Information;

        opt.EnrichDiagnosticContext = (dianosticContext, HttpContext) =>
        {
            dianosticContext.Set("Subject", RequestIdentity.Subject(HttpContext) ?? "anonymous");

            dianosticContext.Set("RemoteIP", HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown");
            dianosticContext.Set("TraceId", HttpContext.TraceIdentifier);

            if (HttpContext.User?.Identity?.IsAuthenticated == true)
            {
                dianosticContext.Set("UserId", RequestIdentity.Subject(HttpContext) ?? "unknown");
            }
        };
    });

    // Configure the HTTP request pipeline.
    if (app.Environment.IsDevelopment())
    {
        app.UseSwagger();
        app.UseSwaggerUI();
    }

    app.UseHttpsRedirection();
    var imageWebRoot = app.Environment.WebRootPath ?? Path.Combine(app.Environment.ContentRootPath, "wwwroot");
    Directory.CreateDirectory(Path.Combine(imageWebRoot, "uploads"));
    app.Environment.WebRootPath = imageWebRoot;
    var imageFiles = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(imageWebRoot);
    app.Environment.WebRootFileProvider = imageFiles;
    app.Lifetime.ApplicationStopped.Register(imageFiles.Dispose);
    app.UseStaticFiles();

    //app.MapHealthChecks("/healths", new HealthCheckOptions
    //{
    //    ResponseWriter = async (context, report) =>
    //    {
    //        context.Response.ContentType = "application/json";

    //        var response = new
    //        {
    //            status = report.Status.ToString(),
    //            checks = report.Entries.Select(entry => new
    //            {
    //                name = entry.Key,
    //                status = entry.Value.Status.ToString(),
    //                description = entry.Value.Description,
    //                duration = entry.Value.Duration.TotalMilliseconds,
    //                exception = entry.Value.Exception?.Message,
    //                data = entry.Value.Data

    //            }),

    //        totalDuration = report.TotalDuration.TotalMilliseconds
    //        };

    //        await context.Response.WriteAsync(JsonSerializer.Serialize(response, new JsonSerializerOptions
    //        {
    //            WriteIndented = true
    //        }));
    //}

    //});

    app.MapHealthChecks("/healths", new HealthCheckOptions
    {
        ResponseWriter = UIResponseWriter.WriteHealthCheckUIResponse
    });

    app.MapHealthChecks("/healths/live", new HealthCheckOptions
    {
        Predicate = _ => false
    });
    app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
    app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("db") });

    app.MapHealthChecks("/healths/ready", new HealthCheckOptions
    {
        Predicate = check => check.Tags.Contains("db")
    });

    if (healthChecksUiEnabled)
    {
        app.MapHealthChecksUI(opt =>
        {
            opt.UIPath = "/healthchecks-ui";
            opt.ApiPath = "/healthchecks-Api";
        });
    }



    app.UseAuthentication();

    app.UsePrivateApiResponses();
    app.UseRateLimiter();

    app.UseAuthorization();

    app.UseOutputCache();

    app.MapControllers();

    // Let React handle browser routes while preserving 404s for missing API routes and assets.
    app.MapFallbackToFile("/", "index.html");
    app.MapFallbackToFile(
        "{*path:nonfile:regex(^(?!(api|assets|uploads|health|healths|healthchecks-ui|healthchecks-api)(/|$)))}",
        "index.html");

    Log.Information("HotelApp API started successfully");

    app.Run();

}
catch (Exception e)
{
    Log.Fatal(e, "API terminated unexpectedly");
    Environment.ExitCode = 1;
}
finally
{
    Log.CloseAndFlush();
}

public partial class Program { }
