using System.Text;
using System.Text.Json;

namespace ChatSystem.Tests.Infrastructure;

public static class JwtTokens
{
    private const string RoleClaim = "http://schemas.microsoft.com/ws/2008/06/identity/claims/role";

    public static JsonElement Payload(string token)
    {
        var part = token.Split('.')[1].Replace('-', '+').Replace('_', '/');
        part = part.PadRight(part.Length + (4 - part.Length % 4) % 4, '=');
        using var document = JsonDocument.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(part)));
        return document.RootElement.Clone();
    }

    // A single role is a string claim, several roles are an array: both come back as a list
    public static List<string> Roles(string token)
    {
        var claim = Payload(token).GetProperty(RoleClaim);
        return claim.ValueKind == JsonValueKind.Array
            ? claim.EnumerateArray().Select(r => r.GetString()!).ToList()
            : new List<string> { claim.GetString()! };
    }
}
