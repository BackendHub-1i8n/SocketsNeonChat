using NeonChat.Shared.Contracts;
using NeonChat.Shared.Domain;
using System.Collections.Concurrent;

namespace NeonChat.Server.Domain
{
    // ══════════════════════════════════════════════════════════════════════
    //  ENTIDAD ROOM
    //  Single Responsibility: gestiona estado de una sala de chat.
    //  Observer Subject: notifica a sus miembros cuando llegan mensajes.
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Representa una sala de chat. Es el Subject en el patrón Observer.
    /// Los clientes (IClientObserver) se suscriben para recibir mensajes.
    /// </summary>
    public sealed class Room
    {
        private readonly ConcurrentDictionary<string, IClientObserver> _members = new();
        private readonly object _lock = new();

        public string Id { get; } = Guid.NewGuid().ToString("N")[..8].ToUpper();
        public string Name { get; }
        public string CreatorId { get; }
        public bool IsPrivate { get; }
        public DateTime CreatedAt { get; } = DateTime.UtcNow;

        public int MemberCount => _members.Count;
        public IReadOnlyList<string> MemberIds => _members.Keys.ToList();

        public Room(string name, string creatorId, bool isPrivate = false)
        {
            Name = name ?? throw new ArgumentNullException(nameof(name));
            CreatorId = creatorId;
            IsPrivate = isPrivate;
        }

        // ─── Observer Methods ──────────────────────────────────────────────

        /// <summary>Agrega un observador (cliente) a la sala.</summary>
        public bool AddMember(IClientObserver observer)
        {
            return _members.TryAdd(observer.ClientId, observer);
        }

        /// <summary>Remueve un observador de la sala.</summary>
        public bool RemoveMember(string clientId)
        {
            return _members.TryRemove(clientId, out _);
        }

        public bool HasMember(string clientId) => _members.ContainsKey(clientId);

        /// <summary>
        /// Notifica a todos los miembros de la sala (broadcast Observer).
        /// Excluye opcionalmente al remitente.
        /// </summary>
        public async Task BroadcastAsync(Message message, string? excludeId = null)
        {
            var tasks = _members.Values
                .Where(m => m.ClientId != excludeId)
                .Select(m => SafeNotifyAsync(m, message));

            await Task.WhenAll(tasks);
        }

        private static async Task SafeNotifyAsync(IClientObserver observer, Message message)
        {
            try { await observer.OnMessageReceivedAsync(message); }
            catch { /* Cliente desconectado — se limpiará en el siguiente ciclo */ }
        }

        public RoomInfo ToInfo() => new(Id, Name, CreatorId, IsPrivate, CreatedAt, MemberCount);

        public override string ToString() =>
            $"Room[{Id}] '{Name}' ({MemberCount} users){(IsPrivate ? " [PRIVATE]" : "")}";
    }

    // ══════════════════════════════════════════════════════════════════════
    //  ENTIDAD CLIENT SESSION
    //  Representa la sesión de un cliente en el servidor.
    // ══════════════════════════════════════════════════════════════════════

    public sealed class ClientSession : IClientObserver
    {
        public string ClientId { get; }
        public string ClientName { get; private set; }
        public bool IsAdmin { get; private set; }
        public DateTime ConnectedAt { get; } = DateTime.UtcNow;
        public string? CurrentRoomId { get; set; }

        private readonly IMessageSender _sender;
        private bool _isDisposed;

        public ClientSession(string id, string name, IMessageSender sender, bool isAdmin = false)
        {
            ClientId = id;
            ClientName = name;
            IsAdmin = isAdmin;
            _sender = sender;
        }

        public async Task OnMessageReceivedAsync(Message message)
        {
            if (_isDisposed) return;
            try { await _sender.SendAsync(message); }
            catch { /* Absorber errores de escritura — se detectará en la lectura */ }
        }

        public Task OnRoomEventAsync(RoomEvent roomEvent)
        {
            var msg = Message.CreateSystem(
                roomEvent.Type switch
                {
                    RoomEventType.Created => $"🏠 Sala '{roomEvent.Room.Name}' creada.",
                    RoomEventType.Deleted => $"🗑 Sala '{roomEvent.Room.Name}' eliminada.",
                    RoomEventType.UserJoined => $"👤 {roomEvent.UserName} se unió a la sala.",
                    RoomEventType.UserLeft => $"👤 {roomEvent.UserName} salió de la sala.",
                    _ => roomEvent.Type.ToString()
                },
                roomEvent.Room.Id
            );
            return OnMessageReceivedAsync(msg);
        }

        public Task OnUserEventAsync(UserEvent userEvent)
        {
            var msg = Message.CreateSystem(
                userEvent.Type == UserEventType.Connected
                    ? $"🟢 {userEvent.User.Name} conectado."
                    : $"🔴 {userEvent.User.Name} desconectado."
            );
            return OnMessageReceivedAsync(msg);
        }

        public void Elevate() => IsAdmin = true;
        public void Dispose() => _isDisposed = true;

        public ClientInfo ToInfo() =>
            new(ClientId, ClientName, IsAdmin, ConnectedAt, CurrentRoomId);
    }

    // ══════════════════════════════════════════════════════════════════════
    //  ENTIDAD ADMIN  (hereda privilegios de ClientSession)
    //  LSP: Admin puede usarse en cualquier lugar donde se espera ClientSession.
    // ══════════════════════════════════════════════════════════════════════

    public sealed class AdminSession : IClientObserver
    {
        public string ClientId { get; } = "ADMIN-" + Guid.NewGuid().ToString("N")[..6].ToUpper();
        public string ClientName { get; } = "NEON_ADMIN";
        public bool IsAdmin => true;
        public DateTime ConnectedAt { get; } = DateTime.UtcNow;

        private readonly IMessageSender _sender;

        public AdminSession(IMessageSender sender)
        {
            _sender = sender;
        }

        public Task OnMessageReceivedAsync(Message message) =>
            _sender.SendAsync(message);

        public Task OnRoomEventAsync(RoomEvent roomEvent) =>
            OnMessageReceivedAsync(Message.CreateSystem(
                $"[ROOM EVENT] {roomEvent.Type}: {roomEvent.Room.Name}"));

        public Task OnUserEventAsync(UserEvent userEvent) =>
            OnMessageReceivedAsync(Message.CreateSystem(
                $"[USER EVENT] {userEvent.Type}: {userEvent.User.Name}"));

        public ClientInfo ToInfo() =>
            new(ClientId, ClientName, true, ConnectedAt);
    }
}
