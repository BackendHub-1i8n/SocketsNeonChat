# 🌐 NeonChat — Sistema de Chat TCP con Arquitectura SOLID

> **C# · .NET 8 · TCP Sockets · Spectre.Console · Cyberpunk Aesthetic**

---

## 📁 Estructura del Proyecto

```
NeonChat/src/
├── Program.cs                          ← Punto de entrada (menú interactivo)
│
├── Shared/                             ← Código compartido cliente-servidor
│   ├── Domain/
│   │   └── Message.cs                 ← Entidad de mensajes + MessageType enum
│   └── Contracts/
│       └── IContracts.cs              ← Todas las interfaces (ISP, DIP)
│
├── Server/
│   ├── Domain/
│   │   ├── Entities.cs                ← Room, ClientSession, AdminSession
│   │   └── Factories.cs               ← RoomFactory, ClientSessionFactory
│   ├── Application/
│   │   ├── RoomService.cs             ← Gestión de salas (implementa IRoomManager)
│   │   ├── ChatService.cs             ← Routing de mensajes
│   │   └── AdminCommands.cs           ← Todos los ICommand (Command Pattern)
│   ├── Infrastructure/
│   │   └── NetworkLayer.cs            ← TCP socket, ClientRegistry, ObservableServer
│   ├── Core/
│   │   └── ChatServer.cs              ← Orquestador principal, MessagePipeline
│   └── Presentation/
│       └── AdminConsole.cs            ← UI Admin con Spectre.Console (neon theme)
│
└── Client/
    ├── Core/
    │   └── ClientSocketManager.cs     ← TCP client + ClientState
    ├── Application/
    │   └── ClientService.cs           ← Facade + ClientMessageDispatcher
    └── Presentation/
        └── ChatClientUI.cs            ← UI Cliente con Spectre.Console (neon theme)
```

---

## 🏗️ Principios SOLID — Mapeo Explícito

### S — Single Responsibility

| Clase | Responsabilidad Única |
|-------|----------------------|
| `ServerSocketManager` | Solo acepta conexiones TCP entrantes |
| `ClientConnectionHandler` | Solo lee y deserializa mensajes del stream |
| `RoomService` | Solo gestiona el ciclo de vida de las salas |
| `ChatService` | Solo enruta y propaga mensajes |
| `CommandRegistry` | Solo registra y despacha comandos |
| `ClientRegistry` | Solo mantiene el registro en memoria de clientes |
| `NeonDisplayStrategy` | Solo renderiza la UI con Spectre.Console |

### O — Open/Closed

```
IMessageHandler ◄── ChatMessageHandler     (nuevo tipo de mensaje: agregar handler)
                ◄── CommandMessageHandler   (sin modificar los existentes)
                ◄── InfoRequestHandler
                ◄── [tuHandler]             ← solo agregar, no modificar

ICommand ◄── CreateRoomCommand             (nuevo comando: implementar ICommand)
         ◄── DeleteRoomCommand             (registrar en CommandRegistry)
         ◄── KickUserCommand
         ◄── [tuComando]                   ← solo agregar, no modificar
```

### L — Liskov Substitution

```
IClientObserver ◄── ClientSession    } Intercambiables: Room.BroadcastAsync
                ◄── AdminSession     } acepta cualquier IClientObserver

IRoomManager    ◄── RoomService      ← sustituible por cualquier implementación
IClientRegistry ◄── ClientRegistry  ← sustituible (ej. Redis-backed registry)
```

### I — Interface Segregation

```
IMessageSender    → SendAsync()                  (solo envío)
IMessageHandler   → HandleAsync(), SupportedTypes (solo handling)
IMessagePipeline  → Register(), DispatchAsync()  (solo pipeline)
IRoomManager      → CRUD de salas                (solo salas)
IClientRegistry   → CRUD de clientes             (solo clientes)
IObservableServer → Subscribe/Notify/Broadcast   (solo observer)
ICommand          → Execute(), Name, Description  (solo comando)
IDisplayStrategy  → Show*()                      (solo visualización)
```

### D — Dependency Inversion

```
ChatServer          depende de → IRoomManager (no RoomService directo)
ChatServer          depende de → IClientRegistry (no ClientRegistry directo)
RoomService         depende de → IRoomFactory (no RoomFactory directa)
CommandMessageHandler depende de → ICommandRegistry (no CommandRegistry)
NeonDisplayStrategy depende de → IDisplayStrategy (contrato de UI)
```

---

## 🎨 Patrones de Diseño — Implementación

### Observer Pattern

