using Godot;
using System;
using System.Collections.Generic;

public partial class KartAIController : Node
{
    private Kart _kart;
    private float _stuckTimer = 0.0f;
    private float _reverseTimer = 0.0f;
    private float _speechTimer = 0.0f;
    private float _ramTelegraphTimer = 0.0f;
    private float _gunnerCooldown = 1.5f;
    private float _empProximitySeconds = 0.0f;
    private float _strobeAccumulator = 0.0f;
    private readonly List<Vector3> _route = new();
    private int _routeIndex;
    private Vector3 _lastObjective = new(float.PositiveInfinity, 0.0f, float.PositiveInfinity);
    private float _routeRefreshTimer;
    private Label3D _rivalLabel;
    private RivalArchetypeRules.RivalArchetype _lastLabeledArchetype = (RivalArchetypeRules.RivalArchetype)(-1);

    public override void _Ready()
    {
        _kart = GetParent<Kart>();
        _speechTimer = (float)GD.RandRange(0.0, 10.0);

        _rivalLabel = new Label3D
        {
            Name = "RivalLabel",
            Text = "RIVAL",
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true,
            Font = GD.Load<Font>("res://assets/fonts/PressStart2P-Regular.ttf"),
            FontSize = 36,
            OutlineSize = 16,
            Modulate = _kart.OwnerPeerId % 2 == 0 ? new Color("9bfaff") : new Color("ffd5d2"),
            OutlineModulate = new Color("091129"),
            Position = new Vector3(0.0f, 2.12f, 0.0f)
        };
        SyncArchetypeLabel();
        CallDeferred(nameof(AttachRivalLabel));
    }

    public void SyncArchetypeLabel()
    {
        if (_kart == null || _rivalLabel == null)
            return;

        _lastLabeledArchetype = _kart.RivalArchetype;
        if ((TaxiMode.Instance?.ShiftNumber ?? 1) <= 1 && _kart.RivalArchetype == RivalArchetypeRules.RivalArchetype.Hustler)
        {
            _rivalLabel.Text = "RIVAL";
            _rivalLabel.Modulate = _kart.OwnerPeerId % 2 == 0 ? new Color("9bfaff") : new Color("ffd5d2");
            return;
        }

        var spec = RivalArchetypeRules.Get(_kart.RivalArchetype);
        _rivalLabel.Text = spec.Label;
        _rivalLabel.Modulate = _kart.RivalArchetype switch
        {
            RivalArchetypeRules.RivalArchetype.Enforcer => new Color("ff5a1f"),
            RivalArchetypeRules.RivalArchetype.Gunner => new Color("f7cb53"),
            RivalArchetypeRules.RivalArchetype.MetroInterceptor => new Color("ff2a55"),
            _ => new Color("19dbe8")
        };
    }

    private void AttachRivalLabel()
    {
        if (_kart != null && GodotObject.IsInstanceValid(_kart) && _rivalLabel != null && !_rivalLabel.IsInsideTree())
            _kart.AddChild(_rivalLabel);
    }

