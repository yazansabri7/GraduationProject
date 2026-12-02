using ChatSystem.DTO.DtoResponce;
using ChatSystem.BLL.Interfaces;
using ChatSystem.BLL.Services;
using ChatSystem.DTO.DtoRequests;
using ChatSystem.PL.Hubs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using System.Security.Claims;

namespace ChatSystem.PL.Areas.Patient.Controller
{
    [Area("Patient")]
    [Route("api/[area]/[controller]")]
    [Authorize(Roles = "Patient")]

    [ApiController]
    public class ChatController : ControllerBase
    {
        private readonly IChatServices _chatServices;
        private readonly IPatientServices _petientServices;
        private readonly IMessageServices _messageServices;
        private readonly ChatMessageSender _messageSender;
        public ChatController(IChatServices chatServices, IPatientServices petientServices,IMessageServices messageServices, ChatMessageSender messageSender)
        {
            _messageSender = messageSender;
            _chatServices = chatServices;
            _petientServices = petientServices;
            _messageServices = messageServices;
        }
        [HttpGet]
        public async Task<IActionResult> GetMyChats()
        {
            var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (userId == null)
            {
                return Unauthorized(new ApiResponce<object> { Success = false, Message = "Unauthorized" });
            }
            var patientId = await _petientServices.GetPatientIdByUserId(userId);
            if (!patientId.Success)
            {
                return NotFound(patientId);
            }
            var result = await _chatServices.GetByPatientIdAsync(patientId.Data,userId);
            return Ok(result);
        }


        [HttpGet("{chatId}/Messages")]
        public async Task<IActionResult> GetMessages(int chatId, [FromQuery] int? before = null, [FromQuery] int take = 50)
        {
            var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

            if (userId == null)
            {
                return Unauthorized(new ApiResponce<object> { Success = false, Message = "Unauthorized" });
            }

            var patientId =
                await _petientServices.GetPatientIdByUserId(userId);

            if (!patientId.Success)
            {
                return NotFound(patientId);
            }

            var result =
                await _messageServices
                    .GetByChatIdForPatientAsync(
                        chatId,
                        patientId.Data,
                        userId,
                        before,
                        take);

            return Ok(result);
        }




        [HttpPost("{chatId}")]
        [EnableRateLimiting("messages")]
        public async Task<IActionResult> CreateMessages(int chatId, [FromBody] MessageRequest request)
        {
            var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

            if (userId == null)
            {
                return Unauthorized(new ApiResponce<object> { Success = false, Message = "Unauthorized" });
            }

            var result = await _messageSender.SendAsync(chatId, userId, User, request);
            return result.Success ? Ok(result) : BadRequest(result);
        }
    }
}
