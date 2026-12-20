using Godot;
using System.Collections.Generic;

public partial class GameManager : Node
{
    public enum BakedKartState
    {
        OfflinePreview,
        SoloActive,
        NetworkHidden
    }

    public readonly record struct FarePayoutBreakdown(int BaseFare, int CleanDrivingBonus, int StyleTip, int PanicDeduction, int FinalPayout);
    public static GameManager Instance { get; private set; }

    [Export] public int SoloAiCount { get; set; } = 2;

    public event System.Action<int, Vector3> LocalPlayerSpawned;

    private const string KartScenePath = "res://kart.tscn";
    private const double SnapshotInterval = 1.0 / 20.0;

    private readonly Dictionary<int, Kart> _playerKarts = new();
    private readonly Dictionary<int, PlayerState> _playerStates = new();
    private Kart _pendingLocalKart;
    private double _snapshotAccumulator;
    private readonly Dictionary<int, int> _nextSnapshotSequences = new();
    private bool _multiplayerSignalsConnected;
    private readonly List<Kart> _aiKarts = new();
    private readonly RivalLivery[] _rivalLiveries =
    {
        new("3552ec", "37f2ff", "4cfbff"),
        new("ef3856", "fff2ca", "ff7592")
    };

    public override void _Ready()
    {
        if (Instance != null && Instance != this)
        {
            GD.PushWarning("Duplicate GameManager detected; removing the later instance.");
            QueueFree();
            return;
        }

        Instance = this;
        ConnectMultiplayerSignals();
        if (IsMultiplayerSmokeRequested())
            CallDeferred(nameof(StartMultiplayerSmokeProbe));

        if (HasActiveNetworkPeer())
        {
            PrepareNetworkSession();

            if (Multiplayer.IsServer())
                CallDeferred(nameof(StartNetworkSession));
            else
                CallDeferred(nameof(NotifyServerReadyForMatch));
        }
    }

    public override void _ExitTree()
    {
        DisconnectMultiplayerSignals();
        if (Instance == this)
            Instance = null;
    }

    public void StartNetworkSession()
    {
        if (!Multiplayer.IsServer())
            return;

        PrepareNetworkSession();
        SpawnPlayerForPeer(Multiplayer.GetUniqueId());

        foreach (int peerId in Multiplayer.GetPeers())
            SendExistingPlayersTo(peerId);

        TaxiMode.Instance?.StartMatch();
    }

    public const int InterceptorPeerId = 199;
    public bool HasActiveInterceptor => _playerKarts.ContainsKey(InterceptorPeerId) && GodotObject.IsInstanceValid(_playerKarts[InterceptorPeerId]);

    public void ContinueSoloSession()
    {
        if (TaxiMode.Instance?.Phase != TaxiMode.MatchPhase.Intermission)
            return;

        DespawnMetroInterceptor();
        int nextShiftNumber = TaxiMode.Instance.ShiftNumber + 1;
        int targetRivalCount = Mathf.Clamp(SoloAiCount + ((nextShiftNumber - 1) / 2), 0, 6);
        while (_aiKarts.Count < targetRivalCount)
            SpawnSoloRival(_aiKarts.Count);

        int district = TaxiMode.Instance.CurrentPlayerDistrict;
        for (int idx = 0; idx < _aiKarts.Count; idx++)
        {
            Kart aiKart = _aiKarts[idx];
            if (!GodotObject.IsInstanceValid(aiKart)) continue;
            float roll = ((idx * 37 + nextShiftNumber * 19) % 100) / 100.0f;
            var arch = RivalArchetypeRules.PickForShiftAndDistrict(nextShiftNumber, district, roll);
            ConfigureRivalArchetype(aiKart, aiKart.OwnerPeerId, arch, applyVisual: nextShiftNumber >= 2);
        }

        int slot = 0;
        foreach (int id in GetRegisteredPlayerIds())
        {
            if (_playerStates.TryGetValue(id, out var st))
            {
                st.AutoFlareAvailable = st.ActiveSkills.Contains("auto_flare");
                st.PitRerolls = 0;
                st.TrunkFares.Clear();
                st.Health = id >= 100 ? st.MaxHealth : st.Health;
            }

            Kart kart = GetKart(id);
            if (GodotObject.IsInstanceValid(kart))
            {
                kart.ClearPassenger();
                kart.SetBoardingProgress(0.0f);
                kart.ResetForRun(GetSpawnTransform(slot));
            }
            slot++;
        }

        TaxiMode.Instance.ContinueEndlessRun();
    }

    public void ResetNetworkSession()
    {
        TaxiMode.Instance?.ResetMatch();
        Kart sceneKart = GetParent()?.GetNodeOrNull<Kart>("Kart");

        foreach (Kart kart in _playerKarts.Values)
        {
            if (GodotObject.IsInstanceValid(kart) && kart != sceneKart)
                kart.QueueFree();
        }

        foreach (Kart aiKart in _aiKarts)
        {
            if (GodotObject.IsInstanceValid(aiKart))
                aiKart.QueueFree();
        }

        _playerKarts.Clear();
        _playerStates.Clear();
        _aiKarts.Clear();
        _pendingLocalKart = null;
        _snapshotAccumulator = 0.0;
        _nextSnapshotSequences.Clear();
        ApplyBakedKartState(BakedKartState.OfflinePreview);
    }

