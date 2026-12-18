using Godot;
using System;
using System.Collections.Generic;

public partial class KartAIController : Node
{
    private Kart _kart;
    private float _stuckTimer = 0.0f;
    private float _reverseTimer = 0.0f;
    private float _speechTimer = 0.0f;
    private readonly List<Vector3> _route = new();
    private int _routeIndex;
    private Vector3 _lastObjective = new(float.PositiveInfinity, 0.0f, float.PositiveInfinity);
    private float _routeRefreshTimer;
    private Label3D _rivalLabel;

    public override void _Ready()
    {
        _kart = GetParent<Kart>();
        _speechTimer = (float)GD.RandRange(0.0, 10.0); // Offset speech timers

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
        CallDeferred(nameof(AttachRivalLabel));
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

        Vector3 targetPos = Vector3.Zero;
        bool hasPassenger = _kart.ActivePassenger.HasValue;
        bool isRammingPlayer = false;

        if (hasPassenger)
        {
            targetPos = TaxiMode.Instance.GetPlayerDestination(_kart.OwnerPeerId);
        }
        else
        {
            var playerKart = GameManager.Instance?.GetKart(1);
            if (playerKart != null && GodotObject.IsInstanceValid(playerKart) && playerKart.ActivePassenger.HasValue)
            {
                float distToPlayer = _kart.GlobalPosition.DistanceTo(playerKart.GlobalPosition);
                if (distToPlayer < 24.0f)
                {
                    targetPos = playerKart.GlobalPosition;
                    isRammingPlayer = true;
                    if (GD.Randf() < (float)delta * 0.4f)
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

        if (targetPos == Vector3.Zero)
        {
            _kart.SetAIInput(0.0f, 0.0f);
            return;
        }

        float dt = (float)delta;
        _routeRefreshTimer -= dt;
        Vector3 currentPos = _kart.GlobalPosition;
        float distToTarget = currentPos.DistanceTo(targetPos);

        // Weapon firing check against target or player
        var aiWeapon = GameManager.Instance?.GetPlayerWeapon(_kart.OwnerPeerId);
        if (aiWeapon != null && !aiWeapon.IsDepleted)
        {
            var targetKart = GameManager.Instance?.GetKart(1);
            if (targetKart != null && GodotObject.IsInstanceValid(targetKart))
            {
                Vector3 toTargetKart = targetKart.GlobalPosition - _kart.GlobalPosition;
                float angleToTarget = Mathf.Abs(WrapAngle(Mathf.Atan2(toTargetKart.X, toTargetKart.Z) - _kart.Rotation.Y));
                if (toTargetKart.Length() < 35.0f && angleToTarget < 0.40f && GD.Randf() < dt * 0.65f)
                {
                    _kart.FireWeapon();
                }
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

        // 1. Calculate steering angle
        Vector3 toTarget = steeringTarget - currentPos;
        float targetAngle = Mathf.Atan2(toTarget.X, toTarget.Z);
        float angleDiff = WrapAngle(targetAngle - _kart.Rotation.Y);
        float steer = Mathf.Clamp(-angleDiff * 2.2f, -1.0f, 1.0f);

        // 2. Calculate throttle and braking
        float forward = 1.0f;
        if (Mathf.Abs(angleDiff) > 1.05f)
            forward = 0.15f;
        else if (Mathf.Abs(angleDiff) > 0.55f)
            forward = 0.45f;

        // Slow down to stop when close to target (unless actively ramming)
        if (!isRammingPlayer && distToTarget < (hasPassenger ? 10.0f : 8.0f))
        {
            Vector3 stoppingVelocity = _kart.LinearVelocity;
            stoppingVelocity.Y = 0.0f;
            float stoppingSpeed = stoppingVelocity.Length();
            forward = distToTarget < 4.0f ? (stoppingSpeed > 0.8f ? -0.35f : 0.0f) : 0.25f;
        }

        // 3. Stuck recovery system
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
                    _reverseTimer = 1.2f; // reverse for 1.2s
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

        // Random speech bubbles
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
