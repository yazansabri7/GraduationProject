using ChatSystem.DAL.Models;
using ChatSystem.Tests.Infrastructure;
using System.Net;
using System.Net.Http.Json;

namespace ChatSystem.Tests;

[Collection(ApiCollection.Name)]
public class LinkingTests
{
    private readonly ApiFixture _api;

    public LinkingTests(ApiFixture api) => _api = api;

    private int CounterOf(TestUser doctor) => _api.Query(db => db.Doctors.Single(d => d.Id == doctor.DoctorId).ActivePatientsCount);

    private async Task<JsonElementList> ChatsOfAsync(TestUser patient)
    {
        var json = await (await patient.Client.GetAsync("/api/Patient/Chat")).ReadJsonAsync();
        return new JsonElementList(json.GetProperty("data").EnumerateArray().ToList());
    }

    [Fact]
    public async Task Link_CreatesTheChat_NotifiesTheDoctor_AndIncrementsTheCounter()
    {
        var doctor = await _api.CreateDoctorAsync();
        var patient = await _api.CreatePatientAsync();
        var before = CounterOf(doctor);

        await _api.LinkAsync(patient, doctor);

        var chats = await ChatsOfAsync(patient);
        Assert.Single(chats.Items);
        Assert.True(chats.Items[0].GetProperty("isActive").GetBoolean());
        Assert.Equal(before + 1, CounterOf(doctor));
        var notifications = await _api.NotificationsOfTypeAsync(doctor.Client, NotificationType.PatientAssigned);
        Assert.Single(notifications);
        Assert.Contains(patient.FullName, notifications[0].GetProperty("message").GetString());
    }

    [Fact]
    public async Task Link_Twice_IsRejected()
    {
        var doctor = await _api.CreateDoctorAsync();
        var patient = await _api.CreatePatientAsync();
        await _api.LinkAsync(patient, doctor);

        var again = await (await patient.Client.PostAsync($"/api/Patient/DoctorPatient/{doctor.DoctorId}", null)).ReadJsonAsync();

        Assert.False(again.Success());
        Assert.Equal("Doctor and Patient are already connected.", again.Message());
        Assert.Equal(1, CounterOf(doctor));
    }

    [Fact]
    public async Task Unlink_ByThePatient_ClosesTheChat_AndTakesAwayTheDoctorsAccess()
    {
        var doctor = await _api.CreateDoctorAsync();
        var patient = await _api.CreatePatientAsync();
        await _api.LinkAsync(patient, doctor);
        var chatId = _api.ChatIdOf(patient, doctor);
        Assert.Equal(HttpStatusCode.OK, (await doctor.Client.GetAsync($"/api/Readings/patient/{patient.PatientId}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await doctor.Client.GetAsync($"/api/Medications/patient/{patient.PatientId}")).StatusCode);

        var unlink = await patient.Client.DeleteAsync($"/api/Patient/DoctorPatient/{doctor.DoctorId}");

        Assert.Equal(HttpStatusCode.OK, unlink.StatusCode);
        Assert.Equal(0, CounterOf(doctor));
        var notifications = await _api.NotificationsOfTypeAsync(doctor.Client, NotificationType.PatientUnlinked);
        Assert.Single(notifications);
        Assert.Equal($"{patient.FullName} ended the connection with you.", notifications[0].GetProperty("message").GetString());

        // The chat stays in the list, closed, and nobody can send in it
        var chats = await ChatsOfAsync(patient);
        Assert.False(chats.Items.Single().GetProperty("isActive").GetBoolean());
        var send = await patient.Client.PostAsJsonAsync($"/api/Patient/Chat/{chatId}", new { content = "hello?" });
        Assert.Equal(HttpStatusCode.BadRequest, send.StatusCode);
        Assert.Equal("This conversation is closed.", (await send.ReadJsonAsync()).Message());
        var doctorSend = await doctor.Client.PostAsJsonAsync($"/api/Doctor/Chat/{chatId}/Messages", new { content = "hello?" });
        Assert.Equal("This conversation is closed.", (await doctorSend.ReadJsonAsync()).Message());

        // The doctor loses the medical data
        Assert.Equal(HttpStatusCode.BadRequest, (await doctor.Client.GetAsync($"/api/Readings/patient/{patient.PatientId}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await doctor.Client.GetAsync($"/api/Medications/patient/{patient.PatientId}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await doctor.Client.PostAsync($"/api/HealthAnalysis/patient/{patient.PatientId}/analyze", null)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await doctor.Client.GetAsync($"/api/Doctor/Doctor/PatientDetails/{patient.PatientId}")).StatusCode);
    }

    [Fact]
    public async Task Unlink_WhenNotConnected_Is404_AndTheCounterNeverGoesBelowZero()
    {
        var doctor = await _api.CreateDoctorAsync();
        var patient = await _api.CreatePatientAsync();

        var response = await patient.Client.DeleteAsync($"/api/Patient/DoctorPatient/{doctor.DoctorId}");
        var json = await response.ReadJsonAsync();

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("These users are not connected.", json.Message());
        Assert.Equal(0, CounterOf(doctor));
    }

    [Fact]
    public async Task Relink_ReusesTheSameChat()
    {
        var doctor = await _api.CreateDoctorAsync();
        var patient = await _api.CreatePatientAsync();
        await _api.LinkAsync(patient, doctor);
        var chatId = _api.ChatIdOf(patient, doctor);
        await patient.Client.DeleteAsync($"/api/Patient/DoctorPatient/{doctor.DoctorId}");

        await _api.LinkAsync(patient, doctor);

        Assert.Equal(chatId, _api.ChatIdOf(patient, doctor));
        Assert.Equal(1, _api.Query(db => db.Chats.Count(c => c.PatientId == patient.PatientId && c.DoctorId == doctor.DoctorId)));
        Assert.Equal(1, CounterOf(doctor));
        Assert.True((await ChatsOfAsync(patient)).Items.Single().GetProperty("isActive").GetBoolean());
        var send = await patient.Client.PostAsJsonAsync($"/api/Patient/Chat/{chatId}", new { content = "back again" });
        Assert.Equal(HttpStatusCode.OK, send.StatusCode);
    }

    [Fact]
    public async Task Unlink_ByTheDoctor_NotifiesThePatient()
    {
        var doctor = await _api.CreateDoctorAsync();
        var patient = await _api.CreatePatientAsync();
        await _api.LinkAsync(patient, doctor);

        var response = await doctor.Client.DeleteAsync($"/api/Doctor/Doctor/MyPatients/{patient.PatientId}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var notifications = await _api.NotificationsOfTypeAsync(patient.Client, NotificationType.PatientUnlinked);
        Assert.Single(notifications);
        Assert.Equal($"Dr. {doctor.FullName} ended the connection with you.", notifications[0].GetProperty("message").GetString());
    }
}

// A tiny wrapper so the tests read well
public record JsonElementList(List<System.Text.Json.JsonElement> Items);
