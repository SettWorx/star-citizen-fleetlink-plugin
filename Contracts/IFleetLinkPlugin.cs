namespace FleetLink.Contracts;

// The hosts bundle this contract. Increment AbiVersion when changing the interface or its data types.
public interface IFleetLinkPlugin : IDisposable
{
    const int AbiVersion = 5;

    PairingIdentity? LoadPairing();
    Task<ServiceIdentity> DiscoverAsync(string address);
    Task<PairingIdentity> PairAsync(string code, string deviceLabel);
    Task UnpairAsync();
    Task ShareAsync(IAsyncEnumerable<ReadOnlyMemory<byte>> frames, IProgress<ShareStatus> progress,
        Func<string> stopReason, CancellationToken cancellationToken);
}

public sealed record ServiceIdentity(string Address, string Name, string ApiHost, string PairingInstructions);
public sealed record PairingIdentity(string UserName, ServiceIdentity Service);
public enum ShareStatus { WaitingForTelemetry, Connecting, Sharing, AnotherSource, Retrying, Disabled, Revoked, FleetEnded }

public interface ILocalPairingPlugin
{
    Task<bool> IsPairingServerReachableAsync(CancellationToken cancellationToken);
    void ForgetPairing();
}

public interface IGameLogSettingsPlugin
{
    void SetGameLogFolder(string? folder);
}

public interface IWalletSharingPlugin
{
    void SetWalletSharing(bool enabled);
}

public interface IFleetDiscoveryPlugin
{
    IAsyncEnumerable<FleetDiscoveryUpdate> WatchFleetsAsync(CancellationToken cancellationToken);
}

public sealed record FleetMemberTelemetry(string Name, string? Ship, double? Speed, double? Heading, double? Health = null)
{
    public string? Status { get; init; }
    public string? Role { get; init; }
    public double? Hull { get; init; }
    public double? Shields { get; init; }
    public bool IsVip { get; init; }
    /// <summary>The same for everyone aboard one hull, seated or walking about it. Null when aboard nothing. Only good for grouping the rows of one update.</summary>
    public string? HullId { get; init; }
    /// <summary>"on_foot", "eva", "seated" or "unknown". On foot with a <see cref="HullId"/> means walking about that ship.</summary>
    public string? Locomotion { get; init; }
    /// <summary>Each shield face 0..1, clockwise from the front: one (a bubble), two (front, rear) or four (front, right, rear, left).</summary>
    public IReadOnlyList<double>? ShieldFaces { get; init; }
    /// <summary>Star map names as the player sees them, outermost first. Only the system means open space.</summary>
    public IReadOnlyList<string>? Place { get; init; }
    /// <summary>Their jump while one is plotted, spooling or under way.</summary>
    public FleetMemberJump? Jump { get; init; }
    /// <summary>Food, water and oxygen, 0..1.</summary>
    public double? Hunger { get; init; }
    public double? Thirst { get; init; }
    public double? Oxygen { get; init; }
    /// <summary>Radiation dose rate where they are. Zero when there is none.</summary>
    public double? Radiation { get; init; }
    /// <summary>What their seat is being used for: "combat", "turret", "missile", "scanning", "mining", "quantum", "refuel" or "salvage". Null when plainly flying, idle or not seated.</summary>
    public string? SeatMode { get; init; }
    /// <summary>Hydrogen and quantum fuel of the ship they are seated in, 0..1.</summary>
    public double? Hydrogen { get; init; }
    public double? QuantumFuel { get; init; }
    /// <summary>The warning lights lit on that ship ("hit", "misl", "pwr", …) and how badly: "minor" or "major". Empty when all is well. Null without ship readings.</summary>
    public IReadOnlyDictionary<string, string>? Warnings { get; init; }
    /// <summary>The shard they are on, as the game names it. Null when it isn't known.</summary>
    public string? Shard { get; init; }
    /// <summary>True when most of the fleet is on one shard and they are on another, so they cannot meet up with it. Null when their shard isn't known.</summary>
    public bool? WrongShard { get; init; }
    public bool IsCritical => Status is "downed" or "dead";

