using ChatSystem.DTO.DtoResponce;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using ChatSystem.BLL.Interfaces;
using ChatSystem.BLL.Services;
using System.Security.Claims;
using ChatSystem.DTO.DtoRequests;

namespace ChatSystem.PL.Areas.Doctor.Controller
{
    [Area("Doctor")]
    [Route("api/[area]/[controller]")]
    [ApiController]
    [Authorize(Roles = "Doctor")]
    public class DoctorController : ControllerBase
    {
        private readonly IDoctorServices _doctorServices;
        private readonly IDoctorPatientServices _doctorPatientServices;
        public DoctorController(IDoctorServices doctorServices, IDoctorPatientServices doctorPatientServices)
        {
            _doctorServices = doctorServices;
            _doctorPatientServices = doctorPatientServices;
        }

        [HttpGet("certificate")]
        public async Task<IActionResult> DownloadMyCertificate()
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
            {
                return Unauthorized(new ApiResponce<object> { Success = false, Message = "Unauthorized" });
            }

            var response = await _doctorServices.GetMyCertificateAsync(userId);
            if (!response.Success)
            {
                return NotFound(response);
            }

            return PhysicalFile(response.Data!.FilePath, response.Data.ContentType, response.Data.DownloadName);
        }

        [HttpGet("MyPatients")]
        public async Task<IActionResult> GetMyPatients()
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
            {
                return Unauthorized(new ApiResponce<object> { Success = false, Message = "Unauthorized" });
            }

            var response = await _doctorServices.GetMyPatient(userId, Request);
            if (!response.Success)
            {
                return BadRequest(response);
            }

            return Ok(response);
        }
        [HttpDelete("MyPatients/{patientId}")]
        public async Task<IActionResult> RemovePatient([FromRoute] int patientId)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
            {
                return Unauthorized(new ApiResponce<object> { Success = false, Message = "Unauthorized" });
            }

            var doctorResponse = await _doctorServices.GetDoctorIdByUserId(userId);
            if (!doctorResponse.Success)
            {
                return NotFound(doctorResponse);
            }

            var response = await _doctorPatientServices.UnlinkAsync(doctorResponse.Data, patientId, userId, UnlinkedBy.Doctor);
            if (!response.Success)
            {
                return response.Message == DoctorPatientServices.NotConnectedMessage ? NotFound(response) : BadRequest(response);
            }

            return Ok(response);
        }
        [HttpGet("PatientDetails/{patientId}")]
        public async Task<IActionResult> GetPatientDetails([FromRoute] int patientId)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
            {
                return Unauthorized(new ApiResponce<object> { Success = false, Message = "Unauthorized" });
            }

            var response = await _doctorServices.GetPatientDetailsAsync(userId, patientId, Request);
            if (!response.Success)
            {
                return BadRequest(response);
            }

            return Ok(response);
        }

        [HttpGet("profile")]
        public async Task<IActionResult> GetDoctorProfile()
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
            {
                return Unauthorized(new ApiResponce<object> { Success = false, Message = "Unauthorized" });
            }

            var response = await _doctorServices.GetDoctorProfileAsync(userId, Request);
            if (!response.Success)
            {
                return BadRequest(response);
            }

            return Ok(response);
        }
        [HttpPost("profile")]
        public async Task<IActionResult> UpdateDoctorProfile([FromBody] UpdateDoctorProfileRequest request)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
            {
                return Unauthorized(new ApiResponce<object> { Success = false, Message = "Unauthorized" });
            }

            var response = await _doctorServices.UpdateDoctorProfileAsync(userId, request);
            if (!response.Success)
            {
                return BadRequest(response);
            }

            return Ok(response);
        }
    }
}
