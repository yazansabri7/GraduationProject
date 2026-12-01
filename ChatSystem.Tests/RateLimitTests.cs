using ChatSystem.Tests.Infrastructure;
using Microsoft.AspNetCore.SignalR.Client;
using System.Net;
using System.Net.Http.Json;

namespace ChatSystem.Tests;

// These tests use the REAL limits from appsettings.json (the other tests raise them),
// and every test starts its own application so the counters never overlap.
public class RateLimitTests
{
    private const string TooManyRequests = "Too many requests. Please try again later.";

    private static async Task<RealLimitsApi> StartAsync()
    {
        var api = new RealLimitsApi();
        await api.InitializeAsync();
        return api;
    }

    [Fact]
    public async Task TheEleventhLoginFromTheSameClient_Gets429WithTheJsonBody()
    {
        var api = await StartAsync();
        try
        {
            var client = api.CreateClient();
            var statuses = new List<HttpStatusCode>();
            HttpResponseMessage? last = null;

            for (var i = 0; i < 11; i++)
            {
                last = await client.PostAsJsonAsync("/api/Account/Login", new { email = ApiFixture.UniqueEmail("nobody"), password = "Whatever@123" });
                statuses.Add(last.StatusCode);
            }

            Assert.DoesNotContain(HttpStatusCode.TooManyRequests, statuses.Take(10));
            Assert.Equal(HttpStatusCode.TooManyRequests, statuses[10]);
            var json = await last!.ReadJsonAsync();
            Assert.False(json.Success());
            Assert.Equal(TooManyRequests, json.Message());
        }
        finally
        {
            await api.DisposeAsync();
        }
    }

    [Fact]
    public async Task TheSixthAnalysisInAMinute_Gets429()
    {
        var api = await StartAsync();
        try
        {
            var patient = await api.CreatePatientAsync();
            await patient.Client.PostAsJsonAsync("/api/Readings/my", new { systolic = 120, diastolic = 80 });

            var statuses = new List<HttpStatusCode>();
            for (var i = 0; i < 6; i++)
            {
                statuses.Add((await patient.Client.PostAsync("/api/HealthAnalysis/my/analyze", null)).StatusCode);
            }

            Assert.All(statuses.Take(5), s => Assert.Equal(HttpStatusCode.OK, s));
            Assert.Equal(HttpStatusCode.TooManyRequests, statuses[5]);
        }
        finally
        {
            await api.DisposeAsync();
        }
    }

    [Fact]
    public async Task TheThirtyFirstMessageInAMinute_IsRejected_OnRestAndOnTheHub()
    {
        var api = await StartAsync();
        try
        {
            var doctor = await api.CreateDoctorAsync();
            var patient = await api.CreatePatientAsync();
            await api.LinkAsync(patient, doctor);
            var chatId = api.ChatIdOf(patient, doctor);

            var rest = new List<HttpStatusCode>();
            for (var i = 1; i <= 31; i++)
            {
                rest.Add((await patient.Client.PostAsJsonAsync($"/api/Patient/Chat/{chatId}", new { content = $"rest {i}" })).StatusCode);
            }

            Assert.All(rest.Take(30), s => Assert.Equal(HttpStatusCode.OK, s));
            Assert.Equal(HttpStatusCode.TooManyRequests, rest[30]);

            await using var hub = await api.ConnectHubAsync("/hubs/chat", patient.Token);
            var accepted = 0;
            Microsoft.AspNetCore.SignalR.HubException? rejection = null;
            for (var i = 1; i <= 31; i++)
            {
                try
                {
                    await hub.Connection.InvokeAsync<System.Text.Json.JsonElement>("SendMessage", chatId, $"hub {i}");
                    accepted++;
                }
                catch (Microsoft.AspNetCore.SignalR.HubException ex)
                {
                    rejection = ex;
                }
            }

            Assert.Equal(30, accepted);
            Assert.NotNull(rejection);
            Assert.Contains(TooManyRequests, rejection!.Message);
        }
        finally
        {
            await api.DisposeAsync();
        }
    }
}

// The same helpers as the shared fixture, on an application with the real rate limits
public class RealLimitsApi : ApiFixture
{
    public RealLimitsApi() : base(new CustomWebApplicationFactory(realRateLimits: true))
    {
    }

    // Never delete the certificates of the other test classes that run at the same time
    protected override bool CleanUpCertificates => false;
}
