using ChatSystem.Tests.Infrastructure;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace ChatSystem.Tests;

[Collection(ApiCollection.Name)]
public class DoctorPatientsTests
{
    private readonly ApiFixture _api;

    public DoctorPatientsTests(ApiFixture api) => _api = api;

    private static async Task<List<JsonElement>> MyPatientsAsync(TestUser doctor)
    {
        var json = await (await doctor.Client.GetAsync("/api/Doctor/Doctor/MyPatients")).ReadJsonAsync();
        return json.GetProperty("data").EnumerateArray().ToList();
    }

    [Fact]
    public async Task MyPatients_ListsOnlyTheActiveLinkedPatients()
    {
        var doctor = await _api.CreateDoctorAsync();
        var otherDoctor = await _api.CreateDoctorAsync();
        var kept = await _api.CreatePatientAsync(fullName: "Kept Patient", dateOfBirth: "1990-06-15");
        var removed = await _api.CreatePatientAsync(fullName: "Removed Patient");
        await _api.LinkAsync(kept, doctor);
        await _api.LinkAsync(removed, doctor);
        Assert.Equal(2, (await MyPatientsAsync(doctor)).Count);

        await removed.Client.DeleteAsync($"/api/Patient/DoctorPatient/{doctor.DoctorId}");
        var patients = await MyPatientsAsync(doctor);

        var only = Assert.Single(patients);
        Assert.Equal(kept.PatientId, only.GetProperty("patientId").GetInt32());
        Assert.Equal("Kept Patient", only.GetProperty("fullName").GetString());
        Assert.Equal(170, only.GetProperty("height").GetDouble());
        Assert.Equal(70, only.GetProperty("weight").GetDouble());
        Assert.True(only.GetProperty("age").GetInt32() >= 35);
        Assert.Empty(await MyPatientsAsync(otherDoctor));
    }

    [Fact]
    public async Task PatientDetails_AreShownForALinkedPatient()
    {
        var doctor = await _api.CreateDoctorAsync();
        var patient = await _api.CreatePatientAsync(fullName: "Details Patient");
        await _api.LinkAsync(patient, doctor);

        var response = await doctor.Client.GetAsync($"/api/Doctor/Doctor/PatientDetails/{patient.PatientId}");
        var json = await response.ReadJsonAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var data = json.GetProperty("data");
        Assert.Equal("Details Patient", data.GetProperty("fullName").GetString());
        Assert.Equal(patient.Email, data.GetProperty("email").GetString());
        Assert.Equal(170, data.GetProperty("height").GetDouble());
        Assert.True(data.GetProperty("age").GetInt32() > 0);
    }

    [Fact]
    public async Task PatientDetails_AreRefusedForAPatientWhoIsNotLinked_Unlinked_OrMissing()
    {
        var doctor = await _api.CreateDoctorAsync();
        var stranger = await _api.CreatePatientAsync();
        var unlinked = await _api.CreatePatientAsync();
        await _api.LinkAsync(unlinked, doctor);
        await unlinked.Client.DeleteAsync($"/api/Patient/DoctorPatient/{doctor.DoctorId}");

        var notLinked = await doctor.Client.GetAsync($"/api/Doctor/Doctor/PatientDetails/{stranger.PatientId}");
        var afterUnlink = await doctor.Client.GetAsync($"/api/Doctor/Doctor/PatientDetails/{unlinked.PatientId}");
        var missing = await doctor.Client.GetAsync("/api/Doctor/Doctor/PatientDetails/9999999");

        Assert.Equal(HttpStatusCode.BadRequest, notLinked.StatusCode);
        Assert.Equal("Patient not assigned to this doctor.", (await notLinked.ReadJsonAsync()).Message());
        Assert.Equal(HttpStatusCode.BadRequest, afterUnlink.StatusCode);
        Assert.Equal("Patient not assigned to this doctor.", (await afterUnlink.ReadJsonAsync()).Message());
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.False((await missing.ReadJsonAsync()).Success());
    }

    [Fact]
    public async Task RemovePatient_WhoIsNotConnected_Is404()
    {
        var doctor = await _api.CreateDoctorAsync();
        var patient = await _api.CreatePatientAsync();

        var response = await doctor.Client.DeleteAsync($"/api/Doctor/Doctor/MyPatients/{patient.PatientId}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("These users are not connected.", (await response.ReadJsonAsync()).Message());
    }

    [Fact]
    public async Task DoctorEndpoints_NeedTheDoctorRole()
    {
        var patient = await _api.CreatePatientAsync();
        var anonymous = _api.CreateClient();

        foreach (var (method, url) in new[]
        {
            (HttpMethod.Get, "/api/Doctor/Doctor/MyPatients"),
            (HttpMethod.Get, "/api/Doctor/Doctor/PatientDetails/1"),
            (HttpMethod.Delete, "/api/Doctor/Doctor/MyPatients/1"),
            (HttpMethod.Get, "/api/Doctor/Doctor/certificate")
        })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await patient.Client.SendAsync(new HttpRequestMessage(method, url))).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.SendAsync(new HttpRequestMessage(method, url))).StatusCode);
        }
    }

    [Fact]
    public async Task AvailableDoctors_AndLinking_NeedThePatientRole()
    {
        var doctor = await _api.CreateDoctorAsync();
        var anonymous = _api.CreateClient();

        Assert.Equal(HttpStatusCode.Forbidden, (await doctor.Client.GetAsync("/api/Patient/Patient/AvailableDoctors")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await doctor.Client.PostAsync($"/api/Patient/DoctorPatient/{doctor.DoctorId}", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await doctor.Client.DeleteAsync($"/api/Patient/DoctorPatient/{doctor.DoctorId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/Patient/Patient/AvailableDoctors")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync($"/api/Patient/DoctorPatient/{doctor.DoctorId}", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.DeleteAsync($"/api/Patient/DoctorPatient/{doctor.DoctorId}")).StatusCode);
    }

    [Fact]
    public async Task Linking_WithAMissingDoctor_IsRejected()
    {
        var patient = await _api.CreatePatientAsync();

        var link = await (await patient.Client.PostAsync("/api/Patient/DoctorPatient/9999999", null)).ReadJsonAsync();
        var unlink = await patient.Client.DeleteAsync("/api/Patient/DoctorPatient/9999999");

        Assert.False(link.Success());
        Assert.Equal(HttpStatusCode.NotFound, unlink.StatusCode);
    }

    [Fact]
    public async Task AvailableDoctors_ShowTheSpecializationAndHideFullDoctors()
    {
        var doctor = await _api.CreateDoctorAsync();
        var patient = await _api.CreatePatientAsync();
        _api.Modify(db => db.Doctors.Single(d => d.Id == doctor.DoctorId).IsAvailable = false);

        var hidden = await (await patient.Client.GetAsync("/api/Patient/Patient/AvailableDoctors")).ReadJsonAsync();
        _api.Modify(db => db.Doctors.Single(d => d.Id == doctor.DoctorId).IsAvailable = true);
        var visible = await (await patient.Client.GetAsync("/api/Patient/Patient/AvailableDoctors")).ReadJsonAsync();

        Assert.DoesNotContain(hidden.GetProperty("data").EnumerateArray(), d => d.GetProperty("id").GetInt32() == doctor.DoctorId);
        var listed = visible.GetProperty("data").EnumerateArray().Single(d => d.GetProperty("id").GetInt32() == doctor.DoctorId);
        Assert.Equal("Cardiology", listed.GetProperty("specialization").GetString());
        Assert.Equal(doctor.FullName, listed.GetProperty("doctorName").GetString());
    }
}