    public void StartSoloSession()
    {
        ResetSoloSession();
        ApplyBakedKartState(BakedKartState.SoloActive);

        var localKart = GetParent()?.GetNodeOrNull<Kart>("Kart");
        if (localKart != null)
        {
            _playerKarts[1] = localKart;
            _playerStates[1] = new PlayerState();
            localKart.OwnerPeerId = 1;
            localKart.IsAI = false;
            localKart.IsLocalPlayer = true;
            localKart.UseLocalInput = true;
            localKart.Visible = true;
            localKart.Freeze = false;
            localKart.ProcessMode = ProcessModeEnum.Inherit;
            localKart.EnsureLocalPlayerFeatures();
            localKart.ConfigureIdentityGlow(new Color(0.0f, 0.86f, 1.0f));
            localKart.ResetForRun(GetSpawnTransform(0));

            var records = RunRecordManager.Load();
            int masteryXp = records.CabMasteryXp[Mathf.Clamp(localKart.VehicleOption, 0, CabPerkRules.VehicleCount - 1)];
            int masteryLevel = CabPerkRules.ComputeMasteryLevel(masteryXp);
            if (CabPerkRules.GrantsStartingNitrous(masteryLevel))
                TryGrantNitrous(1, 1, 3);
            if (!string.IsNullOrEmpty(records.EquippedStartingWeaponId))
            {
                int tier = RunRecordManager.GetWeaponTier(records, records.EquippedStartingWeaponId);
                if (tier >= 1)
                    EquipCraftedWeapon(1, records.EquippedStartingWeaponId, tier);
            }
        }

        int aiCount = Mathf.Clamp(SoloAiCount, 0, 6);
        for (int i = 0; i < aiCount; i++)
            SpawnSoloRival(i);

        TaxiMode.Instance?.StartEndlessRun();
    }

    public void ConfigureRivalArchetype(Kart aiKart, int peerId, RivalArchetypeRules.RivalArchetype archetype, bool applyVisual = true)
    {
        if (aiKart == null || !GodotObject.IsInstanceValid(aiKart))
            return;

        var spec = RivalArchetypeRules.Get(archetype);
        aiKart.RivalArchetype = archetype;
        aiKart.ArchetypeSpeedScale = spec.SpeedScale;
        aiKart.ArchetypeRamDamageMultiplier = spec.RamDamageMultiplier;
        if (applyVisual && spec.VehicleOption != 0)
            aiKart.SetVehicleOption(spec.VehicleOption);

        if (_playerStates.TryGetValue(peerId, out var state))
        {
            state.MaxHealth = spec.MaxHp;
            state.Health = spec.MaxHp;
            SyncPlayerState(peerId, state.Score, state.Money, state.Health);
        }
    }

    public bool SpawnMetroInterceptor(Vector3 nearPlayerPos)
    {
        if (HasActiveInterceptor)
            return false;

        PackedScene kartScene;
        using (PerfProbe.Measure(PerfHotspot.KartSceneLoad))
            kartScene = GD.Load<PackedScene>(KartScenePath);

        var interceptor = kartScene.Instantiate<Kart>();
        interceptor.Name = InterceptorPeerId.ToString();
        interceptor.OwnerPeerId = InterceptorPeerId;
        interceptor.IsAI = true;
        interceptor.UseLocalInput = false;
        interceptor.IsLocalPlayer = false;
        interceptor.AddChild(new KartAIController { Name = "KartAIController" });

        GetParent()?.AddChild(interceptor);
        interceptor.ConfigureIdentityGlow(new Color(1.0f, 0.14f, 0.30f));

        Vector3 spawnPos = nearPlayerPos + new Vector3(0.0f, 0.65f, -45.0f);
        if (TrackBuilder.Instance != null && TrackBuilder.Instance.IntersectionPositions.Count > 0)
        {
            Vector3 best = spawnPos;
            float bestDiff = float.MaxValue;
            foreach (Vector3 pos in TrackBuilder.Instance.IntersectionPositions)
            {
                float diff = Mathf.Abs(pos.DistanceTo(nearPlayerPos) - 45.0f);
                if (diff < bestDiff)
                {
                    bestDiff = diff;
                    best = pos + Vector3.Up * 0.65f;
                }
            }
            spawnPos = best;
        }

        interceptor.ResetForRun(new Transform3D(Basis.Identity, spawnPos));
        _playerKarts[InterceptorPeerId] = interceptor;
        _playerStates[InterceptorPeerId] = new PlayerState { MaxHealth = 130, Health = 130 };
        _aiKarts.Add(interceptor);
        ConfigureRivalArchetype(interceptor, InterceptorPeerId, RivalArchetypeRules.RivalArchetype.MetroInterceptor, applyVisual: true);
        interceptor.TriggerSpeechBubble("LOCKDOWN INTERCEPTOR!");
        return true;
    }

    public void DespawnMetroInterceptor()
    {
        if (_playerKarts.TryGetValue(InterceptorPeerId, out Kart interceptor))
        {
            _playerKarts.Remove(InterceptorPeerId);
            _aiKarts.Remove(interceptor);
            if (GodotObject.IsInstanceValid(interceptor))
            {
                interceptor.GetParent()?.RemoveChild(interceptor);
                interceptor.QueueFree();
            }
        }
        _playerStates.Remove(InterceptorPeerId);
    }

    private void SpawnSoloRival(int rivalIndex)
    {
        using var perf = PerfProbe.Measure(PerfHotspot.KartSceneSpawn);
        int aiId = 100 + rivalIndex;
        if (_playerKarts.ContainsKey(aiId))
            return;

        PackedScene kartScene;
        using (PerfProbe.Measure(PerfHotspot.KartSceneLoad))
            kartScene = GD.Load<PackedScene>(KartScenePath);
        var aiKart = kartScene.Instantiate<Kart>();
        aiKart.Name = aiId.ToString();
        aiKart.OwnerPeerId = aiId;
        aiKart.IsAI = true;
        aiKart.UseLocalInput = false;
        aiKart.IsLocalPlayer = false;
        aiKart.AddChild(new KartAIController { Name = "KartAIController" });

        GetParent()?.AddChild(aiKart);
        _rivalLiveries[rivalIndex % _rivalLiveries.Length].Apply(aiKart);
        aiKart.ConfigureIdentityGlow(rivalIndex % 2 == 0 ? new Color(1.0f, 0.02f, 0.48f) : new Color(1.0f, 0.68f, 0.08f));
        aiKart.ResetForRun(GetSpawnTransform(rivalIndex + 1));
        _playerKarts[aiId] = aiKart;
        _playerStates[aiId] = new PlayerState { MaxHealth = 80, Health = 80 };
        _aiKarts.Add(aiKart);

        // Shift 1 Downtown Rivals keep baseline NeonCabVisual mesh so single_player_level_smoke_test stays intact.
        int shift = TaxiMode.Instance?.ShiftNumber ?? 1;
        if (shift >= 2)
        {
            float roll = ((rivalIndex * 41 + shift * 17) % 100) / 100.0f;
            var arch = RivalArchetypeRules.PickForShiftAndDistrict(shift, TaxiMode.Instance?.CurrentPlayerDistrict ?? 0, roll);
            ConfigureRivalArchetype(aiKart, aiId, arch, applyVisual: true);
        }
        else
        {
            ConfigureRivalArchetype(aiKart, aiId, RivalArchetypeRules.RivalArchetype.Hustler, applyVisual: false);
        }
    }

