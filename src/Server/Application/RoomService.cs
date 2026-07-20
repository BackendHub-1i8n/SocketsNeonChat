using NeonChat.Server.Domain;
using NeonChat.Server.Domain.Factories;
using NeonChat.Shared.Contracts;
using System.Collections.Concurrent;

namespace NeonChat.Server.Application
{
    // ══════════════════════════════════════════════════════════════════════
    //  ROOM SERVICE
    //  Implements IRoomManager — capa de aplicación sobre el dominio.
    //  Single Responsibility: gestión del ciclo de vida de las salas.
    //  DIP: depende de IRoomFactory, no de la implementación concreta.
    // ══════════════════════════════════════════════════════════════════════

    public sealed class RoomService : IRoomManager
    {
        private readonly ConcurrentDictionary<string, Room> _rooms = new();
        private readonly IRoomFactory _factory;
        private readonly IObservableServer _observable;

        public RoomService(IRoomFactory factory, IObservableServer observable)
        {
            _factory = factory;
            _observable = observable;

            // Crear sala global por defecto
            InitializeDefaultRooms();
        }

        private void InitializeDefaultRooms()
        {
            var lobby = _factory.CreatePublicRoom("lobby", "SYSTEM");
            _rooms[lobby.Id] = lobby;
        }

        // ─── IRoomManager ──────────────────────────────────────────────────

        public async Task<RoomInfo?> CreateRoomAsync(string name, string creatorId, bool isPrivate = false)
        {
            try
            {
                var room = isPrivate
                    ? _factory.CreatePrivateRoom(name, creatorId)
                    : _factory.CreatePublicRoom(name, creatorId);

                if (!_rooms.TryAdd(room.Id, room))
                    return null;

                var info = room.ToInfo();

                // Notificar evento a todos los observadores
                await _observable.BroadcastAsync(
                    new Shared.Domain.Message
                    {
                        Type = Shared.Domain.MessageType.RoomCreated,
                        SenderId = "SYSTEM",
                        SenderName = "⚡ SYSTEM",
                        Content = $"Nueva sala '{name}' creada por {creatorId}",
                        RoomId = room.Id,
                        Metadata = new Dictionary<string, string>
                        {
                            ["roomId"] = room.Id,
                            ["roomName"] = room.Name,
                            ["isPrivate"] = isPrivate.ToString()
                        }
                    });

                return info;
            }
            catch (ArgumentException)
            {
                return null;
            }
        }

        public async Task<bool> DeleteRoomAsync(string roomId)
        {
            if (!_rooms.TryRemove(roomId, out var room))
                return false;

            // Notificar a miembros que la sala fue eliminada
            await room.BroadcastAsync(Shared.Domain.Message.CreateSystem(
                $"🗑 La sala '{room.Name}' ha sido eliminada por el administrador.",
                roomId));

            await _observable.BroadcastAsync(new Shared.Domain.Message
            {
                Type = Shared.Domain.MessageType.RoomDeleted,
                SenderId = "SYSTEM",
                SenderName = "⚡ SYSTEM",
                Content = $"Sala '{room.Name}' eliminada.",
                RoomId = roomId,
                Metadata = new Dictionary<string, string>
                {
                    ["roomId"] = roomId,
                    ["roomName"] = room.Name
                }
            });

            return true;
        }

        public Task<bool> AddUserToRoomAsync(string roomId, string userId)
        {
            if (!_rooms.TryGetValue(roomId, out _))
                return Task.FromResult(false);

            // La implementación real necesita el IClientObserver
            // Este método es usado internamente con el observer directo
            return Task.FromResult(true);
        }

        /// <summary>
        /// Versión con el observer concreto para el servidor.
        /// </summary>
        public async Task<bool> AddObserverToRoomAsync(string roomId, IClientObserver observer)
        {
            if (!_rooms.TryGetValue(roomId, out var room))
                return false;

            if (!room.AddMember(observer))
                return false;

            await room.BroadcastAsync(
                Shared.Domain.Message.CreateSystem(
                    $"👤 {observer.ClientId} se ha unido a la sala.", roomId),
                observer.ClientId);

            return true;
        }

        public async Task<bool> RemoveUserFromRoomAsync(string roomId, string userId)
        {
            if (!_rooms.TryGetValue(roomId, out var room))
                return false;

            bool removed = room.RemoveMember(userId);

            if (removed)
            {
                await room.BroadcastAsync(
                    Shared.Domain.Message.CreateSystem(
                        $"👤 {userId} ha salido de la sala.", roomId));
            }

            return removed;
        }

        public Task<RoomInfo?> GetRoomAsync(string roomId)
        {
            _rooms.TryGetValue(roomId, out var room);
            return Task.FromResult(room?.ToInfo());
        }

        public Task<IReadOnlyList<RoomInfo>> GetAllRoomsAsync()
        {
            var list = _rooms.Values
                .Select(r => r.ToInfo())
                .OrderBy(r => r.Name)
                .ToList() as IReadOnlyList<RoomInfo>;

            return Task.FromResult(list);
        }

        public Task<IReadOnlyList<string>> GetRoomUsersAsync(string roomId)
        {
            if (!_rooms.TryGetValue(roomId, out var room))
                return Task.FromResult<IReadOnlyList<string>>(Array.Empty<string>());

            return Task.FromResult<IReadOnlyList<string>>(room.MemberIds);
        }

        // ─── Métodos internos del servidor ────────────────────────────────

        public bool TryGetRoom(string roomId, out Room? room) =>
            _rooms.TryGetValue(roomId, out room);

        public async Task BroadcastToRoomAsync(string roomId,
            Shared.Domain.Message message, string? excludeId = null)
        {
            if (_rooms.TryGetValue(roomId, out var room))
                await room.BroadcastAsync(message, excludeId);
        }
    }
}
