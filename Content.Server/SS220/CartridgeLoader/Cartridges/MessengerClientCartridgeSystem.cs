// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Administration.Logs;
using Content.Server.CartridgeLoader;
using Content.Server.Chat.Systems;
using Content.Server.Power.Components;
using Content.Server.SS220.Messenger;
using Content.Shared.CartridgeLoader;
using Content.Shared.Database;
using Content.Shared.SS220.CartridgeLoader.Cartridges;
using Content.Shared.SS220.Messenger;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Timing;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server.SS220.CartridgeLoader.Cartridges;

public sealed class MessengerClientCartridgeSystem : EntitySystem
{
    [Dependency] private readonly CartridgeLoaderSystem _cartridgeLoaderSystem = default!;
    [Dependency] private readonly MessengerServerSystem _messengerServerSystem = default!;
    [Dependency] private readonly IAdminLogManager _adminLogger = default!;
    [Dependency] private readonly ChatSystem _chat = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly SharedAudioSystem _audio = default!;
    [Dependency] private readonly SharedTransformSystem _xform = default!;

    // queue for ui states — send one state per update to avoid dropped frames
    private readonly Queue<QueueBoundUserInterfaceState> _statesQueue = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MessengerClientCartridgeComponent, CartridgeMessageEvent>(OnUiMessage);
        SubscribeLocalEvent<MessengerClientCartridgeComponent, CartridgeUiReadyEvent>(OnUiReady);
        SubscribeLocalEvent<MessengerClientCartridgeComponent, CartridgeAddedEvent>(OnInstall);

