using ChatSystem.Tests.Infrastructure;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ChatSystem.Tests;

[Collection(ApiCollection.Name)]
public class AuthTests
{
    private readonly ApiFixture _api;

    public AuthTests(ApiFixture api) => _api = api;

    [Fact]
    public async Task RegisterPatient_RecordsAConfirmationEmail()
    {
        var email = ApiFixture.UniqueEmail("reg");

        var response = await _api.RegisterPatientRawAsync(email, "Registering Patient");
        var json = await response.ReadJsonAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(json.Success());
        var mail = _api.Emails.Find(email, "Confirm your ChatSystem email");
        Assert.NotNull(mail);
        Assert.Contains("ConfirmEmail", mail!.Html);
        Assert.False(string.IsNullOrWhiteSpace(mail.Text));
    }

    [Fact]
    public async Task ConfirmationLinkInTheEmail_ConfirmsTheAccount()
    {
        var email = ApiFixture.UniqueEmail("link");
        await _api.RegisterPatientRawAsync(email, "Link Patient");
        var mail = _api.Emails.Find(email, "Confirm your ChatSystem email")!;
        var href = System.Net.WebUtility.HtmlDecode(Regex.Match(mail.Html, "href=\"([^\"]+ConfirmEmail[^\"]+)\"").Groups[1].Value);

        var response = await _api.CreateClient().GetAsync(new Uri(href).PathAndQuery);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(_api.Query(db => db.Users.Single(u => u.Email == email).EmailConfirmed));
    }

    [Fact]
    public async Task Login_BeforeConfirmingTheEmail_ExplainsWhatToDo()
    {
        var user = await _api.CreatePatientAsync(confirm: false, login: false);

        var response = await _api.LoginRawAsync(user.Email, user.Password);
        var json = await response.ReadJsonAsync();

        Assert.False(json.Success());
        Assert.Equal("Please confirm your email first. You can request a new confirmation link.", json.Message());
    }

    [Fact]
    public async Task Login_AfterConfirming_ReturnsATokenWithASeparateRoleClaim()
    {
        var user = await _api.CreatePatientAsync();

        Assert.False(string.IsNullOrEmpty(user.Token));
        Assert.False(string.IsNullOrEmpty(user.RefreshToken));
        Assert.Equal(new[] { "Patient" }, JwtTokens.Roles(user.Token));
    }

    [Fact]
    public async Task Token_HasOneRoleClaimPerRole()
    {
        var user = await _api.CreatePatientAsync();
        _api.Modify(db =>
        {
            var doctorRoleId = db.Roles.Single(r => r.Name == "Doctor").Id;
            db.UserRoles.Add(new Microsoft.AspNetCore.Identity.IdentityUserRole<string> { UserId = user.UserId, RoleId = doctorRoleId });
        });

        var (token, _) = await _api.LoginAsync(user.Email, user.Password);

        var roles = JwtTokens.Roles(token);
        Assert.Equal(2, roles.Count);
        Assert.Contains("Patient", roles);
        Assert.Contains("Doctor", roles);
        Assert.DoesNotContain(roles, r => r.Contains(','));
    }

    [Fact]
    public async Task WrongPasswordFiveTimes_LocksTheAccount()
    {
        var user = await _api.CreatePatientAsync(login: false);

        for (var i = 0; i < 5; i++)
        {
            var wrong = await _api.LoginRawAsync(user.Email, "Wrong@12345");
            Assert.False((await wrong.ReadJsonAsync()).Success());
        }
        var locked = await (await _api.LoginRawAsync(user.Email, user.Password)).ReadJsonAsync();

        Assert.False(locked.Success());
        Assert.Contains("locked", locked.Message(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Refresh_RotatesTheRefreshToken_AndTheOldOneStopsWorking()
    {
        var user = await _api.CreatePatientAsync();
        var client = _api.CreateClient();

        var first = await (await client.PatchAsJsonAsync("/api/Account/RefreshToken", new { token = user.Token, refreshToken = user.RefreshToken })).ReadJsonAsync();
        var replay = await (await client.PatchAsJsonAsync("/api/Account/RefreshToken", new { token = user.Token, refreshToken = user.RefreshToken })).ReadJsonAsync();

        Assert.True(first.Success());
        Assert.NotEqual(user.RefreshToken, first.GetProperty("refreshToken").GetString());
        Assert.False(replay.Success());
    }

    [Fact]
    public async Task Logout_KillsTheRefreshToken()
    {
        var user = await _api.CreatePatientAsync();

        var logout = await user.Client.PostAsync("/api/Account/Logout", null);
        var refresh = await (await _api.CreateClient().PatchAsJsonAsync("/api/Account/RefreshToken", new { token = user.Token, refreshToken = user.RefreshToken })).ReadJsonAsync();

        Assert.Equal(HttpStatusCode.OK, logout.StatusCode);
        Assert.False(refresh.Success());
        Assert.Null(_api.Query(db => db.Users.Single(u => u.Email == user.Email).RefreshToken));
    }

    [Fact]
    public async Task Logout_WithoutAToken_Is401()
    {
        var response = await _api.CreateClient().PostAsync("/api/Account/Logout", null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Registration_WithInvalidData_Returns400InTheProjectShape()
    {
        var response = await _api.CreateClient().PostAsJsonAsync("/api/Account/RegisterPatient", new
        {
            FullName = "Bad Data",
            UserName = ApiFixture.UniqueUserName(),
            Email = "not-an-email",
            Password = ApiFixture.Password,
            ConfirmPassword = ApiFixture.Password,
            Gender = 1,
            Age = 30,
            Height = -5,
            Weight = 70,
            DateOfBirth = "2999-01-01"
        });
        var json = await response.ReadJsonAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.False(json.Success());
        Assert.Equal("Validation failed", json.Message());
        var errors = json.GetProperty("errors").EnumerateArray().Select(e => e.GetString()).ToList();
        Assert.Contains("Email is not valid.", errors);
        Assert.Contains("Height must be between 50 and 250 cm.", errors);
        Assert.Contains("Date of birth must be between 1900 and today.", errors);
    }

    [Fact]
    public async Task ResendConfirmationEmail_IsThrottled_AndConfirmedAndUnknownAccountsAreHandled()
    {
        var user = await _api.CreatePatientAsync(confirm: false, login: false);
        var client = _api.CreateClient();

        // The registration email just set the throttle
        var throttled = await client.PostAsJsonAsync("/api/Account/ResendConfirmationEmail", new { email = user.Email });
        _api.Modify(db => db.Users.Single(u => u.Email == user.Email).ConfirmationEmailLastSentAt = DateTime.UtcNow.AddSeconds(-90));
        var resent = await (await client.PostAsJsonAsync("/api/Account/ResendConfirmationEmail", new { email = user.Email })).ReadJsonAsync();
        _api.ConfirmEmail(user.Email);
        var confirmed = await (await client.PostAsJsonAsync("/api/Account/ResendConfirmationEmail", new { email = user.Email })).ReadJsonAsync();
        var unknown = await (await client.PostAsJsonAsync("/api/Account/ResendConfirmationEmail", new { email = ApiFixture.UniqueEmail("nobody") })).ReadJsonAsync();

        Assert.Equal(HttpStatusCode.BadRequest, throttled.StatusCode);
        Assert.True(resent.Success());
        Assert.Equal(2, _api.Emails.To(user.Email).Count(e => e.Subject == "Confirm your ChatSystem email"));
        Assert.Equal("Your email is already confirmed. You can log in.", confirmed.Message());
        Assert.Equal("If an account with this email exists and is not confirmed, we sent a new confirmation link.", unknown.Message());
    }
}