    public void ResetSoloSession()
    {
        TaxiMode.Instance?.ResetMatch();
        DespawnMetroInterceptor();

        foreach (var aiKart in _aiKarts)
        {
            if (GodotObject.IsInstanceValid(aiKart))
            {
                aiKart.GetParent()?.RemoveChild(aiKart);
                aiKart.QueueFree();
            }
        }
        _aiKarts.Clear();

        _playerKarts.Clear();
        _playerStates.Clear();

        var localKart = GetParent()?.GetNodeOrNull<Kart>("Kart");
        if (localKart != null)
        {
            _playerKarts[1] = localKart;
            _playerStates[1] = new PlayerState();
            localKart.ClearPassenger();
            localKart.SetBoardingProgress(0.0f);
            localKart.SetControlsEnabled(true);
        }
    }

    /// <summary>
    /// Removes the scene-authored kart from the network simulation before any
    /// dynamic peer kart can be spawned. This is safe to call from the lobby
    /// before the match scene reloads and again once GameManager is ready.
    /// </summary>
    public void PrepareNetworkSession()
    {
        ApplyBakedKartState(BakedKartState.NetworkHidden);
    }

    public Kart GetKart(int id)
    {
        return _playerKarts.TryGetValue(id, out Kart kart) && GodotObject.IsInstanceValid(kart) ? kart : null;
    }

    public int GetRegisteredPlayerCount() => _playerKarts.Count;

    public int[] GetRegisteredPlayerIds()
    {
        var ids = new int[_playerKarts.Count];
        _playerKarts.Keys.CopyTo(ids, 0);
        System.Array.Sort(ids);
        return ids;
    }

    public void SetAllKartControlsEnabled(bool enabled)
    {
        foreach (Kart kart in _playerKarts.Values)
        {
            if (GodotObject.IsInstanceValid(kart))
                kart.SetControlsEnabled(enabled);
        }
    }

    private Transform3D GetSpawnTransform(int slot)
    {
        if (TrackBuilder.Instance != null)
            return TrackBuilder.Instance.GetSpawnTransform(slot);

        return new Transform3D(Basis.Identity, new Vector3((slot - 1) * 3.4f, 0.65f, -12.0f));
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!Multiplayer.IsServer())
            return;

