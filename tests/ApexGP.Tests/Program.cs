using System.Numerics;
using ApexGP.Core;

namespace ApexGP.Tests;

public static class Program
{
    private static int _passed, _failed;
    private static readonly List<string> _failures = new();

    public static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "debug")
        {
            DebugScenario(args.Length > 1 ? args[1] : "settle");
            return 0;
        }

        Run("tire.peakLateral", TireModelTests.PeakLateralSlipInPlausibleRange);
        Run("tire.peakLongitudinal", TireModelTests.PeakLongitudinalSlipInPlausibleRange);
        Run("tire.oddSymmetry", TireModelTests.OddSymmetry);
        Run("tire.loadSensitivity", TireModelTests.LoadSensitivityReducesPerNewton);
        Run("tire.brakingSign", TireModelTests.BrakingSlipGivesNegativeForce);

        Run("vehicle.idlesAtStandstill", VehicleDynamicsTests.IdlesAtStandstill);
        Run("vehicle.acceleratesTo100", VehicleDynamicsTests.AcceleratesTo100Kmh);
        Run("vehicle.brakesFrom100", VehicleDynamicsTests.BrakesFrom100Kmh);
        Run("track.buildClosesLoop", TrackTests.Build_ClosesLoopAndMeasuresLength);
        Run("track.dolphinRing", TrackTests.Build_DolphinRingIsValid);
        Run("track.kanyuPass", TrackTests.Build_KanyuPassIsValid);
        Run("track.bayRing", TrackTests.Build_BayRingIsValid);
        Run("track.harbourMeadow", TrackTests.Build_HarbourAndMeadowValid);
        Run("track.gripModel", TrackTests.GripModel_OffTrackIsSlippery);
        Run("track.botCompletesLaps", TrackTests.Bot_CompletesThreeLapsOnTrack);
        Run("track.obstaclesClear", TrackTests.Obstacles_ClearOfTrackAndRendered);
        Run("race.threeCarCompletes", RaceTests.ThreeCarRace_CompletesWithSaneOrdering);
        Run("race.carCarCollision", RaceTests.CarCarCollision_SeparatesWithoutDivergence);
        Run("race.wallClamp", RaceTests.WallClamp_PreventsInfieldCuts);
        Run("race.obstacleCollision", RaceTests.ObstacleCollision_PushesCarOut);
        Run("race.replayRecorder", RaceTests.ReplayRecorder_CapturesAndRoundTrips);
        Run("career.buyTuneConfig", CareerTests.BuyTuneAndInspectConfig);
        Run("career.buyRejectsWhenBroke", CareerTests.BuyRejectsWhenBroke);
        Run("career.eventEntryAndRace", CareerTests.EventEntryRequiresLicenseAndFunds);
        Run("career.licenceRun", CareerTests.LicenseRun_PassesWithBot);
        Run("career.profileRoundTrip", CareerTests.ProfileRoundTrip);
        Run("career.balanceCup1", CareerTests.Balance_StockCarCanWinCup1);
        Run("career.ladder", CareerTests.Ladder_ProgressionIsCompletable);
        Run("career.paintHex", CareerTests.PaintHexIsValid);
        Run("career.emptyGarageGuards", CareerTests.GuardRailsForEmptyGarage);
        Run("career.kanyuChallenge", CareerTests.Balance_TunedCorvidCanWinKanyuChallenge);
        Run("vehicle.brakesFromLowSpeed", VehicleDynamicsTests.BrakesFromLowSpeed);
        Run("vehicle.steadyStateTopSpeed", VehicleDynamicsTests.SteadyStateTopSpeed);
        Run("vehicle.cornering", VehicleDynamicsTests.CorneringSteersAndStaysSane);
        Run("vehicle.mixed120sStable", VehicleDynamicsTests.MixedRun120sStable);
        Run("vehicle.weightTransfer", VehicleDynamicsTests.WeightTransferUnderAcceleration);

        Console.WriteLine($"\n=== {_passed} passed, {_failed} failed ===");
        foreach (var f in _failures) Console.WriteLine("FAIL: " + f);
        return _failed == 0 ? 0 : 1;
    }

    private static void Run(string name, Action test)
    {
        try
        {
            test();
            _passed++;
            Console.WriteLine($"PASS  {name}");
        }
        catch (Exception ex)
        {
            _failed++;
            _failures.Add($"{name}: {ex.Message}");
            Console.WriteLine($"FAIL  {name}: {ex.Message}");
        }
    }

    // Diagnostic: step a scenario and dump state every 0.5 s.
    // Modes: settle (default) | wot | corner
    private static void DebugScenario(string mode = "settle")
    {
        if (mode == "tracks")
        {
            foreach (var (tname, build) in new (string, System.Func<TrackSurface>)[]
            {
                ("sunriseLoop", TrackCatalog.SunriseLoop), ("dolphinRing", TrackCatalog.DolphinRing), ("kanyuPass", TrackCatalog.KanyuPass)
            })
            {
                var tr = build();
                int n = tr.Samples.Length;
                double minV = double.MaxValue, maxK = 0;
                int minI = 0;
                var corners = new List<(double radius, double x, double z)>();
                for (int i = 0; i < n; i++)
                {
                    var a = tr.Samples[i];
                    var b = tr.Samples[(i + 1) % n];
                    var c = tr.Samples[(i + 2) % n];
                    double l1 = Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Z - a.Z) * (b.Z - a.Z));
                    double l2 = Math.Sqrt((c.X - b.X) * (c.X - b.X) + (c.Z - b.Z) * (c.Z - b.Z));
                    double cross = ((b.X - a.X) * (c.Z - b.Z) - (b.Z - a.Z) * (c.X - b.X)) / (l1 * l2 + 1e-9);
                    double k = 2 * Math.Asin(System.Math.Clamp(cross, -1, 1)) / (l1 + l2);
                    if (k > maxK) { maxK = k; minI = i; }
                    double vv = Math.Sqrt(8.0 / Math.Max(k, 1e-4)) * 3.6;
                    if (vv < minV) minV = vv;
                    corners.Add((1.0 / Math.Max(k, 1e-4), a.X, a.Z));
                }
                Console.WriteLine($"  {tname}: length={tr.TotalLength:F0}m minCornerKmh={minV:F0} tightestRadius={1.0 / Math.Max(maxK, 1e-4):F0}m tightest5=" +
                    string.Join(", ", corners.OrderBy(c => c.radius).Take(5).Select(c => $"({c.x:F0},{c.z:F0}) r={c.radius:F0}m")));
                Console.Write("    wrap-area profile (sample i, offset, target km/h):");
                for (int j = -4; j < 6; j++)
                {
                    int idx = ((minI + j) % n + n) % n;
                    Console.Write($" [{idx}] {tr.RacingOffset[idx]:F1}m {tr.SpeedTargets[idx] * 3.6:F0}; ");
                }
                Console.WriteLine();
                Console.Write("    start/end samples (offset, target km/h):");
                for (int idx = n - 8; idx < n; idx++) Console.Write($" [{idx}] {tr.RacingOffset[idx]:F1}m {tr.SpeedTargets[idx] * 3.6:F0};");
                for (int idx = 0; idx < 8; idx++) Console.Write($" [{idx}] {tr.RacingOffset[idx]:F1}m {tr.SpeedTargets[idx] * 3.6:F0};");
                Console.WriteLine();
                int minTi = 0; double minTv = double.MaxValue;
                for (int i = 0; i < n; i++)
                    if (tr.SpeedTargets[i] < minTv) { minTv = tr.SpeedTargets[i]; minTi = i; }
                Console.WriteLine($"    slowest target: {tr.SpeedTargets[minTi] * 3.6:F0} km/h at sample {minTi} ({tr.Samples[minTi].X:F0},{tr.Samples[minTi].Z:F0}) curvature={System.Math.Abs(tr.Samples[minTi].Curvature):F2}");
                if (tname == "sunriseLoop")
                    for (int i = 348; i < 364; i++)
                    {
                        double ds = tr.Samples[i].S - tr.Samples[i - 1].S;
                        if (ds <= 0) ds += tr.TotalLength;
                        Console.WriteLine($"      s[{i}] ({tr.Samples[i].X:F2},{tr.Samples[i].Z:F2}) S={tr.Samples[i].S:F1} ds={ds:F2} dir=({tr.Samples[i].DirX:F2},{tr.Samples[i].DirZ:F2})");
                    }
                if (tname == "kanyuPass")
                    for (int i = 330; i <= 341; i++)
                        Console.WriteLine($"      k[{i}] ({tr.Samples[i].X:F2},{tr.Samples[i].Z:F2}) S={tr.Samples[i].S:F1} dir=({tr.Samples[i].DirX:F2},{tr.Samples[i].DirZ:F2})");
            }
            return;
        }
        var v = TestCars.PrototypeGtB();
        double dt = 1.0 / 240.0;
        if (mode == "wot") { TestCars.Settle(v); v.Throttle = 1.0; }
        if (mode == "steer")
        {
            // Steer sweep: steady-state lateral g vs speed and steer fraction.
            foreach (double kmh in new[] { 40.0, 60.0, 80.0, 100.0 })
            {
                foreach (double steer in new[] { 0.3, 0.6, 1.0 })
                {
                    TestCars.Settle(v);
                    while (v.SpeedKmh < kmh) { v.Throttle = 1.0; v.Step(dt); }
                    v.Throttle = 0.0;
                    v.SteerInput = steer;
                    // 1 s to establish, then average lateral g over 1.5 s
                    TestCars.Simulate(v, 1.0);
                    double gsum = 0; int n = 0; double yawSum = 0;
                    for (int i = 0; i < 360; i++)
                    {
                        v.Step(dt);
                        double mps = v.SpeedKmh / 3.6;
                        gsum += Math.Abs(mps * v.AngularVelocity.Y) / 9.81;
                        yawSum += v.AngularVelocity.Y;
                        n++;
                    }
                    double vNow = v.SpeedKmh / 3.6;
                    Console.WriteLine($"  kmh={v.SpeedKmh,5:F1} steer={steer:F1} lat_g={gsum / n:F2} yaw={yawSum / n:F3} radius={(yawSum / n != 0 ? Math.Abs(vNow / (yawSum / n)) : 0):F1}m");
                }
            }
            return;
        }
        if (mode == "corner")
        {
            TestCars.Settle(v);
            v.Throttle = 1.0;
            while (v.SpeedKmh < 58.0) v.Step(dt);
            TestCars.Simulate(v, 0.2);
            // match the cornering test: sane steer, near-full throttle
            v.Throttle = 1.0;
            v.SteerInput = 0.18;
        }
        Console.WriteLine("   t  kmh  gear clutch      rpm   axleW   spin[FL FR RL RR]      kR    FxR     TdR    yawW   X      Z");
        ClutchState pc = v.Drivetrain.Clutch; int pg = v.Gear;
        for (int i = 0; i <= 1200; i++)
        {
            if (i > 0) v.Step(dt);
            if (v.Drivetrain.Clutch != pc || v.Gear != pg)
            {
                var w = v.Wheels;
                Console.WriteLine($"  ^{i * dt,5:F3} {v.SpeedKmh,5:F1} gear={pg}->{v.Gear} clutch={pc}->{v.Drivetrain.Clutch} rpm={v.EngineRpm,6:F0} axle={v.Drivetrain.AxleOmega,6:F2} spinR={w[2].SpinRate,6:F2} k={w[2].SlipRatio,6:F2} Fx={w[2].TireFx,6:F0} Td={w[2].DriveTorque,6:F0}");
                pc = v.Drivetrain.Clutch; pg = v.Gear;
            }
            if (i % 120 == 0)
            {
                var w = v.Wheels;
                Console.WriteLine(
                    $"{i * dt,5:F1} {v.SpeedKmh,5:F1} {v.Gear,4} {v.Drivetrain.Clutch} {v.EngineRpm,8:F0} {v.Drivetrain.AxleOmega,7:F2} " +
                    $"[{w[0].SpinRate,6:F1} {w[1].SpinRate,6:F1} {w[2].SpinRate,6:F1} {w[3].SpinRate,6:F1}] " +
                    $"{w[2].SlipRatio,5:F2} {w[2].TireFx,6:F0} {w[2].DriveTorque,6:F0} {v.AngularVelocity.Y,6:F2} {v.Position.X,6:F2} {v.Position.Z,7:F2}");
            }
        }
    }
}
