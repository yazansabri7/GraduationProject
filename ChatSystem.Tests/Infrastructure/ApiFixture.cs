using ChatSystem.DAL.Data;
using ChatSystem.DAL.Models;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace ChatSystem.Tests.Infrastructure;

[CollectionDefinition(Name)]
public class ApiCollection : ICollectionFixture<ApiFixture>
{
    public const string Name = "Api";
}

public class TestUser
{
    public string Email { get; set; } = string.Empty;
    public string Password { get; set; } = ApiFixture.Password;
    public string FullName { get; set; } = string.Empty;
    public string UserId { get; set; } = string.Empty;
    public string Token { get; set; } = string.Empty;
    public string RefreshToken { get; set; } = string.Empty;
    public int PatientId { get; set; }
    public int DoctorId { get; set; }
    public HttpClient Client { get; set; } = null!;
}

// One real application (fake AI + fake email) shared by all the functional tests, and the helpers they use
public class ApiFixture : IAsyncLifetime
{
    public const string Password = "Test@12345";
    public const string AdminEmail = "Admin@Gmail.com";
    public const string AdminPassword = "Admin@123";

    public CustomWebApplicationFactory Factory { get; }

    public ApiFixture() : this(new CustomWebApplicationFactory())
    {
    }

    protected ApiFixture(CustomWebApplicationFactory factory)
    {
        Factory = factory;
    }

    // Only the shared fixture removes the test certificates (other test classes may run at the same time)
    protected virtual bool CleanUpCertificates => true;

    public FakeEmailService Emails => Factory.Emails;
    public FakeGeminiHealthClient Gemini => Factory.Gemini;

    private HttpClient? _admin;
    public string AdminUserId { get; private set; } = string.Empty;

    // The sample files
    public static readonly byte[] SmallPdf = Encoding.ASCII.GetBytes("%PDF-1.1\n1 0 obj<<>>endobj\ntrailer<<>>\n%%EOF\n");
    public static readonly byte[] SmallPng = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    public Task InitializeAsync()
    {
        _ = Factory.Server; // starts the host (migrated database, seeded demo users)
        return Task.CompletedTask;
    }

    // The test files are written into the content root: remove the certificates of the test database
    public Task DisposeAsync()
    {
        try
        {
            if (!CleanUpCertificates)
            {
                return Task.CompletedTask;
            }

            var folder = Path.Combine(
                Factory.Services.GetRequiredService<Microsoft.Extensions.Hosting.IHostEnvironment>().ContentRootPath,
                "App_Data", "Certificates");
            foreach (var name in Query(db => db.Doctors.Select(d => d.Certificate).ToList()))
            {
                var path = Path.Combine(folder, Path.GetFileName(name ?? string.Empty));
                if (!string.IsNullOrEmpty(name) && File.Exists(path))
                {
                    File.Delete(path);
                }
            }
        }
        catch
        {
            // cleanup is best effort
        }
        finally
        {
            Factory.Dispose();
        }
        return Task.CompletedTask;
    }

    // ---------------------------------------------------------------- clients and database

