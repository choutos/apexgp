using System.Collections.Generic;
using Godot;
using ApexGP.Core;

namespace ApexGP.Game;

/// <summary>Built car visuals: root node, wheel nodes (for steering/roll), shell material and taillights.</summary>
public sealed class CarVisual
{
    public Node3D Root = null!;
    public Node3D[] Wheels = null!;
    public StandardMaterial3D ShellMaterial = null!;
    public List<StandardMaterial3D> TailLights = new();
}

/// <summary>
/// Builds a low-poly car from BodyStyle data: a proper coupe silhouette (hood,
/// raked windshield, roof, sloped rear glass, boot deck), fender flares, glass,
/// lights, grille, exhausts and mirrors — plus multi-part wheels with rims and
/// spokes. All original, generated procedurally; the shell UVs map into a
/// per-face livery atlas (paint + stripes + roundel).
/// </summary>
public static class CarArt
{
    private const float Under = 0.30f;   // underside above CoG origin (chassis bottom)
    private const float Belt = 0.62f;    // beltline height above CoG origin

    public static CarVisual BuildCar(VehicleConfig cfg, Color paint)
    {
        var b = cfg.Body;
        var root = new Node3D();
        float L = (float)(b.BodyLength / 2.0);
        float W = (float)(b.BodyWidth / 2.0);
        float H = (float)b.BodyHeight;

        // ---- livery atlas: 256x128, 2x2 quadrants (hood/top, roof, left side, right side) ----
        var shellMat = ShellMaterial(cfg, paint);
        var glassMat = new StandardMaterial3D
        {
            // Tinted glass, MATTE: a glossy specular mirrors the sky and reads as a
            // sky-hole in the chase view — keep roughness high so it reads dark.
            AlbedoColor = new Color(0.16f, 0.22f, 0.28f),
            Roughness = 0.55f,
            Metallic = 0.05f,
        };
        // tone-on-tone roof: the paint darkened — a white roof vanishes against a
        // pale sky, which made the greenhouse read as missing
        var roofTone = new Color(
            System.Math.Min(paint.R * 0.62f, 0.80f),
            System.Math.Min(paint.G * 0.62f, 0.80f),
            System.Math.Min(paint.B * 0.62f, 0.82f));
        var roofMat = new StandardMaterial3D
        {
            AlbedoColor = roofTone,
            Roughness = 0.55f,
        };
        var detailMat = new StandardMaterial3D { AlbedoColor = new Color(0.11f, 0.11f, 0.12f), Roughness = 0.7f };
        var shadowMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            VertexColorUseAsAlbedo = true,
            AlbedoColor = Colors.White,
        };
        var chromeMat = new StandardMaterial3D { AlbedoColor = new Color(0.82f, 0.84f, 0.9f), Roughness = 0.35f, Metallic = 0.2f };

        var shell = new SurfaceTool();
        shell.Begin(Godot.Mesh.PrimitiveType.Triangles);
        var glassTool = new SurfaceTool();
        glassTool.Begin(Godot.Mesh.PrimitiveType.Triangles);

        // z profile (front -L .. +L)
        float noseTipY = Belt - (float)b.NoseDrop;
        float frontZ = -L, frontInnerZ = -L + (float)(b.NoseLength);
        float roofY = Belt + H + (float)b.CabinHeight * 0.86f;
        float cabinFrontZ = (float)b.CabinShift + (float)b.CabinLength / 2 - 0.22f;
        float cabinRearZ = (float)b.CabinShift - (float)b.CabinLength / 2 + 0.30f;

