using System;
using Charisma.Common.Extensions;
using Charisma.IdentityService.Application.External;
using Charisma.IdentityService.Domain;
using Charisma.IdentityService.Infrastructure.External;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;
using OpenIddict.Validation.AspNetCore;

namespace Charisma.IdentityService.Infrastructure;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddIdentityModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddCoreCommon();

        var connectionString = configuration.GetConnectionString("IdentityDb");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            services.AddDbContext<IdentityServiceDbContext>(options =>
            {
                options.UseInMemoryDatabase("identity-db");
                options.UseOpenIddict();
            });
        }
        else
        {
            services.AddDbContext<IdentityServiceDbContext>(options =>
            {
                options.UseNpgsql(connectionString);
                options.UseOpenIddict();
            });
        }

        services
            .AddIdentityCore<ApplicationUser>(options =>
            {
                options.Password.RequireNonAlphanumeric = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireDigit = true;
                options.Password.RequiredLength = 8;
                options.User.RequireUniqueEmail = true;
                options.SignIn.RequireConfirmedEmail = false;
            })
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<IdentityServiceDbContext>()
            .AddDefaultTokenProviders();

        var externalIdentitySection = configuration.GetSection("ExternalIdentity");
        services.Configure<ExternalIdentityOptions>(externalIdentitySection);
        var externalIdentityOptions = externalIdentitySection.Get<ExternalIdentityOptions>() ?? new ExternalIdentityOptions();
        var useExternalIdentity = externalIdentityOptions.Enabled && !string.IsNullOrWhiteSpace(externalIdentityOptions.Authority);

        if (useExternalIdentity)
        {
            services.AddHttpClient<IExternalIdentityProviderClient, DuendeIdentityClient>((serviceProvider, client) =>
            {
                var options = serviceProvider.GetRequiredService<IOptions<ExternalIdentityOptions>>().Value;
                client.BaseAddress = new Uri(options.Authority);
                client.Timeout = TimeSpan.FromSeconds(Math.Clamp(options.HttpTimeoutSeconds, 5, 60));
            });

            services.AddAuthentication(options =>
                {
                    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
                    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
                })
                .AddJwtBearer(options =>
                {
                    options.Authority = externalIdentityOptions.Authority;
                    options.Audience = externalIdentityOptions.Audience;
                    options.RequireHttpsMetadata = externalIdentityOptions.RequireHttpsMetadata;
                    options.TokenValidationParameters = new Microsoft.IdentityModel.Tokens.TokenValidationParameters
                    {
                        ValidateIssuer = true,
                        ValidIssuer = externalIdentityOptions.Authority,
                        ValidateAudience = true,
                        ValidAudience = externalIdentityOptions.Audience,
                        NameClaimType = "name",
                        RoleClaimType = "role"
                    };
                });
        }
        else
        {
            services.AddSingleton<IExternalIdentityProviderClient, NullExternalIdentityProviderClient>();

            services.AddOpenIddict()
                .AddCore(options =>
                {
                    options.UseEntityFrameworkCore()
                        .UseDbContext<IdentityServiceDbContext>();
                })
                .AddServer(options =>
                {
                    options.SetTokenEndpointUris("/connect/token");
                    options.SetUserinfoEndpointUris("/connect/userinfo");
                    options.AllowPasswordFlow();
                    options.AllowRefreshTokenFlow();
                    options.RegisterScopes("openid", "profile", "loyalty.read", "loyalty.write", "ledger.read", "ledger.write", "admin.full");
                    options.AddDevelopmentEncryptionCertificate()
                           .AddDevelopmentSigningCertificate();
                    options.UseAspNetCore()
                        .EnableTokenEndpointPassthrough()
                        .EnableUserinfoEndpointPassthrough();
                    options.DisableAccessTokenEncryption();
                })
                .AddValidation(options =>
                {
                    options.UseLocalServer();
                    options.UseAspNetCore();
                });

            services.AddAuthentication(options =>
                {
                    options.DefaultAuthenticateScheme = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme;
                    options.DefaultChallengeScheme = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme;
                })
                .AddBearerToken(IdentityConstants.BearerScheme);
        }

        services.AddAuthorization(options =>
        {
            options.AddPolicy("admin", builder => builder.RequireRole("ROLE_ADMIN"));
        });

        services.AddScoped<IProfilePhotoStorage, LocalPhotoStorage>();
        services.AddSingleton<IContentTypeValidator, DefaultContentTypeValidator>();

        services.AddHostedService<IdentitySeeder>();
        return services;
    }
}

