using ChatSystem.BLL.Interfaces;
using ChatSystem.DAL.Models;
using ChatSystem.DTO.DtoRequests;
using ChatSystem.DTO.DtoResponce;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using System.Security.Claims;

namespace ChatSystem.PL.Hubs
{
    // Shared send-message logic used by ChatHub and the Doctor/Patient ChatControllers
    public class ChatMessageSender
    {
        private const int NotificationPreviewLength = 100;

        private readonly IMessageServices _messageServices;
        private readonly IDoctorServices _doctorServices;
        private readonly IPatientServices _patientServices;
        private readonly IChatServices _chatServices;
        private readonly INotificationService _notificationService;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IHubContext<ChatHub> _hubContext;
        private readonly ILogger<ChatMessageSender> _logger;

        public ChatMessageSender(
            IMessageServices messageServices,
            IDoctorServices doctorServices,
            IPatientServices patientServices,
            IChatServices chatServices,
            INotificationService notificationService,
            UserManager<ApplicationUser> userManager,
            IHubContext<ChatHub> hubContext,
            ILogger<ChatMessageSender> logger)
        {
            _logger = logger;
            _messageServices = messageServices;
            _doctorServices = doctorServices;
            _patientServices = patientServices;
            _chatServices = chatServices;
            _notificationService = notificationService;
            _userManager = userManager;
            _hubContext = hubContext;
        }

        public async Task<ApiResponce<MessageResponce>> SendAsync(
            int chatId,
            string userId,
            ClaimsPrincipal user,
            MessageRequest request)
        {
            var chat = await _chatServices.GetByIdAsync(chatId);

            if (!chat.Success || chat.Data == null)
            {
                return Fail("Chat does not exist.");
            }

            string? receiverUserId;
            ApiResponce<MessageResponce> result;

            if (user.IsInRole("Doctor"))
            {
                var doctorId = await _doctorServices.GetDoctorIdByUserId(userId);

                if (!doctorId.Success)
                {
                    return Fail("Doctor not found.");
                }

                result = await _messageServices.CreateAsyncForDoctor(
                    chatId, doctorId.Data, userId, request);

                if (!result.Success)
                {
                    return result;
                }

                var patientUserId = await _patientServices
                    .GetUserIdByPatientId(chat.Data.PatientId);

                receiverUserId = patientUserId.Success ? patientUserId.Data : null;
            }
            else if (user.IsInRole("Patient"))
            {
                var patientId = await _patientServices.GetPatientIdByUserId(userId);

                if (!patientId.Success)
                {
                    return Fail("Patient not found.");
                }

                result = await _messageServices.CreateAsyncForPatient(
                    chatId, patientId.Data, userId, request);

                if (!result.Success)
                {
                    return result;
                }

                var doctorUserId = await _doctorServices
                    .GetUserIdByDoctorId(chat.Data.DoctorId);

                receiverUserId = doctorUserId.Success ? doctorUserId.Data : null;
            }
            else
            {
                return Fail("Invalid user role.");
            }

            // The message is already saved: a delivery/notification failure must not look like a failed send
            try
            {
                if (receiverUserId == null)
                {
                    _logger.LogWarning("Message {MessageId} saved but the receiver was not found.", result.Data?.Id);
                    return result;
                }

                // Real-time message + unread count for the receiver
                await _hubContext.Clients.User(receiverUserId)
                    .SendAsync("ReceiveMessage", result.Data);

                var unreadCountResult =
                    await _messageServices.GetUnreadMessagesCountAsync(receiverUserId);

                if (unreadCountResult.Success)
                {
                    await _hubContext.Clients.User(receiverUserId)
                        .SendAsync("UpdateUnreadCount", unreadCountResult.Data);
                }

                // Tell both sides to move this chat to the top of their list
                var lastMessage = result.Data!.Content.Length > NotificationPreviewLength
                    ? result.Data.Content[..NotificationPreviewLength]
                    : result.Data.Content;

                foreach (var chatUserId in new[] { userId, receiverUserId })
                {
                    await _hubContext.Clients.User(chatUserId).SendAsync("ChatUpdated", new
                    {
                        ChatId = chatId,
                        LastMessage = lastMessage,
                        LastMessageSenderId = userId,
                        LastMessageAt = result.Data.CreatedAt,
                        UnreadMessagesCount = await _messageServices
                            .GetUnreadMessagesCountByChatAsync(chatId, chatUserId)
                    });
                }

                // Persisted notification (one unread notification per chat)
                var sender = await _userManager.FindByIdAsync(userId);
                var content = result.Data!.Content;

                await _notificationService.CreateOrUpdateUnreadAsync(
                    new CreateNotificationRequest
                    {
                        UserId = receiverUserId,
                        ActorUserId = userId,
                        Type = NotificationType.NewMessage,
                        Title = $"New message from {sender?.FullName}",
                        Message = content.Length > NotificationPreviewLength
                            ? content[..NotificationPreviewLength]
                            : content,
                        ReferenceId = chatId
                    });
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex,
                    "Message {MessageId} saved but real-time delivery or notification failed.",
                    result.Data?.Id);
            }

            return result;
        }

        private static ApiResponce<MessageResponce> Fail(string message)
        {
            return new ApiResponce<MessageResponce>
            {
                Success = false,
                Message = message
            };
        }
    }
}