```
Subject: Room / ObservableServer
Observer: IClientObserver (ClientSession, AdminSession)

Room.BroadcastAsync(message)
  └─► foreach IClientObserver in _members
        └─► observer.OnMessageReceivedAsync(message)
              └─► TcpMessageSender.SendAsync(message)
                    └─► TCP stream → cliente
```

```csharp
// Suscripción
_observable.Subscribe(session);     // agregar observador

// Notificación (broadcast a sala)
await room.BroadcastAsync(message);

// Notificación directa
await _observable.NotifyClientAsync(clientId, message);
```

### Factory Method Pattern

```
IRoomFactory
  └── RoomFactory
        ├── CreatePublicRoom(name, creatorId)  → Room (validado, sanitizado)
        └── CreatePrivateRoom(name, creatorId) → Room (sufijo _priv)

IClientSessionFactory
  └── ClientSessionFactory
        ├── CreateSession(id, name, sender)    → ClientSession
        └── CreateAdminSession(sender)         → AdminSession
```

### Command Pattern

```
ICommand ←── CreateRoomCommand   /createRoom <nombre> [--private]
         ←── DeleteRoomCommand   /deleteRoom <roomId>
         ←── KickUserCommand     /kick <userId> [motivo]
         ←── OpenPrivateChatCommand /openPrivate <u1> <u2>
         ←── ListRoomsCommand    /listRooms
         ←── ListUsersCommand    /listUsers
         ←── HelpCommand         /help

CommandRegistry.ExecuteAsync(input, context)
  └── Parsea el comando
  └── Verifica permisos (RequiresAdmin)
  └── command.ExecuteAsync(context)
  └── Responde al cliente
```

### Singleton Pattern

```csharp
// ServerSocketManager — instancia única del servidor TCP
public static ServerSocketManager GetInstance(int port = 9000)
{
    if (_instance is null)
        lock (_lock)
            _instance ??= new ServerSocketManager(port);
    return _instance;
}
```

### Strategy Pattern

```
IDisplayStrategy ←── NeonDisplayStrategy (cliente + servidor)
                       ├── ShowMessage(Message)   → colores por tipo
                       ├── ShowRoomList(rooms)    → tabla con bordes cyan
                       ├── ShowUserList(users)    → tabla con bordes magenta
                       ├── ShowError/Success/Info → íconos + colores neon
                       └── ShowPrompt(text)       → prompt estilizado

// Cambiar estrategia visual sin tocar la lógica:
IDisplayStrategy display = new MatrixDisplayStrategy(); // futuro
```

### Chain of Responsibility (MessagePipeline)

```
MessagePipeline.DispatchAsync(message)
  └─► ChatMessageHandler     (handles: RoomChat, PrivateChat)
  └─► CommandMessageHandler  (handles: AdminCommand)
  └─► InfoRequestHandler     (handles: RoomList, UserList)
  └─► [siguienteHandler]     ← extender sin modificar
```

### Facade Pattern

```
ClientService (Facade)
  ├── ConnectAsync()       → oculta handshake TCP + auth
  ├── SendChatAsync()      → oculta serialización + routing
  ├── SendPrivateAsync()   → oculta lookup de ID + envío
  ├── SendCommandAsync()   → oculta formato de mensaje
  └── RefreshRoomsAsync()  → oculta protocolo request/response
```

---

## 🔌 Protocolo de Comunicación

### Formato de mensaje

```json
{
  "id": "guid",
  "type": "RoomChat",
  "senderId": "ABCDEF123456",
  "senderName": "cyph3r",
  "targetId": null,
  "roomId": "A1B2C3D4",
  "content": "¡Hola sala!",
  "metadata": {},
  "timestamp": "2025-06-07T12:00:00Z",
  "isFromAdmin": false
}
```

**Delimitador**: newline (`\n`) — un mensaje por línea en el stream TCP.

### Flujo de conexión

```
Cliente                          Servidor
  │                                  │
  │── TCP Connect ──────────────────►│
  │                                  │
  │── {type: Connect, content: name}►│ ← Handshake
  │                                  │
  │◄─ {type: Acknowledgment} ────────│ ← clientId asignado
  │                                  │
  │◄─ {type: UserJoined, broadcast} ─┤ ← notificación global
  │                                  │
  │── {type: RoomChat, ...} ────────►│ ← chat normal
  │◄─ {type: RoomChat, broadcast} ───│ ← recibido de otros
  │                                  │
  │── {type: AdminCommand, /kick x}►│ ← comando admin
  │◄─ {type: AdminResponse} ─────────│ ← resultado
  │                                  │
  │── TCP Disconnect ───────────────►│
  │◄─ {type: UserLeft, broadcast} ───│ ← notificación global
```

---

