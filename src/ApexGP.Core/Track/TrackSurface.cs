using System.Numerics;

namespace ApexGP.Core;

/// <summary>Authoring data for a circuit: control points of a closed loop plus metadata.</summary>
public sealed class TrackData
{
    public string Name = "";
    public List<Vector2> Points = new();
    public double Width = 14.0;

    public TrackData(string name, double width, params (float x, float z)[] pts)
    {
        Name = name;
        Width = width;
        foreach (var (x, z) in pts) Points.Add(new Vector2(x, z));
    }
}

/// <summary>A sampled point along the track centreline.</summary>
public sealed class TrackSample
{
    public double S;        // arc length along the loop
    public double X, Z;
    public double DirX, DirZ;    // unit tangent
    public double RightX, RightZ; // unit right-hand normal
    public double Curvature;     // signed: + = turning left
}

public interface ITrackSurface
{
    /// <summary>Nearest sample index; hint = caller's last known index, -1 = full scan.</summary>
    int NearestIndex(double x, double z, int hint);

    /// <summary>Signed lateral offset from the centreline at a given sample.</summary>
    double LateralOffset(int idx, double x, double z);

    /// <summary>Grip multiplier given the resolved sample index (1.0 = full grip).</summary>
    double GripMultiplierAt(int idx, double x, double z);
}

/// <summary>
/// Built track: sampled centreline of a closed Catmull-Rom loop, racing line,
/// grip model and mesh geometry. Pure math — fully headless-testable.
/// </summary>
public sealed class TrackSurface : ITrackSurface
{
    public TrackData Data = null!;
    public TrackSample[] Samples = Array.Empty<TrackSample>();
    public double[] RacingOffset = Array.Empty<double>(); // lateral offset of the racing line per sample
    public double[] SpeedTargets = Array.Empty<double>(); // m/s target per sample (braking-aware)
    public double TotalLength;
    public double HalfWidth;

    /// <summary>Roadside obstacles with collision: trees (kind 0), light poles (1), billboards (2).</summary>
    public sealed record TrackObstacle(double X, double Z, double Radius, int Kind, double Scale, int Variant, int SampleIndex);
    public List<TrackObstacle> Obstacles = new();

    private const double SampleSpacing = 4.0;   // m between centreline samples

