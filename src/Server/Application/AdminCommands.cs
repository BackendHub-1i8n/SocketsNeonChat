using NeonChat.Server.Application;
using NeonChat.Shared.Contracts;
using NeonChat.Shared.Domain;
using System.Collections.Concurrent;

namespace NeonChat.Server.Application.Commands
{
    // ══════════════════════════════════════════════════════════════════════
    //  COMMAND PATTERN — Comandos administrativos
    //  OCP: nuevos comandos se agregan sin modificar el registry.
    //  Single Responsibility: cada comando encapsula una acción específica.
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Registry de comandos. Despacha comandos por nombre.
    /// </summary>
    public sealed class CommandRegistry : ICommandRegistry
    {
        private readonly ConcurrentDictionary<string, ICommand> _commands = new(
            StringComparer.OrdinalIgnoreCase);

        public void Register(ICommand command) =>
            _commands[command.Name] = command;

        public async Task<CommandResult> ExecuteAsync(string input, CommandContext context)
        {
            if (string.IsNullOrWhiteSpace(input))
                return CommandResult.Fail("Comando vacío.");

            var parts = input.TrimStart('/').Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0)
                return CommandResult.Fail("Formato inválido.");

            var commandName = parts[0];

            if (!_commands.TryGetValue(commandName, out var command))
                return CommandResult.Fail($"Comando desconocido: /{commandName}. Escribe /help.");

            if (command.RequiresAdmin && !context.IsAdmin)
                return CommandResult.Fail("⛔ Acceso denegado. Solo administradores.");

            var argContext = context with { Args = parts[1..] };
            return await command.ExecuteAsync(argContext);
        }

