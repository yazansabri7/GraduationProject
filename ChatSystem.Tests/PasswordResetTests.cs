using ChatSystem.Tests.Infrastructure;
using System.Net;
using System.Net.Http.Json;

namespace ChatSystem.Tests;

[Collection(ApiCollection.Name)]
public class PasswordResetTests
{
    private const string GenericMessage = "If an account with this email exists, we sent a reset code.";
    private const string NewPassword = "Brand@New123";

    private readonly ApiFixture _api;

    public PasswordResetTests(ApiFixture api) => _api = api;

    private Task<HttpResponseMessage> SendCodeAsync(string email) =>
        _api.CreateClient().PostAsJsonAsync("/api/Account/SendCode", new { email });

    private Task<HttpResponseMessage> ResetAsync(string email, string code, string newPassword = NewPassword) =>
        _api.CreateClient().PatchAsJsonAsync("/api/Account/ResetPassword", new { email, code, newPassword });

    private string StoredCode(string email) => _api.Query(db => db.Users.Single(u => u.Email == email).CodeResetPassword)!;

    private static string WrongCodeFor(string code) => code == "000000" ? "111111" : "000000";

    [Fact]
    public async Task SendCode_EmailsASixDigitCode()
    {
        var user = await _api.CreatePatientAsync(login: false);

        var json = await (await SendCodeAsync(user.Email)).ReadJsonAsync();

        Assert.True(json.Success());
        Assert.Equal(GenericMessage, json.Message());
        var code = StoredCode(user.Email);
        Assert.Matches(@"^\d{6}$", code);
        var mail = _api.Emails.Find(user.Email, "password reset code");
        Assert.NotNull(mail);
        Assert.Contains(code, mail!.Html);
        Assert.Contains(code, mail.Text);
    }

    [Fact]
    public async Task SendCode_ForAnUnknownEmail_LooksTheSame_AndSendsNothing()
    {
        var unknown = ApiFixture.UniqueEmail("ghost");

        var response = await SendCodeAsync(unknown);
        var json = await response.ReadJsonAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(json.Success());
        Assert.Equal(GenericMessage, json.Message());
        Assert.Empty(_api.Emails.To(unknown));
    }

    [Fact]
    public async Task SendCode_TwiceWithinAMinute_IsThrottled()
    {
        var user = await _api.CreatePatientAsync(login: false);
        await SendCodeAsync(user.Email);

        var second = await SendCodeAsync(user.Email);
        var json = await second.ReadJsonAsync();

        Assert.Equal(HttpStatusCode.BadRequest, second.StatusCode);
        Assert.Equal("Please wait a minute before requesting a new code.", json.Message());
        Assert.Single(_api.Emails.To(user.Email).Where(e => e.Subject.Contains("reset code")));
    }

    [Fact]
    public async Task FiveWrongCodes_LockTheCode_AndTheRightCodeIsThenRejected()
    {
        var user = await _api.CreatePatientAsync(login: false);
        await SendCodeAsync(user.Email);
        var code = StoredCode(user.Email);
        var wrong = WrongCodeFor(code);

        var messages = new List<string>();
        for (var i = 0; i < 5; i++)
        {
            messages.Add((await (await ResetAsync(user.Email, wrong)).ReadJsonAsync()).Message());
        }
        var afterLockout = await (await ResetAsync(user.Email, code)).ReadJsonAsync();

        Assert.Equal("Invalid code. 4 attempts left.", messages[0]);
        Assert.Equal("Invalid code. 1 attempt left.", messages[3]);
        Assert.Equal("Too many attempts. Please request a new code.", messages[4]);
        Assert.False(afterLockout.Success());
        Assert.Equal("Invalid or expired code. Please request a new code.", afterLockout.Message());
    }

    [Fact]
    public async Task ResetPassword_ForAnUnknownEmail_DoesNotRevealIt()
    {
        var json = await (await ResetAsync(ApiFixture.UniqueEmail("ghost"), "123456")).ReadJsonAsync();

        Assert.False(json.Success());
        Assert.Equal("Invalid or expired code. Please request a new code.", json.Message());
    }

    [Fact]
    public async Task RightCode_ChangesThePassword_SendsAnEmail_AndKillsTheOldRefreshToken()
    {
        var user = await _api.CreatePatientAsync();
        await SendCodeAsync(user.Email);
        var code = StoredCode(user.Email);

        var reset = await (await ResetAsync(user.Email, code)).ReadJsonAsync();

        Assert.True(reset.Success());
        Assert.Equal("Password reset successfully", reset.Message());
        Assert.NotNull(_api.Emails.Find(user.Email, "password was changed"));

        var oldRefresh = await (await _api.CreateClient().PatchAsJsonAsync("/api/Account/RefreshToken",
            new { token = user.Token, refreshToken = user.RefreshToken })).ReadJsonAsync();
        Assert.False(oldRefresh.Success());

        Assert.False((await (await _api.LoginRawAsync(user.Email, user.Password)).ReadJsonAsync()).Success());
        Assert.True((await (await _api.LoginRawAsync(user.Email, NewPassword)).ReadJsonAsync()).Success());
    }
}
