using ChatSystem.DAL.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace ChatSystem.Tests.Infrastructure;

// Everything that must happen once per test run, before any host starts:
// the test database name, a fresh migrated database, and the settings the app reads at startup.
public static class TestEnvironment
{
    public const string DatabaseName = "ChatSystem_Tests";
    public const string JwtKey = "integration-tests-jwt-signing-key-0123456789-abcdefghij";

    private static readonly object Lock = new();
    private static bool _initialized;

    public static string ConnectionString { get; private set; } = string.Empty;

    public static void Initialize()
    {
        lock (Lock)
        {
            if (_initialized)
            {
                return;
            }

            ConnectionString = BuildTestConnectionString();

            // Safety: the dev database "ChatSystem" must never be touched
            var builder = new SqlConnectionStringBuilder(ConnectionString);
            if (!string.Equals(builder.InitialCatalog, DatabaseName, StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"Refusing to run: the database must be '{DatabaseName}', not '{builder.InitialCatalog}'.");
            }

            // Environment variables win over appsettings.json / appsettings.Development.json / user-secrets
            Environment.SetEnvironmentVariable("ConnectionStrings__DefaultConnection", ConnectionString);
            Environment.SetEnvironmentVariable("Jwt__Key", JwtKey);

            // A fresh, fully migrated database once per run
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseSqlServer(ConnectionString)
                .Options;
            using (var context = new ApplicationDbContext(options, new HttpContextAccessor()))
            {
                if (!string.Equals(context.Database.GetDbConnection().Database, DatabaseName, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("The test DbContext does not point at the test database.");
                }
                context.Database.EnsureDeleted();
                context.Database.Migrate();
            }

            _initialized = true;
        }
    }

    // Same SQL Server as the dev connection string, but the database is ChatSystem_Tests
    private static string BuildTestConnectionString()
    {
        var devSettings = FindUp("ChatSystem.PL", "appsettings.Development.json")
            ?? FindUp("ChatSystem.PL", "appsettings.json")
            ?? throw new FileNotFoundException("Could not find the ChatSystem.PL appsettings files.");

        using var stream = File.OpenRead(devSettings);
        using var document = JsonDocument.Parse(stream);
        var devConnection = document.RootElement
            .GetProperty("ConnectionStrings")
            .GetProperty("DefaultConnection")
            .GetString()!;

        var builder = new SqlConnectionStringBuilder(devConnection) { InitialCatalog = DatabaseName };
        return builder.ConnectionString;
    }

    private static string? FindUp(string folder, string file)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null)
        {
            var candidate = Path.Combine(directory.FullName, folder, file);
            if (File.Exists(candidate))
            {
                return candidate;
            }
            directory = directory.Parent;
        }
        return null;
    }
}