        // --- top: hood -> windshield -> roof -> rear glass -> boot deck ---
        Quad(shell, shellMat,
            new(-W * 0.86f, Belt - 0.04f, frontInnerZ), new(W * 0.86f, Belt - 0.04f, frontInnerZ),
            new(W * 0.8f, Belt, frontZ * 0.35f), new(-W * 0.8f, Belt, frontZ * 0.35f));
        Quad(glassTool, glassMat,
            new(-W * 0.78f, Belt + H * 0.02f, frontInnerZ), new(W * 0.78f, Belt + H * 0.02f, frontInnerZ),
            new(W * 0.96f, roofY, cabinFrontZ), new(-W * 0.96f, roofY, cabinFrontZ));
        var roofTool = new SurfaceTool();
        roofTool.Begin(Godot.Mesh.PrimitiveType.Triangles);
        Quad(roofTool, roofMat,
            new(-W * 0.96f, roofY, cabinFrontZ), new(W * 0.96f, roofY, cabinFrontZ),
            new(W * 0.96f, roofY, cabinRearZ), new(-W * 0.96f, roofY, cabinRearZ));
        // rear window: narrow notchback glass between the C-pillars — a full-width
        // fastback read as a giant sail from directly behind
        Quad(glassTool, glassMat,
            new(-W * 0.62f, roofY, cabinRearZ), new(W * 0.62f, roofY, cabinRearZ),
            new(W * 0.66f, Belt + 0.10f, cabinRearZ + 0.7f), new(-W * 0.66f, Belt + 0.10f, cabinRearZ + 0.7f));
        // body-colored deck fills the rest of the tail — mapped to the atlas bottom
        // half (solid paint, no stripes/roundels) so it never samples the roundel
        Quad(shell, shellMat,
            new(-W * 0.66f, Belt + 0.10f, cabinRearZ + 0.7f), new(W * 0.66f, Belt + 0.10f, cabinRearZ + 0.7f),
            new(W * 0.88f, Belt - 0.02f, L - 0.30f), new(-W * 0.88f, Belt - 0.02f, L - 0.30f),
            new(0, 0.5f), new(1, 0.5f), new(1, 1), new(0, 1));
        Quad(shell, shellMat,
            new(-W * 0.88f, Belt - 0.02f, L - 0.30f), new(W * 0.88f, Belt - 0.02f, L - 0.30f),
            new(W * 0.9f, Belt, L), new(-W * 0.9f, Belt, L),
            new(0, 0.5f), new(1, 0.5f), new(1, 1), new(0, 1));

        // --- sides (left/right): shell lower, window band, body-colored upper cabin ---
        foreach (int sgn in new[] { -1, 1 })
        {
            float x = sgn * (W - 0.02f);
            Quad(shell, shellMat,
                new(x, Under, frontZ), new(x, Belt, frontZ),
                new(x, Belt, L), new(x, Under, L));
            // full-height side glass — the greenhouse prism is glass on all sides
            // below the roof (a body-colored C-pillar band above it read as stray
            // red fins from behind)
            Quad(glassTool, glassMat,
                new(x, Belt + H * 0.15f, frontInnerZ + 0.05f), new(x, Belt + H * 0.15f, cabinRearZ),
                new(x, roofY, cabinRearZ),
                new(x, roofY, frontInnerZ + 0.05f));
            // A-pillar: seals the front corner between the windshield edge and the
            // side glass (otherwise sky shows through)
            Quad(shell, shellMat,
                new(x * 0.80f, Belt + H * 0.02f, frontInnerZ), new(x, roofY, cabinFrontZ),
                new(x, Belt + H * 0.15f, frontInnerZ + 0.05f),
                new(x * 0.80f, Belt + H * 0.02f, frontInnerZ));
            // C-pillar / rear quarter: seals the rear corner between the rear window
            // and the side glass, continuing the window's rake out to the deck
            Quad(shell, shellMat,
                new(x * 0.63f, roofY, cabinRearZ), new(x * 0.67f, Belt + 0.10f, cabinRearZ + 0.7f),
                new(x, Belt - 0.02f, L - 0.30f),
                new(x, roofY, cabinRearZ));
            // rear-quarter haunch: closes the side between the C-pillar and the
            // deck, following the rear-window edge line (prevents see-through gaps)
            Quad(shell, shellMat,
                new(x, roofY, cabinRearZ), new(x, Belt + 0.10f, cabinRearZ + 0.7f),
                new(x, Belt - 0.02f, L - 0.30f),
                new(x, Belt - 0.02f, cabinRearZ));
        }