    public HttpClient CreateClient(string? token = null)
    {
        var client = Factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        if (token != null)
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }
        return client;
    }

    public T Query<T>(Func<ApplicationDbContext, T> query)
    {
        using var scope = Factory.Services.CreateScope();
        return query(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());
    }

    // Runs the action and saves the changes
    public void Modify(Action<ApplicationDbContext> action)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        action(db);
        db.SaveChanges();
    }

    public async Task<HttpClient> AdminAsync()
    {
        if (_admin == null)
        {
            var (token, _) = await LoginAsync(AdminEmail, AdminPassword);
            _admin = CreateClient(token);
            AdminUserId = Query(db => db.Users.Single(u => u.Email == AdminEmail).Id);
        }
        return _admin;
    }

    // ---------------------------------------------------------------- users

    public static string UniqueEmail(string prefix) => $"{prefix}.{Guid.NewGuid():N}@test.local";

    public static string UniqueUserName() => "u" + Guid.NewGuid().ToString("N")[..14];

    public Task<HttpResponseMessage> LoginRawAsync(string email, string password)
    {
        return CreateClient().PostAsJsonAsync("/api/Account/Login", new { email, password });
    }

    public async Task<(string Token, string RefreshToken)> LoginAsync(string email, string password)
    {
        var response = await LoginRawAsync(email, password);
        var json = await response.ReadJsonAsync();
        Assert.True(response.IsSuccessStatusCode, $"Login failed for {email}: {json}");
        return (json.GetProperty("token").GetString()!, json.GetProperty("refreshToken").GetString()!);
    }

    public void ConfirmEmail(string email)
    {
        Modify(db => db.Users.Single(u => u.Email == email).EmailConfirmed = true);
    }

    public Task<HttpResponseMessage> RegisterPatientRawAsync(string email, string fullName, int age = 30, string dateOfBirth = "1995-01-01")
    {
        return CreateClient().PostAsJsonAsync("/api/Account/RegisterPatient", new
        {
            FullName = fullName,
            UserName = UniqueUserName(),
            Email = email,
            Password,
            ConfirmPassword = Password,
            Gender = 1,
            Age = age,
            Height = 170,
            Weight = 70,
            DateOfBirth = dateOfBirth,
            City = "Amman"
        });
    }

    public async Task<TestUser> CreatePatientAsync(string? fullName = null, int age = 30, string dateOfBirth = "1995-01-01", bool confirm = true, bool login = true)
    {
        var user = new TestUser { Email = UniqueEmail("patient"), FullName = fullName ?? "Test Patient " + Guid.NewGuid().ToString("N")[..6] };
        var response = await RegisterPatientRawAsync(user.Email, user.FullName, age, dateOfBirth);
        Assert.True(response.IsSuccessStatusCode, $"Patient registration failed: {await response.ReadJsonAsync()}");
        FillIds(user);
        if (confirm) ConfirmEmail(user.Email);
        if (login) await SignInAsync(user);
        return user;
    }

    public MultipartFormDataContent DoctorForm(string email, string fullName, byte[]? certificate, string certificateName = "certificate.pdf", string specialization = "Cardiology")
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent(UniqueUserName()), "UserName" },
            { new StringContent(fullName), "FullName" },
            { new StringContent(email), "Email" },
            { new StringContent(Password), "Password" },
            { new StringContent(Password), "ConfirmPassword" },
            { new StringContent(specialization), "Specialization" }
        };
        if (certificate != null)
        {
            var file = new ByteArrayContent(certificate);
            file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            form.Add(file, "CertificateFile", certificateName);
        }
        return form;
    }

    public async Task<TestUser> CreateDoctorAsync(bool approve = true, bool confirm = true, bool login = true, string? fullName = null)
    {
        var user = new TestUser { Email = UniqueEmail("doctor"), FullName = fullName ?? "Dr Test " + Guid.NewGuid().ToString("N")[..6] };
        var response = await CreateClient().PostAsync("/api/Account/RegisterDoctor", DoctorForm(user.Email, user.FullName, SmallPdf));
        Assert.True(response.IsSuccessStatusCode, $"Doctor registration failed: {await response.ReadJsonAsync()}");
        FillIds(user);
        if (confirm) ConfirmEmail(user.Email);
        if (approve) await ApproveDoctorAsync(user.DoctorId);
        if (login) await SignInAsync(user);
        return user;
    }

    public async Task ApproveDoctorAsync(int doctorId)
    {
        var admin = await AdminAsync();
        var response = await admin.PostAsync($"/api/Admin/Admin/doctors/{doctorId}/approve", null);
        Assert.True(response.IsSuccessStatusCode, $"Approve failed: {await response.ReadJsonAsync()}");
    }

    public async Task SignInAsync(TestUser user)
    {
        (user.Token, user.RefreshToken) = await LoginAsync(user.Email, user.Password);
        user.Client = CreateClient(user.Token);
    }

    private void FillIds(TestUser user)
    {
        Modify(db =>
        {
            var account = db.Users.Single(u => u.Email == user.Email);
            user.UserId = account.Id;
            user.PatientId = db.Patients.Where(p => p.UserId == account.Id).Select(p => p.Id).FirstOrDefault();
            user.DoctorId = db.Doctors.Where(d => d.UserId == account.Id).Select(d => d.Id).FirstOrDefault();
        });
    }

    public async Task LinkAsync(TestUser patient, TestUser doctor)
    {
        var response = await patient.Client.PostAsync($"/api/Patient/DoctorPatient/{doctor.DoctorId}", null);
        var json = await response.ReadJsonAsync();
        Assert.True(json.GetProperty("success").GetBoolean(), $"Link failed: {json}");
    }

    public int ChatIdOf(TestUser patient, TestUser doctor) =>
        Query(db => db.Chats.Single(c => c.PatientId == patient.PatientId && c.DoctorId == doctor.DoctorId).Id);

    // ---------------------------------------------------------------- notifications

    public async Task<List<JsonElement>> NotificationsAsync(HttpClient client)
    {
        var json = await (await client.GetAsync("/api/notifications?pageSize=50")).ReadJsonAsync();
        return json.GetProperty("data").GetProperty("items").EnumerateArray().ToList();
    }

    public async Task<List<JsonElement>> NotificationsOfTypeAsync(HttpClient client, NotificationType type) =>
        (await NotificationsAsync(client)).Where(n => n.GetProperty("type").GetInt32() == (int)type).ToList();

    // ---------------------------------------------------------------- SignalR

    public async Task<HubProbe> ConnectHubAsync(string path, string? token)
    {
        var url = new Uri(Factory.Server.BaseAddress, token == null ? path : $"{path}?access_token={Uri.EscapeDataString(token)}");
        var connection = new HubConnectionBuilder()
            .WithUrl(url, options =>
            {
                options.HttpMessageHandlerFactory = _ => Factory.Server.CreateHandler();
                options.Transports = HttpTransportType.LongPolling;
            })
            .Build();
        var probe = new HubProbe(connection);
        await connection.StartAsync();
        return probe;
    }

    public static async Task<bool> WaitUntilAsync(Func<bool> condition, int timeoutMs = 8000)
    {
        var until = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < until)
        {
            if (condition()) return true;
            await Task.Delay(50);
        }
        return condition();
    }
}

