using ChatSystem.BLL.Interfaces;
using ChatSystem.DAL.Models;
using ChatSystem.DAL.Repository.Classes;
using ChatSystem.DAL.Repository.Interfaces;
using ChatSystem.DAL.Transaction.Interface;
using ChatSystem.DTO.DtoRequests;
using ChatSystem.DTO.DtoResponce;
using Mapster;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Text;

namespace ChatSystem.BLL.Services
{
    public class MessageServices : IMessageServices
    {
        private readonly IChatRepository _chatRepository;
        private readonly IMessageRepository _messageRepository;
        private readonly IUnitOfWork _unitOfWork;
        private readonly IPatientRepository _patientRepository;
        private readonly IDoctorRepository _doctorRepository;
        private readonly INotificationService _notificationService;
        private readonly IDoctorPatientRepository _doctorPatientRepository;
        private readonly ILogger<MessageServices> _logger;

        public MessageServices(
            IChatRepository chatRepository,
            IMessageRepository messageRepository,
            IPatientRepository patientRepository,
            IDoctorRepository doctorRepository,
            INotificationService notificationService,
            IDoctorPatientRepository doctorPatientRepository,
            IUnitOfWork unitOfWork,
            ILogger<MessageServices> logger)
        {
            _logger = logger;
            _doctorPatientRepository = doctorPatientRepository;
            _chatRepository = chatRepository;
            _messageRepository = messageRepository;
            _patientRepository = patientRepository;
            _doctorRepository = doctorRepository;
            _notificationService = notificationService;
            _unitOfWork = unitOfWork;
        }


        private const int MaxMessageLength = 2000;

        // Trim the content and return an error message when it is invalid
        private static string? ValidateContent(MessageRequest request)
        {
            var content = request?.Content?.Trim();

            if (string.IsNullOrWhiteSpace(content))
            {
                return "Message cannot be empty";
            }

            if (content.Length > MaxMessageLength)
            {
                return "Message is too long (max 2000 characters)";
            }

            request!.Content = content;
            return null;
        }

        public async Task<ApiResponce<MessageResponce>> CreateAsyncForDoctor(
    int chatId,
    int doctorId,
    string userId,
    MessageRequest request)
        {
            var chat = await _chatRepository.GetByIdAsync(chatId);

            if (chat == null)
            {
                return new ApiResponce<MessageResponce>
                {
                    Success = false,
                    Message = "Chat does not exist."
                };
            }

            if (chat.DoctorId != doctorId)
            {
                return new ApiResponce<MessageResponce>
                {
                    Success = false,
                    Message = "You are not allowed to send messages in this chat."
                };
            }

            // The chat stays readable after unlinking, but nobody can send in it
            if (await _doctorPatientRepository.GetByDoctorPatientAsync(chat.DoctorId, chat.PatientId) == null)
            {
                return new ApiResponce<MessageResponce>
                {
                    Success = false,
                    Message = "This conversation is closed."
                };
            }

            var contentError = ValidateContent(request);
            if (contentError != null)
            {
                return new ApiResponce<MessageResponce>
                {
                    Success = false,
                    Message = contentError
                };
            }

            var message = new Message
            {
                ChatId = chatId,
                SenderId = userId,
                Content = request.Content
            };
            var patientUserId = await _patientRepository.getUserIdBypatientId(chat.PatientId);
            try
            {
                await _unitOfWork.BeginTransactionAsync();


                var createdMessage = await _messageRepository.Create(message);
                await _unitOfWork.CommitAsync();

                return new ApiResponce<MessageResponce>
                {
                    Success = true,
                    Message = "Message sent successfully.",
                    Data = createdMessage.Adapt<MessageResponce>()

                };
            }
            catch (Exception ex)
            {
                await _unitOfWork.RollbackAsync();
                _logger.LogError(ex, "Failed to send a message in chat {ChatId}", chatId);
                return new ApiResponce<MessageResponce>
                {
                    Success = false,
                    Message = "An error occurred while sending the message."
                };
            }
        }

