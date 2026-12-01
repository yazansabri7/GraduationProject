namespace ChatSystem.BLL.Services
{
    public class FileUploadOptions
    {
        public const string SectionName = "FileUpload";

        public int ProfilePictureMaxMB { get; set; } = 2;

        public int CertificateMaxMB { get; set; } = 5;
    }
}
