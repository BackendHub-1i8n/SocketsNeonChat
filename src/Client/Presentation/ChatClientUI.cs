using NeonChat.Client.Application;
using NeonChat.Client.Core;
using NeonChat.Shared.Contracts;
using NeonChat.Shared.Domain;
using Spectre.Console;

namespace NeonChat.Client.Presentation
{
    // ══════════════════════════════════════════════════════════════════════
    //  CLIENT NEON DISPLAY  —  Strategy de visualización para el cliente
    //  Implementa IDisplayStrategy para el lado cliente.
    // ══════════════════════════════════════════════════════════════════════

    public sealed class ClientNeonDisplay : IDisplayStrategy
    {
        private static readonly string[] _neonPalette =
        [
            "cyan1", "magenta1", "lime",
            "yellow", "cyan", "magenta", "green"
        ];

        private readonly Dictionary<string, string> _userColors = new();
        private int _colorIndex;

        private string GetUserColor(string userId)
        {
            if (!_userColors.TryGetValue(userId, out var color))
            {
                color = _neonPalette[_colorIndex % _neonPalette.Length];
                _userColors[userId] = color;
                _colorIndex++;
            }
            return color;
        }

        public void ShowMessage(Message message)
        {
            var time = message.Timestamp.ToLocalTime().ToString("HH:mm");

            switch (message.Type)
            {
                case MessageType.SystemNotification:
                case MessageType.UserJoined:
                case MessageType.UserLeft:
                    AnsiConsole.MarkupLine(
                        $"  [grey]{time}[/] [yellow]⚡[/] [grey]{Markup.Escape(message.Content)}[/]");
                    break;

                case MessageType.PrivateChat:
                    var isOwn = message.SenderId == "SELF";
                    AnsiConsole.MarkupLine(
                        $"  [grey]{time}[/] [magenta1]🔒 PM[/] " +
                        $"[bold magenta1]{Markup.Escape(message.SenderName)}[/]" +
                        $"[grey] »[/] [italic white]{Markup.Escape(message.Content)}[/]");
                    break;

                case MessageType.AdminResponse:
                    var success = message.SenderName.Contains("✅");
                    var color = success ? "lime" : "red";
                    AnsiConsole.MarkupLine(
                        $"  [grey]{time}[/] [{color}]{Markup.Escape(message.SenderName)}[/] " +
                        $"[white]{Markup.Escape(message.Content)}[/]");
                    break;

                case MessageType.Error:
                    AnsiConsole.MarkupLine(
                        $"  [grey]{time}[/] [bold red]✗[/] [red]{Markup.Escape(message.Content)}[/]");
                    break;

                default:
                    var userColor = GetUserColor(message.SenderId);
                    AnsiConsole.MarkupLine(
                        $"  [grey]{time}[/] [bold {userColor}]{Markup.Escape(message.SenderName)}[/]" +
                        $"[grey] »[/] [white]{Markup.Escape(message.Content)}[/]");
                    break;
            }
        }

        public void ShowRoomList(IEnumerable<RoomInfo> rooms)
        {
            var table = new Table()
                .Border(TableBorder.Rounded)
                .BorderStyle(new Style(Color.Cyan1))
                .AddColumn(new TableColumn("[cyan1]ID[/]").Width(10))
                .AddColumn(new TableColumn("[cyan1]NOMBRE[/]"))
                .AddColumn(new TableColumn("[lime]USERS[/]").Centered())
                .AddColumn(new TableColumn("[magenta1]TIPO[/]").Centered());

            foreach (var r in rooms)
            {
                table.AddRow(
                    $"[grey]{r.Id}[/]",
                    $"[cyan1]{Markup.Escape(r.Name)}[/]",
                    $"[lime]{r.UserCount}[/]",
                    r.IsPrivate ? "[magenta1]🔒 PRIV[/]" : "[grey]🌐 PUB[/]"
                );
            }

            AnsiConsole.Write(new Panel(table)
            {
                Header = new PanelHeader("[bold cyan1] 🏠 SALAS DISPONIBLES [/]"),
                Border = BoxBorder.Double,
                BorderStyle = new Style(Color.Cyan1)
            });
        }

