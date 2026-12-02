using System.Numerics;

namespace ApexGP.Core;

public sealed class SuspensionConfig
{
    public double RestLength = 0.25;        // m
    public double MaxTravel = 0.12;         // m
    public double SpringStiffness = 45000;  // N/m
    public double DamperRate = 3800;        // Ns/m
    public double AntiRollStiffness = 12000;// N/m per m of cross-axle difference
    public double BumpStiffness = 160000;   // N/m beyond MaxTravel
}

public sealed class WheelConfig
{
    public Vector3 MountLocal;              // hub mount in body frame (origin = CoM)
    public double Radius = 0.30;            // m
    public double Inertia = 1.20;           // kg m^2
    public double MaxBrakeTorque = 1000;    // Nm
    public bool IsFront;
    public bool IsDriven;
    public double MuBias = 1.0;             // per-axle grip balance (front > 1 rotates the car)
}

public sealed class DrivetrainConfig
{
    public double[] GearRatios = { 3.6, 2.3, 1.65, 1.25, 1.0 };
    public double FinalDrive = 4.9;
    public double Efficiency = 0.92;
    public double EngineInertia = 0.16;     // kg m^2
    public double IdleRpm = 800;
    public double RedlineRpm = 7800;
    public double ShiftUpRpm = 6900;
    public double ShiftDownRpm = 2000;
    public double ShiftTime = 0.20;         // s of torque cut
    public double ClutchCapacity = 360;     // Nm, engine-side (>= engine peak torque so the clutch stays locked at full throttle)
    public double LaunchFloorRpm = 3000;    // engine floor while slipping under load
    public (double Rpm, double Torque)[] TorqueCurve =
    {
        (800, 115), (1500, 200), (2500, 260), (4000, 295), (5200, 285), (6500, 252), (7800, 186)
    };
    public double FrictionBase = 35;        // Nm
    public double FrictionSlope = 0.015;    // Nm per rad/s
}

/// <summary>Visual proportions + livery of a car body (pure data, consumed by the renderer).</summary>
public sealed class CarBodyStyle
{
    public double BodyLength = 4.2, BodyWidth = 1.72, BodyHeight = 0.42;   // main body box
    public double NoseLength = 1.0, NoseDrop = 0.22;                       // front box
    public double CabinLength = 1.9, CabinHeight = 0.40, CabinShift = 0.30; // glasshouse
    public double SpoilerSpan = 1.6, SpoilerChord = 0.42, SpoilerHeight = 0.26; // rear wing
    public string StripeHex = "E8E4DA";   // secondary livery colour
    public int StripeStyle = 1;           // 0 none, 1 centre stripes, 2 side bands
    public int CarNumber = 0;             // 0 = no roundel
}

public sealed class VehicleConfig
{
    public string Name = "Prototype GT-b";
    public double MassKg = 1180;
    public double CdA = 0.68;               // m^2 drag-area product
    public double InertiaPitch = 2193;      // about X (right axis)
    public double InertiaYaw = 2335;        // about Y (up axis)
    public double InertiaRoll = 502;        // about Z (back axis)
    public double TireMuBase = 1.42;
    public double MaxSteerAngleDeg = 26;
    public bool AbsEnabled = true;
    public bool TractionControlEnabled = true;
    public bool StabilityAssistEnabled = true;
    public CarBodyStyle Body = new();
    public SuspensionConfig Suspension = new();
    public DrivetrainConfig Drivetrain = new();
    public WheelConfig[] Wheels = Array.Empty<WheelConfig>();

    public static VehicleConfig PrototypeGtB() => new()
    {
        Wheels = new[]
        {
            new WheelConfig { MountLocal = new Vector3(-0.75f, -0.10f, -1.25f), IsFront = true,  MaxBrakeTorque = 1400, MuBias = 1.0 },
            new WheelConfig { MountLocal = new Vector3( 0.75f, -0.10f, -1.25f), IsFront = true,  MaxBrakeTorque = 1400, MuBias = 1.0 },
            new WheelConfig { MountLocal = new Vector3(-0.75f, -0.10f,  1.25f), IsDriven = true, MaxBrakeTorque = 950,  MuBias = 1.0 },
            new WheelConfig { MountLocal = new Vector3( 0.75f, -0.10f,  1.25f), IsDriven = true, MaxBrakeTorque = 950,  MuBias = 1.0 },
        }
    };
}
