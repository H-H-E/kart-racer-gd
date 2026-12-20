using Godot;
using System;

/// <summary>
/// Animated, multi-layered loading screen using optimized PAIN TAXI key-art layers
/// and real asynchronous scene loading into <c>res://default_3d.tscn</c>.
/// </summary>
public partial class LoadingScreen : Control
{
    private const string TargetScenePath = "res://default_3d.tscn";
    private const string SettingsPath = "user://pain_taxi_settings.cfg";
    private const float LogicalWidth = 1920.0f;
    private const float LogicalHeight = 1080.0f;
    private const float MinDisplaySeconds = 1.65f;
    private const float FadeOutSeconds = 0.36f;
    private const float BarWidth = 960.0f;
    private const float BarHeight = 186.0f;
    private const float SignBaseRotationRad = 0.104719755f; // +6 deg CW in Godot Y-down (matches PIL rotate(-6))

    private static readonly string[] DispatchStages =
    {
        "HOTWIRING METER…",
        "ARMING ROOF PODS…",
        "LOADING DOWNTOWN GRID…",
        "CLEARING TRAFFIC…",
        "DISPATCH ONLINE"
    };

    private Control _stage;
    private TextureRect _frameRect;
    private TextureRect _explosionRect;
    private TextureRect _explosionBloomRect;
    private ColorRect _contactShadow;
    private TextureRect _taxiRect;
    private ColorRect _signHalo;
    private TextureRect _signRect;
    private ColorRect _logoHalo;
    private TextureRect _logoRect;
    private Control _barContainer;
    private Control _barFillClip;
    private ColorRect _barEdgeFlare;
    private Label _statusLabel;
    private Label _percentLabel;
    private Label _hintLabel;
    private ColorRect _fadeOverlay;
    private LoadingEmberOverlay _emberOverlay;
    private ShaderMaterial _backdropMaterial;

    private readonly Godot.Collections.Array _loadProgress = new();
    private readonly LoadingEmberParticle[] _embers = new LoadingEmberParticle[28];
    private readonly RandomNumberGenerator _rng = new();

    private FontFile _fontOrbitron;
    private FontFile _fontBody;

    private bool _reducedMotion;
    private bool _isHeadless;
    private bool _threadedRequested;
    private bool _sceneReady;
    private bool _transitioning;
    private bool _allowSkip;
    private float _elapsed;
    private float _fadeElapsed;
    private float _targetProgress;
    private float _displayProgress;
    private int _lastPercent = -1;
    private int _lastStageIndex = -1;
    private PackedScene _loadedScene;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsPreset(LayoutPreset.FullRect);

        _isHeadless = DisplayServer.GetName().Equals("headless", StringComparison.OrdinalIgnoreCase);
        _reducedMotion = ReadReducedMotionSetting();
        _rng.Seed = 0x5041494EUL;

        LoadFonts();
        BuildSceneTree();
        InitEmbers();
        SyncStageLayout();

