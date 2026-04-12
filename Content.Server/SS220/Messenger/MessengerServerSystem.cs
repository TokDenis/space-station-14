// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Server.Administration.Logs;
using Content.Server.Power.Components;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.PDA;
using Content.Shared.SS220.CartridgeLoader.Cartridges;
using Content.Shared.SS220.Messenger;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Server.SS220.Messenger;

/// <summary>
/// System responsible for managing server-side logic for the messenger network.
/// Handles contact registration, chat/message sync, and client updates via entity events.
/// </summary>
public sealed class MessengerServerSystem : EntitySystem
{
    [Dependency] private readonly IAdminLogManager _adminLogger = default!;
    [Dependency] private readonly IGameTiming _gameTiming = default!;
    [Dependency] private readonly AccessReaderSystem _accessSystem = default!;
    [Dependency] private readonly SharedContainerSystem _containerSystem = default!;
    [Dependency] private readonly SharedGameTicker _gameTicker = default!;

    private TimeSpan _nextUpdate;
    private readonly TimeSpan _coolDown = TimeSpan.FromSeconds(30);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MessengerServerComponent, MessengerCheckServerEvent>(OnCheckServer);
        SubscribeLocalEvent<MessengerServerComponent, MessengerRequestStateEvent>(OnRequestState);
        SubscribeLocalEvent<MessengerServerComponent, MessengerSendMessageEvent>(OnSendMessage);
        SubscribeLocalEvent<MessengerServerComponent, MessengerDeleteChatMessagesEvent>(OnDeleteChatMessages);
    }

    public override void Update(float frameTime)
    {
        if (_nextUpdate >= _gameTiming.CurTime)
            return;

        _nextUpdate = _gameTiming.CurTime.Add(_coolDown);

        var query = EntityQuery<MessengerServerComponent>();

        // update contact info if changed
        foreach (var server in query)
        {
            foreach (var (entityUid, contactId) in server.GetClientToContact())
            {
                if (!TryComp<IdCardComponent>(entityUid, out var card))
                    continue;

                if (string.IsNullOrEmpty(card.FullName))
                    continue;

                server.UpdateContactName(contactId, card.FullName);
            }
        }
    }

    // ─── C2S handlers ────────────────────────────────────────────────────────

    private void OnCheckServer(Entity<MessengerServerComponent> server, ref MessengerCheckServerEvent args)
    {
        if (!IsServerPowered(server))
            return;

        if (!AccessCheck(server, args.DeviceUid))
            return;

        if (!TryRegisterByIdCard(server, args.DeviceUid, args.ClientCartridgeUid, out var contactId))
            return;

        RaiseLocalEvent(args.ClientCartridgeUid,
            new MessengerServerInfoEvent
            {
                ServerUid = server.Owner,
                ServerName = server.Comp.Name,
                ContactId = contactId.Id,
            });
    }

    private void OnRequestState(Entity<MessengerServerComponent> ent, ref MessengerRequestStateEvent args)
    {
        if (!IsServerPowered(ent))
            return;

        if (!AuthByIdCard(ref ent.Comp, args.DeviceUid, out var contactId))
            return;

        var accessedChats = ent.Comp.GetPublicChats();
        accessedChats.UnionWith(ent.Comp.GetPrivateChats(contactId));

        var chatsList = accessedChats.Select(ent.Comp.GetChat).ToList();

        //
        // --- CONTACTS SYNC ---
        //

        var actualContactIds = new HashSet<uint>();
        foreach (var chat in chatsList)
        {
            actualContactIds.UnionWith(chat.MembersId);
        }

        actualContactIds.ExceptWith(args.KnownContacts ?? []);

        if (actualContactIds.Count > 0)
        {
            RaiseLocalEvent(args.ClientCartridgeUid,
                new MessengerUpdateContactsEvent
                {
                    Contacts = actualContactIds
                        .Select(id => ent.Comp.GetContact(new ContactId(id)))
                        .ToList(),
                });
        }

        //
        // --- MESSAGES SYNC ---
        //

        var requiredMessageIds = new HashSet<uint>();
        foreach (var chat in chatsList)
        {
            requiredMessageIds.UnionWith(chat.MessagesId);
        }

        requiredMessageIds.ExceptWith(args.KnownMessages ?? []);

        if (requiredMessageIds.Count > 0)
        {
            RaiseLocalEvent(args.ClientCartridgeUid,
                new MessengerUpdateMessagesEvent
                {
                    Messages = requiredMessageIds
                        .Select(id => ent.Comp.GetMessage(new MessageId(id)))
                        .ToList(),
                });
        }

        //
        // --- CHATS SYNC ---
        //

        var missingChats = new List<MessengerChat>();
        foreach (var chatId in accessedChats)
        {
            if (!(args.KnownChats ?? []).Contains(chatId.Id))
                missingChats.Add(ent.Comp.GetChat(chatId));
        }

        if (missingChats.Count > 0)
        {
            RaiseLocalEvent(args.ClientCartridgeUid,
                new MessengerUpdateChatsEvent
                {
                    Chats = missingChats,
                });
        }
    }

    private void OnSendMessage(Entity<MessengerServerComponent> ent, ref MessengerSendMessageEvent args)
    {
        // 1. auth
        if (!IsServerPowered(ent))
            return;

        // 2. auth
        if (!AuthByIdCard(ref ent.Comp, args.DeviceUid, out var contactId))
            return;

        var chatId = new ChatId(args.ChatId);

        var accessible = ent.Comp.GetPublicChats();
        accessible.UnionWith(ent.Comp.GetPrivateChats(contactId));

        if (!accessible.Contains(chatId))
        {
            _adminLogger.Add(LogType.MessengerServer,
                LogImpact.Low,
                $"Unauthorized message from device {args.DeviceUid}: chat {args.ChatId}");
            return;
        }

        // 3. build message
        var message = new MessengerMessage(
            args.ChatId,
            contactId.Id,
            _gameTiming.CurTime.Subtract(_gameTicker.RoundStartTimeSpan),
            args.MessageText);

        var msgKey = ent.Comp.AddMessage(message);
        message.Id = msgKey.Id;

        var chat = ent.Comp.GetChat(chatId);
        chat.MessagesId.Add(msgKey.Id);
        chat.LastMessageId = msgKey.Id;

        // 4. broadcast
        BroadcastToChat(ent,
            chatId,
            new MessengerNewMessageEvent
            {
                ChatId = chatId.Id,
                Message = message,
            });
    }

    private void OnDeleteChatMessages(Entity<MessengerServerComponent> ent, ref MessengerDeleteChatMessagesEvent args)
    {
        if (!IsServerPowered(ent))
            return;

        if (!AuthByIdCard(ref ent.Comp, args.DeviceUid, out _))
            return;

        var chat = ent.Comp.GetChat(new ChatId(args.ChatId));

        foreach (var messageId in chat.MessagesId)
        {
            ent.Comp.DeleteMessage(new MessageId(messageId));
        }

        chat.MessagesId.Clear();
        chat.LastMessageId = null;

        RaiseLocalEvent(args.ClientCartridgeUid,
            new MessengerChatClearedEvent
            {
                ChatId = args.ChatId,
            });
    }

    // ─── Helpers ─────────────────────────────────────────────────────────────

    private void BroadcastToChat(Entity<MessengerServerComponent> ent, ChatId chat, MessengerNewMessageEvent evt)
    {
        var members = ent.Comp.GetChat(chat).MembersId;
        foreach (var memberId in members)
        {
            foreach (var cartridgeUid in ent.Comp.GetClientCartridges(new ContactId(memberId)))
            {
                RaiseLocalEvent(cartridgeUid, evt);
            }
        }
    }

    private bool IsServerPowered(Entity<MessengerServerComponent> server)
    {
        return TryComp<ApcPowerReceiverComponent>(server.Owner, out var power) && power.Powered;
    }

    private bool AuthByIdCard(
        ref MessengerServerComponent component,
        EntityUid device,
        [NotNullWhen(true)] out ContactId? contactId)
    {
        contactId = null;

        if (!TryGetIdCard(device, out var idCardUid, out _))
            return false;

        return component.GetContactId(idCardUid.Value, out contactId);
    }

    private bool TryRegisterByIdCard(
        Entity<MessengerServerComponent> server,
        EntityUid device,
        EntityUid clientCartridgeUid,
        [NotNullWhen(true)] out ContactId? contactId)
    {
        contactId = null;

        if (!TryGetIdCard(device, out var idCardUid, out var idCardComponent))
            return false;

        if (server.Comp.GetContactId(idCardUid.Value, out contactId))
        {
            // re-registration: update cartridge routing
            server.Comp.RegisterClientCartridge(contactId, clientCartridgeUid);
            return true;
        }

        RegisterAndInitNewClient(server,
            idCardUid.Value,
            idCardComponent.FullName ?? Loc.GetString("game-ticker-unknown-role"),
            clientCartridgeUid,
            out contactId);

        return true;
    }

    private bool AccessCheck(Entity<MessengerServerComponent> server, EntityUid device)
    {
        if (!TryGetIdCard(device, out var idCardUid, out _))
            return false;

        return _accessSystem.IsAllowed(idCardUid.Value, server.Owner);
    }

    private bool TryGetIdCard(
        EntityUid device,
        [NotNullWhen(true)] out EntityUid? idCardUid,
        [NotNullWhen(true)] out IdCardComponent? idCard)
    {
        idCardUid = null;
        idCard = null;

        if (!_containerSystem.TryGetContainer(device, PdaComponent.PdaIdSlotId, out var container))
            return false;

        foreach (var ent in container.ContainedEntities)
        {
            if (!TryComp(ent, out idCard))
                continue;

            idCardUid = ent;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Creates a new contact and initialises private chats between it and all existing contacts.
    /// </summary>
    private void RegisterAndInitNewClient(
        Entity<MessengerServerComponent> server,
        EntityUid idCardUid,
        string fullName,
        EntityUid clientCartridgeUid,
        out ContactId newContactId)
    {
        newContactId = server.Comp.AddEntityContact(idCardUid, fullName);
        server.Comp.RegisterClientCartridge(newContactId, clientCartridgeUid);

        // for now all entity can write others
        // add chat with yourself to private chats
        // and chats with every entity client
        var chatsList = new List<ChatId>();

        foreach (var (_, existingContactId) in server.Comp.GetClientToContact())
        {
            var existingContact = server.Comp.GetContact(existingContactId);
            var newContact = server.Comp.GetContact(newContactId);

            var chatName = existingContactId.Id == newContactId.Id
                ? Loc.GetString("messenger-ui-favorites-chat")
                : $"{existingContact.Name} and {newContact.Name}";

            // create new chat
            var chatId = server.Comp.AddChat(
                new MessengerChat(chatName,
                    MessengerChatKind.Contact,
                    [existingContactId.Id, newContactId.Id]));

            // add to list for later insert
            chatsList.Add(chatId);

            // add new chat to existed contact
            server.Comp.AddPrivateChats(existingContactId, chatId);

            var chatState = server.Comp.GetChat(chatId);

            // notify all existing clients of this contact about the new chat and new contact
            var updateChatEvt = new MessengerUpdateChatsEvent { Chats = [chatState] };
            var updateContactEvt = new MessengerUpdateContactsEvent { Contacts = [newContact] };

            foreach (var existingCartridgeUid in server.Comp.GetClientCartridges(existingContactId))
            {
                RaiseLocalEvent(existingCartridgeUid, updateChatEvt);
                RaiseLocalEvent(existingCartridgeUid, updateContactEvt);
            }
        }

        // add created chats to new contact private chats
        server.Comp.AddPrivateChats(newContactId, chatsList);
    }

    /// <summary>
    /// Restores the full UI state for a contact identified by the id card in the given loader.
    /// </summary>
    public bool RestoreContactUIStateIdCard(
        EntityUid loader,
        ref MessengerServerComponent component,
        [NotNullWhen(true)] out MessengerUiState? messengerUiState)
    {
        messengerUiState = null;

        if (!TryGetIdCard(loader, out var idCardUid, out _))
            return false;

        if (!component.GetContactId(idCardUid.Value, out var contactId))
            return false;

        messengerUiState = RestoreContactUIState(ref component, contactId);

        return true;
    }

    private static MessengerUiState RestoreContactUIState(ref MessengerServerComponent component, ContactId contactId)
    {
        // get client contact
        var clientContact = component.GetContact(contactId);

        // get not active but accessed chats
        var accessedChats = component.GetPublicChats();
        accessedChats.UnionWith(component.GetPrivateChats(contactId));

        // select chats by accessedChats
        var chatsList = accessedChats.Select(component.GetChat).ToList();

        // select last messages and chat members contact keys
        var lastMessages = new List<MessengerMessage>();
        var membersContactIds = new HashSet<uint>();

        foreach (var messengerChat in chatsList)
        {
            if (messengerChat.LastMessageId != null)
                lastMessages.Add(component.GetMessage(new MessageId(messengerChat.LastMessageId.Value)));

            membersContactIds.UnionWith(messengerChat.MembersId);
        }

        // select contacts by contactIds
        var contacts = new List<MessengerContact>();
        foreach (var memberKey in membersContactIds)
        {
            contacts.Add(component.GetContact(new ContactId(memberKey)));
        }

        // start to make messengerUiState
        // add client contact
        var messengerUi = new MessengerUiState { ClientContact = clientContact };

        // add available chats
        for (var i = 0; i < chatsList.Count; i++)
        {
            var state = new MessengerChatUiState(
                chatsList[i].Id,
                chatsList[i].Name,
                chatsList[i].Kind,
                chatsList[i].MembersId,
                chatsList[i].MessagesId,
                chatsList[i].LastMessageId,
                i);

            messengerUi.Chats.Add(chatsList[i].Id, state);
        }

        // add last messages to messages state store
        foreach (var msg in lastMessages)
        {
            messengerUi.Messages.Add(msg.Id, msg);
        }

        // add contacts
        foreach (var contact in contacts)
        {
            messengerUi.Contacts.Add(contact.Id, contact);
        }

        return messengerUi;
    }
}
