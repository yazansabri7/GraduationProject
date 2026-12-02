using ChatSystem.Tests.Infrastructure;
using System.Net;
using System.Net.Http.Json;

namespace ChatSystem.Tests;

[Collection(ApiCollection.Name)]
public class ProfileTests
{
    private readonly ApiFixture _api;

    public ProfileTests(ApiFixture api) => _api = api;

    // ---------------------------------------------------------------- patient

    [Fact]
    public async Task Patient_CanReadAndUpdateTheirProfile()
    {
        var patient = await _api.CreatePatientAsync(fullName: "Original Patient");

        var before = (await (await patient.Client.GetAsync("/api/Patient/Patient/Profile")).ReadJsonAsync()).GetProperty("data");
        var update = await patient.Client.PostAsJsonAsync("/api/Patient/Patient/Profile",
            new { fullName = "  Updated Patient  ", phoneNumber = "0791234567", city = "Irbid", height = 180, weight = 75 });
        var after = (await (await patient.Client.GetAsync("/api/Patient/Patient/Profile")).ReadJsonAsync()).GetProperty("data");

        Assert.Equal("Original Patient", before.GetProperty("fullName").GetString());
        Assert.Equal(patient.Email, before.GetProperty("email").GetString());
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        Assert.Equal("Updated Patient", after.GetProperty("fullName").GetString());
        Assert.Equal("0791234567", after.GetProperty("phoneNumber").GetString());
        Assert.Equal("Irbid", after.GetProperty("city").GetString());
        Assert.Equal(180, after.GetProperty("height").GetDouble());
        Assert.Equal(75, after.GetProperty("weight").GetDouble());
    }

    [Fact]
    public async Task Patient_UpdateWithOnlySomeFields_KeepsTheOthers()
    {
        var patient = await _api.CreatePatientAsync(fullName: "Keep Name");

        var update = await patient.Client.PostAsJsonAsync("/api/Patient/Patient/Profile", new { city = "Zarqa" });
        var after = (await (await patient.Client.GetAsync("/api/Patient/Patient/Profile")).ReadJsonAsync()).GetProperty("data");

        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        Assert.Equal("Keep Name", after.GetProperty("fullName").GetString());
        Assert.Equal("Zarqa", after.GetProperty("city").GetString());
        Assert.Equal(170, after.GetProperty("height").GetDouble());
    }

    [Theory]
    [InlineData("{\"fullName\":\"A\"}", "Full name must be between 2 and 100 characters.")]
    [InlineData("{\"phoneNumber\":\"not a phone\"}", "Phone number is not valid.")]
    [InlineData("{\"height\":10}", "Height must be between 50 and 250 cm.")]
    [InlineData("{\"weight\":1000}", "Weight must be between 2 and 400 kg.")]
    [InlineData("{\"city\":\"" + "cccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccc" + "\"}", "City must be at most 100 characters.")]
    public async Task Patient_InvalidProfileValues_Return400(string body, string expectedError)
    {
        var patient = await _api.CreatePatientAsync();

        var response = await patient.Client.PostAsync("/api/Patient/Patient/Profile", new StringContent(body, System.Text.Encoding.UTF8, "application/json"));
        var json = await response.ReadJsonAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("Validation failed", json.Message());
        Assert.Contains(expectedError, json.GetProperty("errors").EnumerateArray().Select(e => e.GetString()));
    }