        public void ShowUserList(IEnumerable<ClientInfo> users)
        {
            var table = new Table()
                .Border(TableBorder.Rounded)
                .BorderStyle(new Style(Color.Magenta1))
                .AddColumn(new TableColumn("[magenta1]NOMBRE[/]"))
                .AddColumn(new TableColumn("[yellow]ROL[/]").Centered())
                .AddColumn(new TableColumn("[grey]SALA[/]"));

            foreach (var u in users)
            {
                table.AddRow(
                    $"[cyan1]{Markup.Escape(u.Name)}[/]",
                    u.IsAdmin ? "[bold gold1]👑 ADMIN[/]" : "[grey]👤 USER[/]",
                    $"[grey]{u.CurrentRoomId ?? "—"}[/]"
                );
            }

            AnsiConsole.Write(new Panel(table)
            {
                Header = new PanelHeader("[bold magenta1] 👥 USUARIOS [/]"),
                Border = BoxBorder.Double,
                BorderStyle = new Style(Color.Magenta1)
            });
        }

        public void ShowError(string error) =>
            AnsiConsole.MarkupLine($"[bold red]✗ ERROR:[/] [red]{Markup.Escape(error)}[/]");

        public void ShowSuccess(string message) =>
            AnsiConsole.MarkupLine($"[bold lime]✓[/] [lime]{Markup.Escape(message)}[/]");

        public void ShowInfo(string message) =>
            AnsiConsole.MarkupLine($"[cyan1]ℹ[/] [cyan]{Markup.Escape(message)}[/]");

        public void ShowPrompt(string prompt) =>
            AnsiConsole.Markup($"[bold cyan1]{Markup.Escape(prompt)}[/] ");
    }

    // ══════════════════════════════════════════════════════════════════════
    //  CHAT CLIENT UI  —  interfaz completa del cliente con Spectre.Console
    // ══════════════════════════════════════════════════════════════════════

    public sealed class ChatClientUI
    {
        private readonly ClientService _service;
        private readonly ClientNeonDisplay _display = new();
        private readonly CancellationTokenSource _cts = new();

        private bool _refreshingRooms;

        public ChatClientUI(ClientService service)
        {
            _service = service;
            WireEvents();
        }

        private void WireEvents()
        {
            var d = _service.Dispatcher;

            d.OnChatMessage += msg => _display.ShowMessage(msg);
            d.OnSystemMessage += msg => _display.ShowMessage(msg);
            d.OnPrivateMessage += msg => _display.ShowMessage(msg);
            d.OnCommandResponse += msg => _display.ShowMessage(msg);

            d.OnConnected += welcome =>
            {
                _display.ShowSuccess(welcome);
                PrintRoomHeader();
            };

            d.OnDisconnected += () =>
            {
                AnsiConsole.MarkupLine("\n[bold red]Desconectado del servidor.[/]");
                _cts.Cancel();
            };

            d.OnRoomsUpdated += rooms =>
            {
                if (_refreshingRooms)
                    _display.ShowRoomList(rooms);
                _refreshingRooms = false;
            };

            d.OnUsersUpdated += users => _display.ShowUserList(users);

            d.OnRoomCreated += (id, name) =>
                AnsiConsole.MarkupLine(
                    $"\n[lime]✚ Nueva sala:[/] [bold cyan1]{Markup.Escape(name)}[/] [grey]({id})[/]");

            d.OnRoomDeleted += id =>
                AnsiConsole.MarkupLine(
                    $"\n[red]✖ Sala eliminada:[/] [grey]{id}[/]");

            d.OnJoinRoom += roomId =>
            {
                AnsiConsole.MarkupLine(
                    $"\n[lime]→ Entraste a la sala:[/] [bold cyan1]{roomId}[/]");
                PrintRoomHeader();
            };
        }

        // ─── Banner ─────────────────────────────────────────────────────

        public void ShowClientBanner()
        {
            AnsiConsole.Clear();

            AnsiConsole.Write(new FigletText("NEONCHAT")
                .Color(Color.Magenta1)
                .Centered());

            AnsiConsole.MarkupLine(
                "[cyan1]  ══════════════════════════════════════════[/]");
            AnsiConsole.MarkupLine(
                "[grey]           Cliente de chat cyberpunk v1.0[/]");
            AnsiConsole.MarkupLine(
                "[cyan1]  ══════════════════════════════════════════[/]\n");
        }