## 💻 Uso

### Ejecutar el Servidor

```bash
# Con menú interactivo
dotnet run

# Directo en modo servidor
dotnet run -- server 9000
```

### Ejecutar el Cliente

```bash
# Con menú interactivo
dotnet run

# Directo en modo cliente
dotnet run -- client
```

### Comandos del Chat

| Comando | Descripción | Admin? |
|---------|-------------|--------|
| `/rooms` | Ver salas disponibles | No |
| `/users` | Ver usuarios conectados | No |
| `/pm <user> <msg>` | Mensaje privado | No |
| `/help` | Mostrar ayuda | No |
| `/exit` | Salir del chat | No |
| `/createRoom <nombre> [--private]` | Crear sala | ✅ |
| `/deleteRoom <roomId>` | Eliminar sala | ✅ |
| `/kick <user> [motivo]` | Expulsar usuario | ✅ |
| `/openPrivate <u1> <u2>` | Chat privado entre dos | ✅ |
| `/listRooms` | Lista de salas (server) | ✅ |
| `/listUsers` | Lista de usuarios (server) | ✅ |
| `/dashboard` | Dashboard en vivo (admin) | ✅ |

---

## 🎨 Estética Hacker Neon

### Paleta de colores (Spectre.Console)

```
Primary   = bright_cyan    ← textos principales, bordes de salas
Secondary = bright_magenta ← acento, títulos, privados
Accent    = bright_green   ← éxito, usuarios activos
Warning   = bright_yellow  ← sistema, avisos
Danger    = bright_red     ← errores, expulsiones
Admin     = gold1          ← indicador de admin
Muted     = grey           ← timestamps, metadatos
```

### Componentes visuales

- **FigletText** → banner "NEONCHAT" en ASCII art cyan/magenta
- **Panel con BoxBorder.Double** → paneles con doble borde neon
- **Table con TableBorder.Rounded** → tablas con esquinas redondeadas
- **Status spinner** → animación de carga con Spinner.Dots12
- **Live dashboard** → actualización automática cada 2 segundos
- **Prompt personalizado** → `cyph3r@lobby > $` con colores por rol

---

## 🔧 Extensión del Sistema

### Agregar un nuevo comando

```csharp
// 1. Implementar ICommand
public sealed class BanUserCommand : ICommand
{
    public string Name => "ban";
    public string Description => "Banea a un usuario permanentemente.";
    public string Usage => "/ban <userId> [días]";
    public bool RequiresAdmin => true;

    public async Task<CommandResult> ExecuteAsync(CommandContext ctx)
    {
        // tu lógica aquí
        return CommandResult.Ok("Usuario baneado.");
    }
}

// 2. Registrar en ChatServer.RegisterCommands()
_commandRegistry.Register(new BanUserCommand(_clientRegistry, _banList));
```

### Agregar un nuevo tipo de mensaje

```csharp
// 1. Agregar al enum MessageType
public enum MessageType { ..., FileTransfer }

// 2. Implementar IMessageHandler
public sealed class FileTransferHandler : IMessageHandler
{
    public IEnumerable<MessageType> SupportedTypes => [MessageType.FileTransfer];
    public async Task<bool> HandleAsync(Message msg, CancellationToken ct) { ... }
}

// 3. Registrar en ChatServer.RegisterHandlers()
_pipeline.Register(new FileTransferHandler(...));
```

### Cambiar el backend de persistencia

```csharp
// ClientRegistry → RedisClientRegistry (misma interfaz IClientRegistry)
// RoomService → DatabaseRoomService (misma interfaz IRoomManager)
// ChatService → PersistentChatService (misma interfaz)
// No se requiere modificar ningún otro archivo.
```

---

## 📦 Dependencias

| Paquete | Versión | Uso |
|---------|---------|-----|
| `Spectre.Console` | 0.49.1 | UI enriquecida (tablas, paneles, spinners, colores ANSI) |
| `System.Text.Json` | 8.x (built-in) | Serialización de mensajes |
| `System.Net.Sockets` | 8.x (built-in) | TCP sockets |

> **Nota:** `Spectre.Console` requiere acceso a NuGet.org.  
> En entornos sin internet, el proyecto incluye `Stubs/SpectreStub.cs`  
> que implementa la API mínima sobre `System.Console`.

---

## 📊 Métricas del Proyecto

| Métrica | Valor |
|---------|-------|
| Archivos `.cs` | 14 |
| Líneas de código | ~3,430 |
| Interfaces definidas | 12 |
| Patrones implementados | 7 |
| Capas arquitectónicas | 4 |
| Comandos disponibles | 8 |
| Tipos de mensaje | 22 |
