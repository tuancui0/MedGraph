using System.Text.Json.Serialization;
using MedGraph.API.Common;
using MedGraph.Infrastructure;
using MedGraph.Infrastructure.Persistence;
using MedGraph.Infrastructure.Seeding;
using MedGraph.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.OpenApi;
using Serilog;
using Serilog.Formatting.Compact;

// Used by the container health check; the runtime image has no command-line HTTP client.
if (args.Contains("--healthcheck")) return await HealthProbe.RunAsync();

var builder = WebApplication.CreateBuilder(args);
var configuration = builder.Configuration;

builder.Services.AddSerilog(logger => logger
    .ReadFrom.Configuration(configuration)
    .Enrich.FromLogContext()
    .WriteTo.Console(new CompactJsonFormatter()));

builder.Services.AddMedGraph(configuration);
builder.Services.AddMedGraphSecurity(configuration);
builder.Services.AddMedGraphProblemDetails();
// Nothing is protected with data-protection keys (tokens are signed with Jwt:SigningKey), so none are stored.
builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();

builder.Services
    .AddControllers(options => options.Filters.Add<ValidationFilter>())
    // Binding errors (bad query values, malformed JSON) use the same shape as validator errors.
    .ConfigureApiBehaviorOptions(options => options.InvalidModelStateResponseFactory = context =>
        throw new AppException(ErrorKind.Validation, "validation_failed", "One or more fields are invalid.",
            context.ModelState.Where(e => e.Value!.Errors.Count > 0).ToDictionary(
                e => string.Join('.', e.Key.Split('.').Select(System.Text.Json.JsonNamingPolicy.CamelCase.ConvertName)),
                e => e.Value!.Errors.Select(x => x.ErrorMessage is { Length: > 0 } m ? m : "The value is not valid.").ToArray())))
    .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(
        new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false)));

builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy
    .WithOrigins(configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [])
    .AllowAnyHeader()
    .AllowAnyMethod()
    .AllowCredentials()
    .WithExposedHeaders("ETag", "Location", "Retry-After")));

builder.Services.AddHealthChecks().AddDbContextCheck<MedGraphDbContext>("database", tags: ["ready"]);

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "MedGraph API",
        Version = "v1",
        Description = "Educational medical knowledge platform. Not for diagnosis or treatment.",
    });
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "Paste the accessToken returned by register or login.",
    });
    options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("Bearer", document)] = [],
    });
    options.IncludeXmlComments(Path.Combine(AppContext.BaseDirectory, "MedGraph.API.xml"));
    options.SupportNonNullableReferenceTypes();
    // Lets an optional object say it may be null.
    options.UseAllOfToExtendReferenceSchemas();
    options.DescribeAllParametersInCamelCase();
    options.SchemaFilter<RequireAllPropertiesFilter>();
});

var app = builder.Build();

// One-shot mode used by the migrate container and local setup.
if (args.Contains("--migrate"))
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<DatabaseInitializer>().RunAsync(CancellationToken.None);
    return 0;
}

// Enabled only when a reverse proxy sits in front; otherwise callers could claim any address.
if (configuration.GetValue<bool>("ForwardedHeaders:Enabled"))
{
    var forwarded = new ForwardedHeadersOptions
    {
        ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
        ForwardLimit = 1,
    };
    forwarded.KnownIPNetworks.Clear();
    forwarded.KnownProxies.Clear();
    // Production names the proxy's network. Without it any caller is trusted, which is acceptable only when the
    // API cannot be reached except through the proxy or from this machine.
    if (configuration["ForwardedHeaders:KnownNetwork"] is { Length: > 0 } network)
    {
        forwarded.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
    }
    app.UseForwardedHeaders(forwarded);
}

// Outermost, so that an expected refusal is logged by its status instead of as an unhandled error.
app.UseSerilogRequestLogging();
app.UseExceptionHandler();
app.UseStatusCodePages();

app.Use(async (context, next) =>
{
    context.Response.Headers.XContentTypeOptions = "nosniff";
    if (context.Request.Path.StartsWithSegments("/api")) context.Response.Headers.CacheControl = "no-store";
    await next();
});

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseRouting();
app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false })
    .WithMetadata(new AllowAnonymousAttribute());
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = c => c.Tags.Contains("ready") })
    .WithMetadata(new AllowAnonymousAttribute());

await app.RunAsync();
return 0;

/// <summary>Exposed so integration tests can host the application.</summary>
public partial class Program;
