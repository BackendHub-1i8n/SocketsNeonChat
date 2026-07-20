using NeonChat.Shared.Domain;

namespace NeonChat.Shared.Contracts
{
    // ══════════════════════════════════════════════════════════════════════
    //  CONTRATOS DE RED  (Interface Segregation Principle)
    //  Cada interfaz tiene una responsabilidad única y cohesionada.
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Contrato para enviar mensajes a través del socket.
    /// ISP: separado del contrato de recepción.
    /// </summary>
    public interface IMessageSender
    {
        Task SendAsync(Message message, CancellationToken ct = default);
    }

    /// <summary>
    /// Contrato para manejar mensajes entrantes.
    /// ISP: separado del contrato de envío.
    /// </summary>
    public interface IMessageHandler
    {
        /// <summary>
        /// Procesa un mensaje recibido. Retorna true si fue manejado correctamente.
        /// Open/Closed: nuevos handlers se agregan sin modificar los existentes.
        /// </summary>
        Task<bool> HandleAsync(Message message, CancellationToken ct = default);

        /// <summary>
        /// Tipos de mensaje que este handler puede procesar.
        /// Permite routing eficiente en el pipeline.
        /// </summary>
        IEnumerable<MessageType> SupportedTypes { get; }
    }

    /// <summary>
    /// Pipeline de handlers — aplica Chain of Responsibility.
    /// </summary>
    public interface IMessagePipeline
    {
        void Register(IMessageHandler handler);
        Task DispatchAsync(Message message, CancellationToken ct = default);
    }

    // ══════════════════════════════════════════════════════════════════════
    //  CONTRATOS DE DOMINIO
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Contrato de gestión de salas.
    /// DIP: la capa de aplicación depende de esta abstracción, no de la implementación.
    /// </summary>
    public interface IRoomManager
    {
        Task<RoomInfo?> CreateRoomAsync(string name, string creatorId, bool isPrivate = false);
        Task<bool> DeleteRoomAsync(string roomId);
        Task<bool> AddUserToRoomAsync(string roomId, string userId);
        Task<bool> RemoveUserFromRoomAsync(string roomId, string userId);
        Task<RoomInfo?> GetRoomAsync(string roomId);
        Task<IReadOnlyList<RoomInfo>> GetAllRoomsAsync();
        Task<IReadOnlyList<string>> GetRoomUsersAsync(string roomId);
    }

    /// <summary>
    /// Contrato de gestión de clientes conectados.
    /// LSP: cualquier implementación puede reemplazar a otra sin romper el sistema.
    /// </summary>
    public interface IClientRegistry
    {
        Task RegisterAsync(ClientInfo client);
        Task UnregisterAsync(string clientId);
        Task<ClientInfo?> GetClientAsync(string clientId);
        Task<ClientInfo?> GetClientByNameAsync(string name);
        Task<IReadOnlyList<ClientInfo>> GetAllClientsAsync();
        Task<bool> IsConnectedAsync(string clientId);
    }

    /// <summary>
    /// Contrato de observador para el patrón Observer.
    /// Permite que clientes se suscriban a eventos del servidor.
    /// </summary>
    public interface IClientObserver
    {
        string ClientId { get; }
        Task OnMessageReceivedAsync(Message message);
        Task OnRoomEventAsync(RoomEvent roomEvent);
        Task OnUserEventAsync(UserEvent userEvent);
    }

    /// <summary>
    /// Subject del patrón Observer — el servidor notifica a los observadores.
    /// </summary>
    public interface IObservableServer
    {
        void Subscribe(IClientObserver observer);
        void Unsubscribe(string clientId);
        Task NotifyRoomAsync(string roomId, Message message);
        Task NotifyClientAsync(string clientId, Message message);
        Task BroadcastAsync(Message message);
    }

    // ══════════════════════════════════════════════════════════════════════
    //  CONTRATOS DE COMANDOS  (Command Pattern)
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Contrato base para todos los comandos administrativos.
    /// Command Pattern: encapsula una acción como objeto.
    /// </summary>
    public interface ICommand
    {
        string Name { get; }
        string Description { get; }
        string Usage { get; }
        bool RequiresAdmin { get; }
        Task<CommandResult> ExecuteAsync(CommandContext context);
    }

    /// <summary>
    /// Registry de comandos — permite extensión sin modificación (OCP).
    /// </summary>
    public interface ICommandRegistry
    {
        void Register(ICommand command);
        Task<CommandResult> ExecuteAsync(string input, CommandContext context);
        IEnumerable<ICommand> GetAll();
        ICommand? Find(string name);
    }

    // ══════════════════════════════════════════════════════════════════════
    //  CONTRATOS DE PRESENTACIÓN  (Strategy Pattern)
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Estrategia de visualización — permite cambiar el estilo visual (Strategy Pattern).
    /// </summary>
    public interface IDisplayStrategy
    {
        void ShowMessage(Message message);
        void ShowRoomList(IEnumerable<RoomInfo> rooms);
        void ShowUserList(IEnumerable<ClientInfo> users);
        void ShowError(string error);
        void ShowSuccess(string message);
        void ShowInfo(string message);
        void ShowPrompt(string prompt);
    }

    // ══════════════════════════════════════════════════════════════════════
    //  VALUE OBJECTS / DTOs
    // ══════════════════════════════════════════════════════════════════════

    public sealed record RoomInfo(
        string Id,
        string Name,
        string CreatorId,
        bool IsPrivate,
        DateTime CreatedAt,
        int UserCount = 0
    );

    public sealed record ClientInfo(
        string Id,
        string Name,
        bool IsAdmin,
        DateTime ConnectedAt,
        string? CurrentRoomId = null
    );

    public sealed record CommandContext(
        string CallerId,
        string CallerName,
        bool IsAdmin,
        string[] Args,
        string RawInput
    );

    public sealed record CommandResult(
        bool Success,
        string Message,
        object? Data = null
    )
    {
        public static CommandResult Ok(string msg, object? data = null) =>
            new(true, msg, data);

        public static CommandResult Fail(string msg) =>
            new(false, msg);
    }

    public sealed record RoomEvent(
        RoomEventType Type,
        RoomInfo Room,
        string? UserId = null,
        string? UserName = null
    );

    public sealed record UserEvent(
        UserEventType Type,
        ClientInfo User
    );

    public enum RoomEventType { Created, Deleted, UserJoined, UserLeft }
    public enum UserEventType { Connected, Disconnected }
}
