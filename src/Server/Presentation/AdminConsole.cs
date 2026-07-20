using NeonChat.Server.Core;
using NeonChat.Shared.Contracts;
using NeonChat.Shared.Domain;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace NeonChat.Server.Presentation
{
    // ══════════════════════════════════════════════════════════════════════
    //  NEON THEME  —  paleta de colores cyberpunk
    //  Strategy Pattern: la estrategia visual es intercambiable.
    // ══════════════════════════════════════════════════════════════════════

    public static class NeonTheme
    {
        // Colores principales
        public const string Primary   = "cyan1";
        public const string Secondary = "magenta1";
        public const string Accent    = "lime";
        public const string Warning   = "yellow";
        public const string Danger    = "red";
        public const string Muted     = "grey";
        public const string Admin     = "gold1";

        // Bordes
        public static BoxBorder PanelBorder => BoxBorder.Double;
        public static BoxBorder InnerBorder => BoxBorder.Rounded;

        public static Style PrimaryStyle   => new(Color.Cyan1);
        public static Style SecondaryStyle => new(Color.Magenta1);
        public static Style AccentStyle    => new(Color.Lime);
        public static Style AdminStyle     => new(Color.Gold1, decoration: Decoration.Bold);

        public static Markup Neon(string text, string color = Primary) =>
            new($"[{color}]{Markup.Escape(text)}[/]");

        public static Markup Bold(string text, string color = Primary) =>
            new($"[bold {color}]{Markup.Escape(text)}[/]");

        public static Markup Glyph(string glyph, string color = Secondary) =>
            new($"[{color}]{glyph}[/]");

        public static Rule SectionRule(string title) =>
            new Rule($"[bold {Secondary}]  {title}  [/]")
            {
                Style = new Style(Color.Magenta1)
            };

        public static Panel CreatePanel(IRenderable content, string title, string color = Primary) =>
            new Panel(content)
            {
                Header = new PanelHeader($"[bold {color}] {title} [/]"),
                Border = PanelBorder,
                BorderStyle = new Style(Color.Cyan1)
            };
    }

    // ══════════════════════════════════════════════════════════════════════
    //  NEON DISPLAY STRATEGY  —  implementación de IDisplayStrategy
    //  Spectre.Console rendering con estética cyberpunk.
    // ══════════════════════════════════════════════════════════════════════

    public sealed class NeonDisplayStrategy : IDisplayStrategy
    {
        public void ShowMessage(Message message)
        {
            var timestamp = message.Timestamp.ToLocalTime().ToString("HH:mm:ss");
            var prefix = message.Type switch
            {
                MessageType.SystemNotification => $"[{NeonTheme.Warning}]⚡[/]",
                MessageType.PrivateChat        => $"[{NeonTheme.Secondary}]🔒[/]",
                MessageType.AdminCommand       => $"[{NeonTheme.Admin}]👑[/]",
                MessageType.AdminResponse      => $"[{NeonTheme.Admin}]💬[/]",
                MessageType.UserJoined         => $"[{NeonTheme.Accent}]🟢[/]",
                MessageType.UserLeft           => $"[{NeonTheme.Danger}]🔴[/]",
                _                              => $"[{NeonTheme.Muted}]💬[/]"
            };

            var nameColor = message.IsFromAdmin ? NeonTheme.Admin :
                            message.SenderId == "SYSTEM" ? NeonTheme.Warning : NeonTheme.Primary;

            AnsiConsole.MarkupLine(
                $"[{NeonTheme.Muted}]{timestamp}[/] {prefix} " +
                $"[bold {nameColor}]{Markup.Escape(message.SenderName)}[/] " +
                $"[{NeonTheme.Muted}]»[/] " +
                $"[white]{Markup.Escape(message.Content)}[/]");
        }

        public void ShowRoomList(IEnumerable<RoomInfo> rooms)
        {
            var table = new Table()
                .Border(TableBorder.Rounded)
                .BorderStyle(new Style(Color.Cyan1))
                .AddColumn(new TableColumn($"[bold {NeonTheme.Secondary}]ID[/]").Width(10))
                .AddColumn(new TableColumn($"[bold {NeonTheme.Primary}]NOMBRE[/]"))
                .AddColumn(new TableColumn($"[bold {NeonTheme.Accent}]USUARIOS[/]").Centered())
                .AddColumn(new TableColumn($"[bold {NeonTheme.Warning}]TIPO[/]").Centered());

            foreach (var room in rooms)
            {
                var typeTag = room.IsPrivate
                    ? $"[{NeonTheme.Secondary}]🔒 PRIVADA[/]"
                    : $"[{NeonTheme.Accent}]🌐 PÚBLICA[/]";

                table.AddRow(
                    $"[{NeonTheme.Muted}]{room.Id}[/]",
                    $"[bold {NeonTheme.Primary}]{Markup.Escape(room.Name)}[/]",
                    $"[{NeonTheme.Accent}]{room.UserCount}[/]",
                    typeTag
                );
            }

            var panel = NeonTheme.CreatePanel(table, "⟦ SALAS ACTIVAS ⟧");
            AnsiConsole.Write(panel);
        }

        public void ShowUserList(IEnumerable<ClientInfo> users)
        {
            var table = new Table()
                .Border(TableBorder.Rounded)
                .BorderStyle(new Style(Color.Magenta1))
                .AddColumn(new TableColumn($"[bold {NeonTheme.Secondary}]ID[/]").Width(14))
                .AddColumn(new TableColumn($"[bold {NeonTheme.Primary}]NOMBRE[/]"))
                .AddColumn(new TableColumn($"[bold {NeonTheme.Warning}]ROL[/]").Centered())
                .AddColumn(new TableColumn($"[bold {NeonTheme.Accent}]SALA ACTUAL[/]"));

            foreach (var user in users)
            {
                var role = user.IsAdmin
                    ? $"[bold {NeonTheme.Admin}]👑 ADMIN[/]"
                    : $"[{NeonTheme.Muted}]👤 USER[/]";

                table.AddRow(
                    $"[{NeonTheme.Muted}]{user.Id[..Math.Min(12, user.Id.Length)]}[/]",
                    $"[bold {NeonTheme.Primary}]{Markup.Escape(user.Name)}[/]",
                    role,
                    $"[{NeonTheme.Secondary}]{user.CurrentRoomId ?? "—"}[/]"
                );
            }

            var panel = NeonTheme.CreatePanel(table, "⟦ USUARIOS CONECTADOS ⟧", NeonTheme.Secondary);
            AnsiConsole.Write(panel);
        }

        public void ShowError(string error) =>
            AnsiConsole.MarkupLine($"[bold {NeonTheme.Danger}]✗ ERROR:[/] [red]{Markup.Escape(error)}[/]");

        public void ShowSuccess(string message) =>
            AnsiConsole.MarkupLine($"[bold {NeonTheme.Accent}]✓[/] [lime]{Markup.Escape(message)}[/]");

        public void ShowInfo(string message) =>
            AnsiConsole.MarkupLine($"[{NeonTheme.Primary}]ℹ[/] [cyan]{Markup.Escape(message)}[/]");

        public void ShowPrompt(string prompt) =>
            AnsiConsole.Markup($"[bold {NeonTheme.Secondary}]{Markup.Escape(prompt)}[/] ");
    }

    // ══════════════════════════════════════════════════════════════════════
    //  ADMIN CONSOLE  —  UI completa de administración con Spectre.Console
    // ══════════════════════════════════════════════════════════════════════

    public sealed class AdminConsole
    {
        private readonly ChatServer _server;
        private readonly NeonDisplayStrategy _display = new();
        private readonly CancellationTokenSource _cts = new();

        private readonly Queue<string> _logBuffer = new(capacity: 100);
        private readonly object _logLock = new();

        public AdminConsole(ChatServer server)
        {
            _server = server;
            _server.OnLog += LogEvent;
        }

        private void LogEvent(string msg)
        {
            lock (_logLock)
            {
                if (_logBuffer.Count >= 100) _logBuffer.Dequeue();
                _logBuffer.Enqueue(msg);
            }
        }

        // ─── Boot Sequence ─────────────────────────────────────────────

        public void ShowBanner()
        {
            AnsiConsole.Clear();
            AnsiConsole.Write(new FigletText("NEONCHAT")
                .Color(Color.Cyan1)
                .Centered());

            AnsiConsole.MarkupLine(
                $"\n[{NeonTheme.Secondary}]  ╔══════════════════════════════════════════════╗[/]");
            AnsiConsole.MarkupLine(
                $"[{NeonTheme.Secondary}]  ║[/]  [{NeonTheme.Primary}]Arquitectura TCP/SOLID · Cyberpunk Edition[/]  [{NeonTheme.Secondary}]║[/]");
            AnsiConsole.MarkupLine(
                $"[{NeonTheme.Secondary}]  ╚══════════════════════════════════════════════╝[/]\n");

            AnsiConsole.MarkupLine(
                $"[{NeonTheme.Muted}]  Versión 1.0 · C# · Spectre.Console · .NET 8[/]\n");
        }

        public async Task StartWithAnimationAsync()
        {
            ShowBanner();

            await AnsiConsole.Status()
                .Spinner(Spinner.Known.Dots12)
                .SpinnerStyle(new Style(Color.Cyan1))
                .StartAsync("[cyan]Inicializando sistema NeonChat...[/]", async ctx =>
                {
                    ctx.Status("[cyan]Cargando módulos de red...[/]");
                    await Task.Delay(400);

                    ctx.Status("[magenta]Configurando motor de mensajes...[/]");
                    await Task.Delay(400);

                    ctx.Status("[lime]Registrando comandos administrativos...[/]");
                    await Task.Delay(400);

                    ctx.Status("[gold1]Activando observer matrix...[/]");
                    await Task.Delay(400);
                });

            AnsiConsole.MarkupLine($"\n[bold {NeonTheme.Accent}]✓ Sistema inicializado.[/]\n");
        }

        // ─── Dashboard Live ───────────────────────────────────────────

        public async Task RunDashboardAsync()
        {
            await AnsiConsole.Live(BuildDashboard())
                .AutoClear(false)
                .Overflow(VerticalOverflow.Ellipsis)
                .StartAsync(async ctx =>
                {
                    while (!_cts.Token.IsCancellationRequested)
                    {
                        ctx.UpdateTarget(BuildDashboard());
                        await Task.Delay(2000, _cts.Token).ContinueWith(_ => { });
                    }
                });
        }

        private IRenderable BuildDashboard()
        {
            // Obtener datos de forma síncrona (la UI live es síncrona en Spectre)
            var users = _server.GetConnectedUsersAsync().GetAwaiter().GetResult();
            var rooms = _server.GetRoomsAsync().GetAwaiter().GetResult();

            // Panel usuarios
            var userTable = new Table()
                .NoBorder()
                .AddColumn(new TableColumn($"[{NeonTheme.Primary}]NOMBRE[/]"))
                .AddColumn(new TableColumn($"[{NeonTheme.Warning}]ROL[/]").Width(8))
                .AddColumn(new TableColumn($"[{NeonTheme.Accent}]SALA[/]").Width(12));

            foreach (var u in users.Take(10))
            {
                userTable.AddRow(
                    $"[{NeonTheme.Primary}]{Markup.Escape(u.Name)}[/]",
                    u.IsAdmin ? $"[{NeonTheme.Admin}]ADMIN[/]" : $"[{NeonTheme.Muted}]USER[/]",
                    $"[{NeonTheme.Secondary}]{u.CurrentRoomId?[..Math.Min(8, u.CurrentRoomId?.Length ?? 0)] ?? "—"}[/]"
                );
            }

            var userPanel = new Panel(userTable)
            {
                Header = new PanelHeader($"[bold {NeonTheme.Primary}] 👥 USUARIOS ({users.Count}) [/]"),
                Border = BoxBorder.Rounded,
                BorderStyle = new Style(Color.Cyan1)
            };

            // Panel salas
            var roomTable = new Table()
                .NoBorder()
                .AddColumn(new TableColumn($"[{NeonTheme.Primary}]SALA[/]"))
                .AddColumn(new TableColumn($"[{NeonTheme.Accent}]USERS[/]").Width(6))
                .AddColumn(new TableColumn($"[{NeonTheme.Warning}]TIPO[/]").Width(8));

            foreach (var r in rooms)
            {
                roomTable.AddRow(
                    $"[{NeonTheme.Primary}]{Markup.Escape(r.Name)}[/]",
                    $"[{NeonTheme.Accent}]{r.UserCount}[/]",
                    r.IsPrivate ? $"[{NeonTheme.Secondary}]PRIV[/]" : $"[{NeonTheme.Muted}]PUB[/]"
                );
            }

            var roomPanel = new Panel(roomTable)
            {
                Header = new PanelHeader($"[bold {NeonTheme.Secondary}] 🏠 SALAS ({rooms.Count}) [/]"),
                Border = BoxBorder.Rounded,
                BorderStyle = new Style(Color.Magenta1)
            };

            // Log panel
            var logLines = new List<string>();
            lock (_logLock)
            {
                logLines.AddRange(_logBuffer.TakeLast(8));
            }

            var logContent = new Rows(logLines.Select(l =>
                new Markup($"[{NeonTheme.Muted}]{Markup.Escape(l)}[/]")));

            var logPanel = new Panel(logContent)
            {
                Header = new PanelHeader($"[bold {NeonTheme.Accent}] ⚡ LOG [/]"),
                Border = BoxBorder.Rounded,
                BorderStyle = new Style(Color.Lime)
            };

            // Stats
            var statsTable = new Table()
                .NoBorder()
                .HideHeaders()
                .AddColumn(new TableColumn(""))
                .AddColumn(new TableColumn(""));

            statsTable.AddRow(
                $"[{NeonTheme.Muted}]Usuarios conectados:[/]",
                $"[bold {NeonTheme.Accent}]{users.Count}[/]");
            statsTable.AddRow(
                $"[{NeonTheme.Muted}]Salas activas:[/]",
                $"[bold {NeonTheme.Secondary}]{rooms.Count}[/]");
            statsTable.AddRow(
                $"[{NeonTheme.Muted}]Hora del servidor:[/]",
                $"[{NeonTheme.Warning}]{DateTime.Now:HH:mm:ss}[/]");

            var statsPanel = new Panel(statsTable)
            {
                Header = new PanelHeader($"[bold {NeonTheme.Warning}] 📊 STATS [/]"),
                Border = BoxBorder.Rounded,
                BorderStyle = new Style(Color.Yellow)
            };

            // Layout principal
            var topRow = new Columns(userPanel, roomPanel, statsPanel);

            return new Rows(
                new Markup($"\n[bold {NeonTheme.Secondary}]╔══ NEONCHAT ADMIN DASHBOARD ══╗[/]\n"),
                topRow,
                new Markup(""),
                logPanel,
                new Markup($"\n[{NeonTheme.Muted}]Comandos: /createRoom /deleteRoom /kick /openPrivate /listRooms /listUsers /help[/]\n")
            );
        }

        // ─── REPL Administrativo ──────────────────────────────────────

        public async Task RunAdminReplAsync()
        {
            AnsiConsole.MarkupLine(
                $"[{NeonTheme.Muted}]Escribe comandos (ejemplo: /help, /createRoom cyberpunk)[/]\n");

            while (!_cts.Token.IsCancellationRequested)
            {
                AnsiConsole.Markup($"[bold {NeonTheme.Admin}]👑 ADMIN >[/] [bold {NeonTheme.Primary}]$[/] ");

                var input = Console.ReadLine()?.Trim();
                if (string.IsNullOrEmpty(input)) continue;

                if (input.Equals("/exit", StringComparison.OrdinalIgnoreCase) ||
                    input.Equals("/quit", StringComparison.OrdinalIgnoreCase))
                {
                    _display.ShowInfo("Cerrando servidor...");
                    _cts.Cancel();
                    break;
                }

                if (input.Equals("/dashboard", StringComparison.OrdinalIgnoreCase))
                {
                    await RunDashboardAsync();
                    continue;
                }

                if (input.Equals("/users", StringComparison.OrdinalIgnoreCase))
                {
                    var users = await _server.GetConnectedUsersAsync();
                    _display.ShowUserList(users);
                    continue;
                }

                if (input.Equals("/rooms", StringComparison.OrdinalIgnoreCase))
                {
                    var rooms = await _server.GetRoomsAsync();
                    _display.ShowRoomList(rooms);
                    continue;
                }

                if (input.StartsWith('/'))
                {
                    var result = await _server.ExecuteAdminCommandAsync(input);

                    if (result.Success)
                        _display.ShowSuccess(result.Message);
                    else
                        _display.ShowError(result.Message);
                }
                else
                {
                    _display.ShowInfo("Los comandos deben iniciar con /. Escribe /help.");
                }
            }
        }

        public void Stop() => _cts.Cancel();
    }

    // ══════════════════════════════════════════════════════════════════════
    //  SERVER PROGRAM  —  punto de entrada del servidor
    // ══════════════════════════════════════════════════════════════════════

    public sealed class ServerProgram
    {
        public static async Task RunServerAsync(int port = 9000)
        {
            using var server = new ChatServer(port);
            var adminConsole = new AdminConsole(server);

            await adminConsole.StartWithAnimationAsync();

            // Correr servidor y REPL en paralelo
            var serverTask = server.RunAsync();
            var replTask = adminConsole.RunAdminReplAsync();

            await Task.WhenAny(serverTask, replTask);
            server.Stop();
        }
    }
}