        if (HasActiveNetworkPeer())
            SendKartSnapshots(delta);
    }

    private void ConnectMultiplayerSignals()
    {
        if (_multiplayerSignalsConnected)
            return;

        Multiplayer.PeerConnected += OnPeerConnected;
        Multiplayer.PeerDisconnected += OnPeerDisconnected;
        _multiplayerSignalsConnected = true;
    }

    private void DisconnectMultiplayerSignals()
    {
        if (!_multiplayerSignalsConnected)
            return;

        Multiplayer.PeerConnected -= OnPeerConnected;
        Multiplayer.PeerDisconnected -= OnPeerDisconnected;
        _multiplayerSignalsConnected = false;
    }

    private void OnPeerConnected(long id)
    {
        if (Multiplayer.IsServer())
            GD.Print($"Peer {id} connected; waiting for match-scene ready signal.");
    }

    private void OnPeerDisconnected(long id)
    {
        TaxiMode.Instance?.RemovePlayer((int)id);
        if (Multiplayer.IsServer())
            RemovePlayerForPeer((int)id);
    }

    public void NotifyServerReadyForMatch()
    {
        if (HasActiveNetworkPeer() && !Multiplayer.IsServer())
            RpcId(1, nameof(ClientReadyForMatchRpc));
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ClientReadyForMatchRpc()
    {
        if (!Multiplayer.IsServer())
            return;

        int senderId = Multiplayer.GetRemoteSenderId();
        if (senderId <= 0)
            return;

        SendExistingPlayersTo(senderId);
        SpawnPlayerForPeer(senderId);
        TaxiMode.Instance?.RegisterPlayer(senderId);
        TaxiMode.Instance?.SyncToPeer(senderId);
    }

    private void SpawnPlayerForPeer(int id)
    {
        if (!Multiplayer.IsServer())
            return;

        if (_playerKarts.TryGetValue(id, out Kart existingKart))
        {
            RpcId(id, nameof(SpawnPlayerRpc), id, existingKart.GlobalPosition,
                existingKart.VehicleOption, existingKart.CrownPaintIndex, existingKart.CrownRoofSignVisible);
            return;
        }

        Rpc(nameof(SpawnPlayerRpc), id, PickSpawnPosition(), 0, 0, true);
    }

    private void SendExistingPlayersTo(int targetPeerId)
    {
        foreach (KeyValuePair<int, Kart> entry in _playerKarts)
            RpcId(targetPeerId, nameof(SpawnPlayerRpc), entry.Key, entry.Value.GlobalPosition,
                entry.Value.VehicleOption, entry.Value.CrownPaintIndex, entry.Value.CrownRoofSignVisible);
    }

    private Vector3 PickSpawnPosition()
    {
        var rng = new RandomNumberGenerator();
        rng.Randomize();
        float x = rng.RandfRange(-15, 15);
        float z = rng.RandfRange(-15, 15);
        return new Vector3(x, 2, z);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void SpawnPlayerRpc(int id, Vector3 position, int vehicleOption, int crownPaint, bool crownRoofSign)
    {
        using var perf = PerfProbe.Measure(PerfHotspot.KartSceneSpawn);
        if (_playerKarts.ContainsKey(id))
            return;

        PackedScene kartScene;
        using (PerfProbe.Measure(PerfHotspot.KartSceneLoad))
            kartScene = GD.Load<PackedScene>(KartScenePath);
        var kart = kartScene.Instantiate<Kart>();

        kart.Name = id.ToString();
        kart.OwnerPeerId = id;
        kart.Position = position;
        kart.SetVehicleOption(vehicleOption);
        kart.SetCrownPaint(crownPaint);
        kart.SetCrownRoofSign(crownRoofSign);
        kart.SetMultiplayerAuthority(1);

        bool hasNetworkPeer = HasActiveNetworkPeer();
        bool isLocalPlayer = id == Multiplayer.GetUniqueId();
        kart.IsLocalPlayer = isLocalPlayer;
        // The server owns every rigid body, but the local peer always owns the
        // input stream for its matching spawned kart.
        kart.UseLocalInput = !hasNetworkPeer || isLocalPlayer;
        // The server owns every simulated rigid body. Clients keep replicas frozen,
        // including their local kart; local processing remains active to send input.
        kart.Freeze = hasNetworkPeer && !Multiplayer.IsServer();

        AddChild(kart, true);
        kart.ResetNetworkReplicationState();
        _playerKarts[id] = kart;
        if (!_playerStates.ContainsKey(id))
            _playerStates[id] = new PlayerState();

        if (hasNetworkPeer)
            PrepareNetworkSession();

        if (isLocalPlayer)
        {
            QueueLocalViewRetarget(kart);
            LocalPlayerSpawned?.Invoke(id, position);
        }

        GD.Print($"Spawned kart for peer {id}");
    }

    private void RemovePlayerForPeer(int id)
    {
        if (Multiplayer.IsServer())
            Rpc(nameof(RemovePlayerRpc), id);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RemovePlayerRpc(int id)
    {
        if (_playerKarts.TryGetValue(id, out Kart kart))
        {
            kart.QueueFree();
            _playerKarts.Remove(id);
            _playerStates.Remove(id);
            GD.Print($"Removed kart for peer {id}");
        }
    }

    private void RetargetLocalView(Kart kart)
    {
        Node parent = GetParent();
        parent?.GetNodeOrNull<TrackCamera>("Camera3D")?.SetTarget(kart);

        RetroNeonCabShell shell = parent?.GetNodeOrNull<RetroNeonCabShell>("RetroNeonCabShell");
        if (shell != null)
        {
            shell.SetKart(kart);
            if (HasActiveNetworkPeer())
                shell.StartRun();
        }
    }

    private void QueueLocalViewRetarget(Kart kart)
    {
        _pendingLocalKart = kart;
        CallDeferred(nameof(ApplyPendingLocalViewTarget));
    }

    public void ApplyPendingLocalViewTarget()
    {
        if (_pendingLocalKart == null || !GodotObject.IsInstanceValid(_pendingLocalKart))
        {
            _pendingLocalKart = null;
            return;
        }

        RetargetLocalView(_pendingLocalKart);
        _pendingLocalKart = null;
    }

    private void StartMultiplayerSmokeProbe()
    {
        PackedScene probeScene = GD.Load<PackedScene>("res://tests/multiplayer_two_instance_smoke.tscn");
        Node probe = probeScene?.Instantiate<Node>();
        if (probe != null)
        {
            probe.Name = "MultiplayerSmokeProbe";
            AddChild(probe);
        }
        else
        {
            GD.PushError("Unable to load multiplayer smoke probe.");
        }
    }

    private static bool IsMultiplayerSmokeRequested()
    {
        foreach (string arg in OS.GetCmdlineArgs())
        {
            if (arg.StartsWith("--multiplayer-smoke-role=", System.StringComparison.OrdinalIgnoreCase))
                return true;
        }

        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (arg.StartsWith("--multiplayer-smoke-role=", System.StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private void SendKartSnapshots(double delta)
    {
        _snapshotAccumulator += delta;
        if (_snapshotAccumulator < SnapshotInterval)
            return;

        _snapshotAccumulator = 0.0;
        foreach (KeyValuePair<int, Kart> entry in _playerKarts)
        {
            Kart kart = entry.Value;
            if (kart == null || !GodotObject.IsInstanceValid(kart))
                continue;

            int sequence = _nextSnapshotSequences.TryGetValue(entry.Key, out int currentSequence)
                ? currentSequence + 1
                : 0;
            _nextSnapshotSequences[entry.Key] = sequence;
            Rpc(
                nameof(ApplyKartSnapshotRpc),
                entry.Key,
                sequence,
                kart.GlobalPosition,
                kart.Rotation,
                kart.LinearVelocity
            );
            PerfProbe.Count(PerfEvent.SnapshotRpcSent);
        }
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Unreliable)]
    private void ApplyKartSnapshotRpc(int id, int sequence, Vector3 position, Vector3 rotation, Vector3 velocity)
    {
        if (Multiplayer.IsServer())
            return;

        if (_playerKarts.TryGetValue(id, out Kart kart) && kart != null && GodotObject.IsInstanceValid(kart))
            kart.ApplyNetworkSnapshot(sequence, position, rotation, velocity);
    }

    private bool HasActiveNetworkPeer()
    {
        return Multiplayer.HasMultiplayerPeer() && Multiplayer.MultiplayerPeer is not OfflineMultiplayerPeer;
    }

    private void ApplyBakedKartState(BakedKartState state)
    {
        Kart sceneKart = GetParent()?.GetNodeOrNull<Kart>("Kart");
        if (sceneKart == null || sceneKart.GetParent() == this)
            return;

        bool networked = state == BakedKartState.NetworkHidden;
        sceneKart.UseLocalInput = !networked;
        sceneKart.IsLocalPlayer = !networked;
        sceneKart.Visible = !networked;
        sceneKart.Freeze = networked;
        sceneKart.ProcessMode = networked ? ProcessModeEnum.Disabled : ProcessModeEnum.Inherit;
        sceneKart.SetControlsEnabled(!networked);
        if (networked)
        {
            sceneKart.LinearVelocity = Vector3.Zero;
            sceneKart.AngularVelocity = Vector3.Zero;
            GetParent()?.GetNodeOrNull<TrackCamera>("Camera3D")?.SetTarget(null);
            return;
        }

        sceneKart.EnsureLocalPlayerFeatures();
        RetargetLocalView(sceneKart);
    }

    // --- Phase 1 additions: PlayerState + respawn at depot ---

    public void RespawnAtDepot(int id)
    {
        if (!_playerKarts.TryGetValue(id, out Kart kart)) return;

        int spawnSlot = id >= 100 ? id - 99 : 0;
        kart.ResetForRun(GetSpawnTransform(spawnSlot));

        if (_playerStates.TryGetValue(id, out var state))
        {
            state.Health = state.MaxHealth;
            state.Money = Mathf.Max(0, state.Money - 50);
            SyncPlayerState(id, state.Score, state.Money, state.Health);
        }

        TaxiMode.Instance?.ClearActiveFare(id);
        kart.BroadcastRespawnAudio();
        GD.Print($"Respawned peer {id} at depot with penalty.");
    }

    public int GetPlayerHealth(int id)
    {
        return _playerStates.TryGetValue(id, out var state) ? state.Health : 100;
    }

    public int GetPlayerScore(int id)
    {
        return _playerStates.TryGetValue(id, out var state) ? state.Score : 0;
    }

    public int GetPlayerMoney(int id)
    {
        return _playerStates.TryGetValue(id, out var state) ? state.Money : 0;
    }

    public void ApplyVehicleDamage(int id, int damage) => ApplyVehicleDamageFrom(id, damage, 0);

    public void ApplyVehicleDamageFrom(int id, int damage, int attackerPeerId)
    {
        if (!_playerStates.TryGetValue(id, out var state))
            return;

        if (TrackBuilder.Instance != null && TrackBuilder.Instance.IsPeerBeingRepaired(id))
            return;

        Kart targetKart = _playerKarts.GetValueOrDefault(id);
        if (attackerPeerId > 0 && attackerPeerId != id && targetKart != null && GodotObject.IsInstanceValid(targetKart))
            targetKart.RecordAttacker(attackerPeerId);

        int effectiveDamage = state.HasArmorPlating ? Mathf.Max(1, Mathf.RoundToInt(damage * 0.75f)) : damage;
        if (effectiveDamage > 0)
            RecordCrashForSurge(id);

        state.Health = Mathf.Max(0, state.Health - effectiveDamage);
        SyncPlayerState(id, state.Score, state.Money, state.Health);

        if (state.Health <= 0)
        {
            Vector3 wreckPos = targetKart != null && GodotObject.IsInstanceValid(targetKart) ? targetKart.GlobalPosition : Vector3.Zero;
            CustomerData? stolenPassenger = targetKart != null && GodotObject.IsInstanceValid(targetKart) ? targetKart.ActivePassenger : null;
            int creditedPeerId = attackerPeerId;
            if (targetKart != null && GodotObject.IsInstanceValid(targetKart) && targetKart.TryGetRecentAttacker(out int recentAttacker))
                creditedPeerId = recentAttacker;

            targetKart?.BroadcastDestroyedAudio();

            if (id == InterceptorPeerId)
            {
                if (creditedPeerId > 0 && creditedPeerId < 100)
                {
                    _playerKarts.GetValueOrDefault(creditedPeerId)?.RecordBrawlEvent();
                    TaxiMode.Instance?.OnRivalWrecked(id, creditedPeerId, wreckPos, stolenPassenger);
                }
                else
                {
                    TaxiMode.Instance?.OnRivalWrecked(id, 1, wreckPos, stolenPassenger);
                }
                DespawnMetroInterceptor();
                return;
            }

            RespawnAtDepot(id);

            if (id >= 100 && targetKart != null && GodotObject.IsInstanceValid(targetKart))
            {
                targetKart.ApplyStun(4.0f);
                if (creditedPeerId > 0 && creditedPeerId < 100)
                {
                    _playerKarts.GetValueOrDefault(creditedPeerId)?.RecordBrawlEvent();
                    TaxiMode.Instance?.OnRivalWrecked(id, creditedPeerId, wreckPos, stolenPassenger);
                }
            }
        }
    }

    public void NotifyBailout(int id)
    {
        ResetSurgeOnBailout(id);
        if (_playerStates.TryGetValue(id, out var state))
        {
            SyncPlayerState(id, state.Score, state.Money, state.Health);
        }
        _playerKarts.GetValueOrDefault(id)?.BroadcastPassengerBailoutAudio();
        GD.Print($"Passenger bailed out for peer {id}!");
    }

    public FarePayoutBreakdown AwardFarePayout(int id)
    {
        if (!_playerKarts.TryGetValue(id, out Kart kart) || !kart.ActivePassenger.HasValue) return default;

        var passenger = kart.ActivePassenger.Value;
        int brawlEvents = kart.ConsumeBrawlEvents();
        float rescuedMult = passenger.RescuedMultiplier > 0.0f ? passenger.RescuedMultiplier : 1.0f;

        PlayerState state = _playerStates.GetValueOrDefault(id);
        int vehicleOption = kart.VehicleOption;
        var records = RunRecordManager.Load();
        int masteryXp = records.CabMasteryXp[Mathf.Clamp(vehicleOption, 0, CabPerkRules.VehicleCount - 1)];
        int masteryLevel = CabPerkRules.ComputeMasteryLevel(masteryXp);

        bool hasDistrictPermit = RunRecordManager.HasPermitForDistrict(records, passenger.DistrictIndex);
        float districtFareMult = DistrictRules.DistrictFareMultiplier(passenger.DistrictIndex, hasDistrictPermit);
        float districtTipMult = DistrictRules.DistrictTipMultiplier(passenger.DistrictIndex, hasDistrictPermit);

        float masteryMult = 1.0f + CabPerkRules.MasteryPayoutBonus(masteryLevel);
        float surgeMult = GetSurgeMultiplier(id);
        float hustleMult = kart.HasMeterHustleActive ? 1.15f : 1.0f;
        float baseMult = hustleMult * surgeMult * masteryMult * districtFareMult;
        float thrillTipMult = vehicleOption == 2 ? 2.5f : 2.0f;
        float vipCleanMult = vehicleOption == 4 ? 1.25f : 1.0f;
        float battleScarredRate = CabPerkRules.ComputeBattleScarredTipBonus(vehicleOption, state?.Health ?? 100);
        int scaledRawTip = Mathf.RoundToInt(kart.ConsumeStyleTip() * districtTipMult);

        var (scoreYield, cleanDrivingBonus, styleTip, damagePenalty, finalPayout) = FareRules.CalculateWithModifiers(
            (int)passenger.Distance,
            passenger.GroupSize,
            scaledRawTip,
            kart.PanicMeter,
            passenger.Archetype == CustomerArchetype.VIP,
            passenger.Archetype == CustomerArchetype.ThrillSeeker,
            brawlEvents,
            rescuedMult,
            baseMult,
            thrillTipMult,
            vipCleanMult,
            battleScarredRate);
        FarePayoutBreakdown breakdown = new(scoreYield, cleanDrivingBonus, styleTip, damagePenalty, finalPayout);

        if (state != null)
        {
            if (state.ActiveSkills.Contains("surge_meter") && !state.FareCrashed && kart.PanicMeter < 25.0f)
                state.SurgeStreak = Mathf.Min(3, state.SurgeStreak + 1);
            else if (state.ActiveSkills.Contains("surge_meter"))
                state.SurgeStreak = 0;

            state.FareCrashed = false;
            state.LastDropoffMs = Time.GetTicksMsec();
            state.Money += finalPayout;
            state.Score += finalPayout;
            SyncPlayerState(id, state.Score, state.Money, state.Health);

            TaxiMode.Instance?.RecordFareDelivered(id, passenger, breakdown, kart.PanicMeter);
            TaxiMode.Instance?.AddCashScore(id, finalPayout);
        }

        kart.BroadcastFareCompletedAudio();
        kart.SetLastFarePayout(breakdown);
        GD.Print($"Peer {id} completed taxi run! Payout: {finalPayout} (Base: {scoreYield}, Clean: {cleanDrivingBonus}, Style: {styleTip}, Penalty: {damagePenalty})");
        return breakdown;
    }

    public class PlayerState
    {
        public int Score;
        public int Money;
        public int Health = 100;
        public int MaxHealth = 100;
        public readonly HashSet<string> ActiveSkills = new(System.StringComparer.Ordinal);
        public bool HasArmorPlating => ActiveSkills.Contains("armor_plating");
        public bool HasFareRadar => ActiveSkills.Contains("fare_radar");
        public int NitrousCharges;
        public Weapon CurrentWeapon;
        public int SurgeStreak;
        public bool FareCrashed;
        public bool AutoFlareAvailable;
        public float DriftCapacitorSeconds;
        public readonly Queue<CustomerData> TrunkFares = new();
        public ulong LastDropoffMs;
        public int PitRerolls;
    }

    /// <summary>
    /// Publishes a player's replicated state. Callers pass the score/money/health they just
    /// changed; the rest is read from the stored state so clients also receive armor,
    /// nitrous, fare radar, active skills, and the equipped weapon. Without a peer this applies locally.
    /// </summary>
    public void SyncPlayerState(int id, int score, int money, int health)
    {
        if (!_playerStates.TryGetValue(id, out var state))
            return;

        int weaponClass = state.CurrentWeapon != null ? (int)state.CurrentWeapon.Class : -1;
        int weaponAmmo = state.CurrentWeapon?.Ammo ?? 0;
        string weaponId = state.CurrentWeapon?.WeaponId ?? "";
        string activeSkillsCsv = string.Join(",", state.ActiveSkills);

        // Only the authority publishes. A client applying its own copy would otherwise
        // attempt an authority-mode RPC, which Godot rejects.
        bool isAuthority = Multiplayer.IsServer() || Multiplayer.HasMultiplayerPeer() == false;
        if (isAuthority && Multiplayer.HasMultiplayerPeer())
        {
            Rpc(nameof(SyncPlayerStateRpc), id, score, money, health,
                state.HasArmorPlating, state.NitrousCharges, state.HasFareRadar, weaponClass, weaponAmmo, weaponId, activeSkillsCsv);
        }
        else
        {
            SyncPlayerStateRpc(id, score, money, health,
                state.HasArmorPlating, state.NitrousCharges, state.HasFareRadar, weaponClass, weaponAmmo, weaponId, activeSkillsCsv);
        }
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true)]
    private void SyncPlayerStateRpc(int id, int score, int money, int health, bool armor, int nitrous, bool radar, int weaponClass, int weaponAmmo, string weaponId, string activeSkillsCsv)
    {
        if (!_playerStates.ContainsKey(id))
            _playerStates[id] = new PlayerState();

        var state = _playerStates[id];
        state.Score = score;
        state.Money = money;
        state.Health = health;
        state.ActiveSkills.Clear();
        if (!string.IsNullOrWhiteSpace(activeSkillsCsv))
        {
            foreach (string rawSkill in activeSkillsCsv.Split(',', System.StringSplitOptions.RemoveEmptyEntries | System.StringSplitOptions.TrimEntries))
                state.ActiveSkills.Add(rawSkill);
        }
        if (armor) state.ActiveSkills.Add("armor_plating");
        if (radar) state.ActiveSkills.Add("fare_radar");
        state.NitrousCharges = nitrous;
        state.CurrentWeapon = weaponClass < 0 ? null : new Weapon { Class = (WeaponClass)weaponClass, Ammo = weaponAmmo, WeaponId = weaponId ?? "" };
    }

    // --- Customer archetypes + data structures ---

    public enum CustomerDistance { Near, Moderate, Far }
    public enum CustomerWealth { Low, Medium, High }
    public enum CustomerArchetype { Standard, VIP, ThrillSeeker, Commuter }

    public struct CustomerData
    {
        public CustomerDistance Distance;
        public CustomerWealth Wealth;
        public CustomerArchetype Archetype;
        public int MaxAcceptableDamage;
        public int GroupSize;
        public float LoadTime; // 5-10s
        public float RescuedMultiplier;
        public int DistrictIndex;
    }

    // --- Weapon classes + inventory ---

    public enum WeaponClass { Rocket, Assault, Special }

    public class Weapon
    {
        public WeaponClass Class;
        public int Ammo;
        public int MaxAmmo = 6;
        public int Tier = 1;
        public string WeaponId = "";
        public bool IsDepleted => Ammo <= 0;
        public string DisplayName => !string.IsNullOrEmpty(WeaponId) && (Class == WeaponClass.Special)
            ? WeaponCatalog.GetShortLabel(WeaponId)
            : Class == WeaponClass.Rocket ? "ROCKET" : Class == WeaponClass.Assault ? "ASSAULT" : "SPECIAL";
    }

    public bool ShouldSpawnWeapon(Vector3 pos, float depotDistThreshold = 30f)
    {
        return pos.Length() > depotDistThreshold;
    }

    public void AwardPayout(int id, int amount)
    {
        if (_playerStates.TryGetValue(id, out var state))
        {
            state.Money += amount;
            state.Score += amount;
            SyncPlayerState(id, state.Score, state.Money, state.Health);
        }
    }

    public bool TryPurchaseRepair(int id, int cost)
    {
        if (_playerStates.TryGetValue(id, out var state) && state.Health < 100 && state.Money >= cost)
        {
            state.Money -= cost;
            state.Health = 100;
            _playerKarts.GetValueOrDefault(id)?.RestoreCrown();
            SyncPlayerState(id, state.Score, state.Money, state.Health);
            return true;
        }
        return false;
    }

    public bool HasSkill(int id, string skillId)
        => !string.IsNullOrEmpty(skillId) && _playerStates.TryGetValue(id, out var state) && state.ActiveSkills.Contains(skillId);

    public string[] GetActiveSkills(int id)
    {
        if (!_playerStates.TryGetValue(id, out var state) || state.ActiveSkills.Count == 0)
            return System.Array.Empty<string>();
        var list = new string[state.ActiveSkills.Count];
        state.ActiveSkills.CopyTo(list);
        System.Array.Sort(list, System.StringComparer.Ordinal);
        return list;
    }

    public int GetPassiveSkillCount(int id)
    {
        if (!_playerStates.TryGetValue(id, out var state))
            return 0;
        int count = 0;
        foreach (string skill in state.ActiveSkills)
        {
            if (SkillCatalog.IsPassive(skill))
                count++;
        }
        return count;
    }

    public float GetSurgeMultiplier(int id)
    {
        if (!_playerStates.TryGetValue(id, out var state) || !state.ActiveSkills.Contains("surge_meter"))
            return 1.0f;
        return SkillCatalog.SurgeMultiplier(state.SurgeStreak);
    }

    public int GetPitRerollCount(int id) => _playerStates.TryGetValue(id, out var state) ? state.PitRerolls : 0;

    public bool TryPurchaseSkill(int id, string skillId, int costOverride = -1)
    {
        var def = SkillCatalog.Find(skillId);
        if (def == null || !_playerStates.TryGetValue(id, out var state))
            return false;

        int cost = costOverride >= 0 ? costOverride : def.Value.Cost;
        if (state.Money < cost)
            return false;

        if (def.Value.Id == "nitrous_pack")
        {
            if (state.NitrousCharges >= 3)
                return false;
            state.Money -= cost;
            state.NitrousCharges = Mathf.Min(3, state.NitrousCharges + 3);
        }
        else
        {
            if (state.ActiveSkills.Contains(def.Value.Id))
                return false;
            if (GetPassiveSkillCount(id) >= SkillCatalog.MaxPassiveSkillsPerRun)
                return false;
            state.Money -= cost;
            state.ActiveSkills.Add(def.Value.Id);
            if (def.Value.Id == "auto_flare")
                state.AutoFlareAvailable = true;
        }

        RunRecordManager.RecordSkillDraftPurchased();
        SyncPlayerState(id, state.Score, state.Money, state.Health);
        return true;
    }

    public bool TryRerollPitStop(int id)
    {
        if (!_playerStates.TryGetValue(id, out var state) || state.Money < SkillCatalog.RerollCost)
            return false;

        state.Money -= SkillCatalog.RerollCost;
        state.PitRerolls++;
        SyncPlayerState(id, state.Score, state.Money, state.Health);
        return true;
    }

    public bool TryConsumeAutoFlare(int id)
    {
        if (_playerStates.TryGetValue(id, out var state) && state.ActiveSkills.Contains("auto_flare") && state.AutoFlareAvailable)
        {
            state.AutoFlareAvailable = false;
            return true;
        }
        return false;
    }

    public bool CanQueueTrunkFare(int id)
        => _playerStates.TryGetValue(id, out var state) && state.ActiveSkills.Contains("double_fare_rig") && state.TrunkFares.Count == 0;

    public int GetTrunkFareCount(int id)
        => _playerStates.TryGetValue(id, out var state) ? state.TrunkFares.Count : 0;

    public bool TryQueueTrunkFare(int id, CustomerData fare)
    {
        if (!CanQueueTrunkFare(id))
            return false;
        _playerStates[id].TrunkFares.Enqueue(fare);
        return true;
    }

    public bool TryDequeueTrunkFare(int id, out CustomerData fare)
    {
        if (_playerStates.TryGetValue(id, out var state) && state.TrunkFares.Count > 0)
        {
            fare = state.TrunkFares.Dequeue();
            return true;
        }
        fare = default;
        return false;
    }

    public void RecordCrashForSurge(int id)
    {
        if (_playerStates.TryGetValue(id, out var state))
        {
            state.FareCrashed = true;
            state.SurgeStreak = 0;
        }
    }

    public void ResetSurgeOnBailout(int id)
    {
        if (_playerStates.TryGetValue(id, out var state))
        {
            state.SurgeStreak = 0;
            state.FareCrashed = true;
        }
    }

    public bool ConsumeMeterHustleBonus(int id)
    {
        Kart kart = _playerKarts.GetValueOrDefault(id);
        if (kart == null || kart.VehicleOption != 0)
            return false;

        if (_playerStates.TryGetValue(id, out var state) && state.LastDropoffMs > 0)
        {
            ulong elapsed = Time.GetTicksMsec() - state.LastDropoffMs;
            state.LastDropoffMs = 0;
            return elapsed <= 15000;
        }
        return false;
    }

    public bool TryPurchaseArmor(int id, int cost) => TryPurchaseSkill(id, "armor_plating", cost);
    public bool TryPurchaseNitrous(int id, int cost) => TryPurchaseSkill(id, "nitrous_pack", cost);
    public bool TryPurchaseRadar(int id, int cost) => TryPurchaseSkill(id, "fare_radar", cost);

    public bool TryGrantNitrous(int id, int amount, int maxCharges = 3)
    {
        if (amount <= 0 || !_playerStates.TryGetValue(id, out var state))
            return false;

        int next = Mathf.Min(maxCharges, state.NitrousCharges + amount);
        if (next == state.NitrousCharges)
            return false;

        state.NitrousCharges = next;
        SyncPlayerState(id, state.Score, state.Money, state.Health);
        return true;
    }

    public bool HasArmorPlating(int id) => HasSkill(id, "armor_plating");
    public int GetNitrousCharges(int id) => _playerStates.TryGetValue(id, out var state) ? state.NitrousCharges : 0;
    public bool HasFareRadar(int id) => HasSkill(id, "fare_radar");

    public bool TryUseNitrousCharge(int id)
    {
        if (_playerStates.TryGetValue(id, out var state) && state.NitrousCharges > 0)
        {
            state.NitrousCharges--;
            return true;
        }
        return false;
    }

    public Weapon GetPlayerWeapon(int id) => _playerStates.TryGetValue(id, out var state) ? state.CurrentWeapon : null;

    public bool HasPlayerWeapon(int id) => GetPlayerWeapon(id) != null;

    /// <summary>
    /// Authority-side weapon change. The broadcast carries the weapon and its ammo so clients
    /// stop guessing what the owner is holding.
    /// </summary>
    public void SetPlayerWeapon(int id, Weapon weapon)
    {
        if (_playerStates.TryGetValue(id, out var state))
            state.CurrentWeapon = weapon;

        SyncWeaponState(id);
    }

    /// <summary>
    /// Republishes the stored weapon and ammo after an authority-side change that only spends
    /// a round, so clients track the magazine instead of counting their own shots.
    /// </summary>
    public void SyncWeaponState(int id)
    {
        if (_playerStates.TryGetValue(id, out var state))
            SyncPlayerState(id, state.Score, state.Money, state.Health);
    }

    public bool TryPurchaseAmmo(int id, int cost)
    {
        if (!_playerStates.TryGetValue(id, out var state) || state.CurrentWeapon == null || state.Money < cost)
            return false;
        int maxAmmo = Mathf.Max(state.CurrentWeapon.MaxAmmo, state.CurrentWeapon.Ammo);
        if (state.CurrentWeapon.Ammo >= maxAmmo)
            return false;
        state.Money -= cost;
        state.CurrentWeapon.Ammo = maxAmmo;
        SyncPlayerState(id, state.Score, state.Money, state.Health);
        SyncWeaponState(id);
        return true;
    }

    public bool TryPurchaseAmmo(int id, Weapon w, int cost) => TryPurchaseAmmo(id, cost);

    public bool EquipCraftedWeapon(int id, string weaponId, int tier)
    {
        if (!_playerStates.TryGetValue(id, out var state))
            return false;
        var def = WeaponCatalog.Find(weaponId);
        if (def == null)
            return false;
        int clampedTier = Mathf.Clamp(tier, 1, 2);
        int baseAmmo = WeaponCatalog.GetAmmo(def.Value.Id, clampedTier);
        if (HasSkill(id, "overclocked_ordnance"))
            baseAmmo = Mathf.CeilToInt(baseAmmo * 1.5f);
        state.CurrentWeapon = new Weapon
        {
            Class = WeaponClass.Special,
            WeaponId = def.Value.Id,
            Tier = clampedTier,
            Ammo = baseAmmo,
            MaxAmmo = baseAmmo
        };
        SyncWeaponState(id);
        return true;
    }

    public bool AddNudgeCharge(int id)
    {
        if (!_playerStates.TryGetValue(id, out var state))
            return false;

        if (state.CurrentWeapon != null &&
            !state.CurrentWeapon.IsDepleted &&
            state.CurrentWeapon.WeaponId == "emp_shunt")
        {
            return false;
        }

        state.CurrentWeapon = new Weapon
        {
            Class = WeaponClass.Special,
            WeaponId = "emp_shunt",
            Ammo = 1
        };
        SyncWeaponState(id);
        _playerKarts.GetValueOrDefault(id)?.TriggerSpeechBubble("ARMED: EMP SHUNT [1]");
        return true;
    }

    public void EnsureGunnerWeapon(int id)
    {
        if (!_playerStates.TryGetValue(id, out var state))
            return;

        if (state.CurrentWeapon != null && !state.CurrentWeapon.IsDepleted)
            return;

        var cls = (id + (TaxiMode.Instance?.ShiftNumber ?? 1)) % 2 == 0
            ? WeaponClass.Rocket
            : WeaponClass.Assault;
        state.CurrentWeapon = new Weapon
        {
            Class = cls,
            WeaponId = cls == WeaponClass.Rocket ? "rocket" : "assault",
            Ammo = cls == WeaponClass.Rocket ? 2 : 6
        };
        SyncWeaponState(id);
    }
}
