using System.Collections.Generic;
using UnityEngine;

namespace BAKroom.Level
{
    /// <summary>
    /// Палитра Level 0 собрана не на глаз: в основе светлые жёлтые тона подборки
    /// Backrooms (#ECD485/#F5DA89/#D3AF63/#816E1E), нейтральная liminal-база
    /// (#F5F0E8/#E8E0D8/#C8BFB0/#8A8278/#1C1A18) и тёмные влажные земли (#292813/#6A5B1A).
    /// Фиолетово-современные liminal-палитры сознательно не используются.
    /// </summary>
    public static class Level0Palette
    {
        public static readonly Color WallLight = FromHex("#E8DCC8");
        public static readonly Color WallYellow = FromHex("#ECD485");
        public static readonly Color WallYellowLight = FromHex("#F5DA89");
        public static readonly Color WallDeep = FromHex("#D3AF63");
        public static readonly Color DirtyOlive = FromHex("#816E1E");
        public static readonly Color CarpetAccent = FromHex("#C4A747");
        public static readonly Color CarpetDark = FromHex("#6A5B1A");
        public static readonly Color RottenOlive = FromHex("#292813");
        public static readonly Color CeilingCream = FromHex("#F5F0E8");
        public static readonly Color CeilingGray = FromHex("#E8E0D8");
        public static readonly Color CarpetGray = FromHex("#C8BFB0");
        public static readonly Color MidGray = FromHex("#8A8278");
        public static readonly Color DarkEnd = FromHex("#1C1A18");

        private static Color FromHex(string hex)
        {
            ColorUtility.TryParseHtmlString(hex, out Color c);
            return c;
        }
    }

    public sealed class Level0Assets
    {
        public Material Wallpaper;
        public Material Carpet;
        public Material Ceiling;
        public Material Trim;
        public Material PanelFrame;
        public Material PanelOn;
        public Material PanelDead;
        public Material Puddle;
        public Material Mold;
        public Material Stain;

        private readonly List<Object> _owned = new List<Object>();

        internal void Track(Object o) { if (o != null) _owned.Add(o); }

        public void SetReflectionIntensity(float intensity)
        {
            if (Puddle != null) Puddle.SetFloat("_EnvMapIntensity", intensity);
            if (PanelFrame != null) PanelFrame.SetFloat("_EnvMapIntensity", intensity * 0.55f);
            if (Wallpaper != null) Wallpaper.SetFloat("_EnvMapIntensity", Mathf.Lerp(0.08f, 0.38f, Mathf.Clamp01(intensity)));
        }

        public void Dispose()
        {
            for (int i = 0; i < _owned.Count; i++)
            {
                if (_owned[i] != null) Object.Destroy(_owned[i]);
            }
            _owned.Clear();
        }
    }

    /// <summary>
    /// Процедурные текстуры без внешних ассетов. Делаются один раз при старте:
    /// обои с паттерном/швами/потёками, коммерческий ковёр с петлевым ворсом,
    /// потолочная плитка с микропорами и водяными пятнами, альфа-плесень и потёки.
    /// Случайность тут только детерминированная (свои сиды), чтобы текстуры не менялись между запусками.
    /// </summary>
    public static class Level0TextureFactory
    {
        private struct Rng
        {
            private uint _s;
            public Rng(int seed)
            {
                _s = unchecked((uint)seed);
                if (_s == 0) _s = 2166136261u;
            }
            public float NextFloat()
            {
                _s ^= _s << 13;
                _s ^= _s >> 17;
                _s ^= _s << 5;
                return (_s >> 8) * (1f / 16777216f);
            }
        }

