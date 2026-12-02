using ChatSystem.DTO.DtoResponce;
using ChatSystem.BLL.Interfaces;
using ChatSystem.DTO.DtoRequests;
using ChatSystem.PL.Hubs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using System.Security.Claims;

namespace ChatSystem.PL.Areas.Doctor.Controller
{
    [Area("Doctor")]
    [Route("api/[area]/[controller]")]
    [ApiController]
    [Authorize(Roles = "Doctor")]
    public class ChatController : ControllerBase
    {
        private readonly IChatServices _chatServices;
        private readonly IDoctorServices _doctorServices;
        private readonly IMessageServices _messageServices;
        private readonly ChatMessageSender _messageSender;

        public ChatController(
            IChatServices chatServices,
            IDoctorServices doctorServices,
            IMessageServices messageServices,
            ChatMessageSender messageSender)
        {
            _messageSender = messageSender;
            _chatServices = chatServices;
            _doctorServices = doctorServices;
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

            var doctorId = await _doctorServices.GetDoctorIdByUserId(userId);


            if (!doctorId.Success)
            {
                return NotFound(doctorId);
            }

            var result =
                await _chatServices.GetByDoctorIdAsync(doctorId.Data, userId);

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

            var doctorId =
                await _doctorServices.GetDoctorIdByUserId(userId);

            if (!doctorId.Success)
            {
                return NotFound(doctorId);
            }

            var result =
                await _messageServices.GetByChatIdForDoctorAsync(
                    chatId,
                    doctorId.Data,
                    userId,
                    before,
                    take);

            return Ok(result);
        }

        [HttpPost("{chatId}/Messages")]
        [EnableRateLimiting("messages")]
        public async Task<IActionResult> CreateMessage(int chatId, [FromBody] MessageRequest request) {
        var userId=User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (userId == null) {
            return Unauthorized(new ApiResponce<object> { Success = false, Message = "Unauthorized" });
            }
            var result = await _messageSender.SendAsync(chatId, userId, User, request);
            return result.Success ? Ok(result) : BadRequest(result);
        }



    }
}