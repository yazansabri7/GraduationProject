using Microsoft.AspNetCore.Http;

namespace ChatSystem.BLL.Services
{
    // The only place that builds a profile picture URL
    public static class ProfilePictureUrl
    {
        public static string? Build(string? scheme, string? host, string? fileName)
        {
            return string.IsNullOrEmpty(fileName)
                ? null
                : $"{scheme}://{host}/images/ProfilePictures/{fileName}";
        }

        public static string? Build(HttpRequest? request, string? fileName)
        {
            return request == null
                ? null
                : Build(request.Scheme, request.Host.ToString(), fileName);
        }
    }
}