        // --- front (tapered), full rear panel, rear glass, underside ---
        Quad(shell, shellMat,
            new(-W, Belt - 0.05f, frontZ), new(W, Belt - 0.05f, frontZ),
            new(W, noseTipY, frontZ), new(-W, noseTipY, frontZ));
        Quad(shell, shellMat,
            new(W * 0.9f, Belt, L), new(-W * 0.9f, Belt, L),
            new(-W * 0.9f, Under, L), new(W * 0.9f, Under, L));
        Quad(shell, shellMat,
            new(W * 0.9f, Belt, L), new(-W * 0.9f, Belt, L),
            new(-W * 0.9f, Belt - 0.02f, L - 0.55f), new(W * 0.9f, Belt - 0.02f, L - 0.55f));
        Quad(glassTool, glassMat,
            new(W * 0.9f, Belt - 0.02f, L - 0.55f), new(-W * 0.9f, Belt - 0.02f, L - 0.55f),
            new(-W * 0.84f, Belt - 0.34f, L), new(W * 0.84f, Belt - 0.34f, L));
        var underTool = new SurfaceTool();
        underTool.Begin(Godot.Mesh.PrimitiveType.Triangles);
        Quad(underTool, detailMat,
            new(-W, Under, frontZ), new(W, Under, frontZ),
            new(W, Under, L), new(-W, Under, L));

        root.AddChild(new MeshInstance3D { Mesh = shell.Commit() });
        root.AddChild(new MeshInstance3D { Mesh = glassTool.Commit() });
        root.AddChild(new MeshInstance3D { Mesh = underTool.Commit() });
        root.AddChild(new MeshInstance3D { Mesh = roofTool.Commit() });

