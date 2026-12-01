using Microsoft.AspNetCore.Http;
using System;
using System.Collections.Generic;
using System.Text;

namespace ChatSystem.BLL.Interfaces
{
    public interface IFileService
    {
        Task<string?> UploadAsync(IFormFile file , string folder);
        Task DeleteAsync(string folder , string fileName);

        // Validation: returns an error message, or null when the file is valid
        Task<string?> ValidateProfilePictureAsync(IFormFile? file);
        string? ValidateCertificate(IFormFile? file);

        // Certificates are stored outside wwwroot (App_Data/Certificates)
        Task<string> SaveCertificateAsync(IFormFile file);
        void DeleteCertificate(string fileName);
        string? GetCertificatePath(string? fileName);
    }
}