        // S2C events raised by MessengerServerSystem
        SubscribeLocalEvent<MessengerClientCartridgeComponent, MessengerServerInfoEvent>(OnServerInfo);
        SubscribeLocalEvent<MessengerClientCartridgeComponent, MessengerUpdateContactsEvent>(OnUpdateContacts);
        SubscribeLocalEvent<MessengerClientCartridgeComponent, MessengerUpdateChatsEvent>(OnUpdateChats);
        SubscribeLocalEvent<MessengerClientCartridgeComponent, MessengerUpdateMessagesEvent>(OnUpdateMessages);
        SubscribeLocalEvent<MessengerClientCartridgeComponent, MessengerNewMessageEvent>(OnNewMessage);
        SubscribeLocalEvent<MessengerClientCartridgeComponent, MessengerChatClearedEvent>(OnChatCleared);
        SubscribeLocalEvent<MessengerClientCartridgeComponent, MessengerServerErrorEvent>(OnServerError);
    }

    public override void Update(float frameTime)
    {
        // send one state per update
        if (_statesQueue.TryDequeue(out var state))
        {
            if (state.State != null)
                _cartridgeLoaderSystem.UpdateCartridgeUiState(state.LoaderUid, state.State);
        }

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<MessengerClientCartridgeComponent, TransformComponent>();

        while (query.MoveNext(out var uid, out var comp, out var xform))
        {
            if (comp.PlayMusic)
            {
                comp.PlayMusic = false;
                _audio.PlayEntity(
                    GetSound(comp),
                    Filter.Empty().AddInRange(_xform.GetMapCoordinates(uid, xform), comp.Sound.Range),
                    comp.Loader,
                    true,
                    AudioParams.Default.WithMaxDistance(comp.Sound.Range).WithVolume(comp.Sound.Volume)
                );
            }

            if (TerminatingOrDeleted(comp.ActiveServer))
                comp.ActiveServer = null;

            if (comp.ActiveServer == null &&
                comp.Loader != default &&
                now >= comp.NextServerScanTime)
            {
                comp.NextServerScanTime = now + comp.ServerScanInterval;
                BroadcastCheckServer(uid, comp.Loader);
            }

            if (!comp.SendState)
                continue;

            if (comp.ActiveServer == null)
                continue;

            if (!TryComp<MessengerServerComponent>(comp.ActiveServer.Value, out var server))
                continue;

            if (!_messengerServerSystem.RestoreContactUIStateIdCard(
                    comp.Loader,
                    ref server,
                    out var messengerUiState))
            {
                continue;
            }

            foreach (var (chatId, chatState) in messengerUiState.Chats)
            {
                chatState.IsMuted = comp.MutedChats.Contains(chatId);
            }

            EnqueueUiState(comp.Loader, messengerUiState);
            comp.SendState = false;
        }
    }

    // ─── S2C handlers ────────────────────────────────────────────────────────

    private void OnServerInfo(Entity<MessengerClientCartridgeComponent> ent, ref MessengerServerInfoEvent args)
    {
        if (ent.Comp.ActiveServer == null)
        {
            ent.Comp.ActiveServer = args.ServerUid;
            ent.Comp.OwnContactId = args.ContactId;
        }

        ent.Comp.Servers[args.ServerUid] = new ServerInfo { Name = args.ServerName };
        ent.Comp.SendState = true;
    }

    private void OnUpdateContacts(Entity<MessengerClientCartridgeComponent> ent, ref MessengerUpdateContactsEvent args)
    {
        if (args.Contacts.Count == 0)
            return;

        EnqueueUiState(ent.Comp.Loader, new MessengerContactUiState(args.Contacts));
    }

    private void OnUpdateChats(Entity<MessengerClientCartridgeComponent> ent, ref MessengerUpdateChatsEvent args)
    {
        if (args.Chats.Count == 0)
            return;

        EnqueueUiState(ent.Comp.Loader, new MessengerChatUpdateUiState(args.Chats));
    }

    private void OnUpdateMessages(Entity<MessengerClientCartridgeComponent> ent, ref MessengerUpdateMessagesEvent args)
    {
        if (args.Messages.Count == 0)
            return;

        EnqueueUiState(ent.Comp.Loader, new MessengerMessagesUiState(args.Messages));
    }

    private void OnNewMessage(Entity<MessengerClientCartridgeComponent> ent, ref MessengerNewMessageEvent args)
    {
        if (!(ent.Comp.OwnContactId.HasValue && args.Message.FromContactId == ent.Comp.OwnContactId.Value) &&
            !ent.Comp.MutedChats.Contains(args.Message.ChatId))
            ent.Comp.PlayMusic = true;

        EnqueueUiState(ent.Comp.Loader, new MessengerNewChatMessageUiState(args.ChatId, args.Message));
    }

    private void OnChatCleared(Entity<MessengerClientCartridgeComponent> ent, ref MessengerChatClearedEvent args)
    {
        EnqueueUiState(ent.Comp.Loader, new MessengerDeleteMsgInChatUiState(args.ChatId));
    }

    private void OnServerError(Entity<MessengerClientCartridgeComponent> ent, ref MessengerServerErrorEvent args)
    {
        EnqueueUiState(ent.Comp.Loader, new MessengerErrorUiState(args.Text));
    }

    // ─── UI message handlers (Client → Server) ───────────────────────────────

    private void OnUiMessage(Entity<MessengerClientCartridgeComponent> ent, ref CartridgeMessageEvent args)
    {
        if (ent.Comp.ActiveServer == null)
            return;

        var serverUid = ent.Comp.ActiveServer.Value;
        var deviceUid = GetEntity(args.LoaderUid);

        switch (args)
        {
            // to sync state on UI and on server, client sends what it knows,
            // server responds with only the missing pieces
            case MessengerUpdateStateUiEvent e:
            {
                if (e.IsFullState)
                {
                    ent.Comp.SendState = true;
                    break;
                }

                RaiseLocalEvent(serverUid,
                    new MessengerRequestStateEvent
                    {
                        DeviceUid = deviceUid,
                        ClientCartridgeUid = ent.Owner,
                        KnownContacts = e.CurrentContacts is { Count: > 0 } ? e.CurrentContacts : null,
                        KnownMessages = e.CurrentMessages is { Count: > 0 } ? e.CurrentMessages : null,
                        KnownChats = e.CurrentChats is { Count: > 0 } ? e.CurrentChats : null,
                    });
                break;
            }

            case MessengerSendMessageUiEvent e:
            {
                if (string.IsNullOrEmpty(e.MessageText))
                    break;

                var filtered = _chat.ReplaceWords(e.MessageText);

                _adminLogger.Add(
                    LogType.MessengerClientCartridge,
                    LogImpact.Low,
                    $"Send: sender entity: {ent}, device entity: {args.LoaderUid}, chatID: {e.ChatId}, msg: {e.MessageText}, filtered: {filtered}");

                RaiseLocalEvent(serverUid,
                    new MessengerSendMessageEvent
                    {
                        DeviceUid = deviceUid,
                        ClientCartridgeUid = ent.Owner,
                        ChatId = e.ChatId,
                        MessageText = filtered,
                    });
                break;
            }

            case MessengerClearChatUiMessageEvent e:
            {
                RaiseLocalEvent(serverUid,
                    new MessengerDeleteChatMessagesEvent
                    {
                        DeviceUid = deviceUid,
                        ClientCartridgeUid = ent.Owner,
                        ChatId = e.ChatId,
                    });
                break;
            }

            case MessengerMuteChatUiMessageEvent e:
            {
                if (!ent.Comp.MutedChats.Remove(e.ChatId))
                    ent.Comp.MutedChats.Add(e.ChatId);

                ent.Comp.SendState = true;
                break;
            }

            case MessengerChangeSoundUiEvent e:
            {
                ent.Comp.CurrentSound = e.SoundIndex;
                ent.Comp.PlayMusic = true;
                break;
            }
        }
    }

    // ─── Helpers ─────────────────────────────────────────────────────────────

    private void OnInstall(Entity<MessengerClientCartridgeComponent> ent, ref CartridgeAddedEvent args)
    {
        ent.Comp.Loader = args.Loader;

        if (ent.Comp.IsInstalled)
            return;

        ent.Comp.IsInstalled = true;
        BroadcastCheckServer(ent, args.Loader);
    }

    private void OnUiReady(Entity<MessengerClientCartridgeComponent> ent, ref CartridgeUiReadyEvent args)
    {
        EnqueueUiState(
            args.Loader,
            new MessengerSoundSettingsUiState(ent.Comp.Sound.List.Count, ent.Comp.CurrentSound));

        if (ent.Comp.ActiveServer != null)
            return;

        BroadcastCheckServer(ent, args.Loader);

        EnqueueUiState(
            args.Loader,
            new MessengerErrorUiState(Loc.GetString("messenger-error-server-not-found")));
    }

    /// <summary>
    /// Discovers messenger servers on the same map by raising
    /// <see cref="MessengerCheckServerEvent"/> on each powered server entity.
    /// </summary>
    private void BroadcastCheckServer(EntityUid cartridgeUid, EntityUid loaderUid)
    {
        var mapId = Transform(loaderUid).MapID;

        var query = EntityQueryEnumerator<MessengerServerComponent, ApcPowerReceiverComponent, TransformComponent>();
        while (query.MoveNext(out var serverUid, out _, out var power, out var xform))
        {
            if (xform.MapID != mapId || !power.Powered)
                continue;

            RaiseLocalEvent(serverUid,
                new MessengerCheckServerEvent
                {
                    DeviceUid = loaderUid,
                    ClientCartridgeUid = cartridgeUid,
                });
        }
    }

    private void EnqueueUiState(EntityUid loaderUid, BoundUserInterfaceState messengerUiState)
    {
        _statesQueue.Enqueue(new QueueBoundUserInterfaceState(loaderUid, messengerUiState));
    }

    private static SoundPathSpecifier GetSound(MessengerClientCartridgeComponent comp)
    {
        return comp.Sound.List.TryGetValue(comp.CurrentSound, out var soundPath)
            ? new SoundPathSpecifier(soundPath)
            : new SoundPathSpecifier("/Audio/SS220/Messenger/notify_classic.ogg");
    }
}

public sealed class QueueBoundUserInterfaceState
{
    public EntityUid LoaderUid;
    public readonly BoundUserInterfaceState? State;

    public QueueBoundUserInterfaceState(EntityUid loaderUid, BoundUserInterfaceState? state)
    {
        LoaderUid = loaderUid;
        State = state;
    }
}
