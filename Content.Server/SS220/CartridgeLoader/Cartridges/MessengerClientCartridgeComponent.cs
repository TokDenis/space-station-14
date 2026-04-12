// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

namespace Content.Server.SS220.CartridgeLoader.Cartridges;

[RegisterComponent]
public sealed partial class MessengerClientCartridgeComponent : Component
{
    // to reduce the call to onInstall
    public bool IsInstalled = false;

    // EntityUid of loader device
    public EntityUid Loader;

    // List of accessed servers, in future user could select a server to connect
    public Dictionary<EntityUid, ServerInfo> Servers = new();

    // Current active server
    public EntityUid? ActiveServer;

    // When true, component try to send full state of messenger
    public bool SendState;

    public TimeSpan NextServerScanTime;
    public TimeSpan ServerScanInterval = TimeSpan.FromSeconds(5);

    // Own contact id on active server, used to skip ringtone for own messages
    public uint? OwnContactId;

    // Chat ids for which notifications are muted
    public HashSet<uint> MutedChats = new();
    public bool PlayMusic = false;
    [DataField]
    public SoundInfo Sound;
    public int CurrentSound = 0;

    [DataDefinition]
    public sealed partial class SoundInfo
    {
        [DataField] public List<string> List;
        [DataField] public float Volume;
        [DataField] public float Range;
    }
}

public sealed class ServerInfo
{
    public string Name = "";
}
