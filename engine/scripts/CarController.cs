using System.Collections.Generic;
using Godot;
using ApexGP.Core;

namespace ApexGP.Game;

/// <summary>
/// Thin Godot wrapper around the ApexGP.Core Vehicle. Reads player input,
/// steps the sim on a fixed 1/120 s grid, and pushes state into visual nodes.
/// Contains zero game logic — the truth lives in Core.
/// </summary>
public partial class CarController : Node3D
{
    private Vehicle _vehicle = null!;
    private Vehicle? _injected;
    private readonly Node3D[] _wheels = new Node3D[4];
    private readonly float[] _wheelRollAngle = new float[4];
    private MeshInstance3D? _bodyMesh;
    private CarVisual? _visual;
    public CarVisual? Visual => _visual;

    /// <summary>When true, an external RaceController steps this vehicle.</summary>
    public bool ExternalControl { get; set; }

    public CarController WithVehicle(Vehicle v)
    {
        _injected = v;
        return this;
    }

    public CarController WithPaint(Color c)
    {
        _paint = c;
        if (_visual != null)
            _visual.ShellMaterial.AlbedoTexture = CarArt.LiveryTexture(_vehicle.Config, c);
        return this;
    }

    private Node3D _brakeLights = null!;
    private readonly List<StandardMaterial3D> _brakeLightMats = new();
    private double _brakeGlow;
    private Color _paint = new(0.78f, 0.16f, 0.12f);

    /// <summary>Replay ghost: visuals only, transform driven by the replay sampler.</summary>
    public bool GhostMode { get; set; }
    private VehicleConfig _ghostConfig = null!;

    public void SetGhostTransform(Vector3 pos, Quaternion rot)
    {
        Position = pos;
        Basis = new Basis(rot);
    }

    public Vehicle Sim => _vehicle;

    public void SetSurface(ITrackSurface surface) => _vehicle.Surface = surface;

    /// <summary>Public entry so the shell can feed inputs before the race steps.</summary>
    public void PollInput(double delta) => ReadInput(delta);

    /// <summary>0..1. Set directly for tests; otherwise read from input.</summary>
    public double ThrottleInput { get; set; }
    /// <summary>Current speed in km/h (from the sim), for HUD/camera use.</summary>
    public double Kmh => Sim?.SpeedKmh ?? 0.0;
    public double BrakeInput { get; set; }
    /// <summary>-1..1, positive = left.</summary>
    public double SteerInput { get; set; }

    public bool UseKeyboard { get; set; } = true;

    private double _smokeT;
    private int _smokePhase;
    private bool _smokeMode;
    private AudioStreamPlayer? _engineSound;

    /// <summary>Procedural engine audio: a synthesized firing-order loop, pitch-tracked to RPM.</summary>
    private void BuildEngineAudio()
    {
        // Softer 4-cylinder firing loop: fundamental + 2nd/3rd harmonics with a
        // rounded pulse envelope and a low thrum — less sawtooth, less rasp.
        // All components complete whole cycles per loop (no clicks).
        const int SampleRate = 11025;
        const int Samples = 480;
        var data = new byte[Samples * 2];
        for (int i = 0; i < Samples; i++)
        {
            double f = (double)i / Samples;                 // 0..1 per loop
            double ph = 2 * System.Math.PI * 6.0 * f;       // 6 firing events per rev
            double envelope = 0.62 + 0.38 * System.Math.Cos(2 * System.Math.PI * 3.0 * f);
            double v = 0.55 * System.Math.Sin(ph)
                     + 0.32 * System.Math.Sin(2 * ph + 0.6)
                     + 0.12 * System.Math.Sin(3 * ph)
                     + 0.18 * System.Math.Sin(ph / 2);      // 3 cycles/loop: low thrum
            v *= envelope;
            short s16 = (short)(System.Math.Clamp(v, -1, 1) * 9000);
            data[i * 2] = (byte)(s16 & 0xFF);
            data[i * 2 + 1] = (byte)((s16 >> 8) & 0xFF);
        }
        _engineSound = new AudioStreamPlayer
        {
            Stream = new AudioStreamWav
            {
                Format = AudioStreamWav.FormatEnum.Format16Bits,
                MixRate = SampleRate,
                Stereo = false,
                LoopMode = AudioStreamWav.LoopModeEnum.Forward,
                LoopBegin = 0,
                LoopEnd = Samples,
                Data = data,
            },
            VolumeDb = -13f,
        };
        AddChild(_engineSound);
        _engineSound.Play();
    }

