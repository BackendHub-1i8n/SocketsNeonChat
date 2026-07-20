using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace NeonChat.Shared.Domain
{
    /// <summary>
    /// Tipos de mensaje que puede manejar el protocolo NeonChat.
    /// El patrón Open/Closed permite agregar nuevos tipos sin modificar la lógica existente.
    /// </summary>
    public enum MessageType
    {
        // Mensajes de protocolo/conexión
        Connect,
        Disconnect,
        Heartbeat,
        Acknowledgment,

        // Mensajes de chat
        PublicChat,
        PrivateChat,
        RoomChat,
        SystemNotification,

        // Mensajes administrativos
        AdminCommand,
        AdminResponse,

        // Gestión de salas
        CreateRoom,
        DeleteRoom,
        JoinRoom,
        LeaveRoom,
        RoomList,
        RoomCreated,
        RoomDeleted,

        // Estado del servidor
        UserList,
        UserJoined,
        UserLeft,
        Error
    }

    /// <summary>
    /// Entidad principal de comunicación entre cliente y servidor.
    /// Serializable como JSON para transmisión por TCP.
    /// Aplica Single Responsibility: solo representa datos del mensaje.
    /// </summary>
    public sealed class Message
    {
        [JsonPropertyName("id")]
        public Guid Id { get; init; } = Guid.NewGuid();

        [JsonPropertyName("type")]
        public MessageType Type { get; init; }

        [JsonPropertyName("senderId")]
        public string SenderId { get; init; } = string.Empty;

        [JsonPropertyName("senderName")]
        public string SenderName { get; init; } = string.Empty;

        [JsonPropertyName("targetId")]
        public string? TargetId { get; init; }

        [JsonPropertyName("roomId")]
        public string? RoomId { get; init; }

        [JsonPropertyName("content")]
        public string Content { get; init; } = string.Empty;

        [JsonPropertyName("metadata")]
        public Dictionary<string, string> Metadata { get; init; } = new();

        [JsonPropertyName("timestamp")]
        public DateTime Timestamp { get; init; } = DateTime.UtcNow;

        [JsonPropertyName("isFromAdmin")]
        public bool IsFromAdmin { get; init; }

        // ─── Factory Methods ───────────────────────────────────────────────

        public static Message CreateSystem(string content, string? roomId = null) =>
            new()
            {
                Type = MessageType.SystemNotification,
                SenderId = "SYSTEM",
                SenderName = "⚡ SYSTEM",
                Content = content,
                RoomId = roomId
            };

        public static Message CreateError(string error, string targetId) =>
            new()
            {
                Type = MessageType.Error,
                SenderId = "SYSTEM",
                SenderName = "⚠ ERROR",
                TargetId = targetId,
                Content = error
            };

        public static Message CreateChat(string senderId, string senderName,
            string content, string roomId) =>
            new()
            {
                Type = MessageType.RoomChat,
                SenderId = senderId,
                SenderName = senderName,
                Content = content,
                RoomId = roomId
            };

        public static Message CreatePrivate(string senderId, string senderName,
            string targetId, string content) =>
            new()
            {
                Type = MessageType.PrivateChat,
                SenderId = senderId,
                SenderName = senderName,
                TargetId = targetId,
                Content = content
            };

        // ─── Serialización ─────────────────────────────────────────────────

        private static readonly JsonSerializerOptions _options = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = false
        };

        public string Serialize() => JsonSerializer.Serialize(this, _options);

        public static Message? Deserialize(string json) =>
            JsonSerializer.Deserialize<Message>(json, _options);

        public override string ToString() =>
            $"[{Type}] {SenderName}: {Content}";
    }
}