public interface IProfilePhotoStorage
{
    Task<string> SaveAsync(Guid userId, Stream stream, string contentType, CancellationToken cancellationToken);
    Task DeleteAsync(string blobUrl, CancellationToken cancellationToken);
}

public interface IContentTypeValidator
{
    bool IsAllowed(string contentType, long length);
}

internal sealed class DefaultContentTypeValidator : IContentTypeValidator
{
    private static readonly HashSet<string> Allowed = new(StringComparer.OrdinalIgnoreCase)
    {
        "image/jpeg",
        "image/png",
        "image/webp"
    };

    private const long MaxSizeBytes = 5 * 1024 * 1024;

    public bool IsAllowed(string contentType, long length)
        => Allowed.Contains(contentType) && length <= MaxSizeBytes;
}

internal sealed class LocalPhotoStorage : IProfilePhotoStorage
{
    private readonly IWebHostEnvironment _environment;

    public LocalPhotoStorage(IWebHostEnvironment environment)
    {
        _environment = environment;
    }

    public async Task<string> SaveAsync(Guid userId, Stream stream, string contentType, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.Combine(_environment.ContentRootPath, "photo-store"));
        var extension = contentType switch
        {
            "image/png" => "png",
            "image/webp" => "webp",
            _ => "jpg"
        };
        var fileName = $"{userId}-{Guid.NewGuid():N}.{extension}";
        var filePath = Path.Combine(_environment.ContentRootPath, "photo-store", fileName);
        await using var file = File.Create(filePath);
        await stream.CopyToAsync(file, cancellationToken);
        return $"photo-store/{fileName}";
    }

    public Task DeleteAsync(string blobUrl, CancellationToken cancellationToken)
    {
        var path = Path.Combine(_environment.ContentRootPath, blobUrl);
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        return Task.CompletedTask;
    }
}

internal sealed class IdentitySeeder : IHostedService
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<IdentitySeeder> _logger;

    public IdentitySeeder(IServiceProvider serviceProvider, ILogger<IdentitySeeder> logger)
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        using var scope = _serviceProvider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityServiceDbContext>();
        await db.Database.EnsureCreatedAsync(cancellationToken);

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();

        var roles = new[] { "ROLE_USER", "ROLE_SUPPORT", "ROLE_ADMIN", "ROLE_FINANCE", "ROLE_AUDITOR", "ROLE_SERVICE" };
        foreach (var role in roles)
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                await roleManager.CreateAsync(new IdentityRole<Guid>(role)
                {
                    NormalizedName = role
                });
            }
        }

        var admin = await userManager.FindByEmailAsync("admin@charisma.dev");
        if (admin is null)
        {
            admin = ApplicationUser.Create("admin@charisma.dev", "Admin", "en-US");
            var result = await userManager.CreateAsync(admin, "ChangeMe!123");
            if (result.Succeeded)
            {
                await userManager.AddToRolesAsync(admin, roles);
                _logger.LogInformation("Seeded default admin user");
            }
            else
            {
                _logger.LogError("Failed seeding admin: {errors}", string.Join(",", result.Errors.Select(x => x.Description)));
            }
        }

        if (!await db.OAuthClients.AnyAsync(cancellationToken))
        {
            db.OAuthClients.Add(new OAuthClientModel
            {
                ClientId = "charisma-dev",
                ClientName = "Charisma Dev Portal",
                HashedSecret = BCrypt.Net.BCrypt.HashPassword("charisma-dev-secret"),
                Scopes = "openid profile loyalty.read loyalty.write ledger.read ledger.write",
                RedirectUris = "http://localhost:3000/auth/callback"
            });
            await db.SaveChangesAsync(cancellationToken);
            _logger.LogInformation("Seeded default OAuth client charisma-dev");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}


