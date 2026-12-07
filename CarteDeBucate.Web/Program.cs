using Amazon;
using Amazon.S3;
using CarteDeBucate.Web.Services.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using CarteDeBucate.Web.BackgroundServices;
using CarteDeBucate.Web.Services;
using CarteDeBucate.Web.Services.Photos;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Localization;
using Microsoft.Extensions.Caching.Distributed;

bool bootstrapAccountIdentity = args.Contains("--bootstrap-account-identity", StringComparer.Ordinal);
var builder = WebApplication.CreateBuilder(
    args.Where(arg => arg != "--bootstrap-account-identity").ToArray());

string? configuredDatabasePath = builder.Configuration["DatabasePath"];

if (string.IsNullOrWhiteSpace(configuredDatabasePath))
{
    throw new InvalidOperationException("DatabasePath is not configured.");
}

string databasePath = Path.IsPathFullyQualified(configuredDatabasePath)
    ? Path.GetFullPath(configuredDatabasePath)
    : Path.GetFullPath(configuredDatabasePath, builder.Environment.ContentRootPath);

if (bootstrapAccountIdentity)
{
    AppServiceFactory.EnsureDatabaseIsUpToDate(databasePath);
    Guid lineageUuid = new DatabaseMigrator(databasePath).BootstrapLineage();
    Console.WriteLine($"Database lineage UUID: {lineageUuid:D}");
    return;
}

ForwardedHeadersOptions? renderForwardedHeadersOptions =
    RenderForwardedHeadersConfiguration.CreateOptions(
        Environment.GetEnvironmentVariable("RENDER"));

ApplicationOptions applicationOptions =
    builder.Configuration.GetSection("Application").Get<ApplicationOptions>() ?? new();
ResendOptions resendOptions =
    builder.Configuration.GetSection("Resend").Get<ResendOptions>() ?? new();

EmailConfigurationValidator.Validate(
    applicationOptions,
    resendOptions,
    builder.Environment.IsProduction());

string databaseDirectoryPath = Path.GetDirectoryName(databasePath)
    ?? throw new InvalidOperationException("DatabasePath must have a parent directory.");

string? configuredRecipePhotosPath = builder.Configuration["RecipePhotosPath"];

if (string.IsNullOrWhiteSpace(configuredRecipePhotosPath))
{
    throw new InvalidOperationException("RecipePhotosPath is not configured.");
}

string recipePhotosPath = Path.IsPathFullyQualified(configuredRecipePhotosPath)
    ? Path.GetFullPath(configuredRecipePhotosPath)
    : Path.GetFullPath(configuredRecipePhotosPath, databaseDirectoryPath);

builder.Services.AddLocalization(options => options.ResourcesPath = "Resources");
builder.Services.AddControllersWithViews().AddViewLocalization();
builder.Services.AddAuthenticationEndpointRateLimiting();

string[] allowedOrigins =
    builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];

builder.Services.AddCors(options =>
{
    options.AddPolicy("ChromeExtension", policy =>
    {
        policy
            .WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});

string jwtKey = builder.Configuration["Jwt:Key"]
    ?? throw new InvalidOperationException("Jwt:Key is not configured.");

string jwtIssuer = builder.Configuration["Jwt:Issuer"]
    ?? throw new InvalidOperationException("Jwt:Issuer is not configured.");

string jwtAudience = builder.Configuration["Jwt:Audience"]
    ?? throw new InvalidOperationException("Jwt:Audience is not configured.");

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "CarteDeBucate.Auth.v2";
        options.LoginPath = "/Account/Login";
        options.LogoutPath = "/Account/Logout";
        options.AccessDeniedPath = "/Account/AccessDenied";
        options.EventsType = typeof(SecurityVersionCookieAuthenticationEvents);
    })
    .AddJwtBearer(
        JwtBearerDefaults.AuthenticationScheme,
        options =>
        {
            options.MapInboundClaims = false;
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = jwtIssuer,

                ValidateAudience = true,
                ValidAudience = jwtAudience,

                ValidateLifetime = true,

                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey))
            };
            options.EventsType = typeof(SecurityVersionJwtBearerEvents);
        });
builder.Services.AddScoped<IJwtTokenService, JwtTokenService>();
builder.Services.AddSingleton<TimeProvider>(TimeProvider.System);
builder.Services.AddSingleton(applicationOptions);
builder.Services.AddSingleton(resendOptions);
builder.Services.AddSingleton<PasswordHasher>();
builder.Services.AddSingleton<IEmailTemplateRenderer, EmailTemplateRenderer>();
builder.Services.AddSingleton<IAccountLinkBuilder, AccountLinkBuilder>();
builder.Services.AddScoped<IAccountRegistrationService, AccountRegistrationService>();
builder.Services.AddScoped<IAccountPasswordResetService, AccountPasswordResetService>();
builder.Services.AddScoped<IAccountEmailService, AccountEmailService>();
builder.Services.AddScoped<IAccountPasswordService, AccountPasswordService>();

