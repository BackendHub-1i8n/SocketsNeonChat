using NeonChat.Client.Core;
using NeonChat.Shared.Contracts;
using NeonChat.Shared.Domain;

namespace NeonChat.Client.Application
{
    // ══════════════════════════════════════════════════════════════════════
    //  CLIENT MESSAGE HANDLER  —  procesa mensajes entrantes del servidor
    //  Open/Closed: cada tipo de mensaje tiene su handler, extensible.
    // ══════════════════════════════════════════════════════════════════════

    public sealed class ClientMessageDispatcher
    {
        private readonly ClientState _state;

        // Eventos para que la UI se suscriba (Observer en el cliente)
        public event Action<Message>? OnChatMessage;
        public event Action<Message>? OnSystemMessage;
        public event Action<Message>? OnPrivateMessage;
        public event Action<string>? OnConnected;
        public event Action? OnDisconnected;
        public event Action<List<RoomInfo>>? OnRoomsUpdated;
        public event Action<List<ClientInfo>>? OnUsersUpdated;
        public event Action<Message>? OnCommandResponse;
        public event Action<string, string>? OnRoomCreated;  // (id, name)
        public event Action<string>? OnRoomDeleted;           // (id)
        public event Action<string>? OnJoinRoom;              // (roomId)

        public ClientMessageDispatcher(ClientState state) => _state = state;

        public Task DispatchAsync(Message message)
        {
            _state.AddMessage(message);

            return message.Type switch
            {
                MessageType.Acknowledgment    => HandleAcknowledgment(message),
                MessageType.RoomChat          => HandleRoomChat(message),
                MessageType.PrivateChat       => HandlePrivateChat(message),
                MessageType.SystemNotification => HandleSystem(message),
                MessageType.UserJoined        => HandleSystem(message),
                MessageType.UserLeft          => HandleSystem(message),
                MessageType.AdminResponse     => HandleAdminResponse(message),
                MessageType.RoomList          => HandleRoomList(message),
                MessageType.UserList          => HandleUserList(message),
                MessageType.RoomCreated       => HandleRoomCreated(message),
                MessageType.RoomDeleted       => HandleRoomDeleted(message),
                MessageType.JoinRoom          => HandleJoinRoom(message),
                MessageType.Disconnect        => HandleForcedDisconnect(message),
                MessageType.Error             => HandleError(message),
                _                             => Task.CompletedTask
            };
        }

        private Task HandleAcknowledgment(Message msg)
        {
            if (msg.Metadata.TryGetValue("clientId", out var id))
                _state.ClientId = id;

            if (msg.Metadata.TryGetValue("lobbyId", out var lobbyId))
                _state.CurrentRoomId = lobbyId;

            _state.IsConnected = true;
            OnConnected?.Invoke(msg.Content);
            return Task.CompletedTask;
        }

        private Task HandleRoomChat(Message msg)
        {
            OnChatMessage?.Invoke(msg);
            return Task.CompletedTask;
        }

        private Task HandlePrivateChat(Message msg)
        {
            OnPrivateMessage?.Invoke(msg);
            return Task.CompletedTask;
        }

        private Task HandleSystem(Message msg)
        {
            OnSystemMessage?.Invoke(msg);
            return Task.CompletedTask;
        }

        private Task HandleAdminResponse(Message msg)
        {
            OnCommandResponse?.Invoke(msg);
            return Task.CompletedTask;
        }

        private Task HandleRoomList(Message msg)
        {
            _state.UpdateRooms(msg.Content);
            OnRoomsUpdated?.Invoke(_state.KnownRooms);
            return Task.CompletedTask;
        }

        private Task HandleUserList(Message msg)
        {
            _state.UpdateUsers(msg.Content);
            OnUsersUpdated?.Invoke(_state.KnownUsers);
            return Task.CompletedTask;
        }

        private Task HandleRoomCreated(Message msg)
        {
            if (msg.Metadata.TryGetValue("roomId", out var id) &&
                msg.Metadata.TryGetValue("roomName", out var name))
            {
                OnRoomCreated?.Invoke(id, name);
            }
            OnSystemMessage?.Invoke(msg);
            return Task.CompletedTask;
        }

        private Task HandleRoomDeleted(Message msg)
        {
            if (msg.Metadata.TryGetValue("roomId", out var id))
            {
                if (_state.CurrentRoomId == id)
                    _state.CurrentRoomId = null;
                OnRoomDeleted?.Invoke(id);
            }
            OnSystemMessage?.Invoke(msg);
            return Task.CompletedTask;
        }

        private Task HandleJoinRoom(Message msg)
        {
            if (msg.Metadata.TryGetValue("roomId", out var roomId))
            {
                _state.CurrentRoomId = roomId;
                _state.CurrentRoomName = msg.Metadata.GetValueOrDefault("roomName");
                OnJoinRoom?.Invoke(roomId);
            }
            OnSystemMessage?.Invoke(msg);
            return Task.CompletedTask;
        }

        private Task HandleForcedDisconnect(Message msg)
        {
            OnSystemMessage?.Invoke(msg);
            _state.IsConnected = false;
            OnDisconnected?.Invoke();
            return Task.CompletedTask;
        }

        private Task HandleError(Message msg)
        {
            OnSystemMessage?.Invoke(msg);
            return Task.CompletedTask;
        }
    }

    // ══════════════════════════════════════════════════════════════════════
    //  CLIENT SERVICE  —  fachada de alto nivel para la UI
    //  Facade Pattern: simplifica la interacción con la capa de red.
    // ══════════════════════════════════════════════════════════════════════

    public sealed class ClientService : IDisposable
    {
        public ClientSocketManager Socket { get; }
        public ClientState State { get; }
        public ClientMessageDispatcher Dispatcher { get; }

        private readonly CancellationTokenSource _cts = new();

        public ClientService()
        {
            State = new ClientState();
            Socket = new ClientSocketManager();
            Dispatcher = new ClientMessageDispatcher(State);

            Socket.OnMessageReceived += Dispatcher.DispatchAsync;
            Socket.OnDisconnected += () => State.IsConnected = false;
        }

        public async Task<bool> ConnectAsync(string host, int port,
            string username, bool isAdmin = false)
        {
            State.Username = username;
            State.IsAdmin = isAdmin;

            bool ok = await Socket.ConnectAsync(host, port, username, isAdmin, _cts.Token);

            if (ok)
            {
                // Iniciar loop de recepción en background
                _ = Task.Run(() => Socket.ListenAsync(_cts.Token), _cts.Token);
            }

            return ok;
        }

        public Task SendChatAsync(string content)
        {
            if (State.CurrentRoomId is null)
                return Task.CompletedTask;

            return Socket.SendChatAsync(
                State.ClientId, State.Username, content, State.CurrentRoomId);
        }

        public Task SendPrivateAsync(string targetId, string content) =>
            Socket.SendPrivateAsync(State.ClientId, State.Username, targetId, content);

        public Task SendCommandAsync(string command) =>
            Socket.SendCommandAsync(State.ClientId, State.Username, command, State.IsAdmin);

        public Task RefreshRoomsAsync() =>
            Socket.RequestRoomListAsync(State.ClientId);

        public Task RefreshUsersAsync() =>
            Socket.RequestUserListAsync(State.ClientId);

        public void Disconnect()
        {
            _cts.Cancel();
            Socket.Disconnect();
        }

        public void Dispose()
        {
            Disconnect();
            Socket.Dispose();
            _cts.Dispose();
        }
    }
}
