using NeonChat.Server.Application;
using NeonChat.Server.Application.Commands;
using NeonChat.Server.Domain;
using NeonChat.Server.Domain.Factories;
using NeonChat.Server.Infrastructure;
using NeonChat.Shared.Contracts;
using NeonChat.Shared.Domain;
using System.Net.Sockets;

namespace NeonChat.Server.Core
{
    // ══════════════════════════════════════════════════════════════════════
    //  MESSAGE PIPELINE  —  Chain of Responsibility + Observer
    //  Despacha mensajes entrantes al handler correcto.
    // ══════════════════════════════════════════════════════════════════════

    public sealed class MessagePipeline : IMessagePipeline
    {
        private readonly List<IMessageHandler> _handlers = new();

        public void Register(IMessageHandler handler) => _handlers.Add(handler);

        public async Task DispatchAsync(Message message, CancellationToken ct = default)
        {
            foreach (var handler in _handlers)
            {
                if (handler.SupportedTypes.Contains(message.Type))
                {
                    bool handled = await handler.HandleAsync(message, ct);
                    if (handled) return;
                }
            }
        }
    }

    // ══════════════════════════════════════════════════════════════════════
    //  HANDLERS DE MENSAJES  (Open/Closed: extensibles sin modificar Core)
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Handler para mensajes de chat (sala y privado).
    /// </summary>
    public sealed class ChatMessageHandler : IMessageHandler
    {
        private readonly ChatService _chat;

        public IEnumerable<MessageType> SupportedTypes =>
        [
            MessageType.RoomChat,
            MessageType.PrivateChat
        ];

        public ChatMessageHandler(ChatService chat) => _chat = chat;

        public async Task<bool> HandleAsync(Message message, CancellationToken ct)
        {
            if (message.Type == MessageType.RoomChat && message.RoomId is not null)
            {
                await _chat.SendToRoomAsync(message.SenderId, message.RoomId, message.Content);
                return true;
            }

            if (message.Type == MessageType.PrivateChat && message.TargetId is not null)
            {
                await _chat.SendPrivateAsync(message.SenderId, message.TargetId, message.Content);
                return true;
            }

            return false;
        }
    }

    /// <summary>
    /// Handler para comandos de administración.
    /// </summary>
    public sealed class CommandMessageHandler : IMessageHandler
    {
        private readonly ICommandRegistry _commands;
        private readonly IClientRegistry _clients;
        private readonly IObservableServer _observable;

        public IEnumerable<MessageType> SupportedTypes => [MessageType.AdminCommand];

        public CommandMessageHandler(ICommandRegistry commands, IClientRegistry clients,
            IObservableServer observable)
        {
            _commands = commands;
            _clients = clients;
            _observable = observable;
        }

        public async Task<bool> HandleAsync(Message message, CancellationToken ct)
        {
            var clientInfo = await _clients.GetClientAsync(message.SenderId);
            if (clientInfo is null) return false;

            var ctx = new CommandContext(
                message.SenderId,
                message.SenderName,
                clientInfo.IsAdmin || message.IsFromAdmin,
                Array.Empty<string>(),
                message.Content
            );

            var result = await _commands.ExecuteAsync(message.Content, ctx);

            // Responder al cliente que ejecutó el comando
            await _observable.NotifyClientAsync(message.SenderId, new Message
            {
                Type = MessageType.AdminResponse,
                SenderId = "SYSTEM",
                SenderName = result.Success ? "✅ SYSTEM" : "❌ SYSTEM",
                Content = result.Message,
                TargetId = message.SenderId
            });

            return true;
        }
    }

    /// <summary>
    /// Handler para solicitudes de lista de salas/usuarios.
    /// </summary>
    public sealed class InfoRequestHandler : IMessageHandler
    {
        private readonly IRoomManager _rooms;
        private readonly IClientRegistry _clients;
        private readonly IObservableServer _observable;

        public IEnumerable<MessageType> SupportedTypes =>
        [
            MessageType.RoomList,
            MessageType.UserList
        ];

        public InfoRequestHandler(IRoomManager rooms, IClientRegistry clients, IObservableServer observable)
        {
            _rooms = rooms;
            _clients = clients;
            _observable = observable;
        }

