using ChatSystem.Tests.Infrastructure;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace ChatSystem.Tests;

// The account endpoints that the other classes only touch on the happy path
[Collection(ApiCollection.Name)]
public class AccountEndpointTests
{
    private readonly ApiFixture _api;

    public AccountEndpointTests(ApiFixture api) => _api = api;

    private static MultipartFormDataContent PictureForm(byte[] bytes, string fileName, string contentType)
    {
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        return new MultipartFormDataContent { { file, "File", fileName } };
    }

    // ---------------------------------------------------------------- profile picture

    [Fact]
    public async Task DeleteProfilePicture_RemovesTheUploadedPicture()
    {
        var patient = await _api.CreatePatientAsync();
        await patient.Client.PostAsync("/api/Account/ProfilePicture", PictureForm(ApiFixture.SmallPng, "me.png", "image/png"));
        Assert.NotNull(_api.Query(db => db.Users.Single(u => u.Id == patient.UserId).ProfilePicture));

        var delete = await patient.Client.DeleteAsync("/api/Account/ProfilePicture");

        Assert.Equal(HttpStatusCode.OK, delete.StatusCode);
        Assert.Null(_api.Query(db => db.Users.Single(u => u.Id == patient.UserId).ProfilePicture));
        var profile = await (await patient.Client.GetAsync("/api/Patient/Patient/Profile")).ReadJsonAsync();
        Assert.Equal(System.Text.Json.JsonValueKind.Null, profile.GetProperty("profilePicture").ValueKind);
    }

