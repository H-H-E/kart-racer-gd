using Godot;
using System;
using System.Collections.Generic;

/// <summary>Procedural wheel and chassis motion for the Crown Victoria visual.</summary>
public partial class CrownVictoriaVisual
{
    private static readonly string[] MotionWheelIds = { "Wheel_FL", "Wheel_FR", "Wheel_RL", "Wheel_RR" };
    private Transform3D _motionModelRest;
    private readonly Dictionary<string, Transform3D> _motionWheelRest = new();
    private readonly Dictionary<string, Transform3D> _motionWheelModelRest = new();
    private float _wheelRoll;
    private float _steer;
    private float _motionLongitudinal;
    private float _motionLateral;
    private Vector3 _motionLastVelocity;
    private bool _motionHasVelocity;

    private void InitMotion()
    {
        _motionWheelRest.Clear();
        _motionWheelModelRest.Clear();
        if (_model == null) return;

        _motionModelRest = _model.Transform;
        foreach (string id in MotionWheelIds)
            if (_parts.TryGetValue(id, out Node3D wheel))
            {
                _motionWheelRest[id] = wheel.Transform;
                _motionWheelModelRest[id] = _model.GlobalTransform.AffineInverse() * wheel.GlobalTransform;
            }

        _steer = _wheelRoll = 0.0f;
        _motionLongitudinal = 0.0f;
        _motionLateral = 0.0f;
        _motionHasVelocity = false;
    }

    private void StepMotion(float dt)
    {
        if (_model == null || _kart == null || dt <= 0.0f) return;

        Vector3 velocity = _kart.LinearVelocity;
        Vector3 forward = _kart.GlobalTransform.Basis.Z.Normalized();
        Vector3 right = _kart.GlobalTransform.Basis.X.Normalized();
        float speed = velocity.Dot(forward);
        float longitudinalAccel = 0.0f;
        float lateralAccel = 0.0f;
        if (_motionHasVelocity)
        {
            Vector3 acceleration = (velocity - _motionLastVelocity) / dt;
            longitudinalAccel = acceleration.Dot(forward);
            lateralAccel = acceleration.Dot(right);
        }
        _motionLastVelocity = velocity;
        _motionHasVelocity = true;

        // Filter the physical acceleration so bumps and collision impulses do not snap the shell.
        float filter = 1.0f - Mathf.Exp(-7.5f * dt);
        _motionLongitudinal = Mathf.Lerp(_motionLongitudinal, Mathf.Clamp(longitudinalAccel, -30.0f, 30.0f), filter);
        _motionLateral = Mathf.Lerp(_motionLateral, Mathf.Clamp(lateralAccel, -24.0f, 24.0f), filter);

        const float wheelRadius = 0.321f * 0.52f;
        _wheelRoll = Mathf.Wrap(_wheelRoll - speed / wheelRadius * dt, -Mathf.Pi, Mathf.Pi);

        // Small, damped pitch and roll cues for launch, braking and cornering. Apply from the
        // original model transform on every frame to prevent transform accumulation.
        float pitch = Mathf.DegToRad(Mathf.Clamp(-_motionLongitudinal * 0.19f, -1.8f, 1.8f));
        float roll = Mathf.DegToRad(Mathf.Clamp(_motionLateral * 0.14f, -1.5f, 1.5f));
        Vector3 localOffset = new(0.0f, Mathf.Clamp(Mathf.Abs(_motionLongitudinal) * 0.0008f, 0.0f, 0.018f), 0.0f);
        _model.Transform = new Transform3D(
            _motionModelRest.Basis * new Basis(Vector3.Right, pitch) * new Basis(Vector3.Back, roll),
            _motionModelRest.Origin + localOffset);

        float input = _kart.VisualSteeringInput;
        float target = float.IsNaN(input)
            ? Mathf.Clamp(_kart.AngularVelocity.Y * (speed < -.5f ? -.16f : .16f), -.48f, .48f)
            : -Mathf.Clamp(input, -1f, 1f) * .48f;
        _steer = Mathf.Lerp(_steer, target, 1f - Mathf.Exp(-15f * dt));

        // Build wheel poses in the unpitched model frame so the tires stay on the ground.
        Transform3D restingModelGlobal = _model.GetParentNode3D().GlobalTransform * _motionModelRest;
        Basis rolling = new(Vector3.Right, _wheelRoll);
        Basis turning = new(Vector3.Up, _steer);
        foreach (var (id, modelRest) in _motionWheelModelRest)
        {
            Node3D wheel = _parts[id];
            Basis steering = id.StartsWith("Wheel_F", StringComparison.Ordinal) ? turning : Basis.Identity;
            Basis wheelBasis = restingModelGlobal.Basis * modelRest.Basis * steering * rolling;
            wheel.GlobalTransform = new Transform3D(wheelBasis, restingModelGlobal * modelRest.Origin);
        }

    }

    private void ResetMotion()
    {
        _steer = _wheelRoll = 0.0f;
        _motionLongitudinal = 0.0f;
        _motionLateral = 0.0f;
        _motionHasVelocity = false;
        if (_model != null)
            _model.Transform = _motionModelRest;
        foreach (var (id, transform) in _motionWheelRest)
            if (_parts.TryGetValue(id, out Node3D wheel))
                wheel.Transform = transform;
    }
}