        public static Level0Assets Build(bool highResolution)
        {
            var assets = new Level0Assets();
            int big = highResolution ? 1024 : 512;
            int med = highResolution ? 512 : 256;

            Texture2D wallpaperMap = null, wallpaperSmooth = null;
            Texture2D carpetMap = null, carpetSmooth = null;
            Texture2D ceilingMap = null;

            MakeWallpaper(big, out wallpaperMap, out wallpaperSmooth);
            MakeCarpet(big, out carpetMap, out carpetSmooth);
            ceilingMap = MakeCeiling(med);
            Texture2D moldMap = MakeMold(med);
            Texture2D stainMap = MakeStain(med);
            Texture2D puddleSmooth = MakePuddleSmoothness(med);

            assets.Track(wallpaperMap); assets.Track(wallpaperSmooth);
            assets.Track(carpetMap); assets.Track(carpetSmooth);
            assets.Track(ceilingMap); assets.Track(moldMap); assets.Track(stainMap); assets.Track(puddleSmooth);

            assets.Wallpaper = MakeLit("Level0_Wallpaper", wallpaperMap, wallpaperSmooth, Color.white, 0f, 0.36f, 0.32f, 0.06f);
            assets.Carpet = MakeLit("Level0_Carpet", carpetMap, carpetSmooth, Color.white, 0f, 0.08f, 0.18f, 0.1f);
            assets.Ceiling = MakeLit("Level0_Ceiling", ceilingMap, null, Color.white, 0f, 0.14f, 0.2f, 0.05f);
            assets.Trim = MakeLit("Level0_Trim", null, null, Level0Palette.RottenOlive, 0f, 0.32f, 0.25f, 0f);

            assets.PanelFrame = MakeLit("Level0_PanelFrame", null, null, Level0Palette.MidGray, 0.65f, 0.38f, 0.7f, 0f);
            assets.PanelOn = MakeLit("Level0_PanelOn", null, null, Level0Palette.CeilingCream, 0f, 0.42f, 0.7f, 0f);
            EnableEmission(assets.PanelOn, new Color(1f, 0.92f, 0.74f), 2.6f);
            assets.PanelDead = MakeLit("Level0_PanelDead", null, null, new Color(0.43f, 0.41f, 0.34f), 0f, 0.32f, 0.25f, 0f);

            assets.Puddle = MakeLit("Level0_Puddle", null, puddleSmooth, new Color(0.055f, 0.065f, 0.05f, 0.88f), 0f, 0.92f, 1.5f, 0f);
            MakeTransparent(assets.Puddle, false);

            assets.Mold = MakeLit("Level0_Mold", moldMap, null, Color.white, 0f, 0.05f, 0.05f, 0f);
            MakeTransparent(assets.Mold, true);

            assets.Stain = MakeLit("Level0_Stain", stainMap, null, Color.white, 0f, 0.18f, 0.12f, 0f);
            MakeTransparent(assets.Stain, true);

            foreach (Material m in new[] { assets.Wallpaper, assets.Carpet, assets.Ceiling, assets.Trim, assets.PanelFrame, assets.PanelOn, assets.PanelDead, assets.Puddle, assets.Mold, assets.Stain })
            {
                assets.Track(m);
            }
            return assets;
        }

        private static Material MakeLit(string name, Texture2D baseMap, Texture2D smoothMap, Color color,
            float metallic, float smoothness, float envIntensity, float bumpScale)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            bool urp = shader != null;
            if (shader == null) shader = Shader.Find("Standard");
            var mat = new Material(shader) { name = name };
            mat.color = color;
            if (baseMap != null)
            {
                mat.SetTexture("_BaseMap", baseMap);
                mat.SetTexture("_MainTex", baseMap);
                if (bumpScale > 0f && urp)
                {
                    mat.SetTexture("_BumpMap", baseMap);
                    mat.SetFloat("_BumpScale", bumpScale);
                }
            }
            if (smoothMap != null && urp)
            {
                mat.SetTexture("_SmoothnessMap", smoothMap);
                mat.SetTexture("_MetallicGlossMap", smoothMap);
            }
            else
            {
                mat.SetFloat("_Smoothness", smoothness);
                mat.SetFloat("_Glossiness", smoothness);
            }
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_EnvMapIntensity", envIntensity);
            return mat;
        }

