using ChatSystem.DAL.Models;
using ChatSystem.Tests.Infrastructure;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace ChatSystem.Tests;

[Collection(ApiCollection.Name)]
public class ChatTests
{
    private readonly ApiFixture _api;

    public ChatTests(ApiFixture api) => _api = api;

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

    private static async Task<List<JsonElement>> MessagesAsync(TestUser patient, int chatId, string query = "")
    {
        var json = await (await patient.Client.GetAsync($"/api/Patient/Chat/{chatId}/Messages{query}")).ReadJsonAsync();
        return json.GetProperty("data").EnumerateArray().ToList();
    }

    [Fact]
    public async Task RestSend_ReachesTheReceiverOverSignalR_AndKeepsOneNewMessageNotification()
    {
        var (patient, doctor, chatId) = await LinkedPairAsync();
        await using var chatHub = await _api.ConnectHubAsync("/hubs/chat", doctor.Token);
        await using var notificationHub = await _api.ConnectHubAsync("/hubs/notifications", doctor.Token);

        var first = await PatientSendAsync(patient, chatId, "hello doctor");
        var second = await PatientSendAsync(patient, chatId, "are you there?");

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.True(await ApiFixture.WaitUntilAsync(() => chatHub.Events("ReceiveMessage").Count == 2));
        Assert.Equal("hello doctor", chatHub.Events("ReceiveMessage")[0].GetProperty("content").GetString());
        Assert.NotNull(await chatHub.WaitForAsync("UpdateUnreadCount", count => count.GetInt32() == 2));
        var chatUpdated = await chatHub.WaitForAsync("ChatUpdated", e => e.GetProperty("lastMessage").GetString() == "are you there?");
        Assert.NotNull(chatUpdated);
        Assert.Equal(chatId, chatUpdated!.Value.GetProperty("chatId").GetInt32());
        Assert.Equal(2, chatUpdated.Value.GetProperty("unreadMessagesCount").GetInt32());

        // One persisted notification per chat, delivered once in real time (the second message only updates it)
        Assert.NotNull(await notificationHub.WaitForAsync("ReceiveNotification"));
        await Task.Delay(300);
        Assert.Single(notificationHub.Events("ReceiveNotification"));
        var stored = (await _api.NotificationsOfTypeAsync(doctor.Client, NotificationType.NewMessage))
            .Where(n => n.GetProperty("referenceId").GetInt32() == chatId).ToList();
        Assert.Single(stored);
        Assert.Equal("are you there?", stored[0].GetProperty("message").GetString());
        Assert.Equal(patient.FullName, stored[0].GetProperty("actorName").GetString());
    }

    [Fact]
    public async Task EmptyAndTooLongMessages_AreRejected()
    {
        var (patient, _, chatId) = await LinkedPairAsync();

        var empty = await PatientSendAsync(patient, chatId, "   ");
        var tooLong = await PatientSendAsync(patient, chatId, new string('x', 2001));

        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
        Assert.Equal("Message cannot be empty", (await empty.ReadJsonAsync()).Message());
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
        Assert.Equal("Message is too long (max 2000 characters)", (await tooLong.ReadJsonAsync()).Message());
        Assert.Empty(await MessagesAsync(patient, chatId));
    }

    [Fact]
    public async Task Messages_AreOrdered_AndPagedWithBeforeAndTake()
    {
        var (patient, _, chatId) = await LinkedPairAsync();
        for (var i = 1; i <= 5; i++)
        {
            await PatientSendAsync(patient, chatId, $"m{i}");
        }

        var all = await MessagesAsync(patient, chatId);
        var latestTwo = await MessagesAsync(patient, chatId, "?take=2");
        var firstOfLatest = latestTwo[0].GetProperty("id").GetInt32();
        var previousTwo = await MessagesAsync(patient, chatId, $"?before={firstOfLatest}&take=2");

        Assert.Equal(new[] { "m1", "m2", "m3", "m4", "m5" }, all.Select(m => m.GetProperty("content").GetString()));
        Assert.Equal(new[] { "m4", "m5" }, latestTwo.Select(m => m.GetProperty("content").GetString()));
        Assert.Equal(new[] { "m2", "m3" }, previousTwo.Select(m => m.GetProperty("content").GetString()));
        var invalid = await (await patient.Client.GetAsync($"/api/Patient/Chat/{chatId}/Messages?take=101")).ReadJsonAsync();
        Assert.False(invalid.Success());
    }

    [Fact]
    public async Task ANonMember_CannotReadSendOrMarkAsRead()
    {
        var (patient, _, chatId) = await LinkedPairAsync();
        await PatientSendAsync(patient, chatId, "private");
        var outsider = await _api.CreatePatientAsync();
        await using var hub = await _api.ConnectHubAsync("/hubs/chat", outsider.Token);

        var read = await (await outsider.Client.GetAsync($"/api/Patient/Chat/{chatId}/Messages")).ReadJsonAsync();
        var send = await PatientSendAsync(outsider, chatId, "intruder");
        var mark = await Assert.ThrowsAsync<HubException>(() => hub.Connection.InvokeAsync("MarkMessagesAsRead", chatId));

        Assert.False(read.Success());
        Assert.Equal("You are not allowed to access this chat.", read.Message());
        Assert.Equal(HttpStatusCode.BadRequest, send.StatusCode);
        Assert.Contains("You are not allowed to access this chat.", mark.Message);
        Assert.Equal(1, _api.Query(db => db.Messages.Count(m => m.ChatId == chatId)));
        Assert.True(_api.Query(db => db.Messages.Where(m => m.ChatId == chatId).All(m => !m.IsRead)));
    }

