using ChatSystem.BLL.Services;
using ChatSystem.DTO.DtoResponce;
using ChatSystem.BLL.Interfaces;
using ChatSystem.DTO.DtoRequests;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using System.Security.Claims;

namespace ChatSystem.PL.Areas.Identity
{
    [Route("api/[controller]")]
    [ApiController]
    public class AccountController : ControllerBase
    {
        private readonly IAuthService _authService;
        private readonly IConfiguration _configuration;
        public AccountController(IAuthService authService, IConfiguration configuration)
        {
            _authService = authService;
            _configuration = configuration;
        }

        [HttpPost("RegisterDoctor")]
        [EnableRateLimiting("auth")]
        [Consumes("multipart/form-data")]
        public async Task<IActionResult> RegisterDoctor([FromForm] RegisterDoctorRequest registerDto)
        {
            var result = await _authService.RegisterDoctor(registerDto , Request);
            if (!result.Success)
            {
                return BadRequest(result);
            }
            return Ok(result);
        }
        [HttpPost("ResubmitDoctorCertificate")]
        [EnableRateLimiting("auth")]
        [Consumes("multipart/form-data")]
        public async Task<IActionResult> ResubmitDoctorCertificate([FromForm] ResubmitDoctorCertificateRequest request)
        {
            var result = await _authService.ResubmitDoctorCertificateAsync(request);
            if (!result.Success)
            {
                return BadRequest(result);
            }
            return Ok(result);
        }
        [HttpPost("ResendConfirmationEmail")]
        [EnableRateLimiting("auth")]
        public async Task<IActionResult> ResendConfirmationEmail([FromBody] ResendConfirmationEmailRequest request)
        {
            var result = await _authService.ResendConfirmationEmailAsync(request, Request);
            if (!result.Success)
            {
                return BadRequest(result);
            }
            return Ok(result);
        }
        [HttpPost("Logout")]
        [Authorize]
        public async Task<IActionResult> Logout()
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (userId == null)
            {
                return Unauthorized(new ApiResponce<object> { Success = false, Message = "Unauthorized" });
            }
            var result = await _authService.LogoutAsync(userId);
            if (!result.Success)
            {
                return BadRequest(result);
            }
            return Ok(result);
        }
        [HttpPost("Login")]
        [EnableRateLimiting("auth")]
        public async Task<IActionResult> Login([FromBody] LoginRequest loginDto)
        {
            var result = await _authService.Login(loginDto);
            if (!result.Success)
            {
                return BadRequest(result);
            }
            return Ok(result);
        }
        [HttpGet("ConfirmEmail")]
        public async Task<IActionResult> ConfirmEmail([FromQuery] string token, [FromQuery] string userId)
        {
            // Opened in a browser from the e-mail link: a small page instead of JSON
            var result = await _authService.ConfirmEmailAsync(token, userId);
            if (!result)
            {
                return new ContentResult
                {
                    StatusCode = StatusCodes.Status400BadRequest,
                    ContentType = "text/html; charset=utf-8",
                    Content = EmailTemplates.ResultPage(
                        EmailKind.Danger,
                        "Email confirmation failed",
                        "Failed to confirm email. The link is invalid or has expired. You can request a new confirmation link from the app.")
                };
            }
            return new ContentResult
            {
                ContentType = "text/html; charset=utf-8",
                Content = EmailTemplates.ResultPage(
                    EmailKind.Success,
                    "Email confirmed",
                    "Email confirmed successfully. You can now log in.",
                    "Log in",
                    _configuration["App:FrontendUrl"])
            };
        }

        [HttpPost("RegisterPatient")]
        [EnableRateLimiting("auth")]
        public async Task<IActionResult> RegisterPatient([FromBody] RegisterPatientRequest registerDto)
        {
            var result = await _authService.RegisterPatient(registerDto, Request);
            if (!result.Success)
            {
                return BadRequest(result);
            }
            return Ok(result);
        }
        [HttpPost("SendCode")]
        [EnableRateLimiting("auth")]
        public async Task<IActionResult> SendCode([FromBody] ForgetPasswordRequest request)
        {
            var result = await _authService.ForgetPasswordAsync(request);
            if (!result.Success)
            {
                return BadRequest(result);
            }
            return Ok(result);
        }

        [HttpPatch("ResetPassword")]
        [EnableRateLimiting("auth")]
        public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequest request)
        {
            var result = await _authService.ResetPasswordAsync(request);
            if (!result.Success)
            {
                return BadRequest(result);
            }
            return Ok(result);
        }
        [HttpPost("ProfilePicture")]
        [Authorize]
        public async Task<IActionResult> UploadProfilePicture([FromForm] UploadProfilePictureRequest request)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (userId == null)
            {
                return Unauthorized(new ApiResponce<object> { Success = false, Message = "Unauthorized" });
            }
            var response = await _authService.UploadProfilePictureAsync(request.File, userId);
            if(!response.Success)
            {
                return BadRequest(response);
            }
            return Ok(response);
        }
        [HttpDelete("ProfilePicture")]
        [Authorize]
        public async Task<IActionResult> DeleteProfilePicture()
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (userId == null)
            {
                return Unauthorized(new ApiResponce<object> { Success = false, Message = "Unauthorized" });
            }
            var response = await _authService.DeleteProfilePictureAsync(userId);
            if (!response.Success)
            {
                return BadRequest(response);
            }
            return Ok(response);
        }
        [HttpPatch("RefreshToken")]
        [EnableRateLimiting("auth")]
        public async Task<IActionResult> RefreshToken([FromBody] TokenApiRequest request)
        {
            var response = await _authService.RefreshTokenAsync(request);
            if (!response.Success)
            {
                return BadRequest(response);
            }
            return Ok(response);
        }
    }
}
