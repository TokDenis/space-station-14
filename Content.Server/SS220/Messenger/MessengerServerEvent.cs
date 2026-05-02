// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.SS220.Messenger;

namespace Content.Server.SS220.Messenger;

/// <summary>
/// Raised by server on a client cartridge entity in response to
/// <see cref="MessengerCheckServerEvent"/>.
/// </summary>
[ByRefEvent]
public record struct MessengerServerInfoEvent(EntityUid ServerUid, string ServerName, uint ContactId);

/// <summary>Raised by server on a client cartridge to push contact data.</summary>
[ByRefEvent]
public record struct MessengerUpdateContactsEvent(List<MessengerContact> Contacts);

/// <summary>Raised by server on a client cartridge to push chat data.</summary>
[ByRefEvent]
public record struct MessengerUpdateChatsEvent(List<MessengerChat> Chats);

/// <summary>Raised by server on a client cartridge to push message data.</summary>
[ByRefEvent]
public record struct MessengerUpdateMessagesEvent(List<MessengerMessage> Messages);

/// <summary>Broadcast by server on all relevant client cartridges when a new message arrives.</summary>
[ByRefEvent]
public record struct MessengerNewMessageEvent(uint ChatId, MessengerMessage Message);

/// <summary>Raised by server on a client cartridge when a chat's messages are cleared.</summary>
[ByRefEvent]
public record struct MessengerChatClearedEvent(uint ChatId);

/// <summary>Raised by server on a client cartridge to report an error.</summary>
[ByRefEvent]
public record struct MessengerServerErrorEvent(string Text);