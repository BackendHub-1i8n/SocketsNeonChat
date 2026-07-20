using NeonChat.Server.Domain;
using NeonChat.Shared.Contracts;
using NeonChat.Shared.Domain;
using System.Collections.Concurrent;

namespace NeonChat.Server.Application
{
    // ══════════════════════════════════════════════════════════════════════
    //  CHAT SERVICE
    //  Responsabilidad: routing y propagación de mensajes.
    //  Single Responsibility: solo maneja el flujo de mensajes, no las salas.
    // ══════════════════════════════════════════════════════════════════════

    public sealed class ChatService
    {
        private readonly IClientRegistry _clients;
        private readonly RoomService _rooms;
        private readonly IObservableServer _observable;

        // Log de mensajes recientes (cola circular)
        private readonly ConcurrentQueue<Message> _messageLog = new();
        private const int MaxLogSize = 500;

        public ChatService(IClientRegistry clients, RoomService rooms, IObservableServer observable)
        {
            _clients = clients;
            _rooms = rooms;
            _observable = observable;
        }

        // ─── Envío de mensajes ─────────────────────────────────────────────

        /// <summary>
        /// Envía un mensaje a todos los miembros de una sala.
        /// </summary>
        public async Task<bool> SendToRoomAsync(string senderId, string roomId, string content)
        {
            var sender = await _clients.GetClientAsync(senderId);
            if (sender is null) return false;

            var userInfo = await _clients.GetAllClientsAsync();
            var senderInfo = userInfo.FirstOrDefault(u => u.Id == senderId);
            if (senderInfo is null) return false;

            var message = Message.CreateChat(senderId, senderInfo.Name, content, roomId);
            LogMessage(message);

            await _rooms.BroadcastToRoomAsync(roomId, message, excludeId: null);
            return true;
        }

        /// <summary>
        /// Envía un mensaje privado de un cliente a otro.
        /// </summary>
        public async Task<bool> SendPrivateAsync(string senderId, string targetId, string content)
        {
            var allClients = await _clients.GetAllClientsAsync();
            var sender = allClients.FirstOrDefault(c => c.Id == senderId);
            var target = allClients.FirstOrDefault(c => c.Id == targetId);

            if (sender is null || target is null) return false;

            var message = Message.CreatePrivate(senderId, sender.Name, targetId, content);
            LogMessage(message);

            // Notificar al destinatario
            await _observable.NotifyClientAsync(targetId, message);

            // Confirmar al remitente (echo con tipo PrivateChat)
            await _observable.NotifyClientAsync(senderId, message);

            return true;
        }

        /// <summary>
        /// Envía un mensaje del sistema a toda la red.
        /// </summary>
        public async Task BroadcastSystemAsync(string content)
        {
            var message = Message.CreateSystem(content);
            LogMessage(message);
            await _observable.BroadcastAsync(message);
        }

        /// <summary>
        /// Envía un mensaje del sistema a una sala específica.
        /// </summary>
        public async Task NotifyRoomAsync(string roomId, string content)
        {
            var message = Message.CreateSystem(content, roomId);
            LogMessage(message);
            await _rooms.BroadcastToRoomAsync(roomId, message);
        }

        // ─── Historial ─────────────────────────────────────────────────────

        public IReadOnlyList<Message> GetRecentMessages(int count = 50) =>
            _messageLog.TakeLast(Math.Min(count, MaxLogSize)).ToList();

        private void LogMessage(Message message)
        {
            _messageLog.Enqueue(message);
            // Mantener tamaño máximo
            while (_messageLog.Count > MaxLogSize)
                _messageLog.TryDequeue(out _);
        }
    }
}
