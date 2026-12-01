using ChatSystem.BLL.Interfaces;
using ChatSystem.BLL.Services;
using ChatSystem.DAL.Models;
using ChatSystem.DTO.DtoRequests;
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

            return PhysicalFile(response.Data!.FilePath, response.Data.ContentType, response.Data.DownloadName);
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
                return Unauthorized();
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
                return Unauthorized();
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
                return Unauthorized();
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
                return Unauthorized();
            }
            var response = await _adminService.GetAdminProfileAsync(userId,Request);
            if (!response.Success)
            {
                return BadRequest(response.Message);
            }
            return Ok(response);
        }
        [HttpPost("profile")]
        public async Task<IActionResult> UpdateAdminProfile([FromBody] UpdateAdminProfileRequest request)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
            {
                return Unauthorized();
            }

            var response = await _adminService.UpdateAdminProfileAsync(userId, request);
            if (!response.Success)
            {
                return BadRequest(response.Message);
            }

            return Ok(response);
        }
    }
}