IConfigurationSection deletionRegister = builder.Configuration.GetSection("AccountDeletionRegister");
if (deletionRegister.Exists())
{
    string bucket = RequiredRegisterSetting("Bucket");
    string region = RequiredRegisterSetting("Region");
    string environmentId = RequiredRegisterSetting("EnvironmentId");

    builder.Services.AddSingleton<IAmazonS3>(_ => new AmazonS3Client(new AmazonS3Config
    {
        RegionEndpoint = RegionEndpoint.GetBySystemName(region),
        // A retry can obscure whether the first conditional write reached S3.
        MaxErrorRetry = 0
    }));
    builder.Services.AddScoped<IAccountDeletionRegister>(services => new S3AccountDeletionRegister(
        services.GetRequiredService<IAmazonS3>(), bucket, environmentId,
        new DatabaseMigrator(databasePath).ReadLineageUuid()));

    string RequiredRegisterSetting(string key) =>
        deletionRegister[key] is { } value && !string.IsNullOrWhiteSpace(value)
            ? value
            : throw new InvalidOperationException($"AccountDeletionRegister:{key} is not configured.");
}


if (resendOptions.Enabled)
{
    builder.Services.AddResendEmailDelivery(resendOptions);
}
else if (builder.Environment.IsDevelopment())
{
    builder.Services.AddSingleton<IEmailSender>(serviceProvider =>
        new InMemoryEmailSender(
            serviceProvider.GetRequiredService<ILogger<InMemoryEmailSender>>()));
}
else
{
    builder.Services.AddSingleton<IEmailSender>(_ => new InMemoryEmailSender());
}

RecipePhotoOptions recipePhotoOptions = new();
builder.Services.AddSingleton(recipePhotoOptions);
builder.Services.AddSingleton<IExtensionAuthenticationCodeService, ExtensionAuthenticationCodeService>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUserContext, HttpCurrentUserContext>();
builder.Services.AddScoped<IRecipeRepository>(serviceProvider =>
    AppServiceFactory.CreateDatabaseRecipeRepository(
        databasePath,
        serviceProvider.GetRequiredService<ILogger<DatabaseRecipeRepository>>()));
builder.Services.AddScoped<IUserRepository>(_ =>
    AppServiceFactory.CreateDatabaseUserRepository(databasePath));
builder.Services.AddScoped<IAuthenticatedSessionValidator, AuthenticatedSessionValidator>();
builder.Services.AddScoped<SecurityVersionCookieAuthenticationEvents>();
builder.Services.AddScoped<SecurityVersionJwtBearerEvents>();
builder.Services.AddScoped<IGlobalSessionInvalidationService, GlobalSessionInvalidationService>();
builder.Services.AddScoped<IAccountRepository>(_ =>
    AppServiceFactory.CreateDatabaseAccountRepository(databasePath));

builder.Services.AddScoped<IRecipePhotoService>(serviceProvider =>
{
    IRecipeRepository recipeRepository =
        serviceProvider.GetRequiredService<IRecipeRepository>();

    ICurrentUserContext currentUserContext =
        serviceProvider.GetRequiredService<ICurrentUserContext>();

    ILoggerFactory loggerFactory =
        serviceProvider.GetRequiredService<ILoggerFactory>();
    TimeProvider timeProvider =
        serviceProvider.GetRequiredService<TimeProvider>();

    return AppServiceFactory.CreateDatabaseRecipePhotoService(
        databasePath,
        recipePhotosPath,
        recipeRepository,
        currentUserContext,
        recipePhotoOptions,
        timeProvider,
        loggerFactory);
});

string? redisConnectionString =
    builder.Configuration.GetConnectionString("Redis");
bool isRedisCacheEnabled = !string.IsNullOrWhiteSpace(redisConnectionString);

if (isRedisCacheEnabled)
{
    builder.Services.AddStackExchangeRedisCache(options =>
    {
        options.Configuration = redisConnectionString;
        options.InstanceName = "CarteDeBucate:";
    });
    string cacheEnvironment = builder.Environment.EnvironmentName;
    Guid cacheBootNamespace = Guid.NewGuid();
    builder.Services.AddScoped<IRecipeCacheService>(serviceProvider =>
        new RedisRecipeCacheService(
            serviceProvider.GetRequiredService<IDistributedCache>(),
            cacheEnvironment,
            cacheBootNamespace));
}