    public string Format(string? shipName = null)
    {
        var condition = Status switch
        {
            "downed" => "Down",
            "dead" => "Dead",
            _ when Health is < 0.75 => "Injured",
            _ => null
        };
        var person = string.Join(" · ", new[] { Name.ReplaceLineEndings(" "), condition, Health is double hp ? $"HP {hp:P0}" : "HP —" }
            .OfType<string>());
        var vehicle = string.Join(" · ", new[] { (shipName ?? Ship)?.ReplaceLineEndings(" "), Role,
            Speed is double speed ? $"{speed:0} m/s" : null, Heading is double heading ? $"{heading:000}°" : null,
            Hull is double hull ? $"Hull {hull:P0}" : null, Shields is double shields ? $"Shields {shields:P0}" : null }
            .Where(value => !string.IsNullOrWhiteSpace(value)));
        return vehicle.Length == 0 ? person : $"{person} │ {vehicle}";
    }
}

/// <summary>State is "plotted", "aligning" or "travelling". Names are null for a beacon or HUD marker, or when the member does not share location.</summary>
public sealed record FleetMemberJump(string State, string? Destination, string? Start)
{
    /// <summary>Planned arrival, in Unix milliseconds.</summary>
    public long? EtaAt { get; init; }
    public double? RemainingMetres { get; init; }
    public double? TotalMetres { get; init; }
    /// <summary>0..1 along the route while travelling, when the distances are known.</summary>
    public double? Progress => State == "travelling" && TotalMetres is > 0 and double total && RemainingMetres is double left
        ? Math.Clamp(1 - left / total, 0, 1) : null;
}

public sealed record FleetOrder(string Id, string Text, long IssuedAt, long? AcknowledgedAt)
{
    public string Scope { get; init; } = "individual";
    public bool RequiresAcknowledgement { get; init; } = true;
    public bool CanAcknowledge => RequiresAcknowledgement && AcknowledgedAt is null;
}

public interface IFleetOrdersPlugin
{
    Task AcknowledgeFleetOrderAsync(string fleetId, string orderId, CancellationToken cancellationToken);
}

public interface IFleetMembershipPlugin
{
    Task<string> ChangeFleetMembershipAsync(string fleetId, bool leave, CancellationToken cancellationToken);
}

public interface IFleetTelemetryPlugin
{
    Task ShareFleetAsync(string fleetId, IAsyncEnumerable<ReadOnlyMemory<byte>> frames, IProgress<ShareStatus> progress,
        Func<string> stopReason, CancellationToken cancellationToken);
}

public interface IFleetArrivalTelemetryPlugin
{
    Task ShareFleetWithArrivalsAsync(string fleetId, IAsyncEnumerable<ReadOnlyMemory<byte>> frames,
        Func<DateTimeOffset?> readArrival, IProgress<ShareStatus> progress, Func<string> stopReason,
        CancellationToken cancellationToken);
}

public sealed record DiscoverableFleet(string Id, string Name)
{
    public string? Membership { get; init; }
    public FleetOrder? Order { get; init; }
    public IReadOnlyList<FleetOrder> Orders { get; init; } = Array.Empty<FleetOrder>();
    public string? SquadName { get; init; }
    public bool IsVip { get; init; }
    public string? SharingRequirementNotice { get; init; }
    public IReadOnlyList<FleetMemberTelemetry> Telemetry { get; init; } = Array.Empty<FleetMemberTelemetry>();
    public bool FleetTelemetryAvailable { get; init; }
    public bool ConcurrentOrgSharing { get; init; }
    public bool CanShareFleet => FleetTelemetryAvailable && Membership == "joined";

    public string? MembershipLabel => Membership switch
    {
        "pending" => "Awaiting commander approval",
        "joined" => SharingRequirementNotice ?? "Joined",
        "rejected" => "Request rejected",
        "ended" => "Fleet ended",
        _ => null,
    };

    public string? MembershipAction => Membership switch
    {
        "none" => FleetTelemetryAvailable ? "Request to join & share" : "Request to join",
        "pending" => "Cancel request",
        "joined" => "Leave fleet",
        "rejected" => "Clear rejection",
        _ => null,
    };
}
public sealed record FleetDiscoveryUpdate(FleetDiscoveryState State, IReadOnlyList<DiscoverableFleet> Fleets);
public enum FleetDiscoveryState { Available, Unsupported, Unavailable, AccessDenied, PairingRevoked }
