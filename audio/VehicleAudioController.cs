using Godot;

public partial class VehicleAudioController : Node3D
{
    private Kart _kart;
    private AudioStreamPlayer3D _idlePlayer;
    private AudioStreamPlayer3D _drivePlayer;
    private AudioStreamPlayer3D _skidPlayer;
    private AudioStreamPlayer3D _engineStartPlayer;
    private AudioStreamPlayer _instrument;
    private AudioStreamGeneratorPlayback _playback;
    private MeterMotor _motor;
    private Vector2[] _block;
    private int _capacity, _lastFree, _reserve;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Pausable;
        _kart = GetParentOrNull<Kart>();
        if (_kart == null)
        {
            SetProcess(false);
            return;
        }

        _kart.DriftReleased += OnDriftReleased;
        _kart.NitrousFired += OnNitrousFired;
        _idlePlayer = CreateLoopPlayer("EngineIdle", "res://assets/audio/vehicles/engine_idle.wav", -24.0f, 1.0f, 72.0f);
        _drivePlayer = CreateLoopPlayer("EngineDrive", "res://assets/audio/vehicles/engine_drive.wav", -48.0f, 0.8f, 82.0f);
        _skidPlayer = CreateLoopPlayer("TireSkid", "res://assets/audio/vehicles/tire_skid.wav", -60.0f, 1.0f, 65.0f);
        PlayEngineStart();
    }

    public override void _ExitTree()
    {
        SetProcess(false);
        if (IsInstanceValid(_kart))
        {
            _kart.DriftReleased -= OnDriftReleased;
            _kart.NitrousFired -= OnNitrousFired;
        }
        StopMotor();
        StopAndRelease(_idlePlayer);
        StopAndRelease(_drivePlayer);
        StopAndRelease(_skidPlayer);
        StopAndRelease(_engineStartPlayer);
    }

    public override void _Process(double delta)
    {
        using var perf = PerfProbe.Measure(PerfHotspot.VehicleAudioProcess);
        if (!IsInstanceValid(_kart))
            return;

        float dt = (float)delta;
        float speed = _kart.LinearVelocity.Length();
        float speedRatio = Mathf.Clamp(speed / Mathf.Max(1.0f, _kart.MaxForwardSpeed), 0.0f, 1.15f);
        float driveBlend = Mathf.SmoothStep(0.08f, 0.82f, speedRatio);

        float idleTarget = _kart.ControlsEnabled ? Mathf.Lerp(-7.0f, -24.0f, speedRatio) : -24.0f;
        float driveTarget = _kart.ControlsEnabled ? Mathf.Lerp(-42.0f, -7.0f, driveBlend) : -55.0f;
        float idlePitch = 0.78f + speedRatio * 0.48f;
        float drivePitch = 0.72f + speedRatio * 0.72f;

        Vector3 localVelocity = _kart.GlobalTransform.Basis.Inverse() * _kart.LinearVelocity;
        float lateralSlip = Mathf.Abs(localVelocity.X);
        float skidIntensity = speed > 4.0f ? Mathf.Clamp((lateralSlip - 1.8f) / 6.0f, 0.0f, 1.0f) : 0.0f;
        if (_kart.DriftAmount > 0.15f && speed > 4.0f)
            skidIntensity = Mathf.Max(skidIntensity, _kart.DriftAmount * 0.9f);
        if (speed > 5.0f && _kart.BrakeInputActive)
            skidIntensity = Mathf.Max(skidIntensity, 0.7f);
        float skidTarget = Mathf.Lerp(-60.0f, -6.0f, skidIntensity);

        // Direct highway starts use the scene cab before IsLocalPlayer is assigned.
        bool driver = _kart.UseLocalInput && !_kart.IsAI;
        if (driver && AudioManager.Instance is { GameplayMix: true } audio)
        {
            UpdateMotor(speedRatio, audio);
            // Leave just enough acoustic engine texture to give the synth a mechanical edge.
            // The original idle and drive loops have firing frequencies of ~43 and ~73 Hz.
            idleTarget = Mathf.Lerp(-22f, -60f, Mathf.Clamp(speedRatio * 3f, 0f, 1f));
            driveTarget -= 10f;
            skidTarget -= 8f;
            idlePitch = Mathf.Clamp(_motor.Frequency / 43f, 0.75f, 1.6f);
            drivePitch = Mathf.Clamp(_motor.Frequency / 73.3f, 0.6f, 2.9f);
        }
        else
        {
            StopMotor();
            if (driver)
            {
                idleTarget = driveTarget = skidTarget = -60f;
            }
        }

        float blend = 1.0f - Mathf.Exp(-8.0f * dt);
        _idlePlayer.VolumeDb = Mathf.Lerp(_idlePlayer.VolumeDb, idleTarget, blend);
        _drivePlayer.VolumeDb = Mathf.Lerp(_drivePlayer.VolumeDb, driveTarget, blend);
        _skidPlayer.VolumeDb = Mathf.Lerp(_skidPlayer.VolumeDb, skidTarget, blend);

        _idlePlayer.PitchScale = idlePitch;
        _drivePlayer.PitchScale = drivePitch;
        _skidPlayer.PitchScale = Mathf.Lerp(0.88f, 1.18f, skidIntensity);
    }

    private void OnDriftReleased() => _motor?.ReleaseDrift();
    private void OnNitrousFired() => _motor?.FireNitrous();

    private void UpdateMotor(float speedRatio, AudioManager audio)
    {
        if (_motor == null)
        {
            _motor = new MeterMotor();
            // The menu pauses the tree, so _Process cannot clear buffered audio on its own.
            audio.GameplayEnded += StopMotor;
            _block ??= new Vector2[128];
            if (_instrument == null)
            {
                _instrument = new AudioStreamPlayer
                {
                    Name = "MeterMotor",
                    Bus = "Vehicles",
                    Stream = new AudioStreamGenerator { MixRate = MeterMotor.Rate, BufferLength = 0.15f }
                };
                AddChild(_instrument);
            }
            _instrument.Play();
            _playback = (AudioStreamGeneratorPlayback)_instrument.GetStreamPlayback();
            _capacity = _playback.GetFramesAvailable();
            _lastFree = _capacity;
            _reserve = Mathf.Min(_capacity, MeterMotor.Rate / 8);
        }

        bool boosting = EndlessRoadMode.Instance is { State: EndlessRoadMode.RunState.Running, IsBoosting: true };
        float steer = _kart.VisualSteeringInput;
        var input = new MeterMotor.Input(
            _kart.ControlsEnabled ? Mathf.Min(1f, speedRatio) : 0f,
            _kart.Throttle, _kart.DriftAmount,
            Mathf.Clamp(_kart.DriftCharge / Mathf.Max(0.01f, _kart.DriftMaxChargeTime), 0f, 1f),
            float.IsFinite(steer) ? steer : 0f, boosting, audio.PlayingRushHour);
        // A large mixer callback can consume over 90 ms at once. Prime the ring, then
        // keep one observed pull plus 30 ms in reserve, with a 50 ms floor for frame jitter.
        // Decay slowly because the game can sample the queue partway through a callback.
        int free = _playback.GetFramesAvailable();
        int pulled = free - _lastFree;
        _reserve = Mathf.Clamp(Mathf.Max(_reserve - pulled / 20, pulled + MeterMotor.Rate * 3 / 100),
            MeterMotor.Rate / 20, _capacity);
        int queued = _capacity - free;
        int blocks = Mathf.Max(0, (_reserve - queued) / _block.Length);
        for (int i = 0; i < blocks; i++)
        {
            _motor.Render(_block, input);
            _playback.PushBuffer(_block);
        }
        _lastFree = free - blocks * _block.Length;
    }

    private void StopMotor()
    {
        if (_motor == null) return;
        if (AudioManager.Instance != null) AudioManager.Instance.GameplayEnded -= StopMotor;
        _instrument.Stop();
        _playback.Dispose();
        _playback = null;
        _motor = null;
    }

    private AudioStreamPlayer3D CreateLoopPlayer(string name, string path, float volumeDb, float pitch, float maxDistance)
    {
        AudioStream stream = GD.Load<AudioStream>(path);
        if (stream is AudioStreamWav wav)
            wav.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
        else if (stream is AudioStreamOggVorbis ogg)
            ogg.Loop = true;

        var player = new AudioStreamPlayer3D
        {
            Name = name,
            Stream = stream,
            Bus = "Vehicles",
            VolumeDb = volumeDb,
            PitchScale = pitch,
            MaxDistance = maxDistance,
            UnitSize = 6.0f
        };
        AddChild(player);
        player.Play();
        return player;
    }

    private void PlayEngineStart()
    {
        AudioStream stream = GD.Load<AudioStream>("res://assets/audio/vehicles/engine_start.wav");
        if (stream == null)
            return;

        _engineStartPlayer = new AudioStreamPlayer3D
        {
            Name = "EngineStart",
            Stream = stream,
            Bus = "Vehicles",
            VolumeDb = -5.0f,
            MaxDistance = 72.0f,
            UnitSize = 6.0f
        };
        AddChild(_engineStartPlayer);
        _engineStartPlayer.Finished += _engineStartPlayer.QueueFree;
        _engineStartPlayer.Play();
    }

    private static void StopAndRelease(AudioStreamPlayer3D player)
    {
        if (!GodotObject.IsInstanceValid(player))
            return;

        player.Stop();
        player.Stream = null;
    }
}
