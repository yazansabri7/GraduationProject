using ChatSystem.BLL.Interfaces;
using ChatSystem.BLL.MapsterConfigurations;
using ChatSystem.BLL.Services;
using ChatSystem.DAL.Data;
using ChatSystem.DAL.Models;
using ChatSystem.DAL.Repository.Classes;
using ChatSystem.DAL.Repository.Interfaces;
using ChatSystem.DAL.Transaction.Class;
using ChatSystem.DAL.Transaction.Interface;
using ChatSystem.DAL.Utils;
using ChatSystem.PL.Hubs;
using Mapster;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using System.Security.Claims;
using Microsoft.OpenApi;

var MyAllowSpecificOrigins = "_myAllowSpecificOrigins";

var builder = WebApplication.CreateBuilder(args);
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? Array.Empty<string>();
builder.Services.AddCors(options =>
{
    options.AddPolicy(name: MyAllowSpecificOrigins,
                      policy =>
                      {
                          policy
            .WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
                      });
});

// Add services to the container.
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "Paste the JWT token (without the Bearer prefix)."
    });
    options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("Bearer", document)] = new List<string>()
    });
});

// 1. Database Context
builder.Services.AddDbContext<ApplicationDbContext>(options =>

    options.UseSqlServer(
        builder.Configuration.GetConnectionString("DefaultConnection")));

// 2. Identity (Called ONCE here)
builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
{
    options.Password.RequireDigit = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireUppercase = true;
    options.Password.RequireNonAlphanumeric = true;
    options.Password.RequiredLength = 8;

    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);

    options.User.RequireUniqueEmail = true;
    options.SignIn.RequireConfirmedEmail = true;

})
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddDefaultTokenProviders();

// 3. Authentication & JWT
builder.Services.AddAuthentication(opt =>
{
    opt.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    opt.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
    .AddJwtBearer(options =>
    {
        options.Events = new JwtBearerEvents
        {
            // Blocked or deleted users are rejected immediately (REST and SignalR); the status is cached for 30 seconds
            OnTokenValidated = async context =>
            {
                var userId = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
                if (string.IsNullOrEmpty(userId))
                {
                    return;
                }

                // A transient or database error must not reject the request: it is logged, nothing is cached,
                // and only a user who is really blocked or deleted fails
                bool isOut;
                try
                {
                    var cache = context.HttpContext.RequestServices.GetRequiredService<IMemoryCache>();
                    if (!cache.TryGetValue(UserStatusCache.Key(userId), out isOut))
                    {
                        var db = context.HttpContext.RequestServices.GetRequiredService<ApplicationDbContext>();
                        isOut = await db.Users
                            .AsNoTracking()
                            .Where(u => u.Id == userId)
                            .Select(u => u.IsBlocked || u.IsDeleted)
                            .FirstOrDefaultAsync(context.HttpContext.RequestAborted);
                        cache.Set(UserStatusCache.Key(userId), isOut, UserStatusCache.Duration);
                    }
                }
                catch (Exception ex)
                {
                    context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>()
                        .CreateLogger("JwtUserStatus")
                        .LogWarning(ex, "User status check failed for user {UserId}; the request continues", userId);
                    return;
                }

                if (isOut)
                {
                    context.Fail("The account is blocked or deleted.");
                }
            },
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];

                var path = context.HttpContext.Request.Path;

                if (!string.IsNullOrEmpty(accessToken) &&
                    path.StartsWithSegments("/hubs"))
                {
                    context.Token = accessToken;
                }

                return Task.CompletedTask;
            }
        };
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"],
            ValidAudience = builder.Configuration["Jwt:Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(System.Text.Encoding.UTF8.GetBytes(builder.Configuration["Jwt:Key"]!))
        };
    });

// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

