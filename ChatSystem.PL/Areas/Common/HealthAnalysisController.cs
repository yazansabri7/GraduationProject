using ChatSystem.BLL.Interfaces;
using ChatSystem.DTO.DtoResponce;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using System.Security.Claims;

namespace ChatSystem.PL.Areas.Common
{
    [Route("api/[controller]")]
    [ApiController]
    public class HealthAnalysisController : ControllerBase
    {
        private readonly IHealthAnalysisService _healthAnalysisService;
        private readonly ILogger<HealthAnalysisController> _logger;

        public HealthAnalysisController(
            IHealthAnalysisService healthAnalysisService,
            ILogger<HealthAnalysisController> logger)
        {
            _healthAnalysisService = healthAnalysisService;
            _logger = logger;
        }

        [HttpPost("my/analyze")]
        [EnableRateLimiting("ai")]
        [Authorize(Roles = "Patient")]
        public async Task<IActionResult> AnalyzeMyReadings([FromQuery] bool force = false)
        {
            var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (userId is null)
            {
                return Unauthorized(new ApiResponce<object> { Success = false, Message = "Unauthorized" });
            }

            ApiResponce<HealthAnalysisResponse> result;
            try
            {
                result = await _healthAnalysisService.AnalyzeMyReadingsAsync(userId, force, HttpContext.RequestAborted);
            }
            catch (OperationCanceledException) when (HttpContext.RequestAborted.IsCancellationRequested)
            {
                _logger.LogInformation("Client cancelled the AI analysis request");
                return StatusCode(499, new ApiResponce<object> { Success = false, Message = "The request was cancelled." });
            }

            if (!result.Success)
            {
                return BadRequest(result);
            }

            return Ok(result);
        }

        [HttpGet("my/history")]
        [Authorize(Roles = "Patient")]
        public async Task<IActionResult> GetMyHistory([FromQuery] int take = 10)
        {
            if (take < 1 || take > 50)
            {
                return BadRequest(new ApiResponce<object> { Success = false, Message = "take must be between 1 and 50" });
            }

            var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (userId is null)
            {
                return Unauthorized(new ApiResponce<object> { Success = false, Message = "Unauthorized" });
            }

            var result = await _healthAnalysisService.GetMyHistoryAsync(userId, take);
            if (!result.Success)
            {
                return BadRequest(result);
            }

            return Ok(result);
        }

        [HttpPost("patient/{patientId}/analyze")]
        [EnableRateLimiting("ai")]
        [Authorize(Roles = "Doctor")]
        public async Task<IActionResult> AnalyzePatient(
            [FromRoute] int patientId,
            [FromQuery] bool force = false)
        {
            var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (userId is null)
            {
                return Unauthorized(new ApiResponce<object> { Success = false, Message = "Unauthorized" });
            }

            ApiResponce<HealthAnalysisResponse> result;
            try
            {
                result = await _healthAnalysisService.AnalyzePatientForDoctorAsync(userId, patientId, force, HttpContext.RequestAborted);
            }
            catch (OperationCanceledException) when (HttpContext.RequestAborted.IsCancellationRequested)
            {
                _logger.LogInformation("Client cancelled the AI analysis request");
                return StatusCode(499, new ApiResponce<object> { Success = false, Message = "The request was cancelled." });
            }

            if (!result.Success)
            {
                return BadRequest(result);
            }

            return Ok(result);
        }

        [HttpGet("patient/{patientId}/history")]
        [Authorize(Roles = "Doctor")]
        public async Task<IActionResult> GetPatientHistory([FromRoute] int patientId, [FromQuery] int take = 10)
        {
            if (take < 1 || take > 50)
            {
                return BadRequest(new ApiResponce<object> { Success = false, Message = "take must be between 1 and 50" });
            }

            var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (userId is null)
            {
                return Unauthorized(new ApiResponce<object> { Success = false, Message = "Unauthorized" });
            }

            var result = await _healthAnalysisService.GetPatientHistoryForDoctorAsync(userId, patientId, take);
            if (!result.Success)
            {
                return BadRequest(result);
            }

            return Ok(result);
        }
    }
}
