using ChatSystem.DTO.DtoResponce;
using ChatSystem.BLL.Interfaces;
using ChatSystem.BLL.Services;
using ChatSystem.DTO.DtoRequests;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace ChatSystem.PL.Areas.Patient.Controller
{
    [Route("api/[controller]")]
    [ApiController]
    
    public class ReadingsController : ControllerBase
    {
        private readonly IReadingService _readingService;

        public ReadingsController(IReadingService readingService)
        {
            _readingService = readingService;
        }
        [HttpGet("my")]
        [Authorize(Roles = "Patient")]
        public async Task<IActionResult> GetReadings([FromQuery] int page = 1, [FromQuery] int pageSize = 50)
        {
            var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (userId is null)
            {
                return Unauthorized(new ApiResponce<object> { Success = false, Message = "Unauthorized" });
            }
            var result = await _readingService.GetReadingsAsync(userId, page, pageSize);
            if (!result.Success)
            {
                return BadRequest(result);
            }

            return Ok(result);
        }
        [HttpPost("my")]
        [Authorize(Roles = "Patient")]
        public async Task<IActionResult> AddReading([FromBody] ReadingRequest request)
        {
            var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (userId is null)
            {
                return Unauthorized(new ApiResponce<object> { Success = false, Message = "Unauthorized" });
            }

            var result = await _readingService.AddReadingAsync(request, userId);
            if (!result.Success)
            {
                return BadRequest(result);
            }

            return Ok(result);
        }
        [HttpPatch("my/{readingId}")]
        [Authorize(Roles = "Patient")]
        public async Task<IActionResult> UpdateReading([FromBody] UpdateReadingRequest request , [FromRoute] int readingId)
        {
            var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (userId is null)
            {
                return Unauthorized(new ApiResponce<object> { Success = false, Message = "Unauthorized" });
            }
            var result = await _readingService.UpdateReadingAsync(request , userId , readingId);
            if (!result.Success)
            {
                return BadRequest(result);
            }
            return Ok(result);
        }
        [HttpDelete("my/{readingId}")]
        [Authorize(Roles = "Patient")]
        public async Task<IActionResult> DeleteReading([FromRoute] int readingId)
        {
            var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (userId is null)
            {
                return Unauthorized(new ApiResponce<object> { Success = false, Message = "Unauthorized" });
            }
            var result = await _readingService.DeleteReadingAsync(userId, readingId);
            if (!result.Success)
            {
                return BadRequest(result);
            }
            return Ok(result);
        }
        [HttpGet("patient/{patientId}")]
        [Authorize(Roles = "Doctor")]
        public async Task<IActionResult> GetReadingForDoctor([FromRoute] int patientId, [FromQuery] int page = 1, [FromQuery] int pageSize = 50)
        {
            var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (userId is null)
            {
                return Unauthorized(new ApiResponce<object> { Success = false, Message = "Unauthorized" });
            }
            var result = await _readingService.GetReadingForDoctorAsync(patientId, userId, page, pageSize);
            if (!result.Success)
            {
                return BadRequest(result);
            }
            return Ok(result);
        }
    }
}
