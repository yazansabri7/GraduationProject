using ChatSystem.BLL.Interfaces;
using ChatSystem.BLL.Services;
using ChatSystem.DTO.DtoRequests;
using ChatSystem.DTO.DtoResponce;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using static Microsoft.EntityFrameworkCore.DbLoggerCategory.Database;
namespace ChatSystem.PL.Hubs
{
    [Authorize]
    public class ChatHub:Hub
    {
        private static readonly Dictionary<string, HashSet<string>> _connections = new();
        private readonly IMessageServices _messageServices;
        private readonly IDoctorServices _doctorServices;
        private readonly IPatientServices _patientServices;
        private readonly IChatServices _chatServices;
        private readonly ChatMessageSender _messageSender;
        public ChatHub(IMessageServices messageServices,IDoctorServices doctorServices,IPatientServices patientServices, IChatServices chatServices, ChatMessageSender messageSender)
        {
            _messageSender = messageSender;
            _messageServices = messageServices;
            _doctorServices = doctorServices;
            _patientServices = patientServices;
            _chatServices = chatServices;
        }
        public async Task<MessageResponce> SendMessage(int chatId, string content)
        {
            // 1. نجيب UserId من JWT
            var userId = Context.UserIdentifier;

            if (string.IsNullOrEmpty(userId))
            {
                throw new HubException("User is not authenticated.");
            }

            // 2. الإرسال والتنبيهات مشتركة مع الـ REST controllers
            var result = await _messageSender.SendAsync(
                chatId,
                userId,
                Context.User!,
                new MessageRequest { Content = content });

            if (!result.Success)
            {
                throw new HubException(result.Message);
            }

            // 3. إرجاع الرسالة للمرسل
            return result.Data!;
        }

        public async Task MarkMessagesAsRead(int chatId)
        {
            var userId = Context.UserIdentifier;

            if (string.IsNullOrEmpty(userId))
            {
                throw new HubException("User is not authenticated.");
            }

            var chat = await _chatServices.GetByIdAsync(chatId);

            if (!chat.Success || chat.Data == null)
            {
                throw new HubException("Chat does not exist.");
            }

            string? senderUserId = null;

            // التأكد أن المستخدم هو الدكتور أو المريض صاحب هذه الـ Chat
            if (Context.User?.IsInRole("Doctor") == true)
            {
                var doctorId = await _doctorServices.GetDoctorIdByUserId(userId);

                if (!doctorId.Success || chat.Data.DoctorId != doctorId.Data)
                {
                    throw new HubException("You are not allowed to access this chat.");
                }

                var patient = await _patientServices
                    .GetUserIdByPatientId(chat.Data.PatientId);

                if (patient.Success)
                {
                    senderUserId = patient.Data;
                }
            }
            else if (Context.User?.IsInRole("Patient") == true)
            {
                var patientId = await _patientServices.GetPatientIdByUserId(userId);

                if (!patientId.Success || chat.Data.PatientId != patientId.Data)
                {
                    throw new HubException("You are not allowed to access this chat.");
                }

                var doctor = await _doctorServices
                    .GetUserIdByDoctorId(chat.Data.DoctorId);

                if (doctor.Success)
                {
                    senderUserId = doctor.Data;
                }
            }
            else
            {
                throw new HubException("You are not allowed to access this chat.");
            }

            var result = await _messageServices
                .MarkMessagesAsReadAsync(chatId, userId);

            if (!result)
            {
                return;
            }

            // الرقم الجديد للرسائل غير المقروءة للمستخدم نفسه
            var unreadCountResult = await _messageServices
                .GetUnreadMessagesCountAsync(userId);

            if (unreadCountResult.Success)
            {
                await Clients.Caller
                    .SendAsync("UpdateUnreadCount", unreadCountResult.Data);
            }

            if (!string.IsNullOrEmpty(senderUserId))
            {
                await Clients.User(senderUserId)
                    .SendAsync("MessagesRead", new
                    {
                        ChatId = chatId,
                        ReadAt = DateTime.UtcNow
                    });
            }
        }


        public override async Task OnConnectedAsync()
        {
            var userId = Context.UserIdentifier;
            if (!string.IsNullOrEmpty(userId))
            {
                lock (_connections)
                {
                    if (!_connections.ContainsKey(userId))
                    {
                        _connections.Add(userId, new HashSet<string>());
                    }
                    _connections[userId].Add(Context.ConnectionId);
                }
                Console.WriteLine($"User Connected: {userId}");
            }

            

            await base.OnConnectedAsync();
        }

        public override async Task OnDisconnectedAsync(Exception? exception)
        {
            var userId = Context.UserIdentifier;

            if (!string.IsNullOrEmpty(userId)) {

                lock (_connections)
                {
                    if (_connections.ContainsKey(userId))
                    {
                        _connections[userId].Remove(Context.ConnectionId);
                        if (_connections[userId].Count == 0)
                        {
                            _connections.Remove(userId);
                            Console.WriteLine($"User {userId} is Offline");
                        }
                    }
                }
            }

            await base.OnDisconnectedAsync(exception);
        }
    }
}