// 4. DI / Repositories & Services
builder.Services.AddScoped<ISeedData, RoleSeedData>();
builder.Services.Configure<FileUploadOptions>(builder.Configuration.GetSection(FileUploadOptions.SectionName));
builder.Services.AddScoped<IFileService, FileService>();
builder.Services.AddScoped<ISeedData, UserSeedData>();
builder.Services.AddScoped<IJwtService, JwtService>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IRepository<ApplicationUser>, Repository<ApplicationUser>>();
builder.Services.AddScoped<IUserRepository, UserRepository>();
builder.Services.AddScoped<IDoctorRepository, DoctorRepository>();
builder.Services.AddScoped<IPatientRepository, PatientRepository>();
builder.Services.AddScoped<IUnitOfWork, UnitOfWork>();
builder.Services.AddTransient<IEmailService, EmailSender>();
builder.Services.AddTransient<IEmailSender>(sp => sp.GetRequiredService<IEmailService>());
builder.Services.AddScoped<IChatServices, ChatServices>();
builder.Services.AddScoped<IChatRepository, ChatRepository>();
builder.Services.AddScoped<IDoctorPatientRepository, DoctorPatientRepository>();
builder.Services.AddScoped<IDoctorPatientServices, DoctorPatientServices>();
builder.Services.AddScoped<IPatientServices, PatientServices>();
builder.Services.AddScoped<IDoctorServices, DoctorServices>();
builder.Services.AddScoped<IMessageRepository, MessageRepository>();
builder.Services.AddScoped<IMessageServices, MessageServices>();
builder.Services.AddScoped<IReadingRepository, ReadingRepository>();
builder.Services.AddScoped<IReadingService, ReadingService>();
builder.Services.AddScoped<IMedicationRepository, MedicationRepository>();
builder.Services.AddScoped<IMedicationService, MedicationService>();
builder.Services.AddScoped< INotificationService,NotificationService>();
builder.Services.AddScoped<INotificationRepository, NotificationRepository>();
builder.Services.AddScoped<INotificationSender,SignalRNotificationSender>();
builder.Services.AddSignalR();
builder.Services.AddSingleton<UserConnectionTracker>();
builder.Services.AddScoped<IForceLogoutSender, SignalRForceLogoutSender>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ChatMessageSender>();
builder.Services.AddMemoryCache();
builder.Services.AddScoped<IAdminRepository, AdminRepository>();
builder.Services.AddScoped<IAdminService, AdminService>();
builder.Services.AddScoped<IAuditService, AuditService>();

// AI health analysis (Gemini). ApiKey comes from user-secrets / env var Gemini__ApiKey
builder.Services.Configure<GeminiOptions>(builder.Configuration.GetSection(GeminiOptions.SectionName));
// Timeouts are controlled by the CancellationTokens inside GeminiHealthClient (per-attempt + total budget)
builder.Services.AddHttpClient<IGeminiHealthClient, GeminiHealthClient>(client =>
{
    client.Timeout = Timeout.InfiniteTimeSpan;
});
builder.Services.AddScoped<IAlertRepository, AlertRepository>();
builder.Services.AddScoped<IHealthAnalysisService, HealthAnalysisService>();


//Add Mapster Configurations
MapsterConfig.MapsterConfigRegister();


var app = builder.Build();

if (allowedOrigins.Length == 0)
{
    app.Logger.LogWarning("CORS configuration warning: Cors:AllowedOrigins is empty. Browser clients will be blocked.");
}

// Log a configuration error at startup if no Gemini model is configured
if (app.Services.GetRequiredService<IOptions<GeminiOptions>>().Value.GetModels().Count == 0)
{
    app.Logger.LogError("Gemini configuration error: no models configured. Set Gemini:Models (or the legacy Gemini:Model). AI health analysis will fail until this is fixed.");
}

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
    app.MapOpenApi();
}

app.UseHttpsRedirection();
app.UseCors(MyAllowSpecificOrigins);

app.UseStaticFiles();
// Authentication must come BEFORE Authorization
app.UseAuthentication();
app.UseAuthorization();

// Seed Data
using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    var seeders = services.GetServices<ISeedData>();
    foreach (var seeder in seeders)
    {
        await seeder.DataSeed();
    }
}

app.MapControllers();
app.MapHub<ChatHub>("/hubs/chat");
app.MapHub<NotificationHub>("/hubs/notifications");

app.Run();