        private static void EnableEmission(Material mat, Color emissionColor, float intensity)
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", new Color(emissionColor.r * intensity, emissionColor.g * intensity, emissionColor.b * intensity, 1f));
        }

        private static void MakeTransparent(Material mat, bool doubleSided)
        {
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_AlphaClip", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            if (doubleSided) mat.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Off);
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        }

        private static Texture2D FinishTexture(string name, int size, Color[] pixels, bool srgb)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true, srgb)
            {
                name = name,
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
                anisoLevel = 8
            };
            tex.SetPixels(pixels);
            tex.Apply(true, false);
            return tex;
        }

        private static float Hash01(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)seed;
                h ^= (uint)x * 374761393u;
                h ^= (uint)y * 668265263u;
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFFu) * (1f / 16777216f);
            }
        }

        private static float Smooth01(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }

        private static float ValueNoise(float x, float y, int seed)
        {
            int xi = Mathf.FloorToInt(x);
            int yi = Mathf.FloorToInt(y);
            float xf = x - xi;
            float yf = y - yi;
            float u = xf * xf * (3f - 2f * xf);
            float v = yf * yf * (3f - 2f * yf);
            float a = Hash01(xi, yi, seed);
            float b = Hash01(xi + 1, yi, seed);
            float c = Hash01(xi, yi + 1, seed);
            float d = Hash01(xi + 1, yi + 1, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, u), Mathf.Lerp(c, d, u), v);
        }

        private static float Fbm(float x, float y, int seed, int octaves = 4)
        {
            float sum = 0f;
            float amp = 0.5f;
            float norm = 0f;
            for (int i = 0; i < octaves; i++)
            {
                sum += ValueNoise(x, y, seed + i * 101) * amp;
                norm += amp;
                x = x * 2.03f + 17.17f;
                y = y * 2.01f + 9.31f;
                amp *= 0.5f;
            }
            return sum / Mathf.Max(0.0001f, norm);
        }

        private static void MakeWallpaper(int size, out Texture2D colorMap, out Texture2D smoothMap)
        {
            var color = new Color[size * size];
            var smooth = new Color[size * size];
            const int seed = 4101;
            for (int y = 0; y < size; y++)
            {
                float v = y / (float)size * 3f; // текстура = 3м × 3м
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size * 3f;
                    float blotch = Fbm(u * 0.75f, v * 0.75f, seed);
                    float streak = Fbm(u * 3.2f, v * 0.32f, seed + 7);

                    Color c = Color.Lerp(Level0Palette.WallLight, Level0Palette.WallYellowLight, 0.35f + 0.35f * blotch);

                    // Мелкий повторяющийся паттерн в духе исходного фото: ромбы и точки.
                    float pu = u / 0.5f;
                    float pv = v / 0.5f;
                    float lx = (pu - Mathf.Floor(pu)) - 0.5f;
                    float ly = (pv - Mathf.Floor(pv)) - 0.5f;
                    float diamond = Mathf.Abs(lx) + Mathf.Abs(ly);
                    float motif = Smooth01((diamond - 0.30f) / 0.08f) * (1f - Smooth01((diamond - 0.40f) / 0.08f));
                    float dot = 1f - Smooth01((Mathf.Sqrt(lx * lx + ly * ly) - 0.055f) / 0.05f);
                    float pattern = Mathf.Clamp01(motif * 0.7f + dot * 0.55f);
                    c = Color.Lerp(c, Level0Palette.WallDeep, pattern * 0.38f);

                    // Швы полотен каждые 0.75м.
                    float seamU = u / 0.75f;
                    float seamDist = Mathf.Min(seamU - Mathf.Floor(seamU), 1f - (seamU - Mathf.Floor(seamU))) * 0.75f;
                    float seam = 1f - Smooth01(seamDist / 0.012f);
                    c = Color.Lerp(c, Level0Palette.DirtyOlive, seam * 0.35f);

                    // Потёки, низ у пола и тень у потолка.
                    c = Color.Lerp(c, Level0Palette.DirtyOlive, Smooth01((streak - 0.62f) / 0.25f) * 0.20f);
                    float bottom = 1f - Smooth01(v / 0.55f);
                    c = Color.Lerp(c, Level0Palette.RottenOlive, bottom * 0.34f);
                    float top = Smooth01((v - 2.45f) / 0.55f);
                    c = Color.Lerp(c, Level0Palette.DirtyOlive, top * 0.16f);

                    float grain = (Hash01(x, y, seed + 99) - 0.5f) * 0.07f;
                    c.r = Mathf.Clamp01(c.r + grain);
                    c.g = Mathf.Clamp01(c.g + grain);
                    c.b = Mathf.Clamp01(c.b + grain);
                    c.a = 1f;
                    color[y * size + x] = c;

                    float damp = Smooth01((blotch - 0.58f) / 0.2f) * 0.5f + bottom * 0.35f;
                    float sm = Mathf.Clamp(0.38f - damp * 0.16f + grain * 0.3f, 0.16f, 0.48f);
                    smooth[y * size + x] = new Color(0f, sm, 0f, 1f);
                }
            }
            colorMap = FinishTexture("Level0_Wallpaper_Albedo", size, color, true);
            smoothMap = FinishTexture("Level0_Wallpaper_Smoothness", size, smooth, false);
        }

        private static void MakeCarpet(int size, out Texture2D colorMap, out Texture2D smoothMap)
        {
            var color = new Color[size * size];
            var smooth = new Color[size * size];
            const int seed = 5202;
            for (int y = 0; y < size; y++)
            {
                float v = y / (float)size * 2f; // текстура = 2м × 2м, внутри две плитки по 1м
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size * 2f;
                    int tileX = Mathf.FloorToInt(u);
                    int tileY = Mathf.FloorToInt(v);
                    float tileTint = Hash01(tileX * 17 + 3, tileY * 31 + 5, seed);
                    float large = Fbm(u * 1.15f, v * 1.15f, seed);
                    Color c = Color.Lerp(Level0Palette.DirtyOlive, Level0Palette.CarpetAccent, 0.34f + 0.20f * tileTint + 0.42f * large);

                    // Петлевой ворс: высокочастотное зерно + короткие направленные волокна.
                    float fiber = Fbm(u * 85f, v * 20f, seed + 31, 2);
                    float grain = Hash01(x, y, seed + 77);
                    float shade = (fiber - 0.5f) * 0.22f + (grain - 0.5f) * 0.2f;
                    c.r = Mathf.Clamp01(c.r + shade);
                    c.g = Mathf.Clamp01(c.g + shade * 0.9f);
                    c.b = Mathf.Clamp01(c.b + shade * 0.72f);

                    // Стыки ковровой плитки.
                    float su = u - Mathf.Floor(u);
                    float sv = v - Mathf.Floor(v);
                    float seamDist = Mathf.Min(Mathf.Min(su, 1f - su), Mathf.Min(sv, 1f - sv));
                    float seam = 1f - Smooth01(seamDist / 0.012f);
                    c = Color.Lerp(c, Level0Palette.RottenOlive, seam * 0.30f);

                    // Влажное прожатие и тёмные пятна.
                    float damp = Smooth01((Fbm(u * 0.8f + 9f, v * 0.8f, seed + 5) - 0.55f) / 0.22f);
                    c = Color.Lerp(c, Level0Palette.RottenOlive, damp * 0.45f);

                    c.a = 1f;
                    color[y * size + x] = c;
                    float sm = Mathf.Clamp(0.07f + damp * 0.3f + (grain - 0.5f) * 0.03f, 0.03f, 0.45f);
                    smooth[y * size + x] = new Color(0f, sm, 0f, 1f);
                }
            }
            colorMap = FinishTexture("Level0_Carpet_Albedo", size, color, true);
            smoothMap = FinishTexture("Level0_Carpet_Smoothness", size, smooth, false);
        }

        private static Texture2D MakeCeiling(int size)
        {
            var pixels = new Color[size * size];
            const int seed = 6103;
            var rng = new Rng(seed);
            var centers = new Vector2[3];
            for (int i = 0; i < centers.Length; i++) centers[i] = new Vector2(rng.NextFloat(), rng.NextFloat());

            for (int y = 0; y < size; y++)
            {
                float v = y / (float)size * 1.2f; // текстура = 1.2м × 1.2м, внутри 2×2 плитки по 0.6м
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size * 1.2f;
                    int tileX = Mathf.FloorToInt(u / 0.6f);
                    int tileY = Mathf.FloorToInt(v / 0.6f);
                    float tint = Hash01(tileX * 13, tileY * 29, seed);
                    Color c = Color.Lerp(Level0Palette.CeilingGray, Level0Palette.CeilingCream, 0.35f + 0.5f * tint);

                    // Границы плиток.
                    float lu = (u / 0.6f) - Mathf.Floor(u / 0.6f);
                    float lv = (v / 0.6f) - Mathf.Floor(v / 0.6f);
                    float edgeDist = Mathf.Min(Mathf.Min(lu, 1f - lu), Mathf.Min(lv, 1f - lv)) * 0.6f;
                    float edge = 1f - Smooth01(edgeDist / 0.008f);
                    c = Color.Lerp(c, Level0Palette.MidGray, edge * 0.55f);

                    // Микропоры акустической плитки.
                    int cell = 9;
                    int cellX = x / cell;
                    int cellY = y / cell;
                    float px = x - cellX * cell;
                    float py = y - cellY * cell;
                    float jx = 1.5f + Hash01(cellX, cellY, seed + 4) * (cell - 3f);
                    float jy = 1.5f + Hash01(cellX + 40, cellY, seed + 8) * (cell - 3f);
                    float dx = px - jx;
                    float dy = py - jy;
                    if (dx * dx + dy * dy < 1.35f) c = Color.Lerp(c, Level0Palette.MidGray, 0.5f);

                    // Водяные кольца.
                    float ring = 0f;
                    Vector2 uv = new Vector2(x / (float)size, y / (float)size);
                    for (int i = 0; i < centers.Length; i++)
                    {
                        float d = Vector2.Distance(uv, centers[i]);
                        float dd = d - 0.21f;
                        ring += Mathf.Exp(-(dd * dd) / 0.0018f);
                    }
                    float ringMask = Hash01(tileX * 7 + 1, tileY * 13 + 2, seed + 44) > 0.45f ? 1f : 0.12f;
                    c = Color.Lerp(c, new Color(0.45f, 0.36f, 0.22f), Mathf.Clamp01(ring) * 0.20f * ringMask);

                    float grain = (Hash01(x, y, seed + 21) - 0.5f) * 0.045f;
                    c.r = Mathf.Clamp01(c.r + grain);
                    c.g = Mathf.Clamp01(c.g + grain);
                    c.b = Mathf.Clamp01(c.b + grain);
                    c.a = 1f;
                    pixels[y * size + x] = c;
                }
            }
            return FinishTexture("Level0_Ceiling_Albedo", size, pixels, true);
        }

        private static Texture2D MakeMold(int size)
        {
            var pixels = new Color[size * size];
            const int seed = 7104;
            for (int y = 0; y < size; y++)
            {
                float v = y / (float)size;
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float n = Fbm(u * 6f, v * 6f, seed);
                    float detail = Fbm(u * 26f, v * 26f, seed + 3);
                    float a = Smooth01((n - 0.58f) / 0.16f) * (0.30f + 0.60f * detail);
                    Color c = Color.Lerp(Level0Palette.RottenOlive, new Color(0.30f, 0.32f, 0.20f), detail);
                    c.a = Mathf.Clamp01(a * 0.58f);
                    pixels[y * size + x] = c;
                }
            }
            return FinishTexture("Level0_Mold_Alpha", size, pixels, true);
        }

        private static Texture2D MakeStain(int size)
        {
            var pixels = new Color[size * size];
            const int seed = 8105;
            for (int y = 0; y < size; y++)
            {
                float v = y / (float)size;
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    Vector2 d2 = new Vector2(u - 0.5f, (v - 0.55f) * 1.25f);
                    float r = d2.magnitude;
                    float wobble = Fbm(u * 7f, v * 7f, seed) * 0.09f;
                    float ring = 0.5f + 0.5f * Mathf.Sin((r + wobble) * 95f);
                    float falloff = 1f - Smooth01((r - 0.18f) / 0.32f);
                    float center = 1f - Smooth01((r - 0.05f) / 0.2f);
                    float breakup = 0.55f + 0.5f * Fbm(u * 9f, v * 9f, seed + 9);
                    float a = falloff * (0.15f + 0.22f * ring + 0.22f * center) * breakup;
                    Color c = Color.Lerp(new Color(0.24f, 0.18f, 0.1f), Level0Palette.RottenOlive, Fbm(u * 9f, v * 9f, seed + 2));
                    c.a = Mathf.Clamp01(a);
                    pixels[y * size + x] = c;
                }
            }
            return FinishTexture("Level0_Stain_Alpha", size, pixels, true);
        }

        private static Texture2D MakePuddleSmoothness(int size)
        {
            var pixels = new Color[size * size];
            const int seed = 9106;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float v = y / (float)size;
                    float streak = Fbm(u * 14f, v * 3f, seed);
                    float sm = Mathf.Clamp(0.82f + (streak - 0.5f) * 0.25f, 0.55f, 0.98f);
                    pixels[y * size + x] = new Color(0f, sm, 0f, 1f);
                }
            }
            return FinishTexture("Level0_Puddle_Smoothness", size, pixels, false);
        }
    }
}
