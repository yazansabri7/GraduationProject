using ChatSystem.BLL.Interfaces;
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

        public AdminController(IAdminService adminService, IDoctorServices doctorServices)
        {
            _adminService = adminService;
            _doctorServices = doctorServices;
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