    public static TrackSurface Build(TrackData data)
    {
        var t = new TrackSurface { Data = data, HalfWidth = data.Width / 2.0 };
        var pts = data.Points;
        int n = pts.Count;
        if (n < 3) throw new ArgumentException("track needs at least 3 control points");

        // Dense sampling of the closed loop. Tangent MAGNITUDES are normalised
        // (unit-direction Hermite): classic Catmull-Rom tangents scale with the
        // neighbour distance, so a 200 m straight next to a 30 m corner produces a
        // huge tangent that overshoots into knots at the lap seam. With unit
        // tangents every segment behaves like a clean arc.
        var raw = new List<(double x, double z)>();
        for (int i = 0; i < n; i++)
        {
            var p0 = pts[(i - 1 + n) % n];
            var p1 = pts[i];
            var p2 = pts[(i + 1) % n];
            var p3 = pts[(i + 2) % n];
            var d1 = new Vector2(p2.X - p0.X, p2.Y - p0.Y);
            if (d1.LengthSquared() > 0) d1 = Vector2.Normalize(d1);
            var d2 = new Vector2(p3.X - p1.X, p3.Y - p1.Y);
            if (d2.LengthSquared() > 0) d2 = Vector2.Normalize(d2);
            // approx segment length to pick a subdivision count
            double segLen = (float)Vector2.Distance(p1, p2);
            int sub = System.Math.Max(2, (int)(segLen / SampleSpacing));
            for (int j = 0; j < sub; j++)
            {
                double u = (double)j / sub;
                raw.Add(Hermite(p1, p2, d1, d2, u));
            }
        }

        // arc-length resample to uniform spacing (explicitly close the raw loop first)
        raw.Add(raw[0]);
        var cum = new List<double> { 0 };
        for (int i = 1; i <= raw.Count; i++)
        {
            var a = raw[i - 1];
            var b = raw[i % raw.Count];
            cum.Add(cum[^1] + System.Math.Sqrt((b.x - a.x) * (b.x - a.x) + (b.z - a.z) * (b.z - a.z)));
        }
        t.TotalLength = cum[^1];
        int count = System.Math.Max(8, (int)(t.TotalLength / SampleSpacing));
        var samples = new List<TrackSample>();
        int rawIdx = 0;
        for (int i = 0; i < count; i++)
        {
            double sTarget = i * t.TotalLength / count;
            while (rawIdx < raw.Count - 1 && cum[rawIdx + 1] < sTarget) rawIdx++;
            double segLen = cum[rawIdx + 1] - cum[rawIdx];
            double f = segLen > 1e-6 ? System.Math.Clamp((sTarget - cum[rawIdx]) / segLen, 0, 1) : 0;
            double px = raw[rawIdx].x + (raw[rawIdx + 1].x - raw[rawIdx].x) * f;
            double pz = raw[rawIdx].z + (raw[rawIdx + 1].z - raw[rawIdx].z) * f;
            samples.Add(new TrackSample { S = sTarget, X = px, Z = pz });
        }

        // tangents / normals / curvature
        for (int i = 0; i < count; i++)
        {
            var prev = samples[(i - 1 + count) % count];
            var cur = samples[i];
            var next = samples[(i + 1) % count];
            double dx = next.X - prev.X, dz = next.Z - prev.Z;
            double len = System.Math.Sqrt(dx * dx + dz * dz);
            if (len < 1e-6) len = 1e-6;
            cur.DirX = dx / len; cur.DirZ = dz / len;
            cur.RightX = cur.DirZ; cur.RightZ = -cur.DirX; // right-hand of travel
        }
        for (int i = 0; i < count; i++)
        {
            var prev = samples[(i - 1 + count) % count];
            var cur = samples[i];
            var next = samples[(i + 1) % count];
            double ds = cur.S - prev.S; if (ds <= 0) ds += t.TotalLength;
            double cross = prev.DirX * next.DirZ - prev.DirZ * next.DirX;
            double angle = System.Math.Asin(System.Math.Clamp(cross, -1, 1));
            cur.Curvature = angle / ds;
        }

        t.Samples = samples.ToArray();

        // racing line: cut to the inside, then smooth
        var off = new double[count];
        for (int i = 0; i < count; i++)
        {
            double k = t.Samples[i].Curvature;
            off[i] = -System.Math.Sign(k) * System.Math.Min(System.Math.Abs(k) * 260.0, t.HalfWidth * 0.55);
        }
        t.RacingOffset = Smooth(off, 9);

        // speed profile from the RACING LINE's own curvature (the offset path bends
        // differently from the centreline — that's what the car actually drives),
        // then a backward pass so the car starts braking before every corner.
        var rp = new (double x, double z)[count];
        for (int i = 0; i < count; i++)
            rp[i] = (samples[i].X + samples[i].RightX * t.RacingOffset[i],
                     samples[i].Z + samples[i].RightZ * t.RacingOffset[i]);

        var vlim = new double[count];
        const double aLatLimit = 11.0, aBrake = 10.0;
        double stepM = t.TotalLength / count;
        // Speed profile from the CENTRELINE curvature: the racing line tightens the
        // apex, but its offsets (smoothed across the lap seam) can kink at the
        // closure — producing a sub-25 km/h blob exactly at the start line. The
        // centreline is geometrically identical for braking purposes and stable.
        for (int i = 0; i < count; i++)
        {
            double k = System.Math.Abs(t.Samples[i].Curvature);
            vlim[i] = System.Math.Min(System.Math.Sqrt(aLatLimit / System.Math.Max(k, 1e-4)), 75.0);
        }
        for (int pass = 0; pass < 2; pass++)
            for (int i = count - 1; i >= 0; i--)
            {
                int nxt = (i + 1) % count;
                vlim[i] = System.Math.Min(vlim[i], System.Math.Sqrt(vlim[nxt] * vlim[nxt] + 2 * aBrake * stepM));
            }
        t.SpeedTargets = vlim;

        GenerateObstacles(t);
        return t;
    }