    [Fact]
    public async Task PatientProfile_NeedsThePatientRole()
    {
        var doctor = await _api.CreateDoctorAsync();
        var anonymous = _api.CreateClient();

        Assert.Equal(HttpStatusCode.Forbidden, (await doctor.Client.GetAsync("/api/Patient/Patient/Profile")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await doctor.Client.PostAsJsonAsync("/api/Patient/Patient/Profile", new { city = "X" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/Patient/Patient/Profile")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync("/api/Patient/Patient/Profile", new { city = "X" })).StatusCode);
    }

    // ---------------------------------------------------------------- doctor

    [Fact]
    public async Task Doctor_CanReadAndUpdateTheirProfile()
    {
        var doctor = await _api.CreateDoctorAsync(fullName: "Dr Original");

        var before = await (await doctor.Client.GetAsync("/api/Doctor/Doctor/profile")).ReadJsonAsync();
        var update = await doctor.Client.PostAsJsonAsync("/api/Doctor/Doctor/profile",
            new { fullName = "Dr Updated", phoneNumber = "0797654321", city = "Aqaba" });
        var after = await (await doctor.Client.GetAsync("/api/Doctor/Doctor/profile")).ReadJsonAsync();

        var data = before.GetProperty("data");
        Assert.Equal("Dr Original", data.GetProperty("fullName").GetString());
        Assert.Equal("Cardiology", data.GetProperty("specialization").GetString());
        Assert.Equal(20, data.GetProperty("maxPatients").GetInt32());
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        Assert.Equal("Dr Updated", after.GetProperty("data").GetProperty("fullName").GetString());
        Assert.Equal("0797654321", after.GetProperty("data").GetProperty("phoneNumber").GetString());
        Assert.Equal("Aqaba", after.GetProperty("data").GetProperty("city").GetString());
    }

    [Theory]
    [InlineData("{\"fullName\":\"X\"}", "Full name must be between 2 and 100 characters.")]
    [InlineData("{\"phoneNumber\":\"12345678901234567890123\"}", "Phone number must be at most 20 characters.")]
    public async Task Doctor_InvalidProfileValues_Return400(string body, string expectedError)
    {
        var doctor = await _api.CreateDoctorAsync();

        var response = await doctor.Client.PostAsync("/api/Doctor/Doctor/profile", new StringContent(body, System.Text.Encoding.UTF8, "application/json"));
        var json = await response.ReadJsonAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(expectedError, json.GetProperty("errors").EnumerateArray().Select(e => e.GetString()));
    }

    [Fact]
    public async Task DoctorProfile_NeedsTheDoctorRole()
    {
        var patient = await _api.CreatePatientAsync();
        var anonymous = _api.CreateClient();

        Assert.Equal(HttpStatusCode.Forbidden, (await patient.Client.GetAsync("/api/Doctor/Doctor/profile")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await patient.Client.PostAsJsonAsync("/api/Doctor/Doctor/profile", new { city = "X" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/Doctor/Doctor/profile")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync("/api/Doctor/Doctor/profile", new { city = "X" })).StatusCode);
    }

    // ---------------------------------------------------------------- admin

    [Fact]
    public async Task Admin_CanReadAndUpdateTheirProfile()
    {
        var admin = await _api.AdminAsync();
        var original = (await (await admin.GetAsync("/api/Admin/Admin/profile")).ReadJsonAsync()).GetProperty("data");
        var originalName = original.GetProperty("fullName").GetString();
        var originalCity = original.GetProperty("city").ValueKind == System.Text.Json.JsonValueKind.Null ? null : original.GetProperty("city").GetString();

        try
        {
            var update = await admin.PostAsJsonAsync("/api/Admin/Admin/profile", new { fullName = "Admin Renamed", city = "Amman", phoneNumber = "0790001111" });
            var after = (await (await admin.GetAsync("/api/Admin/Admin/profile")).ReadJsonAsync()).GetProperty("data");

            Assert.Equal(HttpStatusCode.OK, update.StatusCode);
            Assert.Equal("Admin@Gmail.com", after.GetProperty("email").GetString(), ignoreCase: true);
            Assert.Equal("Admin Renamed", after.GetProperty("fullName").GetString());
            Assert.Equal("Amman", after.GetProperty("city").GetString());
            Assert.Equal("0790001111", after.GetProperty("phoneNumber").GetString());
        }
        finally
        {
            // the admin is shared by every test: put the profile back
            await admin.PostAsJsonAsync("/api/Admin/Admin/profile", new { fullName = originalName, city = originalCity ?? "", phoneNumber = "" });
        }
    }

    [Fact]
    public async Task Admin_InvalidProfileValues_Return400()
    {
        var admin = await _api.AdminAsync();

        var response = await admin.PostAsJsonAsync("/api/Admin/Admin/profile", new { fullName = "A" });
        var json = await response.ReadJsonAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("Full name must be between 2 and 100 characters.", json.GetProperty("errors").EnumerateArray().Select(e => e.GetString()));
    }

    [Fact]
    public async Task AdminProfile_NeedsTheAdminRole()
    {
        var patient = await _api.CreatePatientAsync();
        var doctor = await _api.CreateDoctorAsync();
        var anonymous = _api.CreateClient();

        foreach (var client in new[] { patient.Client, doctor.Client })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/Admin/Admin/profile")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/Admin/Admin/profile", new { city = "X" })).StatusCode);
        }
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/Admin/Admin/profile")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync("/api/Admin/Admin/profile", new { city = "X" })).StatusCode);
    }
}
