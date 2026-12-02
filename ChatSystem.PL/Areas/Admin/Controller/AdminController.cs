using ChatSystem.BLL.Interfaces;
using ChatSystem.BLL.Services;
using ChatSystem.DAL.Models;
using ChatSystem.DTO.DtoRequests;
using ChatSystem.DTO.DtoResponce;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace ChatSystem.PL.Areas.Admin.Controller
{
    [Area("Admin")]
    [Route("api/[area]/[controller]")]
    [ApiController]
    [Authorize(Roles = "Admin")]
    public class AdminController : ControllerBase
    {
        private readonly IAdminService _adminService;
        private readonly IDoctorServices _doctorServices;
        private readonly IDoctorPatientServices _doctorPatientServices;

        public AdminController(IAdminService adminService, IDoctorServices doctorServices, IDoctorPatientServices doctorPatientServices)
        {
            _adminService = adminService;
            _doctorServices = doctorServices;
            _doctorPatientServices = doctorPatientServices;
        }
        [HttpGet("doctors/{doctorId}/certificate")]
        public async Task<IActionResult> DownloadDoctorCertificate([FromRoute] int doctorId)
        {
            var response = await _doctorServices.GetCertificateByDoctorIdAsync(doctorId);
            if (!response.Success)
            {
                return NotFound(response);
            }

            await _adminService.LogCertificateDownloadAsync(doctorId);
            return PhysicalFile(response.Data!.FilePath, response.Data.ContentType, response.Data.DownloadName);
        }
        // 404 for a missing doctor/user, 400 for everything else
        private IActionResult ErrorResult<T>(ApiResponce<T> response)
        {
            return response.Message == AdminService.DoctorNotFoundMessage || response.Message == AdminService.UserNotFoundMessage
                ? NotFound(response)
                : BadRequest(response);
        }
        [HttpGet("stats")]
        public async Task<IActionResult> GetStats()
        {
            return Ok(await _adminService.GetStatsAsync());
        }
        [HttpGet("users")]
        public async Task<IActionResult> GetUsers([FromQuery] string? role, [FromQuery] string? search, [FromQuery] string? status, [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
        {
            var response = await _adminService.GetUsersAsync(role, search, status, page, pageSize, Request);
            return response.Success ? Ok(response) : ErrorResult(response);
        }
        [HttpGet("audit-logs")]
        public async Task<IActionResult> GetAuditLogs([FromQuery] string? action, [FromQuery] string? actorUserId, [FromQuery] string? targetUserId, [FromQuery] string? search, [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
        {
            var response = await _adminService.GetAuditLogsAsync(action, actorUserId, targetUserId, search, from, to, page, pageSize);
            return response.Success ? Ok(response) : ErrorResult(response);
        }
        [HttpGet("users/{userId}")]
        public async Task<IActionResult> GetUserDetails([FromRoute] string userId)
        {
            var response = await _adminService.GetUserDetailsAsync(userId, Request);
            return response.Success ? Ok(response) : ErrorResult(response);
        }
        [HttpPost("users/{userId}/block")]
        public async Task<IActionResult> BlockUser([FromRoute] string userId, [FromBody] UserReasonRequest request)
        {
            var adminUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(adminUserId))
            {
                return Unauthorized(new ApiResponce<object> { Success = false, Message = "Unauthorized" });
            }
            var response = await _adminService.BlockUserAsync(userId, adminUserId, request.Reason);
            return response.Success ? Ok(response) : ErrorResult(response);
        }
        [HttpPost("users/{userId}/unblock")]
        public async Task<IActionResult> UnblockUser([FromRoute] string userId)
        {
            var adminUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(adminUserId))
            {
                return Unauthorized(new ApiResponce<object> { Success = false, Message = "Unauthorized" });
            }
            var response = await _adminService.UnblockUserAsync(userId, adminUserId);
            return response.Success ? Ok(response) : ErrorResult(response);
        }
        [HttpDelete("users/{userId}")]
        public async Task<IActionResult> DeleteUser([FromRoute] string userId, [FromBody] UserReasonRequest request)
        {
            var adminUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(adminUserId))
            {
                return Unauthorized(new ApiResponce<object> { Success = false, Message = "Unauthorized" });
            }
            var response = await _adminService.DeleteUserAsync(userId, adminUserId, request.Reason);
            return response.Success ? Ok(response) : ErrorResult(response);
        }
        [HttpPost("users/{userId}/restore")]
        public async Task<IActionResult> RestoreUser([FromRoute] string userId)
        {
            var adminUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(adminUserId))
            {
                return Unauthorized(new ApiResponce<object> { Success = false, Message = "Unauthorized" });
            }
            var response = await _adminService.RestoreUserAsync(userId, adminUserId);
            return response.Success ? Ok(response) : ErrorResult(response);
        }
        [HttpPost("doctors")]
        [Consumes("multipart/form-data")]
        public async Task<IActionResult> AddDoctor([FromForm] AddDoctorRequest request)
        {
            var adminUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(adminUserId))
            {
                return Unauthorized(new ApiResponce<object> { Success = false, Message = "Unauthorized" });
            }
            var response = await _adminService.AddDoctorAsync(request, adminUserId);
            return response.Success ? Ok(response) : ErrorResult(response);
        }
        [HttpPatch("doctors/{doctorId}")]
        public async Task<IActionResult> UpdateDoctor([FromRoute] int doctorId, [FromBody] UpdateDoctorRequest request)
        {
            var response = await _adminService.UpdateDoctorAsync(doctorId, request);
            return response.Success ? Ok(response) : ErrorResult(response);
        }
        [HttpGet("doctors")]
        public async Task<IActionResult> GetDoctors([FromQuery] DoctorApprovalStatus status = DoctorApprovalStatus.Pending)
        {
            var response = await _adminService.GetDoctorsByStatusAsync(status, Request);
            return Ok(response);
        }
        [HttpPost("doctors/{doctorId}/approve")]
        public async Task<IActionResult> ApproveDoctor([FromRoute] int doctorId)
        {
            var adminUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(adminUserId))
            {
                return Unauthorized(new ApiResponce<object> { Success = false, Message = "Unauthorized" });
            }
            var response = await _adminService.ApproveDoctorAsync(doctorId, adminUserId);
            if (!response.Success)
            {
                return response.Message == AdminService.DoctorNotFoundMessage ? NotFound(response) : BadRequest(response);
            }
            return Ok(response);
        }
        [HttpPost("doctors/{doctorId}/reject")]
        public async Task<IActionResult> RejectDoctor([FromRoute] int doctorId, [FromBody] RejectDoctorRequest request)
        {
            var adminUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(adminUserId))
            {
                return Unauthorized(new ApiResponce<object> { Success = false, Message = "Unauthorized" });
            }
            var response = await _adminService.RejectDoctorAsync(doctorId, adminUserId, request.Reason);
            if (!response.Success)
            {
                return response.Message == AdminService.DoctorNotFoundMessage ? NotFound(response) : BadRequest(response);
            }
            return Ok(response);
        }
        [HttpDelete("doctors/{doctorId}/patients/{patientId}")]
        public async Task<IActionResult> UnlinkDoctorPatient([FromRoute] int doctorId, [FromRoute] int patientId)
        {
            var adminUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(adminUserId))
            {
                return Unauthorized(new ApiResponce<object> { Success = false, Message = "Unauthorized" });
            }
            var response = await _doctorPatientServices.UnlinkAsync(doctorId, patientId, adminUserId, UnlinkedBy.Admin);
            if (!response.Success)
            {
                return response.Message == DoctorPatientServices.NotConnectedMessage ? NotFound(response) : BadRequest(response);
            }
            return Ok(response);
        }
        [HttpGet("profile")]
        public async Task<IActionResult> GetAdminProfile()
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if(string.IsNullOrEmpty(userId))
            {
                return Unauthorized(new ApiResponce<object> { Success = false, Message = "Unauthorized" });
            }
            var response = await _adminService.GetAdminProfileAsync(userId,Request);
            if (!response.Success)
            {
                return BadRequest(response);
            }
            return Ok(response);
        }
        [HttpPost("profile")]
        public async Task<IActionResult> UpdateAdminProfile([FromBody] UpdateAdminProfileRequest request)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
            {
                return Unauthorized(new ApiResponce<object> { Success = false, Message = "Unauthorized" });
            }

            var response = await _adminService.UpdateAdminProfileAsync(userId, request);
            if (!response.Success)
            {
                return BadRequest(response);
            }

            return Ok(response);
        }
    }
}
