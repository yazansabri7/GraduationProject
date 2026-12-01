using ChatSystem.BLL.Interfaces;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace ChatSystem.BLL.Services
{
    public class FileService : IFileService
    {
        private static readonly string[] AllowedImageExtensions = { ".jpg", ".jpeg", ".png", ".webp" };
        private static readonly string[] AllowedImageContentTypes = { "image/jpeg", "image/png", "image/webp" };

        private readonly FileUploadOptions _options;
        private readonly IHostEnvironment _environment;

        public FileService(IOptions<FileUploadOptions> options, IHostEnvironment environment)
        {
            _options = options.Value;
            _environment = environment;
        }

        public async Task DeleteAsync(string folder, string fileName)
        {
           var path = Path.Combine(
                Directory.GetCurrentDirectory(),
                "wwwroot",
                "images",
                folder,
                fileName
            );
            if (File.Exists(path))
                File.Delete(path);
        }

        public async Task<string?> UploadAsync(IFormFile file, string folder)
        {
            if (file != null && file.Length > 0)
            {
                var fileName = Guid.NewGuid() + Path.GetExtension(file.FileName);

                var path = Path.Combine(
                    Directory.GetCurrentDirectory(),
                    "wwwroot",
                    "images",
                    folder
                );

                if (!Directory.Exists(path))
                    Directory.CreateDirectory(path);

                var filePath = Path.Combine(path, fileName);

                using (var stream = File.Create(filePath))
                {
                    await file.CopyToAsync(stream);
                }

                return fileName;
            }

            return null;
        }

        // Profile picture: images only (extension + content type + real file signature) and a size limit
        public async Task<string?> ValidateProfilePictureAsync(IFormFile? file)
        {
            if (file is null || file.Length == 0)
                return "Please choose an image";

            const string notAnImage = "Only JPG, PNG or WEBP images are allowed";

            var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
            if (!AllowedImageExtensions.Contains(extension))
                return notAnImage;

            if (!AllowedImageContentTypes.Contains((file.ContentType ?? string.Empty).ToLowerInvariant()))
                return notAnImage;

            if (file.Length > MaxBytes(_options.ProfilePictureMaxMB))
                return $"Image size must not exceed {_options.ProfilePictureMaxMB} MB";

            var header = new byte[12];
            int read;
            using (var stream = file.OpenReadStream())
            {
                read = await stream.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false);
            }
            if (!HasImageSignature(header, read))
                return notAnImage;

            return null;
        }

        // Certificate: any file type, but it must exist and respect the size limit
        public string? ValidateCertificate(IFormFile? file)
        {
            if (file is null || file.Length == 0)
                return "Please upload your certificate";

            if (file.Length > MaxBytes(_options.CertificateMaxMB))
                return $"Certificate size must not exceed {_options.CertificateMaxMB} MB";

            return null;
        }

        public async Task<string> SaveCertificateAsync(IFormFile file)
        {
            var folder = CertificatesFolder();
            if (!Directory.Exists(folder))
                Directory.CreateDirectory(folder);

            // Keep the original extension only when it is a plain one (e.g. ".pdf")
            var extension = Path.GetExtension(file.FileName);
            if (!Regex.IsMatch(extension, @"^\.[A-Za-z0-9]{1,10}$"))
                extension = string.Empty;

            var fileName = Guid.NewGuid() + extension.ToLowerInvariant();

            using (var stream = File.Create(Path.Combine(folder, fileName)))
            {
                await file.CopyToAsync(stream);
            }

            return fileName;
        }

        public void DeleteCertificate(string fileName)
        {
            var path = GetCertificatePath(fileName);
            if (path != null)
                File.Delete(path);
        }

        // Returns the full path, or null when the stored value is not an existing certificate file (e.g. the old text "MBBS")
        public string? GetCertificatePath(string? fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName))
                return null;

            // Never allow a path: only a bare file name inside the certificates folder
            var path = Path.Combine(CertificatesFolder(), Path.GetFileName(fileName));
            return File.Exists(path) ? path : null;
        }

        private string CertificatesFolder()
        {
            return Path.Combine(_environment.ContentRootPath, "App_Data", "Certificates");
        }

        private static long MaxBytes(int megabytes)
        {
            return (long)megabytes * 1024 * 1024;
        }

        // JPEG: FF D8 FF | PNG: 89 50 4E 47 0D 0A 1A 0A | WEBP: "RIFF" at 0 and "WEBP" at 8
        private static bool HasImageSignature(byte[] h, int length)
        {
            if (length >= 3 && h[0] == 0xFF && h[1] == 0xD8 && h[2] == 0xFF)
                return true;

            if (length >= 8 && h[0] == 0x89 && h[1] == 0x50 && h[2] == 0x4E && h[3] == 0x47
                && h[4] == 0x0D && h[5] == 0x0A && h[6] == 0x1A && h[7] == 0x0A)
                return true;

            if (length >= 12 && h[0] == 'R' && h[1] == 'I' && h[2] == 'F' && h[3] == 'F'
                && h[8] == 'W' && h[9] == 'E' && h[10] == 'B' && h[11] == 'P')
                return true;

            return false;
        }
    }
}
