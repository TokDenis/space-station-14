// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

namespace Content.Server.SS220.Messenger;

/// <summary>
/// Base interface for events raised by the client directly on the server entity.
/// DeviceUid — loader/PDA EntityUid used for auth.
/// ClientCartridgeUid — cartridge EntityUid used to route S2C responses back.
/// </summary>
public interface IMessengerClientEvent
{
    EntityUid DeviceUid { get; }
    EntityUid ClientCartridgeUid { get; }
}

/// <summary>
/// Raised by client on all server entities (map-local) to register and receive
/// a <see cref="MessengerServerInfoEvent"/> response.
/// </summary>
public sealed class MessengerCheckServerEvent : EntityEventArgs, IMessengerClientEvent
{
    public EntityUid DeviceUid { get; init; }
    public EntityUid ClientCartridgeUid { get; init; }
}

/// <summary>
/// Raised by client on its active server to request missing state
/// (contacts/chats/messages not yet known to the client).
/// </summary>
public sealed class MessengerRequestStateEvent : EntityEventArgs, IMessengerClientEvent
{
    public EntityUid DeviceUid { get; init; }
    public EntityUid ClientCartridgeUid { get; init; }
    public HashSet<uint>? KnownChats { get; init; }
    public HashSet<uint>? KnownContacts { get; init; }
    public HashSet<uint>? KnownMessages { get; init; }
}

/// <summary>Raised by client on its active server to send a chat message.</summary>
public sealed class MessengerSendMessageEvent : EntityEventArgs, IMessengerClientEvent
{
    public EntityUid DeviceUid { get; init; }
    public EntityUid ClientCartridgeUid { get; init; }
    public uint ChatId { get; init; }
    public string MessageText { get; init; } = string.Empty;
}

/// <summary>Raised by client on its active server to clear all messages in a chat.</summary>
public sealed class MessengerDeleteChatMessagesEvent : EntityEventArgs, IMessengerClientEvent
{
    public EntityUid DeviceUid { get; init; }
    public EntityUid ClientCartridgeUid { get; init; }
    public uint ChatId { get; init; }
}
