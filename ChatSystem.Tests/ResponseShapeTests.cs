using ChatSystem.Tests.Infrastructure;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ChatSystem.Tests;

// Every action answers with the project's shape: { success, message, data, errors }
[Collection(ApiCollection.Name)]
public class ResponseShapeTests
{
    private readonly ApiFixture _api;

    public ResponseShapeTests(ApiFixture api) => _api = api;

    private static JsonElement AssertShape(JsonElement json, bool? success = null)
    {
        Assert.Equal(JsonValueKind.Object, json.ValueKind);
        foreach (var name in new[] { "success", "message", "data", "errors" })
        {
            Assert.True(json.TryGetProperty(name, out _), $"the property '{name}' is missing: {json}");
        }
        if (success.HasValue) Assert.Equal(success.Value, json.GetProperty("success").GetBoolean());
        Assert.Equal(JsonValueKind.String, json.GetProperty("message").ValueKind);
        return json;
    }

    [Fact]
    public async Task PatientProfile_IsTheFullResponse_NotOnlyTheData()
    {
        var patient = await _api.CreatePatientAsync(fullName: "Shaped Patient");

        var response = await patient.Client.GetAsync("/api/Patient/Patient/Profile");
        var json = AssertShape(await response.ReadJsonAsync(), success: true);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Shaped Patient", json.GetProperty("data").GetProperty("fullName").GetString());
    }

    [Fact]
    public async Task DeleteProfilePicture_Failure_IsTheFullResponse()
    {
        var patient = await _api.CreatePatientAsync();

        var response = await patient.Client.DeleteAsync("/api/Account/ProfilePicture");
        var json = AssertShape(await response.ReadJsonAsync(), success: false);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("No profile picture to delete", json.Message());
    }

    [Fact]
    public async Task AnalysisHistory_WithAnInvalidTake_IsTheFullResponse()
    {
        var patient = await _api.CreatePatientAsync();
        var doctor = await _api.CreateDoctorAsync();
        await _api.LinkAsync(patient, doctor);

        var own = await patient.Client.GetAsync("/api/HealthAnalysis/my/history?take=0");
        var byDoctor = await doctor.Client.GetAsync($"/api/HealthAnalysis/patient/{patient.PatientId}/history?take=99");

        foreach (var response in new[] { own, byDoctor })
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var json = AssertShape(await response.ReadJsonAsync(), success: false);
            Assert.Equal("take must be between 1 and 50", json.Message());
        }
    }

    [Fact]
    public async Task ValidationAndServerErrors_KeepTheirOwnJsonShapes()
    {
        var validation = await _api.CreateClient().PostAsJsonAsync("/api/Account/Login", new { });
        var serverError = await _api.CreateClient().GetAsync("/__test/boom");

        // { success, message, errors } for validation, { success, message, traceId } for unexpected errors
        var validationJson = await validation.ReadJsonAsync();
        Assert.False(validationJson.GetProperty("success").GetBoolean());
        Assert.Equal("Validation failed", validationJson.Message());
        Assert.Equal(JsonValueKind.Array, validationJson.GetProperty("errors").ValueKind);
        var serverJson = await serverError.ReadJsonAsync();
        Assert.False(serverJson.GetProperty("success").GetBoolean());
        Assert.Equal(JsonValueKind.String, serverJson.GetProperty("message").ValueKind);
        Assert.Equal(JsonValueKind.String, serverJson.GetProperty("traceId").ValueKind);
    }

    [Fact]
    public async Task MedicationAndAdminErrors_AreTheFullResponse()
    {
        var patient = await _api.CreatePatientAsync();
        var admin = await _api.AdminAsync();

        var medication = await patient.Client.DeleteAsync("/api/Medications/my/9999999");
        var adminMissing = await admin.GetAsync("/api/Admin/Admin/users/no-such-user");

        AssertShape(await medication.ReadJsonAsync(), success: false);
        AssertShape(await adminMissing.ReadJsonAsync(), success: false);
    }

    // ---------------------------------------------------------------- the e-mail link is a page, not JSON

    [Fact]
    public async Task ConfirmEmail_ShowsAFriendlyPage_WhenTheLinkWorks()
    {
        var email = ApiFixture.UniqueEmail("page");
        await _api.RegisterPatientRawAsync(email, "Page Patient");
        var mail = _api.Emails.Find(email, "Confirm your ChatSystem email")!;
        var href = System.Net.WebUtility.HtmlDecode(Regex.Match(mail.Html, "href=\"([^\"]+ConfirmEmail[^\"]+)\"").Groups[1].Value);

        var response = await _api.CreateClient().GetAsync(new Uri(href).PathAndQuery);
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("Email confirmed successfully. You can now log in.", html);
        Assert.Contains("#16a34a", html);                      // the success color of the e-mail template
        Assert.Contains("Log in", html);                       // the button (App:FrontendUrl is configured)
        Assert.Contains("http://localhost:5173", html);
        Assert.DoesNotContain("<style", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
        Assert.True(_api.Query(db => db.Users.Single(u => u.Email == email).EmailConfirmed));
    }

    [Fact]
    public async Task ConfirmEmail_ShowsAFriendlyFailurePage_WhenTheLinkIsInvalid()
    {
        var user = await _api.CreatePatientAsync(confirm: false, login: false);

        var response = await _api.CreateClient().GetAsync($"/api/Account/ConfirmEmail?token=bad-token&userId={user.UserId}");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("Failed to confirm email", html);
        Assert.Contains("#dc2626", html);                      // the danger color
        Assert.DoesNotContain("bad-token", html);              // the input is never echoed back
        Assert.False(_api.Query(db => db.Users.Single(u => u.Id == user.UserId).EmailConfirmed));
    }

    [Fact]
    public async Task CertificateDownloads_StayFiles()
    {
        var doctor = await _api.CreateDoctorAsync();

        var response = await doctor.Client.GetAsync("/api/Doctor/Doctor/certificate");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(ApiFixture.SmallPdf, await response.Content.ReadAsByteArrayAsync());
    }
}
