using FluentValidation;
using MedGraph.Infrastructure.Persistence;
using MedGraph.Infrastructure.Security;
using MedGraph.Infrastructure.Seeding;
using MedGraph.Modules.Administration.Application;
using MedGraph.Modules.Administration.Contracts;
using MedGraph.Modules.Identity.Application;
using MedGraph.Modules.Identity.Contracts;
using MedGraph.Modules.Identity.Domain;
using MedGraph.Shared;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MedGraph.Infrastructure;

public static partial class DependencyInjection
{
    public static IServiceCollection AddMedGraph(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<TimestampInterceptor>();
        services.AddDbContext<MedGraphDbContext>((provider, options) => options
            .UseNpgsql(configuration.GetConnectionString("Database")
                    ?? throw new InvalidOperationException("ConnectionStrings:Database is not configured."),
                // Loading a concept with its aliases and specialties must not multiply the rows.
                npgsql => npgsql.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery))
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(provider.GetRequiredService<TimestampInterceptor>()));

        services.AddScoped<ITransactionRunner>(p => p.GetRequiredService<MedGraphDbContext>());

        services.AddIdentityCore<User>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.Password.RequiredLength = 10;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireNonAlphanumeric = false;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddRoles<Role>()
            .AddEntityFrameworkStores<MedGraphDbContext>();

        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.Section))
            .Validate(o => o.HasUsableKey(),
                $"Jwt:SigningKey must be at least {JwtOptions.MinimumKeyBytes} bytes and not a placeholder.")
            .ValidateOnStart();
        services.AddSingleton<ITokenService, TokenService>();
        services.AddScoped<DatabaseInitializer>();

        // Administration
        services.AddScoped<IAdministrationDbContext>(p => p.GetRequiredService<MedGraphDbContext>());
        services.AddScoped<IAuditWriter, AuditWriter>();

        // Identity
        services.AddScoped<IIdentityDbContext>(p => p.GetRequiredService<MedGraphDbContext>());
        services.AddScoped<AuthService>();
        services.AddScoped<UserService>();
        services.AddScoped<IUserDirectory>(p => p.GetRequiredService<UserService>());

        AddContentModules(services);

        services.AddValidatorsFromAssemblyContaining<RegisterRequestValidator>();
        return services;
    }

    static partial void AddContentModules(IServiceCollection services);
}