        public IEnumerable<ICommand> GetAll() => _commands.Values.OrderBy(c => c.Name);
        public ICommand? Find(string name) => _commands.GetValueOrDefault(name);
    }

    // ══════════════════════════════════════════════════════════════════════
    //  IMPLEMENTACIONES DE COMANDOS
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>/createRoom &lt;nombre&gt; [--private]</summary>
    public sealed class CreateRoomCommand : ICommand
    {
        private readonly IRoomManager _rooms;
        private readonly ChatService _chat;

        public string Name => "createRoom";
        public string Description => "Crea una nueva sala de chat.";
        public string Usage => "/createRoom <nombre> [--private]";
        public bool RequiresAdmin => true;

        public CreateRoomCommand(IRoomManager rooms, ChatService chat)
        {
            _rooms = rooms;
            _chat = chat;
        }

        public async Task<CommandResult> ExecuteAsync(CommandContext ctx)
        {
            if (ctx.Args.Length == 0)
                return CommandResult.Fail($"Uso: {Usage}");

            var name = ctx.Args[0];
            bool isPrivate = ctx.Args.Contains("--private", StringComparer.OrdinalIgnoreCase);

            var room = await _rooms.CreateRoomAsync(name, ctx.CallerId, isPrivate);

            if (room is null)
                return CommandResult.Fail($"No se pudo crear la sala '{name}'. Nombre inválido o duplicado.");

            await _chat.BroadcastSystemAsync(
                $"🏠 Admin creó la sala '{room.Name}'{(isPrivate ? " [PRIVADA]" : "")}.");

            return CommandResult.Ok($"Sala '{room.Name}' creada. ID: {room.Id}", room);
        }
    }

    /// <summary>/deleteRoom &lt;roomId&gt;</summary>
    public sealed class DeleteRoomCommand : ICommand
    {
        private readonly IRoomManager _rooms;
        private readonly ChatService _chat;

        public string Name => "deleteRoom";
        public string Description => "Elimina una sala existente.";
        public string Usage => "/deleteRoom <roomId>";
        public bool RequiresAdmin => true;

        public DeleteRoomCommand(IRoomManager rooms, ChatService chat)
        {
            _rooms = rooms;
            _chat = chat;
        }

        public async Task<CommandResult> ExecuteAsync(CommandContext ctx)
        {
            if (ctx.Args.Length == 0)
                return CommandResult.Fail($"Uso: {Usage}");

            var roomId = ctx.Args[0];
            var room = await _rooms.GetRoomAsync(roomId);

            if (room is null)
                return CommandResult.Fail($"Sala '{roomId}' no encontrada.");

            bool deleted = await _rooms.DeleteRoomAsync(roomId);

            if (!deleted)
                return CommandResult.Fail("No se pudo eliminar la sala.");

            return CommandResult.Ok($"Sala '{room.Name}' eliminada.");
        }
    }

    /// <summary>/kick &lt;userId&gt; [motivo]</summary>
    public sealed class KickUserCommand : ICommand
    {
        private readonly IClientRegistry _clients;
        private readonly IRoomManager _rooms;
        private readonly IObservableServer _observable;

        public string Name => "kick";
        public string Description => "Expulsa a un usuario del servidor.";
        public string Usage => "/kick <userId|nombre> [motivo]";
        public bool RequiresAdmin => true;

        public KickUserCommand(IClientRegistry clients, IRoomManager rooms, IObservableServer observable)
        {
            _clients = clients;
            _rooms = rooms;
            _observable = observable;
        }

        public async Task<CommandResult> ExecuteAsync(CommandContext ctx)
        {
            if (ctx.Args.Length == 0)
                return CommandResult.Fail($"Uso: {Usage}");

            var nameOrId = ctx.Args[0];
            var reason = ctx.Args.Length > 1 ? string.Join(" ", ctx.Args[1..]) : "Sin motivo";

            // Buscar por nombre o ID
            var target = await _clients.GetClientAsync(nameOrId)
                ?? await _clients.GetClientByNameAsync(nameOrId);

            if (target is null)
                return CommandResult.Fail($"Usuario '{nameOrId}' no encontrado.");

            if (target.IsAdmin)
                return CommandResult.Fail("No puedes expulsar a otro administrador.");

            // Notificar al usuario expulsado
            await _observable.NotifyClientAsync(target.Id, new Message
            {
                Type = MessageType.Disconnect,
                SenderId = "SYSTEM",
                SenderName = "⚡ SYSTEM",
                Content = $"Has sido expulsado. Motivo: {reason}",
                TargetId = target.Id
            });

            // Notificar al servidor
            await _observable.BroadcastAsync(Message.CreateSystem(
                $"⛔ {target.Name} fue expulsado por el admin. Motivo: {reason}"));

            return CommandResult.Ok($"Usuario '{target.Name}' expulsado.");
        }
    }

    /// <summary>/openPrivate &lt;userId1&gt; &lt;userId2&gt;</summary>
    public sealed class OpenPrivateChatCommand : ICommand
    {
        private readonly IClientRegistry _clients;
        private readonly IRoomManager _rooms;
        private readonly ChatService _chat;
        private readonly IObservableServer _observable;

        public string Name => "openPrivate";
        public string Description => "Abre un chat privado entre dos usuarios.";
        public string Usage => "/openPrivate <userId1> <userId2>";
        public bool RequiresAdmin => true;

        public OpenPrivateChatCommand(IClientRegistry clients, IRoomManager rooms,
            ChatService chat, IObservableServer observable)
        {
            _clients = clients;
            _rooms = rooms;
            _chat = chat;
            _observable = observable;
        }

        public async Task<CommandResult> ExecuteAsync(CommandContext ctx)
        {
            if (ctx.Args.Length < 2)
                return CommandResult.Fail($"Uso: {Usage}");

            var user1 = await _clients.GetClientAsync(ctx.Args[0])
                ?? await _clients.GetClientByNameAsync(ctx.Args[0]);
            var user2 = await _clients.GetClientAsync(ctx.Args[1])
                ?? await _clients.GetClientByNameAsync(ctx.Args[1]);

            if (user1 is null) return CommandResult.Fail($"Usuario '{ctx.Args[0]}' no encontrado.");
            if (user2 is null) return CommandResult.Fail($"Usuario '{ctx.Args[1]}' no encontrado.");

            // Crear sala privada para los dos usuarios
            var roomName = $"priv_{user1.Name}_{user2.Name}";
            var room = await _rooms.CreateRoomAsync(roomName, ctx.CallerId, isPrivate: true);

            if (room is null)
                return CommandResult.Fail("No se pudo crear el canal privado.");

            // Notificar a ambos usuarios
            var notify = new Message
            {
                Type = MessageType.JoinRoom,
                SenderId = "SYSTEM",
                SenderName = "⚡ SYSTEM",
                Content = $"El admin abrió un chat privado entre {user1.Name} y {user2.Name}.",
                RoomId = room.Id,
                Metadata = new Dictionary<string, string>
                {
                    ["roomId"] = room.Id,
                    ["roomName"] = room.Name
                }
            };

            await _observable.NotifyClientAsync(user1.Id, notify);
            await _observable.NotifyClientAsync(user2.Id, notify);

            return CommandResult.Ok(
                $"Canal privado '{room.Name}' abierto para {user1.Name} y {user2.Name}.",
                room);
        }
    }

    /// <summary>/listRooms — lista todas las salas activas</summary>
    public sealed class ListRoomsCommand : ICommand
    {
        private readonly IRoomManager _rooms;

        public string Name => "listRooms";
        public string Description => "Lista todas las salas activas.";
        public string Usage => "/listRooms";
        public bool RequiresAdmin => false;

        public ListRoomsCommand(IRoomManager rooms) => _rooms = rooms;

        public async Task<CommandResult> ExecuteAsync(CommandContext ctx)
        {
            var rooms = await _rooms.GetAllRoomsAsync();

            if (!rooms.Any())
                return CommandResult.Ok("No hay salas activas.", Array.Empty<object>());

            var list = rooms.Select(r =>
                $"  [{r.Id}] {r.Name} ({r.UserCount} usuarios){(r.IsPrivate ? " 🔒" : " 🌐")}");

            return CommandResult.Ok(
                "Salas activas:\n" + string.Join("\n", list),
                rooms);
        }
    }

    /// <summary>/listUsers — lista todos los clientes conectados</summary>
    public sealed class ListUsersCommand : ICommand
    {
        private readonly IClientRegistry _clients;

        public string Name => "listUsers";
        public string Description => "Lista todos los usuarios conectados.";
        public string Usage => "/listUsers";
        public bool RequiresAdmin => false;

        public ListUsersCommand(IClientRegistry clients) => _clients = clients;

        public async Task<CommandResult> ExecuteAsync(CommandContext ctx)
        {
            var users = await _clients.GetAllClientsAsync();

            if (!users.Any())
                return CommandResult.Ok("No hay usuarios conectados.", Array.Empty<object>());

            var list = users.Select(u =>
                $"  [{u.Id[..8]}] {u.Name}{(u.IsAdmin ? " 👑" : "")} " +
                $"(sala: {u.CurrentRoomId ?? "ninguna"})");

            return CommandResult.Ok(
                "Usuarios conectados:\n" + string.Join("\n", list),
                users);
        }
    }

    /// <summary>/help — muestra todos los comandos disponibles</summary>
    public sealed class HelpCommand : ICommand
    {
        private readonly ICommandRegistry _registry;

        public string Name => "help";
        public string Description => "Muestra todos los comandos disponibles.";
        public string Usage => "/help [comando]";
        public bool RequiresAdmin => false;

        public HelpCommand(ICommandRegistry registry) => _registry = registry;

        public Task<CommandResult> ExecuteAsync(CommandContext ctx)
        {
            IEnumerable<ICommand> commands = ctx.IsAdmin
                ? _registry.GetAll()
                : _registry.GetAll().Where(c => !c.RequiresAdmin);

            var lines = commands.Select(c =>
                $"  {c.Usage,-40} {c.Description}");

            return Task.FromResult(
                CommandResult.Ok("Comandos disponibles:\n" + string.Join("\n", lines)));
        }
    }
}