    private void UpdateEngineAudio()
    {
        if (_engineSound == null) return;
        bool playerCar = UseKeyboard; // only the player car sings
        _engineSound.StreamPaused = !playerCar;
        if (!playerCar) return;
        double rpm = Sim.EngineRpm;
        double t = System.Math.Clamp(rpm / Sim.Config.Drivetrain.RedlineRpm, 0, 1.2);
        _engineSound.PitchScale = (float)(0.5 + t * 1.9);
        _engineSound.VolumeDb = (float)(-13 + ThrottleInput * 9 + t * 5);
    }

    // ---------- impact feedback (crash audio + debris burst) ----------

    private int _lastGear = 1;
    private CpuParticles3D? _flameA;
    private CpuParticles3D? _flameB;
    private AudioStreamPlayer? _popSound;

    /// <summary>Procedural exhaust pop: a 60 ms filtered noise crackle, one-shot.</summary>
    private void BuildPopAudio()
    {
        const int SampleRate = 11025;
        const int Samples = SampleRate / 16; // ~62 ms
        var data = new byte[Samples * 2];
        var rng = new System.Random(11);
        double state = 0;
        for (int i = 0; i < Samples; i++)
        {
            double t = (double)i / SampleRate;
            double env = System.Math.Exp(-t * 70.0);
            double n = rng.NextDouble() * 2 - 1;
            state = 0.55 * state + 0.45 * n; // crunchy low-pass noise
            short s16 = (short)(System.Math.Clamp(state, -1, 1) * 8500 * env);
            data[i * 2] = (byte)(s16 & 0xFF);
            data[i * 2 + 1] = (byte)((s16 >> 8) & 0xFF);
        }
        _popSound = new AudioStreamPlayer
        {
            Stream = new AudioStreamWav
            {
                Format = AudioStreamWav.FormatEnum.Format16Bits,
                MixRate = SampleRate,
                Stereo = false,
                Data = data,
            },
            VolumeDb = -14f,
        };
        AddChild(_popSound);
    }

    /// <summary>Flame bursts at the exhaust tips on upshifts (GT1-style overrun pops).</summary>
    private void UpdateExhaustFlames()
    {
        int gear = Sim.Gear;
        bool upshift = gear > _lastGear && gear >= 2;
        _lastGear = gear;
        if (!upshift) return;

        bool playerCar = UseKeyboard;
        if (_popSound != null && playerCar) _popSound.Play();

        foreach (var flame in new[] { _flameA, _flameB })
        {
            if (flame == null) continue;
            flame.Restart();
            flame.Emitting = true;
        }
    }

