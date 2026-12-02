using ChatSystem.DAL.Models;
using ChatSystem.Tests.Infrastructure;
using System.Net;
using System.Text.Json;

namespace ChatSystem.Tests;

[Collection(ApiCollection.Name)]
public class NotificationTests
{
    private readonly ApiFixture _api;

    public NotificationTests(ApiFixture api) => _api = api;

    // Notification i is i*10 minutes old: T0 is the newest
    private void Seed(TestUser user, int count)
    {
        _api.Modify(db =>
        {
            for (var i = 0; i < count; i++)
            {
                db.Notifications.Add(new Notification
                {
                    UserId = user.UserId,
                    Type = NotificationType.System,
                    Title = $"T{i}",
                    Message = $"M{i}",
                    CreatedAt = DateTime.UtcNow.AddMinutes(-10 * i)
                });
            }
        });
    }

    private static async Task<JsonElement> PageAsync(TestUser user, string query = "")
    {
        var response = await user.Client.GetAsync($"/api/notifications{query}");
        return await response.ReadJsonAsync();
    }

    private static List<string?> Titles(JsonElement page) =>
        page.GetProperty("data").GetProperty("items").EnumerateArray().Select(n => n.GetProperty("title").GetString()).ToList();

    private static async Task<int> UnreadCountAsync(TestUser user) =>
        (await (await user.Client.GetAsync("/api/notifications/unread-count")).ReadJsonAsync()).GetProperty("data").GetInt32();

    private int IdOf(TestUser user, string title) =>
        _api.Query(db => db.Notifications.Single(n => n.UserId == user.UserId && n.Title == title).Id);

    [Fact]
    public async Task Notifications_AreListedNewestFirst()
    {
        var patient = await _api.CreatePatientAsync();
        Seed(patient, 3);

        var page = await PageAsync(patient);

        Assert.Equal(new[] { "T0", "T1", "T2" }, Titles(page));
        Assert.False(page.GetProperty("data").GetProperty("hasMore").GetBoolean());
        Assert.Equal(JsonValueKind.Null, page.GetProperty("data").GetProperty("nextCursor").ValueKind);
    }

    [Fact]
    public async Task Notifications_CanBePagedWithTheCursor()
    {
        var patient = await _api.CreatePatientAsync();
        Seed(patient, 5);

        var first = await PageAsync(patient, "?pageSize=2");
        var cursor = first.GetProperty("data").GetProperty("nextCursor");
        var secondQuery = $"?pageSize=2&cursorCreatedAt={Uri.EscapeDataString(cursor.GetProperty("createdAt").GetString()!)}&cursorId={cursor.GetProperty("id").GetInt32()}";
        var second = await PageAsync(patient, secondQuery);
        var cursor2 = second.GetProperty("data").GetProperty("nextCursor");
        var thirdQuery = $"?pageSize=2&cursorCreatedAt={Uri.EscapeDataString(cursor2.GetProperty("createdAt").GetString()!)}&cursorId={cursor2.GetProperty("id").GetInt32()}";
        var third = await PageAsync(patient, thirdQuery);

        Assert.Equal(new[] { "T0", "T1" }, Titles(first));
        Assert.True(first.GetProperty("data").GetProperty("hasMore").GetBoolean());
        Assert.Equal(new[] { "T2", "T3" }, Titles(second));
        Assert.True(second.GetProperty("data").GetProperty("hasMore").GetBoolean());
        Assert.Equal(new[] { "T4" }, Titles(third));
        Assert.False(third.GetProperty("data").GetProperty("hasMore").GetBoolean());
    }

    [Theory]
    [InlineData("?pageSize=0")]
    [InlineData("?pageSize=51")]
    [InlineData("?cursorCreatedAt=2026-01-01T00:00:00Z")]
    [InlineData("?cursorId=5")]
    public async Task Notifications_InvalidPagingParameters_Return400(string query)
    {
        var patient = await _api.CreatePatientAsync();

        var response = await patient.Client.GetAsync($"/api/notifications{query}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.False((await response.ReadJsonAsync()).Success());
    }

    [Fact]
    public async Task UnreadCount_FollowsMarkingNotificationsAsRead()
    {
        var patient = await _api.CreatePatientAsync();
        Seed(patient, 3);
        Assert.Equal(3, await UnreadCountAsync(patient));

        var read = await patient.Client.PatchAsync($"/api/notifications/{IdOf(patient, "T1")}/read", null);

        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        Assert.Equal(2, await UnreadCountAsync(patient));
        var page = await PageAsync(patient);
        var items = page.GetProperty("data").GetProperty("items").EnumerateArray().ToList();
        Assert.True(items.Single(n => n.GetProperty("title").GetString() == "T1").GetProperty("isRead").GetBoolean());
        Assert.False(items.Single(n => n.GetProperty("title").GetString() == "T0").GetProperty("isRead").GetBoolean());
    }

    [Fact]
    public async Task MarkAsRead_Twice_Or_ForAMissingNotification_Is404()
    {
        var patient = await _api.CreatePatientAsync();
        Seed(patient, 1);
        var id = IdOf(patient, "T0");
        await patient.Client.PatchAsync($"/api/notifications/{id}/read", null);

        var again = await patient.Client.PatchAsync($"/api/notifications/{id}/read", null);
        var missing = await patient.Client.PatchAsync("/api/notifications/9999999/read", null);
        var notANumber = await patient.Client.PatchAsync("/api/notifications/abc/read", null);

        Assert.Equal(HttpStatusCode.NotFound, again.StatusCode);
        Assert.Equal("Notification not found or already read.", (await again.ReadJsonAsync()).Message());
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, notANumber.StatusCode);
    }

    [Fact]
    public async Task MarkAsRead_OnlyWorksOnYourOwnNotification()
    {
        var owner = await _api.CreatePatientAsync();
        var intruder = await _api.CreatePatientAsync();
        Seed(owner, 1);
        var id = IdOf(owner, "T0");

        var response = await intruder.Client.PatchAsync($"/api/notifications/{id}/read", null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.False(_api.Query(db => db.Notifications.Single(n => n.Id == id).IsRead));
        Assert.Equal(1, await UnreadCountAsync(owner));
    }

    [Fact]
    public async Task ReadAll_MarksOnlyMyNotifications()
    {
        var patient = await _api.CreatePatientAsync();
        var other = await _api.CreatePatientAsync();
        Seed(patient, 3);
        Seed(other, 2);

        var response = await patient.Client.PatchAsync("/api/notifications/read-all", null);
        var json = await response.ReadJsonAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(3, json.GetProperty("data").GetInt32());
        Assert.Equal(0, await UnreadCountAsync(patient));
        Assert.Equal(2, await UnreadCountAsync(other));
    }

    [Fact]
    public async Task NotificationEndpoints_NeedALogin_ButAnyRoleWorks()
    {
        var doctor = await _api.CreateDoctorAsync();
        var anonymous = _api.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/notifications")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/notifications/unread-count")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PatchAsync("/api/notifications/1/read", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PatchAsync("/api/notifications/read-all", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await doctor.Client.GetAsync("/api/notifications")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await doctor.Client.GetAsync("/api/notifications/unread-count")).StatusCode);
    }
}
