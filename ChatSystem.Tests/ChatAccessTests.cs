using ChatSystem.Tests.Infrastructure;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace ChatSystem.Tests;

// The doctor's chat endpoints, the chat authorization rules and the hub error cases
[Collection(ApiCollection.Name)]
public class ChatAccessTests
{
    private readonly ApiFixture _api;

    public ChatAccessTests(ApiFixture api) => _api = api;

    private async Task<(TestUser Patient, TestUser Doctor, int ChatId)> LinkedPairAsync()
    {
        var doctor = await _api.CreateDoctorAsync();
        var patient = await _api.CreatePatientAsync();
        await _api.LinkAsync(patient, doctor);
        return (patient, doctor, _api.ChatIdOf(patient, doctor));
    }

    private static Task<HttpResponseMessage> PatientSendAsync(TestUser patient, int chatId, string content) =>
        patient.Client.PostAsJsonAsync($"/api/Patient/Chat/{chatId}", new { content });

    private static Task<HttpResponseMessage> DoctorSendAsync(TestUser doctor, int chatId, string content) =>
        doctor.Client.PostAsJsonAsync($"/api/Doctor/Chat/{chatId}/Messages", new { content });

    // ---------------------------------------------------------------- the doctor's chat list and messages

    [Fact]
    public async Task Doctor_SeesTheirChats_WithTheLastMessageAndTheUnreadCount()
    {
        var (patient, doctor, chatId) = await LinkedPairAsync();
        await PatientSendAsync(patient, chatId, "first");
        await PatientSendAsync(patient, chatId, "second");

        var json = await (await doctor.Client.GetAsync("/api/Doctor/Chat")).ReadJsonAsync();

        var chat = Assert.Single(json.GetProperty("data").EnumerateArray());
        Assert.Equal(chatId, chat.GetProperty("id").GetInt32());
        Assert.Equal(patient.FullName, chat.GetProperty("fullName").GetString());
        Assert.Equal("second", chat.GetProperty("lastMessage").GetString());
        Assert.Equal(2, chat.GetProperty("unreadMessagesCount").GetInt32());
        Assert.True(chat.GetProperty("isActive").GetBoolean());
        Assert.EndsWith("Z", chat.GetProperty("lastMessageAt").GetString());
    }

    [Fact]
    public async Task Doctor_ReadingTheMessages_MarksThemAsRead_AndSupportsPaging()
    {
        var (patient, doctor, chatId) = await LinkedPairAsync();
        for (var i = 1; i <= 3; i++)
        {
            await PatientSendAsync(patient, chatId, $"m{i}");
        }
        await DoctorSendAsync(doctor, chatId, "reply");

        var latest = await (await doctor.Client.GetAsync($"/api/Doctor/Chat/{chatId}/Messages?take=2")).ReadJsonAsync();
        var all = await (await doctor.Client.GetAsync($"/api/Doctor/Chat/{chatId}/Messages")).ReadJsonAsync();
        var invalid = await (await doctor.Client.GetAsync($"/api/Doctor/Chat/{chatId}/Messages?take=0")).ReadJsonAsync();

        Assert.Equal(new[] { "m3", "reply" }, latest.GetProperty("data").EnumerateArray().Select(m => m.GetProperty("content").GetString()));
        Assert.Equal(new[] { "m1", "m2", "m3", "reply" }, all.GetProperty("data").EnumerateArray().Select(m => m.GetProperty("content").GetString()));
        Assert.False(invalid.Success());
        Assert.Equal("Take must be between 1 and 100.", invalid.Message());
        Assert.True(_api.Query(db => db.Messages.Where(m => m.ChatId == chatId && m.SenderId == patient.UserId).All(m => m.IsRead)));
        var list = await (await doctor.Client.GetAsync("/api/Doctor/Chat")).ReadJsonAsync();
        Assert.Equal(0, list.GetProperty("data")[0].GetProperty("unreadMessagesCount").GetInt32());
    }

    [Fact]
    public async Task Doctor_Messages_EmptyContentIs400()
    {
        var (_, doctor, chatId) = await LinkedPairAsync();

        var response = await DoctorSendAsync(doctor, chatId, "  ");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("Message cannot be empty", (await response.ReadJsonAsync()).Message());
    }

    [Fact]
    public async Task ADoctorWhoIsNotInTheChat_CannotReadOrSend()
    {
        var (patient, _, chatId) = await LinkedPairAsync();
        await PatientSendAsync(patient, chatId, "private");
        var outsider = await _api.CreateDoctorAsync();

        var read = await (await outsider.Client.GetAsync($"/api/Doctor/Chat/{chatId}/Messages")).ReadJsonAsync();
        var send = await DoctorSendAsync(outsider, chatId, "intruder");

        Assert.False(read.Success());
        Assert.Equal("You are not allowed to access this chat.", read.Message());
        Assert.Equal(HttpStatusCode.BadRequest, send.StatusCode);
        Assert.Equal(1, _api.Query(db => db.Messages.Count(m => m.ChatId == chatId)));
    }

    [Fact]
    public async Task AMissingChat_IsReportedOnTheRestEndpoints()
    {
        var doctor = await _api.CreateDoctorAsync();
        var patient = await _api.CreatePatientAsync();

        var doctorRead = await (await doctor.Client.GetAsync("/api/Doctor/Chat/9999999/Messages")).ReadJsonAsync();
        var patientRead = await (await patient.Client.GetAsync("/api/Patient/Chat/9999999/Messages")).ReadJsonAsync();
        var doctorSend = await DoctorSendAsync(doctor, 9999999, "hello");
        var patientSend = await PatientSendAsync(patient, 9999999, "hello");

        Assert.Equal("Chat does not exist.", doctorRead.Message());
        Assert.Equal("Chat does not exist.", patientRead.Message());
        Assert.Equal(HttpStatusCode.BadRequest, doctorSend.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, patientSend.StatusCode);
    }

