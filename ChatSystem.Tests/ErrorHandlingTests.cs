using ChatSystem.Tests.Infrastructure;
using System.Net;

namespace ChatSystem.Tests;

[Collection(ApiCollection.Name)]
public class ErrorHandlingTests
{
    private readonly ApiFixture _api;

    public ErrorHandlingTests(ApiFixture api) => _api = api;

    [Fact]
    public async Task AnUnexpectedException_Returns500WithAGenericBodyAndATraceId()
    {
        var response = await _api.CreateClient().GetAsync("/__test/boom");
        var text = await response.Content.ReadAsStringAsync();
        var json = await response.ReadJsonAsync();

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.False(json.Success());
        Assert.Equal("An unexpected error occurred. Please try again.", json.Message());
        Assert.False(string.IsNullOrWhiteSpace(json.GetProperty("traceId").GetString()));
        Assert.DoesNotContain(BoomController.SecretText, text);
        Assert.DoesNotContain("InvalidOperationException", text);
        Assert.DoesNotContain("   at ", text);
    }

    [Fact]
    public async Task MalformedJson_DoesNotExposeTheParserDetails()
    {
        var content = new StringContent("{\"email\": ", System.Text.Encoding.UTF8, "application/json");

        var response = await _api.CreateClient().PostAsync("/api/Account/Login", content);
        var json = await response.ReadJsonAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("Validation failed", json.Message());
        Assert.DoesNotContain("JSON", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }
}