    [Fact]
    public async Task DeleteProfilePicture_WithoutAPicture_Is400()
    {
        var patient = await _api.CreatePatientAsync();

        var response = await patient.Client.DeleteAsync("/api/Account/ProfilePicture");

        // (this endpoint answers with a plain text message, not the JSON shape)
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("Failed to delete profile picture", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task ProfilePicture_NeedsALogin_AndAFile()
    {
        var patient = await _api.CreatePatientAsync();
        var anonymous = _api.CreateClient();

        var noFile = await patient.Client.PostAsync("/api/Account/ProfilePicture", new MultipartFormDataContent { { new StringContent("x"), "Other" } });

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync("/api/Account/ProfilePicture", PictureForm(ApiFixture.SmallPng, "me.png", "image/png"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.DeleteAsync("/api/Account/ProfilePicture")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, noFile.StatusCode);
        Assert.Equal("Please choose an image", (await noFile.ReadJsonAsync()).Message());
    }

    [Fact]
    public async Task ADoctorCanAlsoManageTheirProfilePicture()
    {
        var doctor = await _api.CreateDoctorAsync();

        var upload = await doctor.Client.PostAsync("/api/Account/ProfilePicture", PictureForm(ApiFixture.SmallPng, "doc.png", "image/png"));
        var delete = await doctor.Client.DeleteAsync("/api/Account/ProfilePicture");

        Assert.Equal(HttpStatusCode.OK, upload.StatusCode);
        Assert.Equal(HttpStatusCode.OK, delete.StatusCode);
    }

    // ---------------------------------------------------------------- confirm email

    [Fact]
    public async Task ConfirmEmail_WithAnInvalidToken_Fails_AndLeavesTheAccountUnconfirmed()
    {
        var user = await _api.CreatePatientAsync(confirm: false, login: false);

        var badToken = await _api.CreateClient().GetAsync($"/api/Account/ConfirmEmail?token=not-a-real-token&userId={user.UserId}");
        var unknownUser = await _api.CreateClient().GetAsync("/api/Account/ConfirmEmail?token=abc&userId=no-such-user");

        Assert.Equal(HttpStatusCode.BadRequest, badToken.StatusCode);
        Assert.Equal("Failed to confirm email", await badToken.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.BadRequest, unknownUser.StatusCode);
        Assert.False(_api.Query(db => db.Users.Single(u => u.Id == user.UserId).EmailConfirmed));
    }

    // ---------------------------------------------------------------- login and registration errors

    [Fact]
    public async Task Login_WithMissingValues_Is400InTheValidationShape()
    {
        var response = await _api.CreateClient().PostAsJsonAsync("/api/Account/Login", new { });
        var json = await response.ReadJsonAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("Validation failed", json.Message());
        var errors = json.GetProperty("errors").EnumerateArray().Select(e => e.GetString()).ToList();
        Assert.Contains("Email is required.", errors);
        Assert.Contains("Password is required.", errors);
    }

    [Fact]
    public async Task Login_WithAWrongPasswordOrUnknownEmail_GivesTheSameMessage()
    {
        var user = await _api.CreatePatientAsync(login: false);

        var wrongPassword = await (await _api.LoginRawAsync(user.Email, "Wrong@12345")).ReadJsonAsync();
        var unknown = await (await _api.LoginRawAsync(ApiFixture.UniqueEmail("nobody"), "Wrong@12345")).ReadJsonAsync();

        Assert.Equal("Invalid email or password", wrongPassword.Message());
        Assert.Equal("Invalid email or password", unknown.Message());
    }

    [Fact]
    public async Task RegisterPatient_DuplicateEmail_MismatchedAndWeakPasswords_Fail()
    {
        var existing = await _api.CreatePatientAsync(login: false);
        var client = _api.CreateClient();

        object Body(string email, string password, string confirm) => new
        {
            FullName = "Some Patient", UserName = ApiFixture.UniqueUserName(), Email = email, Password = password,
            ConfirmPassword = confirm, Gender = 1, Age = 30, Height = 170, Weight = 70, DateOfBirth = "1995-01-01"
        };

        var duplicate = await client.PostAsJsonAsync("/api/Account/RegisterPatient", Body(existing.Email, ApiFixture.Password, ApiFixture.Password));
        var mismatch = await client.PostAsJsonAsync("/api/Account/RegisterPatient", Body(ApiFixture.UniqueEmail("mm"), ApiFixture.Password, "Different@123"));
        var weak = await client.PostAsJsonAsync("/api/Account/RegisterPatient", Body(ApiFixture.UniqueEmail("weak"), "weak", "weak"));

        Assert.Equal("this Email is already exist", (await duplicate.ReadJsonAsync()).Message());
        Assert.Equal("Password and Confirm Password do not match", (await mismatch.ReadJsonAsync()).Message());
        var weakJson = await weak.ReadJsonAsync();
        Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);
        Assert.Equal("Failed to create user", weakJson.Message());
        Assert.True(weakJson.GetProperty("errors").GetArrayLength() > 0);
    }

    [Fact]
    public async Task RegisterDoctor_Errors_AreReported()
    {
        var existing = await _api.CreateDoctorAsync();
        var client = _api.CreateClient();

        var noCertificate = await client.PostAsync("/api/Account/RegisterDoctor", _api.DoctorForm(ApiFixture.UniqueEmail("nocert"), "No Certificate", null));
        var duplicate = await client.PostAsync("/api/Account/RegisterDoctor", _api.DoctorForm(existing.Email, "Duplicate", ApiFixture.SmallPdf));
        var form = _api.DoctorForm(ApiFixture.UniqueEmail("mismatch"), "Mismatch", ApiFixture.SmallPdf);
        var mismatchForm = new MultipartFormDataContent
        {
            { new StringContent(ApiFixture.UniqueUserName()), "UserName" }, { new StringContent("Mismatch"), "FullName" },
            { new StringContent(ApiFixture.UniqueEmail("mismatch")), "Email" }, { new StringContent(ApiFixture.Password), "Password" },
            { new StringContent("Different@123"), "ConfirmPassword" }, { new StringContent("ENT"), "Specialization" },
            { new ByteArrayContent(ApiFixture.SmallPdf), "CertificateFile", "c.pdf" }
        };
        var mismatch = await client.PostAsync("/api/Account/RegisterDoctor", mismatchForm);
        var missingSpecialization = await client.PostAsync("/api/Account/RegisterDoctor", new MultipartFormDataContent
        {
            { new StringContent(ApiFixture.UniqueUserName()), "UserName" }, { new StringContent("No Spec"), "FullName" },
            { new StringContent(ApiFixture.UniqueEmail("nospec")), "Email" }, { new StringContent(ApiFixture.Password), "Password" },
            { new StringContent(ApiFixture.Password), "ConfirmPassword" },
            { new ByteArrayContent(ApiFixture.SmallPdf), "CertificateFile", "c.pdf" }
        });

        Assert.Equal("Please upload your certificate", (await noCertificate.ReadJsonAsync()).Message());
        Assert.Equal("this Email is already exist", (await duplicate.ReadJsonAsync()).Message());
        Assert.Equal("Password and Confirm Password do not match", (await mismatch.ReadJsonAsync()).Message());
        var missing = await missingSpecialization.ReadJsonAsync();
        Assert.Equal(HttpStatusCode.BadRequest, missingSpecialization.StatusCode);
        Assert.Equal("Validation failed", missing.Message());
        Assert.Contains("Specialization is required.", missing.GetProperty("errors").EnumerateArray().Select(e => e.GetString()));
    }

    // ---------------------------------------------------------------- the other token and password endpoints

    [Fact]
    public async Task SendCode_ResetPassword_ResendConfirmation_AndRefresh_ValidateTheirInput()
    {
        var client = _api.CreateClient();

        var sendCode = await client.PostAsJsonAsync("/api/Account/SendCode", new { email = "not-an-email" });
        var badCode = await client.PatchAsJsonAsync("/api/Account/ResetPassword", new { email = "a@b.com", code = "12ab", newPassword = "Brand@New123" });
        var noPassword = await client.PatchAsJsonAsync("/api/Account/ResetPassword", new { email = "a@b.com", code = "123456" });
        var resend = await client.PostAsJsonAsync("/api/Account/ResendConfirmationEmail", new { email = "" });
        var refreshEmpty = await client.PatchAsJsonAsync("/api/Account/RefreshToken", new { });
        var refreshGarbage = await client.PatchAsJsonAsync("/api/Account/RefreshToken", new { token = "garbage", refreshToken = "garbage" });

        foreach (var response in new[] { sendCode, badCode, noPassword, resend, refreshEmpty })
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal("Validation failed", (await response.ReadJsonAsync()).Message());
        }
        Assert.Contains("Code must be exactly 6 digits.", (await badCode.ReadJsonAsync()).GetProperty("errors").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal(HttpStatusCode.BadRequest, refreshGarbage.StatusCode);
        Assert.Equal("Invalid token", (await refreshGarbage.ReadJsonAsync()).Message());
    }

    [Fact]
    public async Task ResubmitCertificate_Errors_AreReported()
    {
        var approved = await _api.CreateDoctorAsync();
        var client = _api.CreateClient();

        MultipartFormDataContent Form(string email, string password, bool withFile)
        {
            var form = new MultipartFormDataContent { { new StringContent(email), "Email" }, { new StringContent(password), "Password" } };
            if (withFile) form.Add(new ByteArrayContent(ApiFixture.SmallPdf), "CertificateFile", "c.pdf");
            return form;
        }

        var noFile = await client.PostAsync("/api/Account/ResubmitDoctorCertificate", Form(approved.Email, approved.Password, false));
        var notRejected = await client.PostAsync("/api/Account/ResubmitDoctorCertificate", Form(approved.Email, approved.Password, true));
        var unknown = await client.PostAsync("/api/Account/ResubmitDoctorCertificate", Form(ApiFixture.UniqueEmail("ghost"), ApiFixture.Password, true));
        var badEmail = await client.PostAsync("/api/Account/ResubmitDoctorCertificate", Form("nope", ApiFixture.Password, true));

        Assert.Equal("Please upload your certificate", (await noFile.ReadJsonAsync()).Message());
        Assert.Equal("Only a rejected doctor registration can be resubmitted.", (await notRejected.ReadJsonAsync()).Message());
        Assert.Equal("Invalid email or password", (await unknown.ReadJsonAsync()).Message());
        Assert.Equal("Validation failed", (await badEmail.ReadJsonAsync()).Message());
    }
}
