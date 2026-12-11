using Godot;
using ApexGP.Core;

namespace ApexGP.Game;

/// <summary>
/// Builds the visual track and its environment from Core geometry: textured
/// tarmac, kerbs, checkered start line, barriers, gravel run-offs, and
/// trackside scenery (grandstand, pit building, billboards, light poles,
/// distant hills, trees).
/// </summary>
public static class TrackMesh
{
    public static Node3D Build(TrackSurface track)
    {
        var root = new Node3D { Name = "Track" };
        int n = track.Samples.Length;
        double hw = track.HalfWidth;
        var asphalt = Palette.Asphalt();
        var kerbMat = Palette.Kerb();

        // --- tarmac ribbon (textured, tiled along length) ---
        var road = new SurfaceTool();
        road.Begin(Godot.Mesh.PrimitiveType.Triangles);
        double v = 0;
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            var s = track.Samples[i];
            var e = track.Samples[j];
            double seg = System.Math.Sqrt((e.X - s.X) * (e.X - s.X) + (e.Z - s.Z) * (e.Z - s.Z));
            double v0 = v, v1 = v + seg / 8.0;
            v = v1;
            AddQuad(road, asphalt,
                XyUV(s, -hw, 0.02f, 0, v0), XyUV(s, +hw, 0.02f, 1, v0),
                XyUV(e, +hw, 0.02f, 1, v1), XyUV(e, -hw, 0.02f, 0, v1));
        }
        root.AddChild(new MeshInstance3D { Mesh = road.Commit() });

