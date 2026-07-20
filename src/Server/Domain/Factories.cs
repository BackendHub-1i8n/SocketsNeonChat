using NeonChat.Shared.Contracts;
using NeonChat.Server.Domain;

namespace NeonChat.Server.Domain.Factories
{
    // ══════════════════════════════════════════════════════════════════════
    //  FACTORY METHOD PATTERN
    //  Centraliza la creación de entidades de dominio.
    //  OCP: nuevos tipos de rooms/clients se agregan creando nuevas factories.
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Contrato de factory para crear salas.
    /// DIP: la aplicación depende de esta abstracción.
    /// </summary>
    public interface IRoomFactory
    {
        Room CreatePublicRoom(string name, string creatorId);
        Room CreatePrivateRoom(string name, string creatorId);
    }

    /// <summary>
    /// Implementación concreta de la factory de salas.
    /// Aplica reglas de validación centralizadas.
    /// </summary>z
    public sealed class RoomFactory : IRoomFactory
    {
        private static readonly HashSet<string> _reservedNames = new(
            StringComparer.OrdinalIgnoreCase)
        {
            "global", "system", "admin", "lobby"
        };

        public Room CreatePublicRoom(string name, string creatorId)
        {
            ValidateName(name, creatorId);
            var sanitized = SanitizeName(name);
            return new Room(sanitized, creatorId, isPrivate: false);
        }

        public Room CreatePrivateRoom(string name, string creatorId)
        {
            ValidateName(name, creatorId);
            var sanitized = SanitizeName(name) + "_priv";
            return new Room(sanitized, creatorId, isPrivate: true);
        }

        private static void ValidateName(string name, string creatorId)
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("El nombre de la sala no puede estar vacío.");

            if (name.Length < 2 || name.Length > 32)
                throw new ArgumentException("El nombre debe tener entre 2 y 32 caracteres.");

            bool isSystem = string.Equals(creatorId, "SYSTEM", StringComparison.OrdinalIgnoreCase);
            if (!isSystem && _reservedNames.Contains(name))
                throw new ArgumentException($"'{name}' es un nombre reservado.");
        }

        private static string SanitizeName(string name) =>
            new string(name.Where(c => char.IsLetterOrDigit(c) || c == '_' || c == '-').ToArray())
                .ToLower();
    }

    /// <summary>
    /// Contrato de factory para crear sesiones de cliente.
    /// </summary>
    public interface IClientSessionFactory
    {
        ClientSession CreateSession(string id, string name, IMessageSender sender);
        AdminSession CreateAdminSession(IMessageSender sender);
    }

    /// <summary>
    /// Factory de sesiones de cliente con validación de nombres.
    /// </summary>
    public sealed class ClientSessionFactory : IClientSessionFactory
    {
        private static readonly HashSet<string> _reservedUsernames = new(
            StringComparer.OrdinalIgnoreCase)
        {
            "system", "admin", "server", "neon_admin", "bot"
        };

        public ClientSession CreateSession(string id, string name, IMessageSender sender)
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("El nombre de usuario no puede estar vacío.");

            if (name.Length < 2 || name.Length > 20)
                throw new ArgumentException("El nombre debe tener entre 2 y 20 caracteres.");

            if (_reservedUsernames.Contains(name))
                throw new ArgumentException($"'{name}' es un nombre reservado.");

            return new ClientSession(id, name, sender);
        }

        public AdminSession CreateAdminSession(IMessageSender sender) =>
            new AdminSession(sender);
    }
}