    [Fact]
    public async Task EmptyChatLists_AreReturnedForNewUsers()
    {
        var doctor = await _api.CreateDoctorAsync();
        var patient = await _api.CreatePatientAsync();

        var doctorChats = await (await doctor.Client.GetAsync("/api/Doctor/Chat")).ReadJsonAsync();
        var patientChats = await (await patient.Client.GetAsync("/api/Patient/Chat")).ReadJsonAsync();

        Assert.Empty(doctorChats.GetProperty("data").EnumerateArray());
        Assert.Empty(patientChats.GetProperty("data").EnumerateArray());
    }

    // ---------------------------------------------------------------- authorization

    [Fact]
    public async Task ChatEndpoints_NeedTheRightRole()
    {
        var (patient, doctor, chatId) = await LinkedPairAsync();
        var anonymous = _api.CreateClient();
        var body = new { content = "hi" };

        // a patient on the doctor routes, a doctor on the patient routes
        Assert.Equal(HttpStatusCode.Forbidden, (await patient.Client.GetAsync("/api/Doctor/Chat")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await patient.Client.GetAsync($"/api/Doctor/Chat/{chatId}/Messages")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await patient.Client.PostAsJsonAsync($"/api/Doctor/Chat/{chatId}/Messages", body)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await doctor.Client.GetAsync("/api/Patient/Chat")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await doctor.Client.GetAsync($"/api/Patient/Chat/{chatId}/Messages")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await doctor.Client.PostAsJsonAsync($"/api/Patient/Chat/{chatId}", body)).StatusCode);

        // no login
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/Doctor/Chat")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync($"/api/Doctor/Chat/{chatId}/Messages")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync($"/api/Doctor/Chat/{chatId}/Messages", body)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/Patient/Chat")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync($"/api/Patient/Chat/{chatId}/Messages")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync($"/api/Patient/Chat/{chatId}", body)).StatusCode);
    }

    // ---------------------------------------------------------------- hub error cases

    [Fact]
    public async Task Hub_SendMessage_Errors_AreReturnedAsHubExceptions()
    {
        var (_, _, chatId) = await LinkedPairAsync();
        var outsider = await _api.CreatePatientAsync();
        await using var hub = await _api.ConnectHubAsync("/hubs/chat", outsider.Token);

        var notMember = await Assert.ThrowsAsync<HubException>(() => hub.Connection.InvokeAsync<JsonElement>("SendMessage", chatId, "hello"));
        var missingChat = await Assert.ThrowsAsync<HubException>(() => hub.Connection.InvokeAsync<JsonElement>("SendMessage", 9999999, "hello"));

        Assert.Contains("You are not allowed to send messages in this chat.", notMember.Message);
        Assert.Contains("Chat does not exist.", missingChat.Message);
    }

    [Fact]
    public async Task Hub_MarkMessagesAsRead_OnAMissingChat_IsAnError()
    {
        var patient = await _api.CreatePatientAsync();
        await using var hub = await _api.ConnectHubAsync("/hubs/chat", patient.Token);

        var error = await Assert.ThrowsAsync<HubException>(() => hub.Connection.InvokeAsync("MarkMessagesAsRead", 9999999));

        Assert.Contains("Chat does not exist.", error.Message);
    }

    [Fact]
    public async Task Hub_AnAdmin_CannotSendOrMarkMessages()
    {
        var (_, _, chatId) = await LinkedPairAsync();
        var (adminToken, _) = await _api.LoginAsync(ApiFixture.AdminEmail, ApiFixture.AdminPassword);
        await using var hub = await _api.ConnectHubAsync("/hubs/chat", adminToken);

        var send = await Assert.ThrowsAsync<HubException>(() => hub.Connection.InvokeAsync<JsonElement>("SendMessage", chatId, "hello"));
        var mark = await Assert.ThrowsAsync<HubException>(() => hub.Connection.InvokeAsync("MarkMessagesAsRead", chatId));

        Assert.Contains("Invalid user role.", send.Message);
        Assert.Contains("You are not allowed to access this chat.", mark.Message);
    }

    [Fact]
    public async Task Hub_ConnectionsAreAcceptedForEveryRole_OnBothHubs()
    {
        var patient = await _api.CreatePatientAsync();
        var doctor = await _api.CreateDoctorAsync();
        var (adminToken, _) = await _api.LoginAsync(ApiFixture.AdminEmail, ApiFixture.AdminPassword);

        foreach (var token in new[] { patient.Token, doctor.Token, adminToken })
        {
            await using var chat = await _api.ConnectHubAsync("/hubs/chat", token);
            await using var notifications = await _api.ConnectHubAsync("/hubs/notifications", token);

            Assert.Equal(HubConnectionState.Connected, chat.Connection.State);
            Assert.Equal(HubConnectionState.Connected, notifications.Connection.State);
        }
    }

    [Fact]
    public async Task Hub_WithAnInvalidToken_IsRejected()
    {
        var error = await Assert.ThrowsAsync<HttpRequestException>(() => _api.ConnectHubAsync("/hubs/notifications", "not-a-token"));

        Assert.Equal(HttpStatusCode.Unauthorized, error.StatusCode);
    }
}