        public async Task<bool> HandleAsync(Message message, CancellationToken ct)
        {
            if (message.Type == MessageType.RoomList)
            {
                var rooms = await _rooms.GetAllRoomsAsync();
                var roomData = rooms.Select(r => $"{r.Id}|{r.Name}|{r.UserCount}|{r.IsPrivate}");

                await _observable.NotifyClientAsync(message.SenderId, new Message
                {
                    Type = MessageType.RoomList,
                    SenderId = "SYSTEM",
                    SenderName = "⚡ SYSTEM",
                    Content = string.Join(";", roomData),
                    TargetId = message.SenderId
                });
                return true;
            }

            if (message.Type == MessageType.UserList)
            {
                var users = await _clients.GetAllClientsAsync();
                var userData = users.Select(u => $"{u.Id}|{u.Name}|{u.IsAdmin}|{u.CurrentRoomId ?? ""}");

                await _observable.NotifyClientAsync(message.SenderId, new Message
                {
                    Type = MessageType.UserList,
                    SenderId = "SYSTEM",
                    SenderName = "⚡ SYSTEM",
                    Content = string.Join(";", userData),
                    TargetId = message.SenderId
                });
                return true;
            }

            return false;
        }
    }

    // ══════════════════════════════════════════════════════════════════════
    //  CHAT SERVER  —  Orquestador principal (Singleton)
    //  Coordina todos los servicios y el ciclo de vida de las conexiones.
    // ══════════════════════════════════════════════════════════════════════

    public sealed class ChatServer : IDisposable
    {
        // ─── Infraestructura ────────────────────────────────────────────
        private readonly ServerSocketManager _socketManager;
        private readonly ClientRegistry _clientRegistry;
        private readonly ObservableServer _observable;

        // ─── Dominio ────────────────────────────────────────────────────
        private readonly RoomService _roomService;
        private readonly ChatService _chatService;
        private readonly CommandRegistry _commandRegistry;
        private readonly MessagePipeline _pipeline;

        // ─── Estado ─────────────────────────────────────────────────────
        private readonly CancellationTokenSource _cts = new();
        private bool _started;

        // Evento para la UI del servidor
        public event Action<string>? OnLog;

        public ChatServer(int port = 9000)
        {
            // Infraestructura
            _socketManager = ServerSocketManager.GetInstance(port);
            _clientRegistry = new ClientRegistry();
            _observable = new ObservableServer();

            // Dominio / Aplicación (DIP: fábricas inyectadas)
            var roomFactory = new RoomFactory();
            _roomService = new RoomService(roomFactory, _observable);
            _chatService = new ChatService(_clientRegistry, _roomService, _observable);

            // Comandos (OCP: registro extensible)
            _commandRegistry = new CommandRegistry();
            RegisterCommands();

            // Pipeline de mensajes
            _pipeline = new MessagePipeline();
            RegisterHandlers();

            // Hookear evento de socket
            _socketManager.OnClientConnected += HandleNewClientAsync;
        }

        private void RegisterCommands()
        {
            _commandRegistry.Register(new CreateRoomCommand(_roomService, _chatService));
            _commandRegistry.Register(new DeleteRoomCommand(_roomService, _chatService));
            _commandRegistry.Register(new KickUserCommand(_clientRegistry, _roomService, _observable));
            _commandRegistry.Register(new OpenPrivateChatCommand(_clientRegistry, _roomService, _chatService, _observable));
            _commandRegistry.Register(new ListRoomsCommand(_roomService));
            _commandRegistry.Register(new ListUsersCommand(_clientRegistry));
            _commandRegistry.Register(new HelpCommand(_commandRegistry));
        }

        private void RegisterHandlers()
        {
            _pipeline.Register(new ChatMessageHandler(_chatService));
            _pipeline.Register(new CommandMessageHandler(_commandRegistry, _clientRegistry, _observable));
            _pipeline.Register(new InfoRequestHandler(_roomService, _clientRegistry, _observable));
        }

        // ─── Ciclo de vida ─────────────────────────────────────────────

        public void Start()
        {
            if (_started) return;
            _socketManager.Start();
            _started = true;
            Log($"🚀 NeonChat Server iniciado en puerto {_socketManager.Port}");
        }

        public async Task RunAsync()
        {
            Start();
            await _socketManager.AcceptClientsAsync(_cts.Token);
        }

        public void Stop()
        {
            _cts.Cancel();
            _socketManager.Stop();
            Log("🛑 Servidor detenido.");
        }

        // ─── Gestión de clientes ───────────────────────────────────────

