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
[ByRefEvent]
public record struct MessengerCheckServerEvent(EntityUid DeviceUid, EntityUid ClientCartridgeUid)
    : IMessengerClientEvent;

/// <summary>
/// Raised by client on its active server to request missing state
/// (contacts/chats/messages not yet known to the client).
/// </summary>
[ByRefEvent]
public record struct MessengerRequestStateEvent(
    EntityUid DeviceUid,
    EntityUid ClientCartridgeUid,
    HashSet<uint>? KnownChats,
    HashSet<uint>? KnownContacts,
    HashSet<uint>? KnownMessages)
    : IMessengerClientEvent;

/// <summary>Raised by client on its active server to send a chat message.</summary>
[ByRefEvent]
public record struct MessengerSendMessageEvent(
    EntityUid DeviceUid,
    EntityUid ClientCartridgeUid,
    uint ChatId,
    string MessageText)
    : IMessengerClientEvent;

/// <summary>Raised by client on its active server to clear all messages in a chat.</summary>
[ByRefEvent]
public record struct MessengerDeleteChatMessagesEvent(
    EntityUid DeviceUid,
    EntityUid ClientCartridgeUid,
    uint ChatId)
    : IMessengerClientEvent;