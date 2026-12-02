using ChatSystem.Tests.Infrastructure;
using System.Net;
using System.Net.Http.Headers;

namespace ChatSystem.Tests;

[Collection(ApiCollection.Name)]
public class FileTests
{
    private readonly ApiFixture _api;

    public FileTests(ApiFixture api) => _api = api;

    private static Task<HttpResponseMessage> UploadPictureAsync(HttpClient client, byte[] bytes, string fileName, string contentType)
    {
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        var form = new MultipartFormDataContent { { file, "File", fileName } };
        return client.PostAsync("/api/Account/ProfilePicture", form);
    }

    [Fact]
    public async Task ProfilePicture_APng_IsAccepted()
    {
        var patient = await _api.CreatePatientAsync();

        var response = await UploadPictureAsync(patient.Client, ApiFixture.SmallPng, "me.png", "image/png");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var profile = (await (await patient.Client.GetAsync("/api/Patient/Patient/Profile")).ReadJsonAsync()).GetProperty("data");
        Assert.Contains("/images/ProfilePictures/", profile.GetProperty("profilePicture").GetString());
    }

    [Fact]
    public async Task ProfilePicture_APdf_IsRejected()
    {
        var patient = await _api.CreatePatientAsync();

        var response = await UploadPictureAsync(patient.Client, ApiFixture.SmallPdf, "doc.pdf", "application/pdf");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task ProfilePicture_APdfRenamedToPng_IsRejected()
    {
        var patient = await _api.CreatePatientAsync();

        var response = await UploadPictureAsync(patient.Client, ApiFixture.SmallPdf, "fake.png", "image/png");
        var json = await response.ReadJsonAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("Only JPG, PNG or WEBP images are allowed", json.Message());
    }

    [Fact]
    public async Task ProfilePicture_ThreeMegabytes_IsRejected()
    {
        var patient = await _api.CreatePatientAsync();
        var big = new byte[3 * 1024 * 1024];
        ApiFixture.SmallPng.CopyTo(big, 0);

        var response = await UploadPictureAsync(patient.Client, big, "big.png", "image/png");
        var json = await response.ReadJsonAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("must not exceed 2 MB", json.Message());
    }

    [Fact]
    public async Task Certificate_LargerThanFiveMegabytes_IsRejected()
    {
        var email = ApiFixture.UniqueEmail("bigcert");

        var response = await _api.CreateClient().PostAsync("/api/Account/RegisterDoctor",
            _api.DoctorForm(email, "Big Certificate Doctor", new byte[6 * 1024 * 1024]));
        var json = await response.ReadJsonAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("must not exceed 5 MB", json.Message());
        Assert.False(_api.Query(db => db.Users.Any(u => u.Email == email)));
    }

    [Fact]
    public async Task Certificate_CanBeDownloadedByTheDoctorAndTheAdmin()
    {
        var doctor = await _api.CreateDoctorAsync();
        var admin = await _api.AdminAsync();

        var byDoctor = await doctor.Client.GetAsync("/api/Doctor/Doctor/certificate");
        var byAdmin = await admin.GetAsync($"/api/Admin/Admin/doctors/{doctor.DoctorId}/certificate");

        Assert.Equal(HttpStatusCode.OK, byDoctor.StatusCode);
        Assert.Equal(ApiFixture.SmallPdf, await byDoctor.Content.ReadAsByteArrayAsync());
        Assert.Equal("application/pdf", byDoctor.Content.Headers.ContentType?.MediaType);
        Assert.Equal(HttpStatusCode.OK, byAdmin.StatusCode);
        Assert.Equal(ApiFixture.SmallPdf, await byAdmin.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task Certificate_IsForbiddenForAPatient()
    {
        var doctor = await _api.CreateDoctorAsync();
        var patient = await _api.CreatePatientAsync();

        var ownRoute = await patient.Client.GetAsync("/api/Doctor/Doctor/certificate");
        var adminRoute = await patient.Client.GetAsync($"/api/Admin/Admin/doctors/{doctor.DoctorId}/certificate");

        Assert.Equal(HttpStatusCode.Forbidden, ownRoute.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, adminRoute.StatusCode);
    }

    [Fact]
    public async Task Certificate_IsNotReachableAsAStaticUrl()
    {
        var doctor = await _api.CreateDoctorAsync();
        var fileName = _api.Query(db => db.Doctors.Single(d => d.Id == doctor.DoctorId).Certificate);
        var anonymous = _api.CreateClient();

        foreach (var url in new[] { $"/App_Data/Certificates/{fileName}", $"/Certificates/{fileName}", $"/certificates/{fileName}", $"/{fileName}" })
        {
            var response = await anonymous.GetAsync(url);
            Assert.True(response.StatusCode == HttpStatusCode.NotFound, $"{url} returned {(int)response.StatusCode}");
        }
    }
}