    /// <summary>
    /// Roadside obstacles (trees, light poles, billboards) — placed deterministically
    /// so the shell renders exactly these positions and the race sim collides against
    /// them. Every placement is checked against the full centreline: a lateral offset
    /// from one sample can otherwise land on another loop of the circuit.
    /// </summary>
    private static void GenerateObstacles(TrackSurface t)
    {
        var samples = t.Samples;
        int n = samples.Length;
        double hw = t.HalfWidth;
        var rng = new System.Random(4242);

        static bool Clear(TrackSample[] all, double x, double z, double clear)
        {
            double r2 = clear * clear;
            foreach (var s in all)
            {
                double dx = s.X - x, dz = s.Z - z;
                if (dx * dx + dz * dz < r2) return false;
            }
            return true;
        }

        static int Nearest(TrackSample[] all, double x, double z)
        {
            int best = 0; double best2 = double.MaxValue;
            for (int i = 0; i < all.Length; i++)
            {
                double dx = all[i].X - x, dz = all[i].Z - z, d2 = dx * dx + dz * dz;
                if (d2 < best2) { best2 = d2; best = i; }
            }
            return best;
        }

        // trees — the dominant roadside obstacle
        int treeCount = System.Math.Max(24, n / 8);
        for (int i = 0; i < treeCount; i++)
        {
            int idx = rng.Next(n);
            if (idx < 10 || idx > n - 10) continue; // keep the grid area clear
            var s = samples[idx];
            double side = rng.NextDouble() > 0.5 ? 1 : -1;
            // near the start straight the pit hall (hw+8) and grandstand (hw+10)
            // live on the sides — push trees out of that zone entirely
            bool nearStart = idx < 45 || idx > n - 45;
            double dist = hw + (nearStart ? 16.0 + rng.NextDouble() * 12.0 : 9.0 + rng.NextDouble() * 18.0);
            double ox = 0, oz = 0;
            bool clear = false;
            for (int attempt = 0; attempt < 6 && !clear; attempt++)
            {
                ox = s.X + s.RightX * dist * side;
                oz = s.Z + s.RightZ * dist * side;
                clear = Clear(samples, ox, oz, hw + 4.0);
                if (!clear) dist += 7.0;
            }
            if (!clear) continue;
            double scale = 0.7 + rng.NextDouble() * 1.1;
            int variant = (int)(rng.NextDouble() * 2);
            t.Obstacles.Add(new TrackObstacle(ox, oz, 0.55 * scale, 0, scale, variant, Nearest(samples, ox, oz)));
        }

        // light poles
        for (int p = 0; p < 8; p++)
        {
            int idx = (int)((p + 0.2) * n / 8.0) % n;
            var s = samples[idx];
            double side = p % 2 == 0 ? 1 : -1;
            double ox = s.X + s.RightX * (hw + 1.8) * side;
            double oz = s.Z + s.RightZ * (hw + 1.8) * side;
            if (!Clear(samples, ox, oz, hw + 2.5)) continue;
            t.Obstacles.Add(new TrackObstacle(ox, oz, 0.18, 1, 1.0, 0, idx));
        }

        // billboards (6, spaced around the lap)
        for (int b = 0; b < 6; b++)
        {
            int idx = (int)((b + 0.5) * n / 6.0) % n;
            var s = samples[idx];
            double side = b % 2 == 0 ? -1 : 1;
            double dist = hw + 4.5;
            double ox = 0, oz = 0;
            bool clear = false;
            for (int attempt = 0; attempt < 6 && !clear; attempt++)
            {
                ox = s.X + s.RightX * dist * side;
                oz = s.Z + s.RightZ * dist * side;
                clear = Clear(samples, ox, oz, hw + 5.0);
                if (!clear) dist += 6.0;
            }
            if (!clear) continue;
            t.Obstacles.Add(new TrackObstacle(ox, oz, 1.6, 2, 1.0, b, idx));
        }
    }

    private static (double x, double z) Hermite(Vector2 a, Vector2 b, Vector2 t1, Vector2 t2, double u)
    {
        double u2 = u * u, u3 = u2 * u;
        double h00 = 2 * u3 - 3 * u2 + 1, h10 = u3 - 2 * u2 + u, h01 = -2 * u3 + 3 * u2, h11 = u3 - u2;
        double d = Vector2.Distance(a, b);
        double x = h00 * a.X + h10 * d * t1.X + h01 * b.X + h11 * d * t2.X;
        double z = h00 * a.Y + h10 * d * t1.Y + h01 * b.Y + h11 * d * t2.Y;
        return (x, z);
    }

    private static double[] Smooth(double[] v, int radius)
    {
        int n = v.Length;
        var outv = new double[n];
        for (int i = 0; i < n; i++)
        {
            double sum = 0; int c = 0;
            for (int j = -radius; j <= radius; j++)
            {
                sum += v[(i + j + n) % n]; c++;
            }
            outv[i] = sum / c;
        }
        return outv;
    }

    /// <summary>Nearest sample index, searching locally around a hint (fast path), else full scan.</summary>
    public int NearestIndex(double x, double z, int hint)
    {
        int n = Samples.Length;
        if (hint < 0 || hint >= n)
        {
            double best = double.MaxValue; int bi = 0;
            for (int i = 0; i < n; i++)
            {
                double d = Dist2(Samples[i].X, Samples[i].Z, x, z);
                if (d < best) { best = d; bi = i; }
            }
            return bi;
        }
        int bestIdx = hint; double bestD = double.MaxValue;
        for (int off = -4; off <= 12; off++)
        {
            int i = (hint + off + n) % n;
            double d = Dist2(Samples[i].X, Samples[i].Z, x, z);
            if (d < bestD) { bestD = d; bestIdx = i; }
        }
        if (bestD > 2500.0) return NearestIndex(x, z, -1); // lost: full rescan
        return bestIdx;
    }

    /// <summary>Signed lateral offset from the centreline (+ = right of travel direction).</summary>
    public double LateralOffset(int idx, double x, double z)
    {
        var s = Samples[idx];
        return (x - s.X) * s.RightX + (z - s.Z) * s.RightZ;
    }

    public double GripMultiplierAt(int idx, double x, double z)
    {
        double lat = System.Math.Abs(LateralOffset(idx, x, z));
        if (lat < HalfWidth * 0.92) return 1.0;          // tarmac
        if (lat < HalfWidth * 1.15) return 0.85;         // kerbs
        return 0.45;                                      // grass
    }

    /// <summary>Racing-line world position ahead of a given progress.</summary>
    public (double x, double z) RacingLineAt(int idx)
    {
        var s = Samples[idx];
        double o = RacingOffset[idx];
        return (s.X + s.RightX * o, s.Z + s.RightZ * o);
    }

    private static double Dist2(double ax, double az, double bx, double bz)
        => (ax - bx) * (ax - bx) + (az - bz) * (az - bz);
}
