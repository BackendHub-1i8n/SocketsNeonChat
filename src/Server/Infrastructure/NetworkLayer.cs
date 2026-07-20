using NeonChat.Server.Domain;
using NeonChat.Shared.Contracts;
using NeonChat.Shared.Domain;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace NeonChat.Server.Infrastructure
{
    // ══════════════════════════════════════════════════════════════════════
    //  TCP MESSAGE SENDER  —  adaptador de socket para IMessageSender
    //  Capa de Infraestructura: implementa el contrato de la capa de dominio.
    //  DIP: el dominio no conoce TcpClient, solo IMessageSender.
    // ══════════════════════════════════════════════════════════════════════

    public sealed class TcpMessageSender : IMessageSender, IDisposable
    {
        private readonly TcpClient _client;
        private readonly SemaphoreSlim _writeLock = new(1, 1);
        private bool _disposed;

        public TcpMessageSender(TcpClient client) => _client = client;

        public async Task SendAsync(Message message, CancellationToken ct = default)
        {
            if (_disposed) return;

            await _writeLock.WaitAsync(ct);
            try
            {
                var json = message.Serialize();
                var bytes = Encoding.UTF8.GetBytes(json + "\n"); // newline como delimitador
                await _client.GetStream().WriteAsync(bytes, ct);
            }
            catch (Exception)
            {
                // Socket roto — el receptor lo detectará
            }
            finally
            {
                _writeLock.Release();
            }
        }

        public void Dispose()
        {
            _disposed = true;
            _writeLock.Dispose();
        }
    }

    // ══════════════════════════════════════════════════════════════════════
    //  CLIENT REGISTRY  —  registro en memoria de clientes activos
    // ══════════════════════════════════════════════════════════════════════

    public sealed class ClientRegistry : IClientRegistry
    {
        // Mapas en memoria: rápido, thread-safe
        private readonly ConcurrentDictionary<string, ClientInfo> _byId = new();
        private readonly ConcurrentDictionary<string, string> _nameToId = new(
            StringComparer.OrdinalIgnoreCase);

        public Task RegisterAsync(ClientInfo client)
        {
            _byId[client.Id] = client;
            _nameToId[client.Name] = client.Id;
            return Task.CompletedTask;
        }

        public Task UnregisterAsync(string clientId)
        {
            if (_byId.TryRemove(clientId, out var client))
                _nameToId.TryRemove(client.Name, out _);
            return Task.CompletedTask;
        }

        public Task<ClientInfo?> GetClientAsync(string clientId)
        {
            _byId.TryGetValue(clientId, out var client);
            return Task.FromResult(client);
        }

        public Task<ClientInfo?> GetClientByNameAsync(string name)
        {
            if (_nameToId.TryGetValue(name, out var id))
                return GetClientAsync(id);
            return Task.FromResult<ClientInfo?>(null);
        }

        public Task<IReadOnlyList<ClientInfo>> GetAllClientsAsync() =>
            Task.FromResult<IReadOnlyList<ClientInfo>>(_byId.Values.ToList());

        public Task<bool> IsConnectedAsync(string clientId) =>
            Task.FromResult(_byId.ContainsKey(clientId));

        public void UpdateClient(ClientInfo updated)
        {
            if (_byId.ContainsKey(updated.Id))
                _byId[updated.Id] = updated;
        }
    }

    // ══════════════════════════════════════════════════════════════════════
    //  OBSERVABLE SERVER  —  implementa el Subject del patrón Observer
    // ══════════════════════════════════════════════════════════════════════

    public sealed class ObservableServer : IObservableServer
    {
        private readonly ConcurrentDictionary<string, IClientObserver> _observers = new();

        public void Subscribe(IClientObserver observer) =>
            _observers[observer.ClientId] = observer;

        public void Unsubscribe(string clientId) =>
            _observers.TryRemove(clientId, out _);

        public async Task NotifyRoomAsync(string roomId, Message message)
        {
            // Delegado a RoomService para el broadcast por sala
            await Task.CompletedTask;
        }

        public async Task NotifyClientAsync(string clientId, Message message)
        {
            if (_observers.TryGetValue(clientId, out var observer))
            {
                try { await observer.OnMessageReceivedAsync(message); }
                catch { /* Observador muerto */ }
            }
        }

        public async Task BroadcastAsync(Message message)
        {
            var tasks = _observers.Values
                .Select(o => SafeNotifyAsync(o, message));
            await Task.WhenAll(tasks);
        }

        private static async Task SafeNotifyAsync(IClientObserver observer, Message message)
        {
            try { await observer.OnMessageReceivedAsync(message); }
            catch { /* Absorber excepciones de observadores muertos */ }
        }

        public int ObserverCount => _observers.Count;
    }

    // ══════════════════════════════════════════════════════════════════════
    //  SERVER SOCKET MANAGER  —  acepta conexiones TCP entrantes
    //  Singleton: solo una instancia activa del servidor.
    //  Single Responsibility: solo gestiona el ciclo accept/listen.
    // ══════════════════════════════════════════════════════════════════════

    public sealed class ServerSocketManager : IDisposable
    {
        // Singleton
        private static ServerSocketManager? _instance;
        private static readonly object _lock = new();

        public static ServerSocketManager GetInstance(int port = 9000)
        {
            if (_instance is null)
            {
                lock (_lock)
                {
                    _instance ??= new ServerSocketManager(port);
                }
            }
            return _instance;
        }

        private readonly TcpListener _listener;
        private readonly int _port;
        private bool _running;
        private bool _disposed;

        // Evento cuando llega un nuevo cliente (DIP: desacopla con Action)
        public event Func<TcpClient, Task>? OnClientConnected;

        private ServerSocketManager(int port)
        {
            _port = port;
            _listener = new TcpListener(IPAddress.Any, port);
        }

        public void Start()
        {
            if (_running) return;
            _listener.Start(backlog: 50);
            _running = true;
        }

        public async Task AcceptClientsAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested && _running)
            {
                try
                {
                    var client = await _listener.AcceptTcpClientAsync(ct);
                    ConfigureClient(client);

                    // No await — cada cliente corre en su propio Task
                    _ = Task.Run(() => OnClientConnected?.Invoke(client), ct);
                }
                catch (OperationCanceledException) { break; }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"[ServerSocket] Error al aceptar cliente: {ex.Message}");
                }
            }
        }

        private static void ConfigureClient(TcpClient client)
        {
            client.NoDelay = true;
            client.ReceiveTimeout = 30_000;
            client.SendTimeout = 10_000;
            client.ReceiveBufferSize = 65536;
            client.SendBufferSize = 65536;
        }

        public void Stop()
        {
            _running = false;
            _listener.Stop();
        }

        public int Port => _port;

        public void Dispose()
        {
            if (_disposed) return;
            Stop();
            _disposed = true;
            _instance = null;
        }
    }

    // ══════════════════════════════════════════════════════════════════════
    //  CLIENT CONNECTION HANDLER  —  lee mensajes de un cliente TCP
    //  Single Responsibility: solo lee y parsea mensajes del stream TCP.
    // ══════════════════════════════════════════════════════════════════════

    public sealed class ClientConnectionHandler
    {
        private readonly TcpClient _tcpClient;
        private readonly TcpMessageSender _sender;

        public TcpMessageSender Sender => _sender;

        public string RemoteAddress =>
            (_tcpClient.Client.RemoteEndPoint as IPEndPoint)?.ToString() ?? "unknown";

        public ClientConnectionHandler(TcpClient tcpClient)
        {
            _tcpClient = tcpClient;
            _sender = new TcpMessageSender(tcpClient);
        }

        /// <summary>
        /// Lee mensajes del stream TCP usando newline como delimitador.
        /// Yield return para procesamiento en streaming.
        /// </summary>
        public async IAsyncEnumerable<Message> ReadMessagesAsync(
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
        {
            using var reader = new StreamReader(_tcpClient.GetStream(), Encoding.UTF8,
                leaveOpen: true, bufferSize: 65536);

            while (!ct.IsCancellationRequested && _tcpClient.Connected)
            {
                string? line;
                try
                {
                    line = await reader.ReadLineAsync(ct);
                }
                catch
                {
                    yield break;
                }

                if (line is null) yield break; // conexión cerrada

                var message = Message.Deserialize(line);
                if (message is not null)
                    yield return message;
            }
        }

        public bool IsConnected => _tcpClient.Connected;

        public void Disconnect()
        {
            try { _tcpClient.Close(); }
            catch { /* Ya cerrado */ }
        }
    }
}
