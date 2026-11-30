using ChatSystem.BLL.Interfaces;
using ChatSystem.DAL.Models;
using ChatSystem.DAL.Repository.Classes;
using ChatSystem.DAL.Repository.Interfaces;
using ChatSystem.DAL.Transaction.Interface;
using ChatSystem.DTO.DtoRequests;
using ChatSystem.DTO.DtoResponce;
using Mapster;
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

        public MessageServices(
            IChatRepository chatRepository,
            IMessageRepository messageRepository,
            IPatientRepository patientRepository,
            IDoctorRepository doctorRepository,
            INotificationService notificationService,
            IUnitOfWork unitOfWork)
        {
            _chatRepository = chatRepository;
            _messageRepository = messageRepository;
            _patientRepository = patientRepository;
            _doctorRepository = doctorRepository;
            _notificationService = notificationService;
            _unitOfWork = unitOfWork;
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
                return new ApiResponce<MessageResponce>
                {
                    Success = false,
                    Message = $"An error occurred while sending the message: {ex.Message}"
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
     string userId)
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

            // Mark patient's messages as read
            await _messageRepository.MarkMessagesAsReadAsync(chatId, userId);

            // Get all messages
            var messages = await _messageRepository.getByChatId(chatId);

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
     string userId)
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

            // Mark doctor's messages as read
            await _messageRepository.MarkMessagesAsReadAsync(chatId, userId);

            // Get all messages
            var messages = await _messageRepository.getByChatId(chatId);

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

        public async Task<bool> MarkMessagesAsReadAsync(int chatId, string userId)
        {
            var messages = await _messageRepository
        .MarkMessagesAsReadAsync(chatId, userId);

            return messages != null && messages.Any();
        }
    }
}