// Records the events a hub connection receives
public class HubProbe : IAsyncDisposable
{
    private static readonly string[] EventNames =
        { "ReceiveMessage", "UpdateUnreadCount", "ChatUpdated", "ReceiveNotification", "ForceLogout", "MessagesRead" };

    private readonly ConcurrentQueue<(string Name, JsonElement Payload)> _events = new();
    private int _closed;

    public HubConnection Connection { get; }
    public bool IsClosed => Volatile.Read(ref _closed) == 1;

    public HubProbe(HubConnection connection)
    {
        Connection = connection;
        foreach (var name in EventNames)
        {
            var captured = name;
            connection.On<JsonElement>(captured, payload => _events.Enqueue((captured, payload.Clone())));
        }
        connection.Closed += _ =>
        {
            Interlocked.Exchange(ref _closed, 1);
            return Task.CompletedTask;
        };
    }

    public List<JsonElement> Events(string name) => _events.Where(e => e.Name == name).Select(e => e.Payload).ToList();

    public async Task<JsonElement?> WaitForAsync(string name, Func<JsonElement, bool>? predicate = null, int timeoutMs = 8000)
    {
        JsonElement? found = null;
        await ApiFixture.WaitUntilAsync(() =>
        {
            foreach (var payload in Events(name))
            {
                if (predicate == null || predicate(payload))
                {
                    found = payload;
                    return true;
                }
            }
            return false;
        }, timeoutMs);
        return found;
    }

    public async ValueTask DisposeAsync()
    {
        try { await Connection.DisposeAsync(); } catch { }
    }
}

public static class HttpExtensions
{
    public static async Task<JsonElement> ReadJsonAsync(this HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        if (string.IsNullOrWhiteSpace(text))
        {
            return default;
        }
        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }

    public static string Message(this JsonElement json) => json.GetProperty("message").GetString() ?? string.Empty;

    public static bool Success(this JsonElement json) => json.GetProperty("success").GetBoolean();

    // DELETE with a JSON body (the admin delete endpoint)
    public static Task<HttpResponseMessage> DeleteWithBodyAsync(this HttpClient client, string url, object body) =>
        client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, url) { Content = JsonContent.Create(body) });
}