        private void PrintRoomHeader()
        {
            var room = _service.State.CurrentRoomName ?? _service.State.CurrentRoomId ?? "—";
            AnsiConsole.MarkupLine(
                $"\n[cyan1]  ╔═══════════════════════════════╗[/]");
            AnsiConsole.MarkupLine(
                $"[cyan1]  ║[/] [bold white]Sala actual: [cyan1]{Markup.Escape(room)}[/][cyan1]  ║[/]");
            AnsiConsole.MarkupLine(
                $"[cyan1]  ╚═══════════════════════════════╝[/]\n");
        }

        // ─── Conexión con spinner ────────────────────────────────────

        public async Task<bool> ConnectWithAnimationAsync(
            string host, int port, string username, bool isAdmin)
        {
            bool result = false;

            await AnsiConsole.Status()
                .Spinner(Spinner.Known.BouncingBar)
                .SpinnerStyle(new Style(Color.Magenta1))
                .StartAsync($"[magenta]Conectando a {host}:{port}...[/]", async ctx =>
                {
                    ctx.Status("[cyan]Estableciendo conexión TCP...[/]");
                    result = await _service.ConnectAsync(host, port, username, isAdmin);

                    if (result)
                    {
                        ctx.Status("[lime]Autenticando...[/]");
                        await Task.Delay(300);
                    }
                });

            return result;
        }

        // ─── REPL del cliente ──────────────────────────────────────────

        public async Task RunAsync()
        {
            ShowHelp();

            while (!_cts.Token.IsCancellationRequested && _service.State.IsConnected)
            {
                var roomLabel = _service.State.CurrentRoomName
                    ?? _service.State.CurrentRoomId
                    ?? "no-room";

                AnsiConsole.Markup(
                    $"[bold magenta1]{Markup.Escape(_service.State.Username)}[/]" +
                    $"[grey]@[/][cyan1]{Markup.Escape(roomLabel)}[/]" +
                    $"[magenta1] >[/] ");

                string? input;
                try
                {
                    input = Console.ReadLine()?.Trim();
                }
                catch
                {
                    break;
                }

                if (string.IsNullOrEmpty(input)) continue;

                if (input.Equals("/exit", StringComparison.OrdinalIgnoreCase) ||
                    input.Equals("/quit", StringComparison.OrdinalIgnoreCase))
                {
                    _service.Disconnect();
                    break;
                }

                await ProcessInputAsync(input);
            }

            AnsiConsole.MarkupLine("\n[cyan1]Sesión terminada. ¡Hasta la próxima![/]");
        }

        private async Task ProcessInputAsync(string input)
        {
            // Comandos locales del cliente
            if (input.Equals("/help", StringComparison.OrdinalIgnoreCase))
            {
                ShowHelp();
                return;
            }

            if (input.Equals("/rooms", StringComparison.OrdinalIgnoreCase))
            {
                _refreshingRooms = true;
                await _service.RefreshRoomsAsync();
                await Task.Delay(300); // Esperar respuesta
                return;
            }

            if (input.Equals("/users", StringComparison.OrdinalIgnoreCase))
            {
                await _service.RefreshUsersAsync();
                await Task.Delay(300);
                return;
            }

            // Mensaje privado: /pm <nombre|id> <mensaje>
            if (input.StartsWith("/pm ", StringComparison.OrdinalIgnoreCase))
            {
                var parts = input[4..].Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 2)
                {
                    _display.ShowError("Uso: /pm <usuario> <mensaje>");
                    return;
                }

                // Buscar ID del usuario por nombre
                var target = _service.State.KnownUsers
                    .FirstOrDefault(u => u.Name.Equals(parts[0], StringComparison.OrdinalIgnoreCase));

                if (target is null)
                {
                    _display.ShowError($"Usuario '{parts[0]}' no encontrado. Usa /users primero.");
                    return;
                }

                await _service.SendPrivateAsync(target.Id, parts[1]);
                AnsiConsole.MarkupLine(
                    $"  [grey]{DateTime.Now:HH:mm}[/] [magenta1]🔒 PM » {Markup.Escape(target.Name)}[/]: " +
                    $"[white]{Markup.Escape(parts[1])}[/]");
                return;
            }