    public override void _PhysicsProcess(double delta)
    {
        using var perf = PerfProbe.Measure(PerfHotspot.AiControllerPhysics);
        if (_kart == null || !GodotObject.IsInstanceValid(_kart))
            return;

        if (_kart.RivalArchetype != _lastLabeledArchetype)
            SyncArchetypeLabel();

        if (TaxiMode.Instance == null || !TaxiMode.Instance.MatchActive)
        {
            _kart.SetAIInput(0.0f, 0.0f);
            return;
        }

        if (_kart.StunTimer > 0.0f)
        {
            _kart.SetAIInput(0.0f, 0.0f);
            return;
        }

        float dt = (float)delta;
        var archetype = _kart.RivalArchetype;
        var playerKart = GameManager.Instance?.GetKart(1);
        bool validPlayer = playerKart != null && GodotObject.IsInstanceValid(playerKart);

        // Archetype label flashes for Enforcer telegraph and MetroInterceptor siren
        _strobeAccumulator += dt;
        if (archetype == RivalArchetypeRules.RivalArchetype.MetroInterceptor && _rivalLabel != null)
        {
            bool redPhase = Mathf.Sin(_strobeAccumulator * 14.0f) >= 0.0f;
            _rivalLabel.Modulate = redPhase ? new Color(1.0f, 0.14f, 0.28f) : new Color(0.18f, 0.56f, 1.0f);
        }
        else if (archetype == RivalArchetypeRules.RivalArchetype.Enforcer && _ramTelegraphTimer > 0.0f && _rivalLabel != null)
        {
            bool flash = Mathf.Sin(_strobeAccumulator * 24.0f) >= 0.0f;
            _rivalLabel.Modulate = flash ? Colors.White : new Color(1.0f, 0.22f, 0.08f);
        }

        Vector3 targetPos = Vector3.Zero;
        bool hasPassenger = _kart.ActivePassenger.HasValue;
        bool isRammingPlayer = false;

        if (archetype == RivalArchetypeRules.RivalArchetype.MetroInterceptor && validPlayer)
        {
            targetPos = playerKart.GlobalPosition;
            isRammingPlayer = true;
            float dist = _kart.GlobalPosition.DistanceTo(playerKart.GlobalPosition);
            if (dist <= 6.0f)
            {
                _empProximitySeconds += dt;
                if (_empProximitySeconds >= 2.0f)
                {
                    _empProximitySeconds = 0.0f;
                    playerKart.ApplyEmpSlow(1.5f);
                    _kart.TriggerSpeechBubble("EMP LOCK!");
                }
            }
            else
            {
                _empProximitySeconds = Mathf.Max(0.0f, _empProximitySeconds - dt * 0.5f);
            }
        }
        else if (archetype == RivalArchetypeRules.RivalArchetype.Enforcer && validPlayer)
        {
            float dist = _kart.GlobalPosition.DistanceTo(playerKart.GlobalPosition);
            if (dist < 50.0f || playerKart.ActivePassenger.HasValue)
            {
                targetPos = playerKart.GlobalPosition;
                isRammingPlayer = true;
                if (dist < 22.0f && _ramTelegraphTimer <= 0.0f)
                {
                    _ramTelegraphTimer = 0.75f;
                    _kart.TriggerSpeechBubble("RAM INBOUND!");
                }
            }
            else
            {
                targetPos = playerKart.GlobalPosition;
            }
            _ramTelegraphTimer = Mathf.Max(0.0f, _ramTelegraphTimer - dt);
        }
        else if (archetype == RivalArchetypeRules.RivalArchetype.Gunner && validPlayer)
        {
            Vector3 toMe = _kart.GlobalPosition - playerKart.GlobalPosition;
            toMe.Y = 0.0f;
            float dist = toMe.Length();
            Vector3 radial = dist > 0.1f ? toMe / dist : Vector3.Right;
            Vector3 orbitPos = playerKart.GlobalPosition + radial.Rotated(Vector3.Up, 0.45f) * 24.0f;
            targetPos = dist > 36.0f ? playerKart.GlobalPosition : orbitPos;

            _gunnerCooldown -= dt;
            if (dist >= 12.0f && dist <= 36.0f && _gunnerCooldown <= 0.0f)
            {
                Vector3 toTarget = playerKart.GlobalPosition - _kart.GlobalPosition;
                float angle = Mathf.Abs(WrapAngle(Mathf.Atan2(toTarget.X, toTarget.Z) - _kart.Rotation.Y));
                if (angle < 0.55f)
                {
                    GameManager.Instance?.EnsureGunnerWeapon(_kart.OwnerPeerId);
                    _kart.TriggerGunnerShot();
                    _gunnerCooldown = 3.5f;
                }
            }
        }
        else
        {
            // Hustler (default)
            bool shouldFlee = validPlayer
                && ((GameManager.Instance?.GetPlayerHealth(_kart.OwnerPeerId) ?? 100) < 40
                    || GameManager.Instance?.GetPlayerWeapon(1) != null)
                && _kart.GlobalPosition.DistanceTo(playerKart.GlobalPosition) < 22.0f;

            if (shouldFlee)
            {
                Vector3 away = (_kart.GlobalPosition - playerKart.GlobalPosition);
                away.Y = 0.0f;
                away = away.LengthSquared() > 0.1f ? away.Normalized() : Vector3.Forward;
                targetPos = _kart.GlobalPosition + away * 35.0f;
            }
            else if (hasPassenger)
            {
                targetPos = TaxiMode.Instance.GetPlayerDestination(_kart.OwnerPeerId);
            }
            else
            {
                if (validPlayer && playerKart.ActivePassenger.HasValue)
                {
                    float distToPlayer = _kart.GlobalPosition.DistanceTo(playerKart.GlobalPosition);
                    if (distToPlayer < 24.0f)
                    {
                        targetPos = playerKart.GlobalPosition;
                        isRammingPlayer = true;
                        if (GD.Randf() < dt * 0.4f)
                        {
                            string[] taunts = { "Nice fare, rookie!", "Outta my way!", "Eat bumper!", "That fare was MINE!" };
                            _kart.TriggerSpeechBubble(taunts[GD.RandRange(0, taunts.Length - 1)]);
                        }
                    }
                }

                if (!isRammingPlayer)
                {
                    targetPos = TaxiMode.Instance.GetStrategicPickupPosition(_kart.GlobalPosition);
                }
            }
        }

        if (targetPos == Vector3.Zero)
        {
            _kart.SetAIInput(0.0f, 0.0f);
            return;
        }

        _routeRefreshTimer -= dt;
        Vector3 currentPos = _kart.GlobalPosition;
        float distToTarget = currentPos.DistanceTo(targetPos);

        // Baseline weapon firing check if holding an equipped pickup
        var aiWeapon = GameManager.Instance?.GetPlayerWeapon(_kart.OwnerPeerId);
        if (archetype != RivalArchetypeRules.RivalArchetype.Gunner && aiWeapon != null && !aiWeapon.IsDepleted && validPlayer)
        {
            Vector3 toTargetKart = playerKart.GlobalPosition - _kart.GlobalPosition;
            float angleToTarget = Mathf.Abs(WrapAngle(Mathf.Atan2(toTargetKart.X, toTargetKart.Z) - _kart.Rotation.Y));
            if (toTargetKart.Length() < 35.0f && angleToTarget < 0.40f && GD.Randf() < dt * 0.65f)
            {
                _kart.TriggerGunnerShot();
            }
        }

        if (TrackBuilder.Instance != null &&
            (_routeRefreshTimer <= 0.0f || _lastObjective.DistanceSquaredTo(targetPos) > 1.0f || _routeIndex >= _route.Count))
        {
            TrackBuilder.Instance.FillStreetRoute(currentPos, targetPos, _route);
            _routeIndex = 0;
            _lastObjective = targetPos;
            _routeRefreshTimer = 1.5f;
        }

        Vector3 steeringTarget = targetPos;
        while (_routeIndex < _route.Count)
        {
            steeringTarget = _route[_routeIndex];
            float waypointDistance = currentPos.DistanceTo(steeringTarget);
            bool finalWaypoint = _routeIndex == _route.Count - 1;
            if (waypointDistance > (finalWaypoint ? 3.5f : 5.0f))
                break;
            _routeIndex++;
        }

        if (_routeIndex < _route.Count)
            steeringTarget = _route[_routeIndex];
        else
            steeringTarget = targetPos;

        Vector3 toTargetVec = steeringTarget - currentPos;
        float targetAngle = Mathf.Atan2(toTargetVec.X, toTargetVec.Z);
        float angleDiff = WrapAngle(targetAngle - _kart.Rotation.Y);
        float steer = Mathf.Clamp(-angleDiff * 2.2f, -1.0f, 1.0f);

        float forward = 1.0f;
        if (Mathf.Abs(angleDiff) > 1.05f)
            forward = 0.15f;
        else if (Mathf.Abs(angleDiff) > 0.55f)
            forward = 0.45f;

        if (!isRammingPlayer && archetype == RivalArchetypeRules.RivalArchetype.Hustler && distToTarget < (hasPassenger ? 10.0f : 8.0f))
        {
            Vector3 stoppingVelocity = _kart.LinearVelocity;
            stoppingVelocity.Y = 0.0f;
            float stoppingSpeed = stoppingVelocity.Length();
            forward = distToTarget < 4.0f ? (stoppingSpeed > 0.8f ? -0.35f : 0.0f) : 0.25f;
        }

        Vector3 planarVelocity = _kart.LinearVelocity;
        planarVelocity.Y = 0.0f;
        float speed = planarVelocity.Length();
        if (_reverseTimer > 0.0f)
        {
            _reverseTimer -= dt;
            forward = -0.8f;
        }
        else
        {
            if (forward > 0.1f && speed < 0.6f)
            {
                _stuckTimer += dt;
                if (_stuckTimer > 1.8f)
                {
                    _reverseTimer = 1.2f;
                    _stuckTimer = 0.0f;

                    if (GD.Randf() < 0.5f)
                        _kart.TriggerSpeechBubble("Move it!");
                }
            }
            else
            {
                _stuckTimer = Mathf.Max(0.0f, _stuckTimer - dt);
            }
        }

        _speechTimer += dt;
        if (_speechTimer > 20.0f)
        {
            _speechTimer = 0.0f;
            if (GD.Randf() < 0.35f)
            {
                string[] phrases = {
                    "Outta my way!",
                    "This fare is mine!",
                    "Beep beep!",
                    "Pain Taxi coming through!",
                    "Out of my way!",
                    "Fasten your seatbelts!"
                };
                _kart.TriggerSpeechBubble(phrases[GD.RandRange(0, phrases.Length - 1)]);
            }
        }

        _kart.SetAIInput(forward, steer);
    }

    private float WrapAngle(float angle)
    {
        while (angle > Mathf.Pi) angle -= Mathf.Tau;
        while (angle < -Mathf.Pi) angle += Mathf.Tau;
        return angle;
    }
}