        public async Task<ApiResponce<MessageResponce>> CreateAsyncForPatient(
    int chatId,
    int patientId,
    string userId,
    MessageRequest request)
        {
            var chat = await _chatRepository.GetByIdAsync(chatId);

            if (chat == null)
            {
                return new ApiResponce<MessageResponce>
                {
                    Success = false,
                    Message = "Chat does not exist."
                };
            }

            if (chat.PatientId != patientId)
            {
                return new ApiResponce<MessageResponce>
                {
                    Success = false,
                    Message = "You are not allowed to send messages in this chat."
                };
            }

            // The chat stays readable after unlinking, but nobody can send in it
            if (await _doctorPatientRepository.GetByDoctorPatientAsync(chat.DoctorId, chat.PatientId) == null)
            {
                return new ApiResponce<MessageResponce>
                {
                    Success = false,
                    Message = "This conversation is closed."
                };
            }

            var contentError = ValidateContent(request);
            if (contentError != null)
            {
                return new ApiResponce<MessageResponce>
                {
                    Success = false,
                    Message = contentError
                };
            }

            var message = new Message
            {
                ChatId = chatId,
                SenderId = userId,
                Content = request.Content
            };

            var createdMessage = await _messageRepository.Create(message);

            return new ApiResponce<MessageResponce>
            {
                Success = true,
                Message = "Message sent successfully.",
                Data = createdMessage.Adapt<MessageResponce>()
            };
        }

        public async Task<ApiResponce<List<MessageResponce>>> GetByChatIdForDoctorAsync(
     int chatId,
     int doctorId,
     string userId,
     int? before = null,
     int take = 50)
        {
            var chat = await _chatRepository.GetByIdAsync(chatId);

            if (chat == null)
            {
                return new ApiResponce<List<MessageResponce>>
                {
                    Success = false,
                    Message = "Chat does not exist."
                };
            }

            if (chat.DoctorId != doctorId)
            {
                return new ApiResponce<List<MessageResponce>>
                {
                    Success = false,
                    Message = "You are not allowed to access this chat."
                };
            }

            if (take < 1 || take > 100)
            {
                return new ApiResponce<List<MessageResponce>>
                {
                    Success = false,
                    Message = "Take must be between 1 and 100."
                };
            }

            // Mark patient's messages as read
            await MarkMessagesAsReadAsync(chatId, userId);

            // Get the latest messages (optionally before a message id)
            var messages = await _messageRepository.getByChatId(chatId, before, take);

            return new ApiResponce<List<MessageResponce>>
            {
                Success = true,
                Message = "Messages retrieved successfully.",
                Data = messages.Adapt<List<MessageResponce>>()
            };
        }

        public async Task<ApiResponce<List<MessageResponce>>> GetByChatIdForPatientAsync(
     int chatId,
     int patientId,
     string userId,
     int? before = null,
     int take = 50)
        {
            var chat = await _chatRepository.GetByIdAsync(chatId);

            if (chat == null)
            {
                return new ApiResponce<List<MessageResponce>>
                {
                    Success = false,
                    Message = "Chat does not exist."
                };
            }

            if (chat.PatientId != patientId)
            {
                return new ApiResponce<List<MessageResponce>>
                {
                    Success = false,
                    Message = "You are not allowed to access this chat."
                };
            }

            if (take < 1 || take > 100)
            {
                return new ApiResponce<List<MessageResponce>>
                {
                    Success = false,
                    Message = "Take must be between 1 and 100."
                };
            }

            // Mark doctor's messages as read
            await MarkMessagesAsReadAsync(chatId, userId);

            // Get the latest messages (optionally before a message id)
            var messages = await _messageRepository.getByChatId(chatId, before, take);

            return new ApiResponce<List<MessageResponce>>
            {
                Success = true,
                Message = "Messages retrieved successfully.",
                Data = messages.Adapt<List<MessageResponce>>()
            };
        }

        public async Task<ApiResponce<int>> GetUnreadMessagesCountAsync(string userId)
        {
            try
            {
                var count = await _messageRepository.GetUnreadMessagesCountAsync(userId);

                return new ApiResponce<int>
                {
                    Success = true,
                    Message = "Unread messages count retrieved successfully.",
                    Data = count
                };
            }
            catch (Exception)
            {
                return new ApiResponce<int>
                {
                    Success = false,
                    Message = "An error occurred while retrieving the unread messages count."
                };
            }
        }

        public async Task<int> GetUnreadMessagesCountByChatAsync(int chatId, string userId)
        {
            return await _messageRepository.GetUnreadMessagesCountByChatAsync(chatId, userId);
        }

        public async Task<bool> MarkMessagesAsReadAsync(int chatId, string userId)
        {
            var messages = await _messageRepository
        .MarkMessagesAsReadAsync(chatId, userId);

            // The chat's new-message notifications are read as well
            await _notificationService.MarkAsReadByReferenceAsync(
                userId, NotificationType.NewMessage, chatId);

            return messages != null && messages.Any();
        }
    }
}
