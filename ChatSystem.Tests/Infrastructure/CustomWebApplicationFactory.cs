using ChatSystem.BLL.Interfaces;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace ChatSystem.Tests.Infrastructure;

// Runs the real application against the ChatSystem_Tests database, with a fake AI and a fake email sender
public class CustomWebApplicationFactory : WebApplicationFactory<Program>
{
    // Hosts seed the (empty) database when they start: never two at the same time
    private static readonly object StartupLock = new();

    private readonly bool _realRateLimits;

    public FakeEmailService Emails { get; } = new();
    public FakeGeminiHealthClient Gemini { get; } = new();

    public CustomWebApplicationFactory(bool realRateLimits = false)
    {
        _realRateLimits = realRateLimits;
        TestEnvironment.Initialize();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Development: the demo users are seeded
        builder.UseEnvironment("Development");

        builder.ConfigureAppConfiguration((_, config) =>
        {
            var settings = new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = TestEnvironment.ConnectionString,
                ["Jwt:Key"] = TestEnvironment.JwtKey
            };

            // The rate-limit tests use the real limits from appsettings.json; everything else raises them
            if (!_realRateLimits)
            {
                foreach (var policy in new[] { "Auth", "Ai", "Messages" })
                {
                    settings[$"RateLimiting:{policy}:PermitLimit"] = "100000";
                }
            }

            config.AddInMemoryCollection(settings);
        });

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IGeminiHealthClient>();
            services.AddSingleton<IGeminiHealthClient>(Gemini);

            services.RemoveAll<IEmailService>();
            services.RemoveAll<IEmailSender>();
            services.AddSingleton<IEmailService>(Emails);
            services.AddSingleton<IEmailSender>(Emails);

            // A test-only endpoint that throws (it is not part of the application)
            services.AddControllers().AddApplicationPart(typeof(BoomController).Assembly);
        });
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        lock (StartupLock)
        {
            return base.CreateHost(builder);
        }
    }
}