        // --- cockpit interior: floor plate + driver, visible through the glass ---
        // (a lit interior behind the windows is what makes the shell read as a car
        // instead of "broken geometry" — the glass used to show pure darkness)
        var cabinMidZ = (cabinFrontZ + cabinRearZ) / 2;
        var interiorMat = new StandardMaterial3D { AlbedoColor = new Color(0.16f, 0.16f, 0.18f), Roughness = 0.9f };
        var cabinFloor = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(W * 1.5f, 0.03f, (cabinFrontZ - cabinRearZ) * 0.9f) },
            Position = new Vector3(0, Belt + 0.02f, cabinMidZ),
        };
        cabinFloor.MaterialOverride = interiorMat;
        root.AddChild(cabinFloor);
        var helmetMat = new StandardMaterial3D { AlbedoColor = new Color(0.92f, 0.9f, 0.82f), Roughness = 0.25f };
        var helmet = new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.145f, Height = 0.29f, RadialSegments = 10, Rings = 6 },
            Position = new Vector3(-0.08f, Belt + H * 0.42f, cabinMidZ - 0.25f),
        };
        helmet.MaterialOverride = helmetMat;
        root.AddChild(helmet);
        var visor = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.16f, 0.055f, 0.05f) },
            Position = new Vector3(-0.08f, Belt + H * 0.42f, cabinMidZ - 0.42f),
        };
        visor.MaterialOverride = detailMat;
        root.AddChild(visor);
        var torso = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.4f, 0.26f, 0.3f) },
            Position = new Vector3(-0.08f, Belt + H * 0.2f, cabinMidZ - 0.1f),
        };
        torso.MaterialOverride = interiorMat;
        root.AddChild(torso);

        // --- nose lower wedge (front bumper) ---
        var noseTool = new SurfaceTool();
        noseTool.Begin(Godot.Mesh.PrimitiveType.Triangles);
        Quad(noseTool, shellMat,
            new(-W, Belt - 0.34f, frontZ), new(W, Belt - 0.34f, frontZ),
            new(W, noseTipY - 0.10f, frontZ), new(-W, noseTipY - 0.10f, frontZ));
        root.AddChild(new MeshInstance3D { Mesh = noseTool.Commit() });

        // --- front splitter (aero box that grounds the stance) ---
        var splitter = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(W * 2.05f, 0.05f, 0.34f) },
            Position = new Vector3(0, Under + 0.03f, frontZ + 0.2f),
        };
        splitter.MaterialOverride = detailMat;
        root.AddChild(splitter);

        // --- fender flares over the wheels ---
        float wb = (float)cfg.Wheels[0].MountLocal.Z, wr = (float)cfg.Wheels[0].Radius;
        foreach (int sgn in new[] { -1, 1 })
            foreach (float z in new[] { wb, -wb })
            {
                var flare = new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = new Vector3(0.16f, (float)(wr * 0.95), 0.95f) },
                    Position = new Vector3(sgn * (W + 0.06f), Belt - 0.10f, z),
                };
                flare.MaterialOverride = shellMat;
                root.AddChild(flare);
            }

        // --- side skirts between the wheels ---
        foreach (int sgn in new[] { -1, 1 })
        {
            var skirt = new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(0.08f, 0.1f, (wb - 0.45f) * 2f) },
                Position = new Vector3(sgn * (W + 0.02f), Under + 0.06f, 0),
            };
            skirt.MaterialOverride = detailMat;
            root.AddChild(skirt);
        }

        // --- lights, grille, exhaust, mirrors ---
        var headMat = new StandardMaterial3D { AlbedoColor = new Color(0.95f, 0.95f, 0.88f), EmissionEnabled = true, Emission = new Color(0.85f, 0.85f, 0.7f) };
        var visual = new CarVisual
        {
            Root = root,
            Wheels = new Node3D[4],
            ShellMaterial = shellMat,
        };
        foreach (float sx in new[] { -0.58f, 0.58f })
        {
            Add(root, new BoxMesh { Size = new Vector3(0.34f, 0.11f, 0.06f) }, headMat, sx, Belt - 0.06f, frontZ - 0.02f);
            var tailMesh = new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(0.30f, 0.10f, 0.05f) },
                Position = new Vector3(sx, Belt - 0.10f, L + 0.02f),
            };
            var tailMat = new StandardMaterial3D { AlbedoColor = new Color(0.55f, 0.05f, 0.03f), EmissionEnabled = true, Emission = new Color(0.5f, 0.06f, 0.04f) };
            tailMesh.MaterialOverride = tailMat;
            visual.TailLights.Add(tailMat);
            root.AddChild(tailMesh);
        }
        Add(root, new BoxMesh { Size = new Vector3(0.9f, 0.16f, 0.08f) }, detailMat, 0f, Belt - 0.22f, frontZ - 0.03f); // grille
        Add(root, new BoxMesh { Size = new Vector3(1.5f, 0.10f, 0.30f) }, detailMat, 0f, Under + 0.03f, L - 0.05f);      // diffuser
        foreach (float ex in new[] { -0.3f, 0.3f })
            Add(root, new CylinderMesh { TopRadius = 0.035f, BottomRadius = 0.035f, Height = 0.09f, RadialSegments = 6 },
                chromeMat, ex, Under + 0.14f, L - 0.02f);
        foreach (float msx in new[] { -1f, 1f })
            Add(root, new BoxMesh { Size = new Vector3(0.04f, 0.05f, 0.035f) }, detailMat, msx * (W + 0.01f), Belt + 0.03f, frontInnerZ + 0.02f);

        // ---- fake ambient shadow: vertex-colored octagon blob, pinned just above
        //      the ground (the resting CoG sits ~0.5 above the track plane, so the
        //      old -0.5 offset ended up below the surface) ----
        var shadowMesh = new SurfaceTool();
        shadowMesh.Begin(Godot.Mesh.PrimitiveType.Triangles);
        float srx = (float)(b.BodyWidth * 0.85f), srz = (float)(b.BodyLength * 0.62f);
        var rimC = new Color(0, 0, 0, 0f);
        var midC = new Color(0, 0, 0, 0.9f);
        for (int i = 0; i < 8; i++)
        {
            float a0 = i / 8f * Mathf.Tau, a1 = (i + 1) / 8f * Mathf.Tau;
            var v0 = new Vector3(Mathf.Cos(a0) * srx, 0f, Mathf.Sin(a0) * srz);
            var v1 = new Vector3(Mathf.Cos(a1) * srx, 0f, Mathf.Sin(a1) * srz);
            shadowMesh.SetMaterial(shadowMat);
            shadowMesh.SetNormal(Vector3.Up); shadowMesh.SetColor(midC);
            shadowMesh.AddVertex(Vector3.Zero);
            shadowMesh.SetNormal(Vector3.Up); shadowMesh.SetColor(rimC);
            shadowMesh.AddVertex(v0);
            shadowMesh.SetNormal(Vector3.Up); shadowMesh.SetColor(rimC);
            shadowMesh.AddVertex(v1);
        }
        var shadow = new MeshInstance3D { Mesh = shadowMesh.Commit() };
        shadow.Position = new Vector3(0, -0.44f, -0.2f);
        root.AddChild(shadow);

        // ---- wheels: tire + rim + spokes + hub, positioned at the mount (Y set by the shell) ----
        for (int i = 0; i < 4; i++)
        {
            var wheel = BuildWheel((float)cfg.Wheels[i].Radius);
            wheel.Position = new Vector3((float)cfg.Wheels[i].MountLocal.X, (float)cfg.Wheels[i].MountLocal.Y - 0.1f, (float)cfg.Wheels[i].MountLocal.Z);
            visual.Wheels[i] = wheel;
            root.AddChild(wheel);
        }
        return visual;
    }

    private static void Add(Node3D parent, Mesh mesh, Material mat, float x, float y, float z)
    {
        var m = new MeshInstance3D { Mesh = mesh, Position = new Vector3(x, y, z) };
        m.MaterialOverride = mat;
        parent.AddChild(m);
    }

    private static void Quad(SurfaceTool st, Material mat, Vector3 a, Vector3 b, Vector3 c, Vector3 d,
        Vector2 uva = default, Vector2 uvb = default, Vector2 uvc = default, Vector2 uvd = default)
    {
        if (uva == default) { uva = new(0, 0); uvb = new(1, 0); uvc = new(1, 1); uvd = new(0, 1); }
        // Double-sided: the back copy is offset 3 mm along -n so the two copies never
        // share depth (coplanar z-fighting read as a "crumpled" glitch). Whichever
        // copy faces the camera is the one lit with a normal pointing at the camera.
        st.SetMaterial(mat);
        var n = Up(a, b, c);
        var nf = -n;
        var eps = n * 0.003f;
        st.SetNormal(n); st.SetUV(uva);
        st.AddVertex(a);
        st.SetUV(uvb); st.AddVertex(b);
        st.SetUV(uvc); st.AddVertex(c);
        st.SetUV(uvd); st.AddVertex(d);
        st.SetNormal(n); st.SetUV(uva);
        st.AddVertex(a);
        st.SetUV(uvc); st.AddVertex(c);
        st.SetUV(uvb); st.AddVertex(b);
        st.SetNormal(nf); st.SetUV(uva);
        st.AddVertex(a - eps);
        st.SetUV(uvc); st.AddVertex(c - eps);
        st.SetUV(uvb); st.AddVertex(b - eps);
        st.SetNormal(nf); st.SetUV(uva);
        st.AddVertex(a - eps);
        st.SetUV(uvd); st.AddVertex(d - eps);
        st.SetUV(uvc); st.AddVertex(c - eps);
    }

    private static Vector3 Up(Vector3 a, Vector3 b, Vector3 c)
    {
        var n = (b - a).Cross(c - a);
        return n.LengthSquared() < 1e-6f ? Vector3.Up : n.Normalized();
    }

    /// <summary>Shell material with per-face livery atlas UVs baked into the mesh.</summary>
    private static StandardMaterial3D ShellMaterial(VehicleConfig cfg, Color paint)
    {
        return new StandardMaterial3D
        {
            AlbedoColor = Colors.White,
            AlbedoTexture = LiveryTexture(cfg, paint),
            // Shiny car paint: crisp speculars under the sun, faint sky reflection.
            Roughness = 0.34f,
            Metallic = 0.16f,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.NearestWithMipmaps,
        };
    }

    /// <summary>Livery atlas: 2x2 (hood | roof / left side | right side) with stripes + roundel.</summary>
    public static ImageTexture LiveryTexture(VehicleConfig cfg, Color paint)
    {
        var b = cfg.Body;
        const int S = 256;
        var img = Godot.Image.CreateEmpty(S, S, false, Godot.Image.Format.Rgba8);
        img.Fill(paint);
        var stripe = Palette.Hex(b.StripeHex, new Color(0.92f, 0.92f, 0.9f));
        void Rect(int x0, int y0, int x1, int y1, Color c)
        {
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                    if (x >= 0 && x < S && y >= 0 && y < S) img.SetPixel(x, y, c);
        }
        // Style 1: twin lengthwise racing stripes (horizontal bands = along the car).
        if (b.StripeStyle == 1) { Rect(0, 14, 256, 38, stripe); Rect(0, 52, 256, 76, stripe); }
        else if (b.StripeStyle == 2) { Rect(0, 52, 256, 78, stripe); Rect(0, 0, 14, 128, stripe); Rect(242, 0, 256, 128, stripe); }

        if (b.CarNumber > 0)
        {
            // roundel in the roof + side quadrants
            void Roundel(int cx, int cy, int r)
            {
                var white = new Color(0.97f, 0.96f, 0.93f);
                var dark = new Color(0.1f, 0.1f, 0.12f);
                for (int y = cy - r - 3; y <= cy + r + 3; y++)
                    for (int x = cx - r - 3; x <= cx + r + 3; x++)
                    {
                        if (x < 0 || x >= S || y < 0 || y >= S) continue;
                        double d = System.Math.Sqrt((x - cx) * (double)(x - cx) + (y - cy) * (double)(y - cy));
                        if (d < r) img.SetPixel(x, y, white);
                        else if (d < r + 4) img.SetPixel(x, y, dark);
                    }
            }
            Roundel(128, 64, 30);          // roof quadrant centre
            Roundel(64, 96, 26);           // left side
            Roundel(192, 96, 26);          // right side
        }
        return ImageTexture.CreateFromImage(img);
    }

    /// <summary>One wheel: tire + rim + 5 spokes + hub. Rotates about its own X axis.</summary>
    public static Node3D BuildWheel(float radius)
    {
        var root = new Node3D();
        var tire = new MeshInstance3D
        {
            Mesh = new CylinderMesh
            {
                TopRadius = radius,
                BottomRadius = radius,
                Height = 0.22f,
                RadialSegments = 14,
            },
            RotationDegrees = new Vector3(0, 0, 90),
        };
        tire.MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.07f, 0.07f, 0.08f), Roughness = 0.92f };
        root.AddChild(tire);

        // NOTE: avoid high metallic — with no reflection environment the CI's
        // flat lighting renders metallic surfaces near-black
        var rimMat = new StandardMaterial3D { AlbedoColor = new Color(0.85f, 0.86f, 0.90f), Roughness = 0.45f, Metallic = 0.15f };
        var discMat = new StandardMaterial3D { AlbedoColor = new Color(0.2f, 0.2f, 0.22f), Roughness = 0.5f, Metallic = 0.2f };
        var rim = new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = radius * 0.68f, BottomRadius = radius * 0.68f, Height = 0.24f, RadialSegments = 10 },
            RotationDegrees = new Vector3(0, 0, 90),
        };
        rim.MaterialOverride = rimMat;
        root.AddChild(rim);
        var disc = new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = radius * 0.52f, BottomRadius = radius * 0.52f, Height = 0.17f, RadialSegments = 12 },
            RotationDegrees = new Vector3(0, 0, 90),
        };
        disc.MaterialOverride = discMat;
        root.AddChild(disc);

        for (int s = 0; s < 5; s++)
        {
            float ang = s / 5f * Mathf.Tau;
            var spoke = new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(0.05f, radius * 1.2f, radius * 0.62f) },
                Position = new Vector3(0f, Mathf.Cos(ang) * radius * 0.34f, Mathf.Sin(ang) * radius * 0.34f),
                Rotation = new Vector3(0, 0, ang + Mathf.Pi / 2f),
            };
            spoke.MaterialOverride = rimMat;
            root.AddChild(spoke);
        }

        var hub = new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = radius * 0.14f, BottomRadius = radius * 0.14f, Height = 0.27f, RadialSegments = 8 },
            RotationDegrees = new Vector3(0, 0, 90),
        };
        hub.MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.6f, 0.62f, 0.68f), Roughness = 0.4f, Metallic = 0.15f };
        root.AddChild(hub);
        return root;
    }
}