        private async Task HandleNewClientAsync(TcpClient tcpClient)
        {
            var handler = new ClientConnectionHandler(tcpClient);
            Log($"🔌 Nueva conexión desde {handler.RemoteAddress}");

            ClientSession? session = null;

            try
            {
                await foreach (var msg in handler.ReadMessagesAsync(_cts.Token))
                {
                    if (session is null)
                    {
                        if (msg.Type == MessageType.Connect)
                        {
                            session = await HandleConnectAsync(msg, handler);
                            if (session is null)
                            {
                                handler.Disconnect();
                                return;
                            }
                        }
                        else
                        {
                            handler.Disconnect();
                            return;
                        }
                    }
                    else
                    {
                        var enriched = new Message
                        {
                            Type = msg.Type,
                            SenderId = session.ClientId,
                            SenderName = session.ClientName,
                            TargetId = msg.TargetId,
                            RoomId = msg.RoomId,
                            Content = msg.Content,
                            Metadata = msg.Metadata,
                            IsFromAdmin = msg.IsFromAdmin || session.IsAdmin
                        };
                        await _pipeline.DispatchAsync(enriched, _cts.Token);
                    }
                }
            }
            finally
            {
                if (session is not null)
                    await HandleDisconnectAsync(session);
                handler.Disconnect();
            }
        }

        private async Task<ClientSession?> HandleConnectAsync(
            Message connectMsg, ClientConnectionHandler handler)
        {
            var name = connectMsg.Content.Trim();

            // Verificar nombre duplicado
            var existing = await _clientRegistry.GetClientByNameAsync(name);
            if (existing is not null)
            {
                await handler.Sender.SendAsync(Message.CreateError(
                    $"Nombre '{name}' ya está en uso.", ""));
                return null;
            }

            var clientId = Guid.NewGuid().ToString("N")[..12].ToUpper();
            var session = new ClientSession(clientId, name, handler.Sender,
                isAdmin: connectMsg.IsFromAdmin);

            // Registrar en el registry y el observable
            await _clientRegistry.RegisterAsync(session.ToInfo());
            _observable.Subscribe(session);

            // Unir a la sala lobby por defecto
            var rooms = await _roomService.GetAllRoomsAsync();
            var lobby = rooms.FirstOrDefault(r => r.Name == "lobby");
            if (lobby is not null)
            {
                await _roomService.AddObserverToRoomAsync(lobby.Id, session);
                session.CurrentRoomId = lobby.Id;
                await _clientRegistry.RegisterAsync(session.ToInfo()); // actualizar
            }

            // Confirmar conexión al cliente
            await handler.Sender.SendAsync(new Message
            {
                Type = MessageType.Acknowledgment,
                SenderId = "SYSTEM",
                SenderName = "⚡ SYSTEM",
                Content = $"Conectado como '{name}'. Bienvenido a NeonChat!",
                TargetId = clientId,
                Metadata = new Dictionary<string, string>
                {
                    ["clientId"] = clientId,
                    ["lobbyId"] = lobby?.Id ?? ""
                }
            });

            // Notificar a todos
            await _observable.BroadcastAsync(new Message
            {
                Type = MessageType.UserJoined,
                SenderId = "SYSTEM",
                SenderName = "⚡ SYSTEM",
                Content = $"🟢 {name} se conectó.",
            });

            Log($"✅ Cliente '{name}' [{clientId}] conectado. Total: {_observable.ObserverCount}");
            return session;
        }

        private async Task HandleDisconnectAsync(ClientSession session)
        {
            await _clientRegistry.UnregisterAsync(session.ClientId);
            _observable.Unsubscribe(session.ClientId);

            if (session.CurrentRoomId is not null)
                await _roomService.RemoveUserFromRoomAsync(session.CurrentRoomId, session.ClientId);

            await _observable.BroadcastAsync(new Message
            {
                Type = MessageType.UserLeft,
                SenderId = "SYSTEM",
                SenderName = "⚡ SYSTEM",
                Content = $"🔴 {session.ClientName} se desconectó.",
            });

            session.Dispose();
            Log($"❌ Cliente '{session.ClientName}' desconectado. Total: {_observable.ObserverCount}");
        }

        // ─── Acceso público para la UI del admin ──────────────────────

        public Task<IReadOnlyList<ClientInfo>> GetConnectedUsersAsync() =>
            _clientRegistry.GetAllClientsAsync();

        public Task<IReadOnlyList<RoomInfo>> GetRoomsAsync() =>
            _roomService.GetAllRoomsAsync();

        public async Task<CommandResult> ExecuteAdminCommandAsync(string command)
        {
            var ctx = new CommandContext("ADMIN", "NEON_ADMIN", true,
                Array.Empty<string>(), command);
            return await _commandRegistry.ExecuteAsync(command, ctx);
        }

        private void Log(string msg) => OnLog?.Invoke($"[{DateTime.Now:HH:mm:ss}] {msg}");

        public void Dispose()
        {
            Stop();
            _cts.Dispose();
            _socketManager.Dispose();
        }
    }
}
