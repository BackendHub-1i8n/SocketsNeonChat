using NeonChat.Client.Presentation;
using NeonChat.Server.Presentation;
using Spectre.Console;

// ══════════════════════════════════════════════════════════════════════════
//  NEONCHAT — Punto de entrada principal
//  Ejecuta en modo servidor o cliente según el argumento.
//
//  Uso:
//    dotnet run -- server [port]     → Inicia el servidor
//    dotnet run -- client            → Inicia el cliente
//    dotnet run                      → Muestra el menú interactivo
// ══════════════════════════════════════════════════════════════════════════

if (args.Length > 0)
{
    switch (args[0].ToLower())
    {
        case "server":
            int serverPort = args.Length > 1 && int.TryParse(args[1], out int p) ? p : 9000;
            await ServerProgram.RunServerAsync(serverPort);
            return;

        case "client":
            await ClientProgram.RunClientAsync();
            return;
    }
}

// Menú interactivo
ShowMainMenu();

static void ShowMainMenu()
{
    AnsiConsole.Clear();

    AnsiConsole.Write(new FigletText("NEONCHAT")
        .Color(Color.Cyan1)
        .Centered());

    AnsiConsole.MarkupLine("[magenta1]  ══════════════════════════════════════════════════[/]");
    AnsiConsole.MarkupLine("[grey]         Sistema de chat TCP · Arquitectura SOLID[/]");
    AnsiConsole.MarkupLine("[magenta1]  ══════════════════════════════════════════════════[/]\n");

    var choice = AnsiConsole.Prompt(
        new SelectionPrompt<string>()
            .Title("[bold cyan1]¿Cómo deseas ejecutar NeonChat?[/]")
            .HighlightStyle(new Style(Color.Cyan1, decoration: Decoration.Bold))
            .AddChoices(
                "🖥  Servidor (Admin Dashboard)",
                "💬 Cliente (Chat)",
                "❌ Salir"
            ));

    AnsiConsole.Clear();

    if (choice.StartsWith("🖥"))
    {
        var port = AnsiConsole.Ask<int>(
            "[cyan1]Puerto del servidor[/] [grey](default: 9000):[/]", 9000);

        ServerProgram.RunServerAsync(port).GetAwaiter().GetResult();
    }
    else if (choice.StartsWith("💬"))
    {
        ClientProgram.RunClientAsync().GetAwaiter().GetResult();
    }
}
