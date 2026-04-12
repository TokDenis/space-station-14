// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.SS220.Messenger;

namespace Content.Server.SS220.Messenger;

/// <summary>
/// Raised by server on a client cartridge entity in response to
/// <see cref="MessengerCheckServerEvent"/>.
/// </summary>
public sealed class MessengerServerInfoEvent : EntityEventArgs
{
    public EntityUid ServerUid { get; init; }
    public string ServerName { get; init; } = string.Empty;
    public uint ContactId { get; init; }
}

/// <summary>Raised by server on a client cartridge to push contact data.</summary>
public sealed class MessengerUpdateContactsEvent : EntityEventArgs
{
    public List<MessengerContact> Contacts { get; init; } = null!;
}

/// <summary>Raised by server on a client cartridge to push chat data.</summary>
public sealed class MessengerUpdateChatsEvent : EntityEventArgs
{
    public List<MessengerChat> Chats { get; init; } = null!;
}

/// <summary>Raised by server on a client cartridge to push message data.</summary>
public sealed class MessengerUpdateMessagesEvent : EntityEventArgs
{
    public List<MessengerMessage> Messages { get; init; } = null!;
}

/// <summary>Broadcast by server on all relevant client cartridges when a new message arrives.</summary>
public sealed class MessengerNewMessageEvent : EntityEventArgs
{
    public uint ChatId { get; init; }
    public MessengerMessage Message { get; init; } = null!;
}

/// <summary>Raised by server on a client cartridge when a chat's messages are cleared.</summary>
public sealed class MessengerChatClearedEvent : EntityEventArgs
{
    public uint ChatId { get; init; }
}

/// <summary>Raised by server on a client cartridge to report an error.</summary>
public sealed class MessengerServerErrorEvent : EntityEventArgs
{
    public string Text { get; init; } = string.Empty;
}