builder.Services.AddScoped<IRecipeLibraryService>(serviceProvider =>
{
    IRecipeRepository recipeRepository =
        serviceProvider.GetRequiredService<IRecipeRepository>();
    IRecipeCacheService? recipeCacheService =
        serviceProvider.GetService<IRecipeCacheService>();
    ICurrentUserContext currentUserContext =
        serviceProvider.GetRequiredService<ICurrentUserContext>();
    ILogger<RecipeLibraryService> logger =
        serviceProvider.GetRequiredService<ILogger<RecipeLibraryService>>();
    IRecipePhotoService recipePhotoService =
        serviceProvider.GetRequiredService<IRecipePhotoService>();

    return AppServiceFactory.CreateRecipeLibraryService(
        recipeRepository,
        recipeCacheService,
        currentUserContext,
        recipePhotoService,
        logger);
});

string[] allowedDevelopmentRecipeImportOrigins =
    builder.Environment.IsDevelopment()
        ? builder.Configuration
            .GetSection("RecipeImport:AllowedDevelopmentOrigins")
            .Get<string[]>() ?? []
        : [];

builder.Services.AddSingleton<IHostAddressResolver, DnsHostAddressResolver>();
builder.Services.AddSingleton<RecipeImportDestinationPolicy>(serviceProvider =>
    new RecipeImportDestinationPolicy(
        serviceProvider.GetRequiredService<IHostAddressResolver>(),
        allowedDevelopmentRecipeImportOrigins));
builder.Services
    .AddHttpClient<IRecipeImporter, RecipeImporter>(
        RecipeImporterHttpClientConfiguration.Configure)
    .ConfigurePrimaryHttpMessageHandler(serviceProvider =>
        new RecipeImportHttpMessageHandler(
            serviceProvider.GetRequiredService<RecipeImportDestinationPolicy>()));
builder.Services
    .AddHttpClient<IRecipePhotoUrlImporter, RecipePhotoUrlImporter>(
        RecipeImporterHttpClientConfiguration.Configure)
    .ConfigurePrimaryHttpMessageHandler(serviceProvider =>
        new RecipeImportHttpMessageHandler(
            serviceProvider.GetRequiredService<RecipeImportDestinationPolicy>()));
builder.Services.AddScoped<IRecipeImporterService, RecipeImporterService>();
builder.Services.AddScoped<IRecipeBackupService>(serviceProvider =>
{
    IRecipeRepository recipeRepository =
        serviceProvider.GetRequiredService<IRecipeRepository>();
    ICurrentUserContext currentUserContext =
        serviceProvider.GetRequiredService<ICurrentUserContext>();

    return AppServiceFactory.CreateRecipeBackupService(
        recipeRepository,
        currentUserContext);
});
builder.Services.AddScoped<IAuthenticationService>(serviceProvider =>
{
    IUserRepository userRepository =
        serviceProvider.GetRequiredService<IUserRepository>();
    ICurrentUserContext currentUserContext =
        serviceProvider.GetRequiredService<ICurrentUserContext>();
    PasswordHasher passwordHasher =
        serviceProvider.GetRequiredService<PasswordHasher>();

    return AppServiceFactory.CreateAuthenticationService(
        userRepository,
        currentUserContext,
        passwordHasher);
});

builder.Services.AddSingleton<IDatabaseBackupService>(serviceProvider =>
    new DatabaseBackupService(
        serviceProvider.GetRequiredService<ILogger<DatabaseBackupService>>(),
        databasePath,
        serviceProvider.GetRequiredService<IWebHostEnvironment>()));
builder.Services.AddHostedService<DatabaseBackupWorker>();

var app = builder.Build();

RequestLocalizationOptions localizationOptions =
    ApplicationLocalization.CreateOptions();

app.Logger.LogInformation(
    "Application starting in {EnvironmentName} environment",
    app.Environment.EnvironmentName);
app.Logger.LogInformation(
    "Redis recipe cache is {RedisCacheStatus}",
    isRedisCacheEnabled ? "enabled" : "disabled");

try
{
    app.Logger.LogInformation("Database initialization and migrations started");

    AppServiceFactory.EnsureDatabaseIsUpToDate(databasePath);

    app.Logger.LogInformation("Database initialization and migrations completed successfully");
}
catch (Exception exception)
{
    app.Logger.LogCritical(
        exception,
        "Application startup failed while initializing or migrating the database");

    throw;
}

if (renderForwardedHeadersOptions is not null)
{
    app.UseForwardedHeaders(renderForwardedHeadersOptions);
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler(new ExceptionHandlerOptions
    {
        ExceptionHandlingPath = "/Home/Error",
        SuppressDiagnosticsCallback = _ => true
    });
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();

app.UseCors("ChromeExtension");

app.UseAuthentication();
app.UseRequestLocalization(localizationOptions);
app.UseRateLimiter();
app.UseAuthorization();

app.MapStaticAssets();

app.MapControllers();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();


app.Run();

public partial class Program
{
}