            // Comandos de servidor (admin y generales)
            if (input.StartsWith('/'))
            {
                await _service.SendCommandAsync(input);
                return;
            }

            // Mensaje normal a la sala actual
            if (_service.State.CurrentRoomId is null)
            {
                _display.ShowError("No estás en ninguna sala. Únete con /join <roomId>.");
                return;
            }

            await _service.SendChatAsync(input);
        }

        private void ShowHelp()
        {
            var helpPanel = new Panel(new Markup(
                $"[bold cyan1]/rooms[/]           [grey]Ver salas disponibles[/]\n" +
                $"[bold cyan1]/users[/]           [grey]Ver usuarios conectados[/]\n" +
                $"[bold cyan1]/pm <user> <msg>[/] [grey]Mensaje privado[/]\n" +
                $"[bold cyan1]/join <roomId>[/]   [grey]Unirse a una sala[/]\n" +
                $"[bold cyan1]/help[/]            [grey]Mostrar esta ayuda[/]\n" +
                $"[bold cyan1]/exit[/]            [grey]Salir del chat[/]\n" +
                $"\n[bold gold1]Comandos admin:[/]\n" +
                $"[gold1]/createRoom <nombre>[/] [grey]Crear sala[/]\n" +
                $"[gold1]/deleteRoom <id>[/]    [grey]Eliminar sala[/]\n" +
                $"[gold1]/kick <user>[/]        [grey]Expulsar usuario[/]\n" +
                $"[gold1]/openPrivate <u1> <u2>[/] [grey]Chat privado[/]\n" +
                $"[gold1]/listRooms[/]          [grey]Listar salas (server)[/]\n" +
                $"[gold1]/listUsers[/]          [grey]Listar usuarios (server)[/]"
            ))
            {
                Header = new PanelHeader("[bold cyan1] ⟦ COMANDOS NEONCHAT ⟧ [/]"),
                Border = BoxBorder.Double,
                BorderStyle = new Style(Color.Cyan1),
                Padding = new Padding(1, 0)
            };

            AnsiConsole.Write(helpPanel);
            AnsiConsole.WriteLine();
        }

        // ─── Asistente de conexión ─────────────────────────────────────

        public static ConnectionParams PromptConnection()
        {
            AnsiConsole.MarkupLine("[cyan1]╔══ CONFIGURACIÓN DE CONEXIÓN ══╗[/]\n");

            var host = AnsiConsole.Ask<string>(
                "[cyan1]Servidor[/] [grey](default: localhost):[/]",
                "localhost");

            var port = AnsiConsole.Ask<int>(
                "[cyan1]Puerto[/] [grey](default: 9000):[/]",
                9000);

            var username = AnsiConsole.Ask<string>("[magenta1]Nombre de usuario:[/]");

            var isAdmin = AnsiConsole.Confirm(
                "[gold1]¿Conectar como administrador?[/]", false);

            AnsiConsole.WriteLine();

            return new ConnectionParams(host, port, username, isAdmin);
        }
    }

    public sealed record ConnectionParams(string Host, int Port, string Username, bool IsAdmin);

    // ══════════════════════════════════════════════════════════════════════
    //  CLIENT PROGRAM  —  punto de entrada del cliente
    // ══════════════════════════════════════════════════════════════════════

    public sealed class ClientProgram
    {
        public static async Task RunClientAsync()
        {
            using var service = new ClientService();
            var ui = new ChatClientUI(service);

            ui.ShowClientBanner();
            var conn = ChatClientUI.PromptConnection();

            bool connected = await ui.ConnectWithAnimationAsync(
                conn.Host, conn.Port, conn.Username, conn.IsAdmin);

            if (!connected)
            {
                AnsiConsole.MarkupLine(
                    $"[bold red]✗ No se pudo conectar a {conn.Host}:{conn.Port}[/]");
                return;
            }

            // Esperar Acknowledgment
            await Task.Delay(500);

            // Cargar datos iniciales
            await service.RefreshRoomsAsync();
            await service.RefreshUsersAsync();
            await Task.Delay(300);

            await ui.RunAsync();
        }
    }
}