    [Fact]
    public async Task MarkingAsRead_ClearsTheUnreadCountAndTheNotification()
    {
        var (patient, doctor, chatId) = await LinkedPairAsync();
        await using var patientHub = await _api.ConnectHubAsync("/hubs/chat", patient.Token);
        await using var doctorHub = await _api.ConnectHubAsync("/hubs/chat", doctor.Token);
        await PatientSendAsync(patient, chatId, "please read this");
        Assert.NotNull(await doctorHub.WaitForAsync("ReceiveMessage"));

        await doctorHub.Connection.InvokeAsync("MarkMessagesAsRead", chatId);

        Assert.NotNull(await doctorHub.WaitForAsync("UpdateUnreadCount", count => count.GetInt32() == 0));
        Assert.NotNull(await patientHub.WaitForAsync("MessagesRead"));
        var notifications = await _api.NotificationsOfTypeAsync(doctor.Client, NotificationType.NewMessage);
        Assert.True(notifications.Single(n => n.GetProperty("referenceId").GetInt32() == chatId).GetProperty("isRead").GetBoolean());
    }

    [Fact]
    public async Task ChatList_IsSortedByTheLatestActivity_AndShowsTheLastMessage()
    {
        var patient = await _api.CreatePatientAsync();
        var doctorA = await _api.CreateDoctorAsync();
        var doctorB = await _api.CreateDoctorAsync();
        var doctorC = await _api.CreateDoctorAsync();
        foreach (var doctor in new[] { doctorA, doctorB, doctorC })
        {
            await _api.LinkAsync(patient, doctor);
        }
        var chatA = _api.ChatIdOf(patient, doctorA);
        var chatB = _api.ChatIdOf(patient, doctorB);
        var chatC = _api.ChatIdOf(patient, doctorC);

        async Task<List<(int Id, string? LastMessage, int Unread)>> ListAsync()
        {
            var json = await (await patient.Client.GetAsync("/api/Patient/Chat")).ReadJsonAsync();
            return json.GetProperty("data").EnumerateArray().Select(c =>
                (c.GetProperty("id").GetInt32(), c.GetProperty("lastMessage").GetString(), c.GetProperty("unreadMessagesCount").GetInt32())).ToList();
        }

        // No messages yet: the newest chat first
        Assert.Equal(new[] { chatC, chatB, chatA }, (await ListAsync()).Select(c => c.Id));

        await DoctorSendAsync(doctorA, chatA, "from A");
        await DoctorSendAsync(doctorB, chatB, "from B");
        await DoctorSendAsync(doctorC, chatC, "from C");
        Assert.Equal(new[] { chatC, chatB, chatA }, (await ListAsync()).Select(c => c.Id));

        await DoctorSendAsync(doctorA, chatA, "from A again");
        var list = await ListAsync();

        Assert.Equal(new[] { chatA, chatC, chatB }, list.Select(c => c.Id));
        Assert.Equal("from A again", list[0].LastMessage);
        Assert.Equal(2, list[0].Unread);
        Assert.Equal("from C", list[1].LastMessage);
    }

    [Fact]
    public async Task ChatHub_WithoutAToken_Is401()
    {
        var chat = await Assert.ThrowsAsync<HttpRequestException>(() => _api.ConnectHubAsync("/hubs/chat", null));
        var notifications = await Assert.ThrowsAsync<HttpRequestException>(() => _api.ConnectHubAsync("/hubs/notifications", null));

        Assert.Equal(HttpStatusCode.Unauthorized, chat.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, notifications.StatusCode);
    }

    [Fact]
    public async Task HubSend_TrimsTheMessage_AndDeliversIt()
    {
        var (patient, doctor, chatId) = await LinkedPairAsync();
        await using var patientHub = await _api.ConnectHubAsync("/hubs/chat", patient.Token);
        await using var doctorHub = await _api.ConnectHubAsync("/hubs/chat", doctor.Token);

        var sent = await patientHub.Connection.InvokeAsync<JsonElement>("SendMessage", chatId, "  over the hub  ");
        var empty = await Assert.ThrowsAsync<HubException>(() => patientHub.Connection.InvokeAsync<JsonElement>("SendMessage", chatId, "   "));

        Assert.Equal("over the hub", sent.GetProperty("content").GetString());
        Assert.NotNull(await doctorHub.WaitForAsync("ReceiveMessage", m => m.GetProperty("content").GetString() == "over the hub"));
        Assert.Contains("Message cannot be empty", empty.Message);
    }
}
