using NeonChat.Shared.Contracts;
using NeonChat.Shared.Domain;
using System.Net.Sockets;
using System.Text;

namespace NeonChat.Client.Core
{
    // ══════════════════════════════════════════════════════════════════════
    //  CLIENT SOCKET MANAGER  —  gestiona la conexión TCP con el servidor
    //  Single Responsibility: solo maneja la capa de red del cliente.
    //  DIP: expone IMessageSender, no detalles del socket.
    // ══════════════════════════════════════════════════════════════════════

    public sealed class ClientSocketManager : IMessageSender, IDisposable
    {
        private TcpClient? _client;
        private StreamReader? _reader;
        private StreamWriter? _writer;
        private readonly SemaphoreSlim _writeLock = new(1, 1);
        private bool _connected;
        private bool _disposed;

        // Eventos para desacoplar del handler de mensajes
        public event Func<Message, Task>? OnMessageReceived;
        public event Action? OnDisconnected;

        public bool IsConnected => _connected && (_client?.Connected ?? false);

        // ─── Conexión ──────────────────────────────────────────────────

        public async Task<bool> ConnectAsync(string host, int port,
            string username, bool isAdmin = false, CancellationToken ct = default)
        {
            try
            {
                _client = new TcpClient();
                _client.NoDelay = true;

                await _client.ConnectAsync(host, port, ct);

                var stream = _client.GetStream();
                _reader = new StreamReader(stream, Encoding.UTF8, leaveOpen: true);
                _writer = new StreamWriter(stream, Encoding.UTF8, leaveOpen: true)
                {
                    AutoFlush = false
                };

                _connected = true;

                // Enviar mensaje de conexión
                await SendAsync(new Message
                {
                    Type = MessageType.Connect,
                    SenderId = "",
                    SenderName = username,
                    Content = username,
                    IsFromAdmin = isAdmin
                }, ct);

                return true;
            }
            catch (Exception ex)
            {
                _connected = false;
                Console.Error.WriteLine($"[Client] Error de conexión: {ex.Message}");
                return false;
            }
        }

        // ─── IMessageSender ────────────────────────────────────────────

        public async Task SendAsync(Message message, CancellationToken ct = default)
        {
            if (!IsConnected || _writer is null) return;

            await _writeLock.WaitAsync(ct);
            try
            {
                var json = message.Serialize();
                await _writer.WriteLineAsync(json.AsMemory(), ct);
                await _writer.FlushAsync(ct);
            }
            catch
            {
                _connected = false;
                OnDisconnected?.Invoke();
            }
            finally
            {
                _writeLock.Release();
            }
        }

        // ─── Loop de recepción ─────────────────────────────────────────

        public async Task ListenAsync(CancellationToken ct = default)
        {
            if (_reader is null) return;

            try
            {
                while (!ct.IsCancellationRequested && IsConnected)
                {
                    var line = await _reader.ReadLineAsync(ct);

                    if (line is null) break;

                    var message = Message.Deserialize(line);
                    if (message is not null && OnMessageReceived is not null)
                        await OnMessageReceived(message);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[Client] Error de lectura: {ex.Message}");
            }
            finally
            {
                _connected = false;
                OnDisconnected?.Invoke();
            }
        }

        // ─── Helpers ───────────────────────────────────────────────────

        public Task SendChatAsync(string senderId, string senderName,
            string content, string roomId) =>
            SendAsync(Message.CreateChat(senderId, senderName, content, roomId));

        public Task SendPrivateAsync(string senderId, string senderName,
            string targetId, string content) =>
            SendAsync(Message.CreatePrivate(senderId, senderName, targetId, content));

        public Task SendCommandAsync(string senderId, string senderName,
            string command, bool isAdmin = false) =>
            SendAsync(new Message
            {
                Type = MessageType.AdminCommand,
                SenderId = senderId,
                SenderName = senderName,
                Content = command,
                IsFromAdmin = isAdmin
            });

        public Task RequestRoomListAsync(string senderId) =>
            SendAsync(new Message
            {
                Type = MessageType.RoomList,
                SenderId = senderId,
                SenderName = "",
                Content = ""
            });

        public Task RequestUserListAsync(string senderId) =>
            SendAsync(new Message
            {
                Type = MessageType.UserList,
                SenderId = senderId,
                SenderName = "",
                Content = ""
            });

        public void Disconnect()
        {
            _connected = false;
            try { _client?.Close(); } catch { }
        }

        public void Dispose()
        {
            if (_disposed) return;
            Disconnect();
            _writer?.Dispose();
            _reader?.Dispose();
            _client?.Dispose();
            _writeLock.Dispose();
            _disposed = true;
        }
    }

    // ══════════════════════════════════════════════════════════════════════
    //  CLIENT STATE  —  estado local del cliente
    //  Single Responsibility: mantiene el estado de sesión del cliente.
    // ══════════════════════════════════════════════════════════════════════

    public sealed class ClientState
    {
        public string ClientId { get; set; } = string.Empty;
        public string Username { get; set; } = string.Empty;
        public string? CurrentRoomId { get; set; }
        public string? CurrentRoomName { get; set; }
        public bool IsAdmin { get; set; }
        public bool IsConnected { get; set; }

        public List<RoomInfo> KnownRooms { get; } = new();
        public List<ClientInfo> KnownUsers { get; } = new();

        // Historial de mensajes por sala
        private readonly Dictionary<string, Queue<Message>> _history = new();
        private const int MaxHistoryPerRoom = 200;

        public void AddMessage(Message msg)
        {
            var key = msg.RoomId ?? msg.SenderId ?? "global";
            if (!_history.TryGetValue(key, out var queue))
            {
                queue = new Queue<Message>(MaxHistoryPerRoom);
                _history[key] = queue;
            }

            if (queue.Count >= MaxHistoryPerRoom)
                queue.Dequeue();

            queue.Enqueue(msg);
        }

        public IReadOnlyList<Message> GetHistory(string? roomId = null) =>
            _history.TryGetValue(roomId ?? "global", out var q)
                ? q.ToList()
                : Array.Empty<Message>();

        public void UpdateRooms(string data)
        {
            KnownRooms.Clear();
            if (string.IsNullOrWhiteSpace(data)) return;

            foreach (var part in data.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var fields = part.Split('|');
                if (fields.Length >= 4)
                {
                    KnownRooms.Add(new RoomInfo(
                        fields[0], fields[1], "", bool.Parse(fields[3]),
                        DateTime.MinValue, int.Parse(fields[2])));
                }
            }
        }

        public void UpdateUsers(string data)
        {
            KnownUsers.Clear();
            if (string.IsNullOrWhiteSpace(data)) return;

            foreach (var part in data.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var fields = part.Split('|');
                if (fields.Length >= 3)
                {
                    KnownUsers.Add(new ClientInfo(
                        fields[0], fields[1], bool.Parse(fields[2]),
                        DateTime.MinValue, fields.Length > 3 ? fields[3] : null));
                }
            }
        }
    }
}