        // --- kerb strips (textured red/white) both sides ---
        foreach (int side in new[] { -1, 1 })
        {
            double inner = hw * (side < 0 ? 0.92 : 1.02);
            double outer = hw * (side < 0 ? 1.02 : 1.15);
            var kerb = new SurfaceTool();
            kerb.Begin(Godot.Mesh.PrimitiveType.Triangles);
            double kv = 0;
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                var s = track.Samples[i];
                var e = track.Samples[j];
                double seg = System.Math.Sqrt((e.X - s.X) * (e.X - s.X) + (e.Z - s.Z) * (e.Z - s.Z));
                double v0 = kv, v1 = kv + seg / 4.0;
                kv = v1;
                AddQuad(kerb, kerbMat,
                    XyUV(s, inner, 0.035f, 0, v0), XyUV(s, outer, 0.045f, 1, v0),
                    XyUV(e, outer, 0.045f, 1, v1), XyUV(e, inner, 0.035f, 0, v1));
            }
            root.AddChild(new MeshInstance3D { Mesh = kerb.Commit() });
        }

        // --- gravel run-offs beyond the kerbs ---
        var gravel = Palette.Gravel();
        foreach (int side in new[] { -1, 1 })
        {
            var g = new SurfaceTool();
            g.Begin(Godot.Mesh.PrimitiveType.Triangles);
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                var s = track.Samples[i];
                var e = track.Samples[j];
                AddQuad(g, gravel,
                    XyUV(s, hw * 1.15 * side, 0.02f, 0, i), XyUV(s, hw * 2.4 * side, 0.02f, 1, i),
                    XyUV(e, hw * 2.4 * side, 0.02f, 1, j), XyUV(e, hw * 1.15 * side, 0.02f, 0, j));
            }
            root.AddChild(new MeshInstance3D { Mesh = g.Commit() });
        }

        // --- checkered start line ---
        var start = track.Samples[0];
        var sl = new SurfaceTool();
        sl.Begin(Godot.Mesh.PrimitiveType.Triangles);
        double slw = hw * 0.9, slt = 1.4;
        AddQuad(sl, Palette.Chequer(),
            P(start, -slw, -slt / 2, 0.045f, 0, 0), P(start, +slw, -slt / 2, 0.045f, 1, 0),
            P(start, +slw, +slt / 2, 0.045f, 1, 4), P(start, -slw, +slt / 2, 0.045f, 0, 4));
        root.AddChild(new MeshInstance3D { Mesh = sl.Commit() });

        // --- guard rails (barrier blocks with red/white stripes) ---
        foreach (int side in new[] { -1, 1 })
        {
            var rail = new SurfaceTool();
            rail.Begin(Godot.Mesh.PrimitiveType.Triangles);
            rail.SetMaterial(Palette.Kerb());
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                var s0 = track.Samples[i];
                var s1 = track.Samples[j];
                double r0 = hw * 1.25 * side, r1 = (hw * 1.25 + 0.35) * side;
                AddQuad(rail, Palette.Kerb(),
                    Xy(s0, r0, 0.3f), Xy(s0, r1, 0.3f),
                    Xy(s1, r1, 0.3f), Xy(s1, r0, 0.3f));
                AddQuad(rail, Palette.Kerb(),
                    Xy(s0, r1, 0.0f), Xy(s0, r1, 0.3f),
                    Xy(s1, r1, 0.3f), Xy(s1, r1, 0.0f));
            }
            root.AddChild(new MeshInstance3D { Mesh = rail.Commit() });
        }

        // --- trackside scenery ---
        AddScenery(root, track);

        // --- start gantry (130 m down the straight, clear of the grid camera) ---
        var gantry = new Node3D();
        gantry.Position = new Vector3((float)(start.DirX * 130), 0f, (float)(start.DirZ * 130));
        var pillarMat = new StandardMaterial3D { AlbedoColor = new Color(0.18f, 0.19f, 0.21f), Metallic = 0.4f, Roughness = 0.5f };
        foreach (int side in new[] { -1, 1 })
        {
            var pillar = new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(0.35f, 5.6f, 0.35f) },
                Position = new Vector3((float)(start.RightX * (hw + 1.2) * side), 2.8f,
                                       (float)(start.RightZ * (hw + 1.2) * side)),
            };
            pillar.MaterialOverride = pillarMat;
            gantry.AddChild(pillar);
        }
        var banner = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(2.2f * (float)hw, 0.8f, 0.12f) },
            Position = new Vector3(0f, 5.2f, 0f),
            Rotation = new Vector3(0, (float)System.Math.Atan2(-start.DirX, -start.DirZ) + Mathf.Pi / 2f, 0),
        };
        // light board with dark lettering: reads as signage against the sky instead
        // of a floating dark slab
        banner.MaterialOverride = Palette.SponsorBoard(new Color(0.88f, 0.86f, 0.76f), new Color(0.15f, 0.16f, 0.2f), 3);
        gantry.AddChild(banner);
        root.AddChild(gantry);

        return root;
    }

    /// <summary>
    /// True when (x,z) is at least `clear` metres away from every centreline sample.
    /// Lateral offsets from a single sample are not safe on curved tracks: another
    /// section of the loop can pass right through the offset point.
    /// </summary>
    private static bool ClearOfTrack(TrackSurface track, double x, double z, double clear)
    {
        double r2 = clear * clear;
        foreach (var s in track.Samples)
        {
            double dx = s.X - x, dz = s.Z - z;
            if (dx * dx + dz * dz < r2) return false;
        }
        return true;
    }

    /// <summary>
    /// Horizon skyline: towers placed outside the circuit's bounding box, varied
    /// height/width, window facades. Sells a big-city feel from the cockpit.
    /// </summary>
    private static void AddSkyline(Node3D root, TrackSurface track)
    {
        double minX = double.MaxValue, maxX = double.MinValue, minZ = double.MaxValue, maxZ = double.MinValue;
        foreach (var s in track.Samples)
        {
            minX = System.Math.Min(minX, s.X); maxX = System.Math.Max(maxX, s.X);
            minZ = System.Math.Min(minZ, s.Z); maxZ = System.Math.Max(maxZ, s.Z);
        }
        double cx = (minX + maxX) / 2, cz = (minZ + maxZ) / 2;
        double spanX = (maxX - minX) / 2 + 46, spanZ = (maxZ - minZ) / 2 + 46;
        var rng = new System.Random(4242);
        var bases = new[]
        {
            new Color(0.30f, 0.34f, 0.44f), new Color(0.36f, 0.38f, 0.48f),
            new Color(0.42f, 0.42f, 0.50f), new Color(0.26f, 0.30f, 0.40f),
        };
        // ring of towers around the circuit
        for (int t = 0; t < 22; t++)
        {
            double ang = t / 22.0 * System.Math.PI * 2;
            double jitter = 0.82 + rng.NextDouble() * 0.55;
            double px = cx + System.Math.Cos(ang) * spanX * jitter;
            double pz = cz + System.Math.Sin(ang) * spanZ * jitter;
            if (!ClearOfTrack(track, px, pz, track.HalfWidth + 18)) continue;
            double w = 10 + rng.NextDouble() * 14;
            double h = 12 + rng.NextDouble() * 46;
            var tower = new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3((float)w, (float)h, (float)(8 + rng.NextDouble() * 10)) },
                Position = new Vector3((float)px, (float)(h / 2), (float)pz),
            };
            tower.MaterialOverride = Palette.Building(bases[t % bases.Length], t);
            root.AddChild(tower);
        }
    }

    /// <summary>
    /// Horizon skyline: towers placed outside the circuit's bounding box, varied
    /// height/width, window facades. Sells a big-city feel from the cockpit.
    /// </summary>
    private static void AddScenery(Node3D root, TrackSurface track)
    {
        int n = track.Samples.Length;
        double hw = track.HalfWidth;
        var start = track.Samples[0];

        if (ClearOfTrack(track, start.X + start.RightX * (hw + 10), start.Z + start.RightZ * (hw + 10), hw + 8))
        {
            // grandstand behind the start straight
            var stand = new Node3D();
            var standMat = new StandardMaterial3D { AlbedoColor = new Color(0.55f, 0.57f, 0.62f), Roughness = 0.8f };
            for (int step = 0; step < 4; step++)
            {
                var row = new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = new Vector3(16f, 0.8f, 2.2f) },
                    Position = new Vector3(0f, 0.4f + step * 0.8f, step * 2.0f),
                };
                row.MaterialOverride = standMat;
                stand.AddChild(row);
            }
            // solid back wall closes the stand silhouette
            var backWall = new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(16f, 4.0f, 0.3f) },
                Position = new Vector3(0f, 2.0f, 7.4f),
            };
            backWall.MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.42f, 0.44f, 0.5f), Roughness = 0.85f };
            stand.AddChild(backWall);
            var roof = new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(16.4f, 0.25f, 9.5f) },
                Position = new Vector3(0f, 4.4f, 3.4f),
            };
            roof.MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.8f, 0.32f, 0.12f), Roughness = 0.6f };
            stand.AddChild(roof);
            // roof support posts
            foreach (float px in new[] { -7.8f, 7.8f })
            {
                var post = new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = new Vector3(0.25f, 4.4f, 0.25f) },
                    Position = new Vector3(px, 2.2f, 0.2f),
                };
                post.MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.45f, 0.47f, 0.52f), Roughness = 0.6f };
                stand.AddChild(post);
            }
            stand.Position = new Vector3((float)(start.X + start.RightX * (hw + 10)), 0f,
                                         (float)(start.Z + start.RightZ * (hw + 10)));
            root.AddChild(stand); // BISECT-B unconditional
        }
        if (ClearOfTrack(track, start.X - start.RightX * (hw + 9), start.Z - start.RightZ * (hw + 9), hw + 8))
        {
            // pit building opposite the grandstand — white hall with dark window bands
            var pit = new Node3D();
            pit.Position = new Vector3((float)(start.X - start.RightX * (hw + 9)), 0f,
                                       (float)(start.Z - start.RightZ * (hw + 9)));
            var pitBody = new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(18f, 4.6f, 5f) },
                Position = new Vector3(0f, 2.3f, 0f),
            };
            pitBody.MaterialOverride = Palette.PitBuilding(new Color(0.72f, 0.72f, 0.74f));
            pit.AddChild(pitBody);
            var pitRoof = new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(18.6f, 0.35f, 5.6f) },
                Position = new Vector3(0f, 4.78f, 0f),
            };
            pitRoof.MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.25f, 0.26f, 0.29f), Roughness = 0.7f };
            pit.AddChild(pitRoof);
            foreach (int band in new[] { -1, 1 })
            {
                var win = new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = new Vector3(16.5f, 1.1f, 0.15f) },
                    Position = new Vector3(0f, 2.9f, band * 2.55f),
                };
                win.MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.13f, 0.16f, 0.2f), Roughness = 0.25f };
                pit.AddChild(win);
            }
            root.AddChild(pit); // BISECT-B unconditional
        }
        // billboards along the track
        var rng = new System.Random(2026);
        Color[] board1 = { new(0.85f, 0.18f, 0.15f), new(0.12f, 0.42f, 0.85f), new(0.95f, 0.75f, 0.1f), new(0.12f, 0.7f, 0.4f) };
        Color[] board2 = { new(0.95f, 0.95f, 0.9f), new(0.15f, 0.15f, 0.17f), new(0.16f, 0.16f, 0.18f), new(0.92f, 0.92f, 0.9f) };
        for (int b = 0; b < 6; b++)
        {
            int i = (int)((b + 0.5) * n / 6.0) % n;
            var s = track.Samples[i];
            double side = b % 2 == 0 ? -1 : 1;
            double dist = hw + 4.5;
            float yaw = (float)System.Math.Atan2(-s.DirX, -s.DirZ) + Mathf.Pi / 2f + 0.9f;
            float cx = 0, cz = 0;
            bool clear = false;
            for (int attempt = 0; attempt < 6 && !clear; attempt++)
            {
                cx = (float)(s.X + s.RightX * dist * side);
                cz = (float)(s.Z + s.RightZ * dist * side);
                clear = ClearOfTrack(track, cx, cz, hw + 5.0);
                if (!clear) dist += 6.0;
            }
            if (!clear) continue;
            foreach (float px in new[] { -2.4f, 2.4f })
            {
                var post = new MeshInstance3D
                {
                    Mesh = new CylinderMesh { TopRadius = 0.1f, BottomRadius = 0.1f, Height = 3.0f, RadialSegments = 6 },
                    Position = new Vector3(cx + Mathf.Cos(yaw) * px, 1.5f, cz - Mathf.Sin(yaw) * px),
                };
                post.MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.25f, 0.26f, 0.28f) };
                root.AddChild(post);
            }
            var panel = new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(6.0f, 2.2f, 0.14f) },
                Position = new Vector3(cx, 3.0f, cz),
                Rotation = new Vector3(0, yaw, 0),
            };
            panel.MaterialOverride = Palette.SponsorBoard(board1[b % 4], board2[b % 4], b);
            root.AddChild(panel);
        }

        // clouds (flat white billboards high above, drifting lazily)
        var cloudMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.96f, 0.97f, 1f, 0.9f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
        };
        for (int c = 0; c < 7; c++)
        {
            double ang = (c + 0.3) / 7.0 * Mathf.Tau;
            double dist = 150 + (c % 3) * 60.0;
            var cloud = new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(26f + (c % 3) * 9f, 2.5f, 8f) },
                Position = new Vector3((float)(System.Math.Cos(ang) * dist), 62f + (c % 4) * 9f,
                                       (float)(System.Math.Sin(ang) * dist - 100f)),
            };
            cloud.MaterialOverride = cloudMat;
            root.AddChild(cloud);
        }

        // city skyline on the horizon: towers of varying height around the circuit
        AddSkyline(root, track);

        // light poles — near the edge, but never on another section of track
        for (int p = 0; p < 8; p++)
        {
            int i = (int)((p + 0.2) * n / 8.0) % n;
            var s = track.Samples[i];
            double side = p % 2 == 0 ? 1 : -1;
            if (!ClearOfTrack(track, s.X + s.RightX * (hw + 1.8) * side,
                              s.Z + s.RightZ * (hw + 1.8) * side, hw + 2.5)) continue;
            var pole = new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.07f, BottomRadius = 0.09f, Height = 5f, RadialSegments = 6 },
                Position = new Vector3((float)(s.X + s.RightX * (hw + 1.8) * side), 2.5f,
                                       (float)(s.Z + s.RightZ * (hw + 1.8) * side)),
            };
            pole.MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.62f, 0.63f, 0.66f), Metallic = 0.5f, Roughness = 0.5f };
            root.AddChild(pole);
            var head = new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(0.7f, 0.18f, 0.4f) },
                Position = new Vector3((float)(s.X + s.RightX * (hw + 1.4) * side), 5.0f,
                                       (float)(s.Z + s.RightZ * (hw + 1.4) * side)),
            };
            head.MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.95f, 0.93f, 0.8f), EmissionEnabled = true, Emission = new Color(0.7f, 0.68f, 0.5f) };
            root.AddChild(head);
        }

        // distant hills (large soft mounds, fogged into the horizon)
        var hillMat = new StandardMaterial3D { AlbedoColor = new Color(0.30f, 0.40f, 0.34f), Roughness = 1f };
        for (int h = 0; h < 10; h++)
        {
            double ang = h / 10.0 * Mathf.Tau;
            double dist = 210 + (h % 3) * 55.0;
            double hx = System.Math.Cos(ang) * dist;
            double hz = System.Math.Sin(ang) * dist - 120;
            float scale = 55f + (h % 4) * 16f;
            var hill = new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = 1f, Height = 0.55f, RadialSegments = 12, Rings = 6 },
                Position = new Vector3((float)hx, 0f, (float)hz),
                Scale = new Vector3(scale, scale * 0.42f, scale),
            };
            hill.MaterialOverride = hillMat;
            root.AddChild(hill);
        }

        // trees with varied sizes — far enough from the racing line AND away from
        // the grid area so they never clip the chase camera
        var treeMat = new StandardMaterial3D { AlbedoColor = new Color(0.14f, 0.36f, 0.17f), Roughness = 1f };
        var treeMat2 = new StandardMaterial3D { AlbedoColor = new Color(0.19f, 0.42f, 0.14f), Roughness = 1f };
        var trunkMat = new StandardMaterial3D { AlbedoColor = new Color(0.32f, 0.22f, 0.12f) };
        for (int t = 0; t < System.Math.Max(40, n / 4); t++)
        {
            int i = rng.Next(n);
            if (i < 10 || i > n - 10) continue; // keep the grid area clear
            var s = track.Samples[i];
            double side = rng.NextDouble() > 0.5 ? 1 : -1;
            // step the distance outward until the spot is clear of every track
            // section — lateral offsets alone can land on another loop of the circuit
            double dist = hw + 9.0 + rng.NextDouble() * 18.0;
            double tx = 0, tz = 0;
            bool clear = false;
            for (int attempt = 0; attempt < 6 && !clear; attempt++)
            {
                tx = s.X + s.RightX * dist * side;
                tz = s.Z + s.RightZ * dist * side;
                clear = ClearOfTrack(track, tx, tz, hw + 4.0);
                if (!clear) dist += 7.0;
            }
            if (!clear) continue; // fully blocked: skip this slot
            double scale = 0.7 + rng.NextDouble() * 1.1;

            var tree = new Node3D();
            var trunk = new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.11f, BottomRadius = 0.15f, Height = 1.0f, RadialSegments = 5 },
                Position = new Vector3(0, 0.5f * (float)scale, 0),
                Scale = new Vector3(1, (float)scale, 1),
            };
            trunk.MaterialOverride = trunkMat;
            tree.AddChild(trunk);
            var crown = new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.0f, BottomRadius = 1.05f, Height = 2.4f, RadialSegments = 6 },
                Position = new Vector3(0, 2.2f * (float)scale, 0),
                Scale = new Vector3((float)scale, (float)scale, (float)scale),
            };
            crown.MaterialOverride = t % 2 == 0 ? treeMat : treeMat2;
            tree.AddChild(crown);
            tree.Position = new Vector3((float)tx, 0f, (float)tz);
            root.AddChild(tree);
        }
    }

    private static Vector3 Xy(TrackSample s, double lateral, float y)
        => new((float)(s.X + s.RightX * lateral), y, (float)(s.Z + s.RightZ * lateral));

    private static Vector3 XyUV(TrackSample s, double lateral, float y, double u, double v)
        => new((float)(s.X + s.RightX * lateral), y, (float)(s.Z + s.RightZ * lateral));

    private static Vector3 P(TrackSample s, double lateral, double along, float y, double u, double v)
        => new((float)(s.X + s.RightX * lateral - s.DirX * along), y, (float)(s.Z + s.RightZ * lateral - s.DirZ * along));

    private static void AddQuad(SurfaceTool st, Material mat, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        st.SetMaterial(mat);
        st.SetNormal(Vector3.Up);
        st.SetUV(new Vector2(0, 0)); st.AddVertex(a);
        st.SetUV(new Vector2(1, 0)); st.AddVertex(b);
        st.SetUV(new Vector2(1, 1)); st.AddVertex(c);
        st.SetNormal(Vector3.Up);
        st.SetUV(new Vector2(0, 0)); st.AddVertex(a);
        st.SetUV(new Vector2(1, 1)); st.AddVertex(c);
        st.SetUV(new Vector2(0, 1)); st.AddVertex(d);
    }
}
