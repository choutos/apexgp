using Godot;

namespace ApexGP.Game;

/// <summary>
/// Procedural texture and colour helpers — every asset is generated in code
/// (clean-room) at load time. All textures are small and nearest-filtered.
/// </summary>
public static class Palette
{
    public static Color Hex(string hex, Color fallback)
    {
        hex = hex.TrimStart('#');
        if (hex.Length != 6 || !System.Text.RegularExpressions.Regex.IsMatch(hex, "\\A[0-9a-fA-F]{6}\\z"))
            return fallback;
        return new Color(
            System.Convert.ToInt32(hex[..2], 16) / 255f,
            System.Convert.ToInt32(hex[2..4], 16) / 255f,
            System.Convert.ToInt32(hex[4..6], 16) / 255f, 1f);
    }

    public static ImageTexture Texture(Image img) => ImageTexture.CreateFromImage(img);

    private static StandardMaterial3D Textured(ImageTexture tex, float roughness = 0.9f, float metallic = 0f, bool repeat = true)
    {
        return new StandardMaterial3D
        {
            AlbedoTexture = tex,
            Roughness = roughness,
            Metallic = metallic,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.NearestWithMipmaps,
        };
    }

    /// <summary>Dark asphalt with subtle aggregate noise.</summary>
    public static StandardMaterial3D Asphalt()
    {
        const int S = 64;
        var img = Godot.Image.CreateEmpty(S, S, false, Godot.Image.Format.Rgba8);
        var rng = new System.Random(77);
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                double n = 0.85 + rng.NextDouble() * 0.3;
                img.SetPixel(x, y, new Color(0.16f * (float)n, 0.16f * (float)n, 0.17f * (float)n));
            }
        return Textured(Texture(img), 0.95f);
    }

    /// <summary>Grass with mottled green noise (two tones).</summary>
    public static StandardMaterial3D Grass()
    {
        const int S = 64;
        var img = Godot.Image.CreateEmpty(S, S, false, Godot.Image.Format.Rgba8);
        var rng = new System.Random(1994);
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                double n = rng.NextDouble();
                float g = (float)(0.34 + n * 0.10);
                img.SetPixel(x, y, new Color(g * 0.42f, g, g * 0.38f));
            }
        return Textured(Texture(img), 1f);
    }

    /// <summary>City-building facade: dark glass tower with a grid of lit windows.</summary>
    public static StandardMaterial3D Building(Color baseColor, int variant)
    {
        const int S = 64;
        var img = Godot.Image.CreateEmpty(S, S, false, Godot.Image.Format.Rgba8);
        var rng = new System.Random(900 + variant);
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                // window grid: 8px cells, 2px mullions — lit windows sprinkle randomly
                bool isWindow = x % 8 >= 1 && y % 8 >= 1;
                double lit = rng.NextDouble();
                Color c;
                if (!isWindow)
                    c = new Color(baseColor.R * 0.55f, baseColor.G * 0.55f, baseColor.B * 0.6f);
                else if (lit < 0.30)
                    c = new Color(0.95f, 0.88f, 0.62f);   // warm lit window
                else if (lit < 0.55)
                    c = new Color(0.55f, 0.65f, 0.80f);   // cool sky reflection
                else
                    c = new Color(0.08f, 0.10f, 0.15f);   // dark glass
                img.SetPixel(x, y, c);
            }
        return new StandardMaterial3D
        {
            AlbedoColor = Colors.White,
            AlbedoTexture = Texture(img),
            Roughness = 0.65f,
            Metallic = 0.35f,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.NearestWithMipmaps,
        };
    }

    /// <summary>Sandy run-off texture (subtle gravel tones — must not read as static).</summary>
    public static StandardMaterial3D Gravel()
    {
        const int S = 64;
        var img = Godot.Image.CreateEmpty(S, S, false, Godot.Image.Format.Rgba8);
        var rng = new System.Random(4242);
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                double n = 0.93 + rng.NextDouble() * 0.14;
                img.SetPixel(x, y, new Color(0.66f * (float)n, 0.58f * (float)n, 0.44f * (float)n));
            }
        return Textured(Texture(img), 1f);
    }

    /// <summary>Red/white kerb stripes along the U axis (length direction).</summary>
    public static StandardMaterial3D Kerb()
    {
        const int S = 64;
        var img = Godot.Image.CreateEmpty(S, S, false, Godot.Image.Format.Rgba8);
        bool red = false;
        for (int x = 0; x < S; x++)
        {
            if (x % 16 == 0) red = !red;
            var c = red ? new Color(0.82f, 0.10f, 0.08f) : new Color(0.93f, 0.93f, 0.9f);
            for (int y = 0; y < S; y++) img.SetPixel(x, y, c);
        }
        return Textured(Texture(img), 0.85f);
    }

    /// <summary>Black/white start-finish chequer.</summary>
    public static StandardMaterial3D Chequer()
    {
        const int S = 64;
        const int Cell = 8;
        var img = Godot.Image.CreateEmpty(S, S, false, Godot.Image.Format.Rgba8);
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                bool white = ((x / Cell) + (y / Cell)) % 2 == 0;
                img.SetPixel(x, y, white ? new Color(0.95f, 0.95f, 0.94f) : new Color(0.08f, 0.08f, 0.09f));
            }
        return Textured(Texture(img), 0.85f);
    }

    /// <summary>Fictional sponsor board: bold colour blocks with a diagonal swoosh (no text).</summary>
    public static StandardMaterial3D SponsorBoard(Color base1, Color base2, int variant)
    {
        const int W = 128, H = 48;
        var img = Godot.Image.CreateEmpty(W, H, false, Godot.Image.Format.Rgba8);
        img.Fill(base1);
        var rng = new System.Random(variant * 977 + 5);
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                // diagonal swoosh band
                double d = (x + y * 2.2) % (W * 0.9);
                if (d < W * 0.16) img.SetPixel(x, y, base2);
                else if (y < 3 || y > H - 4) img.SetPixel(x, y, new Color(0.06f, 0.06f, 0.07f));
                else if (variant % 2 == 1 && x % 16 < 4 && y % 2 == 0) img.SetPixel(x, y, base2.Darkened(0.25f));
            }
        _ = rng;
        return Textured(Texture(img), 0.75f);
    }

    /// <summary>Building wall with dark window rows.</summary>
    public static StandardMaterial3D PitBuilding(Color wall)
    {
        const int W = 64, H = 64;
        var img = Godot.Image.CreateEmpty(W, H, false, Godot.Image.Format.Rgba8);
        img.Fill(wall);
        for (int y = 6; y < H - 8; y += 10)
            for (int x = 4; x < W - 4; x += 9)
                for (int dy = 0; dy < 6; dy++)
                    for (int dx = 0; dx < 6; dx++)
                        if (x + dx < W && y + dy < H) img.SetPixel(x + dx, y + dy, new Color(0.12f, 0.16f, 0.22f));
        return Textured(Texture(img), 0.85f);
    }

    /// <summary>Vertical gradient (light at bottom, dark at top) for showroom backdrops.</summary>
    public static StandardMaterial3D Gradient(Color bottom, Color top)
    {
        const int S = 32;
        var img = Godot.Image.CreateEmpty(2, S, false, Godot.Image.Format.Rgba8);
        for (int y = 0; y < S; y++)
        {
            float t = (float)y / (S - 1);
            var c = bottom.Lerp(top, t);
            for (int x = 0; x < 2; x++) img.SetPixel(x, y, c);
        }
        var tex = Texture(img);
        return new StandardMaterial3D
        {
            AlbedoTexture = tex,
            Roughness = 1f,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
        };
    }
}