        GetViewport().SizeChanged += SyncStageLayout;
        BeginSceneLoad();
    }

    public override void _ExitTree()
    {
        if (IsInstanceValid(GetViewport()))
            GetViewport().SizeChanged -= SyncStageLayout;
    }

    public override void _Input(InputEvent @event)
    {
        if (!_allowSkip || _transitioning || !_sceneReady)
            return;

        bool skipPressed = @event is InputEventKey key && key.Pressed && !key.Echo
            || @event is InputEventMouseButton mouse && mouse.Pressed
            || @event is InputEventJoypadButton joy && joy.Pressed;

        if (skipPressed)
            BeginTransition();
    }

    public override void _Process(double delta)
    {
        float dt = (float)Math.Clamp(delta, 0.0, 0.1);
        _elapsed += dt;

        PollThreadedLoad();

        float minWaitSatisfied = _isHeadless ? 1.0f : Mathf.Clamp(_elapsed / MinDisplaySeconds, 0.0f, 1.0f);
        float desiredProgress = _sceneReady
            ? (_isHeadless ? 1.0f : Mathf.Lerp(0.14f, 1.0f, (float)Mathf.Ease(minWaitSatisfied, 0.55f)))
            : Mathf.Min(_targetProgress, 0.94f);

        float lerpRate = _sceneReady ? 8.5f : 5.0f;
        _displayProgress = _isHeadless && _sceneReady
            ? 1.0f
            : Mathf.Lerp(_displayProgress, Math.Max(_displayProgress, desiredProgress), 1.0f - Mathf.Exp(-lerpRate * dt));

        if (_sceneReady && (_isHeadless || (_elapsed >= MinDisplaySeconds && _displayProgress >= 0.992f)))
        {
            _displayProgress = 1.0f;
            _allowSkip = true;
            if (!_transitioning)
                BeginTransition();
        }
        else if (_sceneReady && _displayProgress > 0.72f)
        {
            _allowSkip = true;
        }

        UpdateProgressVisuals();
        if (!_isHeadless)
            UpdateAnimations(dt);

        if (_transitioning)
        {
            if (_isHeadless)
            {
                CommitSceneChange();
                return;
            }

            _fadeElapsed += dt;
            float fadeT = Mathf.Clamp(_fadeElapsed / FadeOutSeconds, 0.0f, 1.0f);
            float eased = fadeT * fadeT * (3.0f - 2.0f * fadeT);
            _fadeOverlay.Color = new Color(0.027f, 0.020f, 0.055f, eased);
            if (fadeT >= 1.0f)
                CommitSceneChange();
        }
    }

    private void BeginSceneLoad()
    {
        Error err = ResourceLoader.LoadThreadedRequest(TargetScenePath, string.Empty, false);
        _threadedRequested = err == Error.Ok;
        if (!_threadedRequested)
        {
            GD.PushWarning($"LoadingScreen: threaded load request failed ({err}), falling back to direct load.");
            _loadedScene = ResourceLoader.Load<PackedScene>(TargetScenePath);
            _sceneReady = _loadedScene != null;
            _targetProgress = _sceneReady ? 1.0f : 0.0f;
        }
    }

    private void PollThreadedLoad()
    {
        if (_sceneReady || !_threadedRequested)
            return;

        _loadProgress.Clear();
        ResourceLoader.ThreadLoadStatus status = ResourceLoader.LoadThreadedGetStatus(TargetScenePath, _loadProgress);

        if (status == ResourceLoader.ThreadLoadStatus.InProgress)
        {
            if (_loadProgress.Count > 0)
            {
                float raw = (float)_loadProgress[0].AsDouble();
                _targetProgress = Mathf.Clamp(Math.Max(_targetProgress, raw), 0.0f, 0.96f);
            }
        }
        else if (status == ResourceLoader.ThreadLoadStatus.Loaded)
        {
            _loadedScene = ResourceLoader.LoadThreadedGet(TargetScenePath) as PackedScene;
            _sceneReady = _loadedScene != null;
            _targetProgress = 1.0f;
        }
        else if (status == ResourceLoader.ThreadLoadStatus.Failed || status == ResourceLoader.ThreadLoadStatus.InvalidResource)
        {
            GD.PushWarning($"LoadingScreen: threaded load returned {status}, falling back to direct load.");
            _threadedRequested = false;
            _loadedScene = ResourceLoader.Load<PackedScene>(TargetScenePath);
            _sceneReady = _loadedScene != null;
            _targetProgress = _sceneReady ? 1.0f : 0.0f;
        }
    }

    private void BeginTransition()
    {
        if (_transitioning || _loadedScene == null)
            return;

        _transitioning = true;
        _fadeElapsed = 0.0f;
        UpdateProgressVisuals();
    }

    private void CommitSceneChange()
    {
        if (_loadedScene == null || GetTree() == null)
            return;

        PackedScene next = _loadedScene;
        _loadedScene = null;
        Error err = GetTree().ChangeSceneToPacked(next);
        if (err != Error.Ok)
            GD.PushError($"LoadingScreen: failed to switch to {TargetScenePath}: {err}");
    }

    private void BuildSceneTree()
    {
        // Full-viewport moody night-asphalt radial backdrop with subtle ember heat core.
        _backdropMaterial = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = @"
shader_type canvas_item;
uniform float time_sec = 0.0;
void fragment() {
    vec2 center = vec2(0.60, 0.48);
    vec2 delta = (UV - center) / vec2(0.56, 0.64);
    float d = clamp(length(delta), 0.0, 1.0);
    float pulse = 1.0 + 0.06 * sin(time_sec * 1.4);
    vec3 core = vec3(0.40, 0.165, 0.063) * pulse;
    vec3 mid = vec3(0.18, 0.075, 0.141);
    vec3 edge = vec3(0.035, 0.031, 0.082);
    vec3 col = d < 0.42
        ? mix(core, mid, d / 0.42)
        : mix(mid, edge, (d - 0.42) / 0.58);
    float floorMask = pow(smoothstep(0.64, 1.0, UV.y), 1.35);
    col = mix(col, vec3(0.027, 0.020, 0.051), floorMask * 0.72);
    float vignette = smoothstep(0.55, 1.18, length((UV - vec2(0.5)) * vec2(1.15, 1.05)));
    col *= 1.0 - vignette * 0.35;
    COLOR = vec4(col, 1.0);
}"
            }
        };

        var backdrop = new ColorRect
        {
            Name = "Backdrop",
            MouseFilter = MouseFilterEnum.Ignore,
            Material = _backdropMaterial
        };
        backdrop.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(backdrop);

        // Aspect-locked 1920x1080 hero composition stage centered inside any viewport ratio.
        _stage = new Control
        {
            Name = "HeroStage",
            Size = new Vector2(LogicalWidth, LogicalHeight),
            MouseFilter = MouseFilterEnum.Ignore
        };
        AddChild(_stage);

        // Explosion burst + subtle additive heat bloom behind the cab.
        Texture2D expTex = LoadTex("res://assets/loading/explosion.webp");
        _explosionRect = MakeCenteredTexture("Explosion", expTex, new Vector2(1250, 455), new Vector2(1240, 631), 1.12f);
        _stage.AddChild(_explosionRect);

        _explosionBloomRect = MakeCenteredTexture("ExplosionBloom", expTex, new Vector2(1250, 455), new Vector2(1240, 631), 1.16f);
        _explosionBloomRect.Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
        _explosionBloomRect.Modulate = new Color(1.0f, 0.65f, 0.25f, 0.22f);
        _stage.AddChild(_explosionBloomRect);

        // Soft radial contact shadow grounding the armored taxi tires.
        _contactShadow = MakeRadialGlow("ContactShadow", new Vector2(1245, 758), new Vector2(920, 145), new Color(0.0f, 0.0f, 0.0f, 0.78f));
        _stage.AddChild(_contactShadow);

        // Floating embers drifting behind/around the hero vehicle.
        _emberOverlay = new LoadingEmberOverlay { Name = "Embers", MouseFilter = MouseFilterEnum.Ignore, Size = new Vector2(LogicalWidth, LogicalHeight) };
        _stage.AddChild(_emberOverlay);

        // Hero armored PAIN TAXI with RPG gunner & driver.
        Texture2D taxiTex = LoadTex("res://assets/loading/hero_taxi.webp");
        _taxiRect = MakeCenteredTexture("HeroTaxi", taxiTex, new Vector2(1270, 485), new Vector2(1180, 853), 0.80f);
        _stage.AddChild(_taxiRect);

        // Cracked amber TAXI roof sign hovering lower-left with faulty-wiring amber glow.
        _signHalo = MakeRadialGlow("SignHalo", new Vector2(420, 680), new Vector2(480, 290), new Color(1.0f, 0.596f, 0.094f, 0.30f));
        _signHalo.Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
        _stage.AddChild(_signHalo);

        Texture2D signTex = LoadTex("res://assets/loading/taxi_sign.webp");
        _signRect = MakeCenteredTexture("TaxiSign", signTex, new Vector2(420, 680), new Vector2(460, 285), 0.62f);
        _signRect.Rotation = SignBaseRotationRad;
        _stage.AddChild(_signRect);

        // Warm backing glow + riveted flaming metallic 3D PAIN TAXI logo (upper-left).
        _logoHalo = MakeRadialGlow("LogoHalo", new Vector2(455, 325), new Vector2(820, 500), new Color(1.0f, 0.38f, 0.07f, 0.24f));
        _logoHalo.Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
        _stage.AddChild(_logoHalo);

        Texture2D logoTex = LoadTex("res://assets/loading/logo.webp");
        _logoRect = MakeCenteredTexture("PainTaxiLogo", logoTex, new Vector2(455, 325), new Vector2(1080, 622), 0.70f);
        _stage.AddChild(_logoRect);

        // Torn bullet-ridden yellow/black checkered loading bar (dimmed track + lit clipped reveal).
        BuildLoadingBar();

        // Full-viewport riveted steel & hazard-stripe frame sealing all 4 screen edges.
        _frameRect = new TextureRect
        {
            Name = "SteelFrame",
            Texture = LoadTex("res://assets/loading/frame.webp"),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _frameRect.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(_frameRect);

        // Smooth fade-out curtain into default_3d.tscn.
        _fadeOverlay = new ColorRect
        {
            Name = "FadeOverlay",
            Color = new Color(0.027f, 0.020f, 0.055f, 0.0f),
            MouseFilter = MouseFilterEnum.Ignore
        };
        _fadeOverlay.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(_fadeOverlay);
    }

    private void BuildLoadingBar()
    {
        float barLeft = (LogicalWidth - BarWidth) * 0.5f;
        float barTop = 905.0f - BarHeight * 0.5f;

        _barContainer = new Control
        {
            Name = "LoadingBar",
            Position = new Vector2(barLeft, barTop),
            Size = new Vector2(BarWidth, BarHeight),
            MouseFilter = MouseFilterEnum.Ignore
        };
        _stage.AddChild(_barContainer);

        Texture2D barTex = LoadTex("res://assets/loading/loading_bar_frame.webp");

        var dimTrack = new TextureRect
        {
            Name = "BarTrackDim",
            Texture = barTex,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            Size = new Vector2(BarWidth, BarHeight),
            Modulate = new Color(0.32f, 0.31f, 0.35f, 1.0f),
            MouseFilter = MouseFilterEnum.Ignore
        };
        _barContainer.AddChild(dimTrack);

        _barFillClip = new Control
        {
            Name = "BarFillClip",
            Position = Vector2.Zero,
            Size = new Vector2(0.0f, BarHeight),
            ClipContents = true,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _barContainer.AddChild(_barFillClip);

        var litTrack = new TextureRect
        {
            Name = "BarTrackLit",
            Texture = barTex,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            Size = new Vector2(BarWidth, BarHeight),
            MouseFilter = MouseFilterEnum.Ignore
        };
        _barFillClip.AddChild(litTrack);

        // Glowing amber plasma seam gliding across the leading edge of the reveal.
        _barEdgeFlare = MakeRadialGlow("BarEdgeFlare", new Vector2(0, BarHeight * 0.5f), new Vector2(64, BarHeight * 0.92f), new Color(1.0f, 0.80f, 0.24f, 0.85f));
        _barEdgeFlare.Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
        _barContainer.AddChild(_barEdgeFlare);

        // Crisp dispatch status & percentage strip neatly above the checkered metal bar.
        _statusLabel = MakeLabel("HOTWIRING METER…", _fontOrbitron, 24, new Color("ffdc52"), HorizontalAlignment.Left);
        _statusLabel.Name = "StatusLabel";
        _statusLabel.Position = new Vector2(barLeft + 44.0f, barTop - 32.0f);
        _statusLabel.Size = new Vector2(640.0f, 36.0f);
        _stage.AddChild(_statusLabel);

        _percentLabel = MakeLabel("0%", _fontOrbitron, 24, new Color("fff6d6"), HorizontalAlignment.Right);
        _percentLabel.Name = "PercentLabel";
        _percentLabel.Position = new Vector2(barLeft + BarWidth - 204.0f, barTop - 32.0f);
        _percentLabel.Size = new Vector2(160.0f, 36.0f);
        _stage.AddChild(_percentLabel);

        _hintLabel = MakeLabel("ARMORED NIGHT DISPATCH", _fontBody, 24, new Color(0.86f, 0.80f, 0.68f, 0.72f), HorizontalAlignment.Center);
        _hintLabel.Name = "HintLabel";
        _hintLabel.Position = new Vector2(barLeft, barTop + BarHeight - 8.0f);
        _hintLabel.Size = new Vector2(BarWidth, 32.0f);
        _stage.AddChild(_hintLabel);
    }

    private void UpdateProgressVisuals()
    {
        float p = Mathf.Clamp(_displayProgress, 0.0f, 1.0f);
        // Align visible reveal with the inner checkered span (x norm 0.041..0.950 -> slight extra lead into metal caps).
        float visualFillWidth = p <= 0.002f ? 0.0f : Mathf.Lerp(BarWidth * 0.04f, BarWidth, p);
        _barFillClip.Size = new Vector2(visualFillWidth, BarHeight);

        bool showFlare = p > 0.01f && p < 0.995f;
        _barEdgeFlare.Visible = showFlare;
        if (showFlare)
        {
            float flicker = _reducedMotion ? 1.0f : (0.85f + 0.15f * Mathf.Sin(_elapsed * 18.0f));
            _barEdgeFlare.Position = new Vector2(visualFillWidth - _barEdgeFlare.Size.X * 0.5f, (BarHeight - _barEdgeFlare.Size.Y) * 0.5f);
            _barEdgeFlare.Modulate = new Color(1.0f, 1.0f, 1.0f, flicker);
        }

        int pct = Mathf.Clamp(Mathf.RoundToInt(p * 100.0f), 0, 100);
        if (pct != _lastPercent)
        {
            _lastPercent = pct;
            _percentLabel.Text = $"{pct}%";
        }

        int stageIndex = p >= 0.995f
            ? DispatchStages.Length - 1
            : Mathf.Clamp((int)(p * (DispatchStages.Length - 1)), 0, DispatchStages.Length - 2);

        if (stageIndex != _lastStageIndex)
        {
            _lastStageIndex = stageIndex;
            _statusLabel.Text = DispatchStages[stageIndex];
        }

        if (_allowSkip && _hintLabel.Text != "DROP IN READY")
            _hintLabel.Text = "DROP IN READY";
    }

    private void UpdateAnimations(float dt)
    {
        float t = _elapsed;
        float motion = _reducedMotion ? 0.18f : 1.0f;

        if (_backdropMaterial != null)
            _backdropMaterial.SetShaderParameter("time_sec", _reducedMotion ? 0.0f : t);

        // Hero entrance ease-out (0.0 -> 0.55s).
        float intro = _reducedMotion ? 1.0f : Mathf.Clamp(t / 0.55f, 0.0f, 1.0f);
        float easeOut = 1.0f - Mathf.Pow(1.0f - intro, 3.0f);

        // 1. Armored taxi: punchy slide-in + engine idle rumble + gentle suspension bounce.
        float rumble = Mathf.Sin(t * 29.0f) * 1.1f * motion;
        float bounce = Mathf.Sin(t * 3.1f) * 4.0f * motion;
        float rock = Mathf.Sin(t * 2.2f) * 0.0075f * motion;
        Vector2 taxiBase = new(1270.0f, 485.0f);
        Vector2 taxiPos = taxiBase + new Vector2((1.0f - easeOut) * 90.0f, bounce + rumble);
        PlaceCentered(_taxiRect, taxiPos, 0.80f);
        _taxiRect.Rotation = rock;

        float shadowScale = 1.0f - (bounce * 0.012f);
        _contactShadow.Scale = new Vector2(shadowScale, shadowScale);
        _contactShadow.Position = new Vector2(1245.0f - _contactShadow.Size.X * 0.5f, 758.0f - _contactShadow.Size.Y * 0.5f);

        // 2. Explosion: breathing blast pulse behind the cab + additive glow flicker.
        float expPulse = 1.12f + Mathf.Sin(t * 2.6f) * 0.032f * motion;
        float expFlicker = 0.94f + 0.06f * Mathf.Sin(t * 11.5f) * motion;
        PlaceCentered(_explosionRect, new Vector2(1250.0f, 455.0f), expPulse);
        _explosionRect.Modulate = new Color(1.0f, 0.97f + 0.03f * expFlicker, 0.92f + 0.08f * expFlicker, 1.0f);

        PlaceCentered(_explosionBloomRect, new Vector2(1250.0f, 455.0f), expPulse * 1.04f);
        _explosionBloomRect.Modulate = new Color(1.0f, 0.65f, 0.25f, (0.16f + 0.10f * Mathf.Sin(t * 4.8f)) * motion + 0.06f);

        // 3. Flaming metallic logo: slight impact settle on launch + warm heat breathing.
        float logoIntroScale = Mathf.Lerp(1.06f, 1.0f, easeOut);
        float logoBreath = 1.0f + Mathf.Sin(t * 1.9f) * 0.008f * motion;
        PlaceCentered(_logoRect, new Vector2(455.0f, 325.0f), 0.70f * logoIntroScale * logoBreath);
        _logoHalo.Modulate = new Color(1.0f, 1.0f, 1.0f, 0.78f + 0.22f * Mathf.Sin(t * 3.4f) * motion);

        // 4. Cracked amber TAXI sign: subtle float + realistic faulty-bulb flicker.
        float signBob = Mathf.Sin(t * 1.7f + 0.8f) * 5.0f * motion;
        float signSway = Mathf.Sin(t * 1.3f) * 0.020f * motion;
        PlaceCentered(_signRect, new Vector2(420.0f, 680.0f + signBob), 0.62f);
        _signRect.Rotation = SignBaseRotationRad + signSway;

        float bulbFlicker = ComputeFaultyBulbFlicker(t, _reducedMotion);
        _signRect.Modulate = new Color(0.84f + 0.16f * bulbFlicker, 0.78f + 0.22f * bulbFlicker, 0.72f + 0.28f * bulbFlicker, 1.0f);
        _signHalo.Position = new Vector2(420.0f - _signHalo.Size.X * 0.5f, 680.0f + signBob - _signHalo.Size.Y * 0.5f);
        _signHalo.Modulate = new Color(1.0f, 1.0f, 1.0f, 0.35f + 0.65f * bulbFlicker);

        // 5. Drifting embers behind the hero vehicle.
        UpdateEmbers(dt, motion);
    }

    private static float ComputeFaultyBulbFlicker(float t, bool reducedMotion)
    {
        if (reducedMotion)
            return 0.92f;

        float baseWave = 0.86f + 0.14f * Mathf.Sin(t * 4.2f);
        // Periodic brief short-circuit stutter every ~3.4 seconds.
        float cycle = t % 3.4f;
        if (cycle > 2.85f && cycle < 2.91f)
            return 0.32f;
        if (cycle > 2.97f && cycle < 3.01f)
            return 0.45f;
        return baseWave;
    }

    private void InitEmbers()
    {
        for (int i = 0; i < _embers.Length; i++)
            RespawnEmber(ref _embers[i], true);
        _emberOverlay.Embers = _embers;
    }

    private void RespawnEmber(ref LoadingEmberParticle e, bool randomAge)
    {
        e.Position = new Vector2(_rng.RandfRange(420.0f, 1680.0f), _rng.RandfRange(280.0f, 820.0f));
        e.Velocity = new Vector2(_rng.RandfRange(28.0f, 105.0f), _rng.RandfRange(-110.0f, -38.0f));
        e.Size = _rng.RandfRange(2.0f, 5.2f);
        e.Phase = _rng.RandfRange(0.0f, Mathf.Tau);
        e.MaxLife = _rng.RandfRange(1.8f, 4.2f);
        e.Life = randomAge ? _rng.RandfRange(0.0f, e.MaxLife) : 0.0f;
        e.Tint = _rng.Randf() > 0.35f
            ? new Color(1.0f, 0.72f, 0.22f, 1.0f)
            : new Color(1.0f, 0.42f, 0.12f, 1.0f);
    }

    private void UpdateEmbers(float dt, float motion)
    {
        if (_reducedMotion)
        {
            _emberOverlay.Visible = false;
            return;
        }

        _emberOverlay.Visible = true;
        for (int i = 0; i < _embers.Length; i++)
        {
            ref LoadingEmberParticle e = ref _embers[i];
            e.Life += dt;
            if (e.Life >= e.MaxLife || e.Position.Y < -20.0f || e.Position.X > LogicalWidth + 20.0f)
                RespawnEmber(ref e, false);

            float sway = Mathf.Sin(_elapsed * 3.1f + e.Phase) * 24.0f * motion;
            e.Position += new Vector2((e.Velocity.X + sway) * dt, e.Velocity.Y * dt);
        }
        _emberOverlay.QueueRedraw();
    }

    private void SyncStageLayout()
    {
        if (_stage == null || !IsInstanceValid(GetViewport()))
            return;

        Vector2 vp = GetViewport().GetVisibleRect().Size;
        float scale = Mathf.Min(vp.X / LogicalWidth, vp.Y / LogicalHeight);
        _stage.Scale = new Vector2(scale, scale);
        _stage.Position = (vp - new Vector2(LogicalWidth, LogicalHeight) * scale) * 0.5f;
    }

    private void LoadFonts()
    {
        _fontOrbitron = LoadDynamicFont("res://assets/fonts/Orbitron-wght.ttf");
        _fontBody = LoadDynamicFont("res://assets/fonts/VT323-Regular.ttf");
    }

    private static FontFile LoadDynamicFont(string path)
    {
        if (!ResourceLoader.Exists(path))
            return null;

        FontFile font = new();
        Error err = font.LoadDynamicFont(path);
        return err == Error.Ok ? font : null;
    }

    private static Texture2D LoadTex(string path)
    {
        if (!ResourceLoader.Exists(path))
        {
            GD.PushWarning($"LoadingScreen: texture missing at {path}");
            return null;
        }

        return GD.Load<Texture2D>(path);
    }

    private static TextureRect MakeCenteredTexture(string name, Texture2D tex, Vector2 center, Vector2 naturalSize, float scale)
    {
        var rect = new TextureRect
        {
            Name = name,
            Texture = tex,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            Size = naturalSize,
            PivotOffset = naturalSize * 0.5f,
            Scale = new Vector2(scale, scale),
            MouseFilter = MouseFilterEnum.Ignore
        };
        rect.Position = center - naturalSize * 0.5f;
        return rect;
    }

    private static void PlaceCentered(TextureRect rect, Vector2 center, float scale)
    {
        rect.Scale = new Vector2(scale, scale);
        rect.Position = center - rect.Size * 0.5f;
    }

    private static ColorRect MakeRadialGlow(string name, Vector2 center, Vector2 size, Color color)
    {
        var mat = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = @"
shader_type canvas_item;
uniform vec4 glow_color : source_color = vec4(1.0, 0.5, 0.1, 0.5);
void fragment() {
    float d = length((UV - vec2(0.5)) * 2.0);
    float a = pow(clamp(1.0 - d, 0.0, 1.0), 2.1);
    COLOR = vec4(glow_color.rgb, glow_color.a * a);
}"
            }
        };
        mat.SetShaderParameter("glow_color", color);

        var rect = new ColorRect
        {
            Name = name,
            Size = size,
            PivotOffset = size * 0.5f,
            Position = center - size * 0.5f,
            Material = mat,
            Color = Colors.White,
            MouseFilter = MouseFilterEnum.Ignore
        };
        return rect;
    }

    private static Label MakeLabel(string text, Font font, int size, Color color, HorizontalAlignment align)
    {
        var label = new Label
        {
            Text = text,
            HorizontalAlignment = align,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore
        };
        if (font != null)
            label.AddThemeFontOverride("font", font);
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        label.AddThemeColorOverride("font_outline_color", new Color("090713"));
        label.AddThemeConstantOverride("outline_size", 5);
        return label;
    }

    private static bool ReadReducedMotionSetting()
    {
        ConfigFile cfg = new();
        if (cfg.Load(HarnessProfile.Resolve(SettingsPath)) != Error.Ok)
            return false;
        return cfg.GetValue("accessibility", "reduced_motion", false).AsBool();
    }

}

internal struct LoadingEmberParticle
{
    public Vector2 Position;
    public Vector2 Velocity;
    public float Size;
    public float Phase;
    public float Life;
    public float MaxLife;
    public Color Tint;
}

internal partial class LoadingEmberOverlay : Control
{
    public LoadingEmberParticle[] Embers;

    public override void _Draw()
    {
        if (Embers == null)
            return;

        for (int i = 0; i < Embers.Length; i++)
        {
            LoadingEmberParticle e = Embers[i];
            float lifeT = Mathf.Clamp(e.Life / Mathf.Max(e.MaxLife, 0.001f), 0.0f, 1.0f);
            float alpha = Mathf.Sin(lifeT * Mathf.Pi) * 0.85f;
            if (alpha <= 0.02f)
                continue;

            Color c = new(e.Tint.R, e.Tint.G, e.Tint.B, alpha);
            DrawCircle(e.Position, e.Size, c);
        }
    }
}