    private void BuildExhaustFlames()
    {
        double L = Sim.Config.Body.BodyLength / 2.0;
        foreach (float sx in new[] { -0.3f, 0.3f })
        {
            var flame = new CpuParticles3D
            {
                OneShot = true,
                Emitting = false,
                Explosiveness = 1f,
                Amount = 10,
                Lifetime = 0.14f,
                Spread = 8f,
                InitialVelocityMin = 1.0f,
                InitialVelocityMax = 3.0f,
                Direction = new Vector3(0, 0, 1), // rearward (+z in car space)
                Gravity = Vector3.Zero,
                ScaleAmountMin = 1.2f,
                ScaleAmountMax = 2.0f,
                Mesh = new SphereMesh { Radius = 0.055f, Height = 0.11f, RadialSegments = 6, Rings = 4 },
                Position = new Vector3(sx, 0.16f, (float)(L - 0.02)),
            };
            flame.MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(1.0f, 0.62f, 0.15f),
                EmissionEnabled = true,
                Emission = new Color(1.0f, 0.55f, 0.1f),
                EmissionEnergyMultiplier = 2.4f,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            };
            AddChild(flame);
            if (_flameA == null) _flameA = flame; else _flameB = flame;
        }
    }

    private AudioStreamPlayer? _crashSound;
    private CpuParticles3D? _impactBurstA;
    private CpuParticles3D? _impactBurstB;
    private int _burstIndex;
    private double _lastCrashSoundAt = -10;

    /// <summary>Procedural crash: a low thump + a short noise crunch, one-shot.</summary>
    private void BuildCrashAudio()
    {
        const int SampleRate = 11025;
        const int Samples = SampleRate / 4; // 0.25 s
        var data = new byte[Samples * 2];
        var rng = new System.Random(7);
        double noiseState = 0;
        for (int i = 0; i < Samples; i++)
        {
            double t = (double)i / SampleRate; // seconds
            double decay = System.Math.Exp(-t * 26.0);            // fast punch decay
            double thump = 0.9 * System.Math.Sin(2 * System.Math.PI * 62.0 * t) * decay;
            double noise = rng.NextDouble() * 2 - 1;              // -1..1
            noiseState = 0.72 * noiseState + 0.28 * noise;        // 1-pole low-pass
            double crunch = 1.6 * noiseState * System.Math.Exp(-t * 42.0);
            double body = 0.35 * System.Math.Sin(2 * System.Math.PI * 150.0 * t) * System.Math.Exp(-t * 60.0);
            short s16 = (short)(System.Math.Clamp(thump + crunch + body, -1, 1) * 11000);
            data[i * 2] = (byte)(s16 & 0xFF);
            data[i * 2 + 1] = (byte)((s16 >> 8) & 0xFF);
        }
        _crashSound = new AudioStreamPlayer
        {
            Stream = new AudioStreamWav
            {
                Format = AudioStreamWav.FormatEnum.Format16Bits,
                MixRate = SampleRate,
                Stereo = false,
                Data = data,
            },
            VolumeDb = -16f,
        };
        AddChild(_crashSound);
    }

    public void PlayCrash(double strength)
    {
        if (_crashSound == null) return;
        double now = TimeSourceMillis();
        if (now - _lastCrashSoundAt < 220) return; // no staccato spam while scraping
        _lastCrashSoundAt = now;
        double s = System.Math.Clamp(strength, 2.0, 20.0);
        _crashSound.PitchScale = (float)(0.85 - System.Math.Min(s, 14.0) * 0.012);
        _crashSound.VolumeDb = (float)(-26 + System.Math.Min(s, 16.0) * 1.7);
        _crashSound.Play();
    }

    private double TimeSourceMillis() => Godot.Time.GetTicksMsec() / 1000.0;

    /// <summary>Pooled one-shot debris burst under the car (rocks/dust on impact).</summary>
    public void SpawnImpactBurst()
    {
        var target = _burstIndex++ % 2 == 0 ? _impactBurstA : _impactBurstB;
        if (target == null)
        {
            target = new CpuParticles3D
            {
                OneShot = true,
                Emitting = false,
                Explosiveness = 1f,
                Amount = 16,
                Lifetime = 0.55f,
                Spread = 55f,
                InitialVelocityMin = 2.5f,
                InitialVelocityMax = 6.5f,
                Direction = new Vector3(0, 1, 0),
                Gravity = new Vector3(0, -9f, 0),
                ScaleAmountMin = 1.4f,
                ScaleAmountMax = 2.6f,
                Mesh = new BoxMesh { Size = new Vector3(0.09f, 0.07f, 0.09f) },
            };
            target.MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.52f, 0.46f, 0.36f),
                Roughness = 1f,
            };
            AddChild(target);
            if (_impactBurstA == null) _impactBurstA = target; else _impactBurstB = target;
        }
        target.GlobalPosition = GlobalPosition + new Vector3(0, 0.25f, 0);
        target.Restart();
        target.Emitting = true;
    }


    public override void _Ready()
    {
        _vehicle = _injected ?? new Vehicle(VehicleConfig.PrototypeGtB());
        _vehicle.Position = new System.Numerics.Vector3(0f, 1.0f, 0f);
        if (GhostMode)
        {
            // replay ghost / showroom car: visuals only. Settle the inert vehicle on
            // the flat ground so wheel geometry and ride height match a live car.
            BuildVisual();
            for (int i = 0; i < 240; i++) _vehicle.Step(1.0 / 120.0);
            for (int i = 0; i < 4; i++) PlaceWheel(i);
            // place so the settled CoG sits discTop + restHeight
            Position = new Vector3(Position.X, 0.08f + (float)_vehicle.Position.Y, Position.Z);
            return;
        }
        BuildVisual();
        BuildEngineAudio();
        BuildCrashAudio();
        BuildPopAudio();
        BuildExhaustFlames();
        WithPaint(_paint);
        _smokeMode = UseKeyboard && OS.GetEnvironment("APEXGP_SMOKE") == "1";
        if (_smokeMode)
        {
            UseKeyboard = false;
            GD.Print("APEXGP_SMOKE begin");
        }
    }

    private void BuildVisual()
    {
        _visual = CarArt.BuildCar(_vehicle.Config, _paint);
        for (int i = 0; i < 4; i++)
        {
            _wheels[i] = _visual.Wheels[i];
            PlaceWheel(i);
        }
        _brakeLightMats.Clear();
        _brakeLightMats.AddRange(_visual.TailLights);
        AddChild(_visual.Root);
    }

    private void PlaceWheel(int i)
    {
        var wc = _vehicle.Config.Wheels[i];
        var w = _vehicle.Wheels[i];
        _wheels[i].Position = new Vector3(
            (float)wc.MountLocal.X,
            (float)(wc.MountLocal.Y - (_vehicle.Config.Suspension.RestLength - w.SuspensionCompression)),
            (float)wc.MountLocal.Z);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (GhostMode) return; // transform driven externally by the replay sampler
        if (_smokeMode)
        {
            _smokeT += delta;
            switch (_smokePhase)
            {
                case 0: // wait for the green flag
                    ThrottleInput = 0; BrakeInput = 0;
                    if (_smokeT >= 1.4) _smokePhase = 1;
                    break;
                case 1: // full throttle for 3 s of racing
                    ThrottleInput = 1.0; BrakeInput = 0;
                    if (_smokeT >= 4.6)
                    {
                        GD.Print($"APEXGP_SMOKE accel={Sim.SpeedKmh:F2}");
                        _smokePhase = 2;
                    }
                    break;
                case 2: // full brake (phase extended for the buffed car's higher entry speed)
                    ThrottleInput = 0; BrakeInput = 1;
                    if (_smokeT >= 6.8)
                    {
                        GD.Print($"APEXGP_SMOKE brake={Sim.SpeedKmh:F2}");
                        _smokePhase = 3;
                    }
                    break;
            }
        }

        ReadInput(delta);
        var sim = _vehicle;

        if (ExternalControl)
        {
            // The RaceController steps this car and feeds its inputs; we just render.
            sim.Throttle = ThrottleInput;
            sim.Brake = BrakeInput;
            sim.SteerInput = SteerInput;
            ApplySimToScene(delta);
            return;
        }

        sim.Throttle = ThrottleInput;
        sim.Brake = BrakeInput;
        sim.SteerInput = SteerInput;

        const double StepDt = 1.0 / 120.0;
        _accum += System.Math.Min(delta, 0.1);
        int guard = 0;
        while (_accum >= StepDt && guard < 8)
        {
            sim.Step(StepDt);
            _accum -= StepDt;
            guard++;
        }

        ApplySimToScene(delta);
        UpdateBrakeLights(delta);
        UpdateEngineAudio();
        UpdateExhaustFlames();
        UpdateRumble();
    }

    private void UpdateBrakeLights(double delta)
    {
        if (_brakeLightMats.Count == 0) return;
        _brakeGlow = System.Math.Clamp(_brakeGlow + (BrakeInput > 0.1 ? delta * 6 : -delta * 6), 0, 1);
        foreach (var m in _brakeLightMats)
            m.Emission = new Color((float)(_brakeGlow * 0.9), 0.02f, 0.02f);
    }

    /// <summary>Gamepad rumble tied to tire slip (v0.2 FFB stand-in).</summary>
    private void UpdateRumble()
    {
        if (!UseKeyboard) return; // keyboard-only players don't own a pad
        float slip = 0f;
        foreach (var w in Sim.Wheels)
            slip = System.Math.Max(slip, (float)System.Math.Abs(w.SlipRatio) - 0.15f);
        float strong = System.Math.Clamp(slip * 0.8f, 0f, 0.8f);
        Input.StartJoyVibration(0, strong * 0.6f, strong, 0.12f);
    }

    private double _accum;
    private double _steerCurrent;

    private void ReadInput(double delta)
    {
        if (!UseKeyboard)
            return;

        double thr = 0, brk = 0, steer = 0;
        float rTrig = Input.GetJoyAxis(0, JoyAxis.TriggerRight);
        float lTrig = Input.GetJoyAxis(0, JoyAxis.TriggerLeft);
        if (Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up) || rTrig > 0.4f)
            thr = 1;
        if (Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down) || lTrig > 0.4f)
            brk = 1;
        if (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left))
            steer += 1;
        if (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right))
            steer -= 1;
        float axisX = Input.GetJoyAxis(0, JoyAxis.LeftX);
        if (System.Math.Abs(axisX) > 0.15)
            steer -= axisX; // stick right = steer right (negative)

        ThrottleInput = thr;
        BrakeInput = brk;
        double steerTarget = System.Math.Clamp(steer, -1, 1);
        // Rate-limit keyboard steering: digital keys would otherwise demand an
        // instant 26° step, which snaps the car sideways. Full lock in ~0.3 s.
        bool keySteer = Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left) ||
                        Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right);
        double steerRate = keySteer ? 3.5 : 8.0;
        _steerCurrent += System.Math.Clamp(steerTarget - _steerCurrent, -steerRate * delta, steerRate * delta);
        SteerInput = _steerCurrent;
    }

    /// <summary>Tire smoke + skid marks: CPU-particle smoke at the rear wheels and a
    /// short ribbon trail on the asphalt whenever the rears are sliding.</summary>
    private readonly Vector3[] _lastSkid = new Vector3[2];
    private readonly bool[] _hasLastSkid = new bool[2];
    private readonly CpuParticles3D?[] _smoke = new CpuParticles3D?[2];
    private readonly List<(Vector3 a, Vector3 b)> _skidTrail = new();
    private MeshInstance3D? _skidNode;
    private ImmediateMesh? _skidMesh;
    private bool _skidDirty;
    private static readonly Vector3[] RearMounts =
    {
        new(-0.75f, 0f, 1.25f), new(0.75f, 0f, 1.25f),
    };

    private static StandardMaterial3D SkidMaterial()
    {
        return new StandardMaterial3D
        {
            AlbedoColor = new Color(0.04f, 0.04f, 0.05f, 0.4f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
    }

    private void UpdateTireFeedback(double delta)
    {
        var sim = _vehicle;
        if (sim == null || _visual == null) return;
        double speed = sim.SpeedKmh;
        bool moving = speed > 18;
        var quat = new Godot.Quaternion(sim.Orientation.X, sim.Orientation.Y, sim.Orientation.Z, sim.Orientation.W);

        for (int wi = 0; wi < 2; wi++)
        {
            int w = 2 + wi;
            var wheel = sim.Wheels[w];
            bool slipping = System.Math.Abs(wheel.SlipRatio) > 0.28 ||
                            System.Math.Abs(wheel.SlipAngleDeg) > 11;
            bool smoking = slipping && moving;

            // smoke emitter (lazily built, attached to the car visual)
            if (_smoke[wi] == null)
            {
                var smokeMat = new StandardMaterial3D
                {
                    AlbedoColor = new Color(0.82f, 0.82f, 0.84f, 0.30f),
                    Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                    BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
                    VertexColorUseAsAlbedo = true,
                };
                var quad = new QuadMesh { Size = new Vector2(0.55f, 0.55f), Material = smokeMat };
                _smoke[wi] = new CpuParticles3D
                {
                    Amount = 26,
                    Lifetime = 0.75,
                    Emitting = false,
                    LocalCoords = false,
                    Direction = new Vector3(0, 1, 0),
                    Spread = 18,
                    InitialVelocityMin = 1.2f,
                    InitialVelocityMax = 3.0f,
                    Gravity = new Vector3(0, -1.2f, 0),
                    ScaleAmountMin = 0.7f,
                    ScaleAmountMax = 2.4f,
                    Color = new Color(0.82f, 0.82f, 0.84f, 0.32f),
                    Mesh = quad,
                    Position = new Vector3(RearMounts[wi].X, -0.5f, RearMounts[wi].Z),
                };
                _visual.Root.AddChild(_smoke[wi]);
            }
            _smoke[wi]!.Emitting = smoking;

            // skid trail (world-space ribbon behind each sliding rear wheel)
            if (smoking)
            {
                var mount = new Vector3(RearMounts[wi].X, 0f, RearMounts[wi].Z);
                var world = new Vector3(sim.Position.X, sim.Position.Y, sim.Position.Z) + new Godot.Basis(quat) * mount;
                world = new Vector3(world.X, 0.03f, world.Z);
                if (_hasLastSkid[wi])
                {
                    float d = (_lastSkid[wi] - world).Length();
                    if (d > 0.3f && d < 5f)
                    {
                        _skidTrail.Add((_lastSkid[wi], world));
                        if (_skidTrail.Count > 360) _skidTrail.RemoveAt(0);
                        _skidDirty = true;
                    }
                }
                _lastSkid[wi] = world;
                _hasLastSkid[wi] = true;
            }
            else
            {
                _hasLastSkid[wi] = false;
            }
        }

        if (_skidDirty) RebuildSkidMesh();
    }

    private void RebuildSkidMesh()
    {
        _skidDirty = false;
        if (_skidMesh == null)
        {
            _skidMesh = new ImmediateMesh();
            _skidNode = new MeshInstance3D { Mesh = _skidMesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            _skidNode.MaterialOverride = SkidMaterial();
            GetParent().AddChild(_skidNode);
        }
        _skidMesh.ClearSurfaces();
        if (_skidTrail.Count == 0) return;
        _skidMesh.SurfaceBegin(Godot.Mesh.PrimitiveType.Triangles, SkidMaterial());
        var up = Vector3.Up;
        foreach (var (a, b) in _skidTrail)
        {
            var dir = b - a;
            var side = new Vector3(-dir.Z, 0, dir.X);
            if (side.LengthSquared() > 1e-6f) side = side.Normalized() * 0.14f;
            var a0 = a - side; var a1 = a + side;
            var b0 = b - side; var b1 = b + side;
            foreach (var v in new[] { a0, a1, b1, a0, b1, b0 })
            {
                _skidMesh.SurfaceSetNormal(up);
                _skidMesh.SurfaceAddVertex(v);
            }
        }
        _skidMesh.SurfaceEnd();
    }

    private void ApplySimToScene(double delta)
    {
        var sim = _vehicle;
        GlobalTransform = new Transform3D(
            new Basis(new Godot.Quaternion(sim.Orientation.X, sim.Orientation.Y, sim.Orientation.Z, sim.Orientation.W)),
            new Godot.Vector3(sim.Position.X, sim.Position.Y, sim.Position.Z));

        // wheels: steer (front) around Y, roll around local X
        for (int i = 0; i < 4; i++)
        {
            var w = sim.Wheels[i];
            PlaceWheel(i);
            // spin around the wheel axle (X) after steering yaw (Y) — Godot Euler order
            // is YXZ, so (roll, steer, 0) rolls about the steered axle. The previous
            // (0, steer, roll) tumbled the wheel around the car's longitudinal axis.
            _wheelRollAngle[i] = Mathf.Wrap(_wheelRollAngle[i] + (float)w.SpinRate * (float)delta, 0f, Mathf.Tau);
            _wheels[i].Rotation = new Vector3(-_wheelRollAngle[i], (float)w.SteerAngleRad, 0f);
        }

        UpdateTireFeedback(delta);
    }
}
