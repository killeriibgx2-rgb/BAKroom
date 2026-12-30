using System.Collections.Generic;
using UnityEngine;
using BAKroom.Core;

namespace BAKroom.Level
{
    /// <summary>
    /// Палитра Level 0 в духе исходного фото и референсов: выцветший жёлтый,
    /// влажная горчица, тёмная оливка у пола. Текстуры берутся НЕ рисуются кодом:
    /// это CC0-наборы ambientCG (Carpet011, Wallpaper001A, OfficeCeiling001),
    /// лежащие в Assets/Resources/Textures/Surfaces. Сначала ищется 4K,
    /// потом 2K, потом 1K — апгрейд до 4K делается скриптом
    /// Tools/download_cc0_textures.py без правки кода. Если файла нет,
    /// материал падает в качественный одноцветный фолбэк с предупреждением в лог.
    /// </summary>
    public static class Level0Palette
    {
        public static readonly Color WallpaperTint = new Color(0.96f, 0.83f, 0.46f, 1f);
        public static readonly Color CarpetTint = new Color(1.0f, 0.97f, 0.88f, 1f);
        public static readonly Color CeilingTint = new Color(0.98f, 0.965f, 0.90f, 1f);
        public static readonly Color Baseboard = new Color(0.30f, 0.255f, 0.135f, 1f);
        public static readonly Color LampMetal = new Color(0.60f, 0.61f, 0.62f, 1f);
        public static readonly Color CeilingRail = new Color(0.78f, 0.78f, 0.76f, 1f);
        public static readonly Color TubeOnColor = new Color(1.0f, 0.96f, 0.86f, 1f);
        public static readonly Color TubeDeadColor = new Color(0.42f, 0.42f, 0.40f, 1f);
        public static readonly Color OutletPlastic = new Color(0.82f, 0.79f, 0.70f, 1f);
        public static readonly Color DarkSlot = new Color(0.05f, 0.045f, 0.035f, 1f);
        public static readonly Color CeilingStain = new Color(0.52f, 0.42f, 0.26f, 1f);
    }

    public sealed class Level0Materials : System.IDisposable
    {
        public Material Wallpaper;
        public Material Carpet;
        public Material CeilingTile;
        public Material CeilingRail;
        public Material Baseboard;
        public Material LampHousing;
        public Material TubeOn;
        public Material TubeDead;
        public Material Puddle;
        public Material WetCarpet;
        public Material CeilingStain;
        public Material OutletPlastic;
        public Material DarkSlot;

        private readonly List<Material> _ownedMaterials = new List<Material>();
        private readonly List<Texture2D> _loadedTextures = new List<Texture2D>();

        public static Level0Materials Load()
        {
            var mats = new Level0Materials();
            mats.BuildAll();
            return mats;
        }

        private void BuildAll()
        {
            Shader urp = Shader.Find("Universal Render Pipeline/Lit");
            ShaderFallbackWarn(urp);

            Texture2D wallpaperColor = LoadSurface("Wallpaper001A", "Color", true);
            Texture2D wallpaperNormal = LoadSurface("Wallpaper001A", "NormalGL", false);
            Texture2D carpetColor = LoadSurface("Carpet011", "Color", true);
            Texture2D carpetNormal = LoadSurface("Carpet011", "NormalGL", false);
            Texture2D ceilingColor = LoadSurface("OfficeCeiling001", "Color", true);
            Texture2D ceilingNormal = LoadSurface("OfficeCeiling001", "NormalGL", false);

            Wallpaper = MakeLit("Level0_Wallpaper", wallpaperColor, wallpaperNormal,
                Level0Palette.WallpaperTint, metallic: 0f, smoothness: 0.34f, bumpScale: 0.45f, envIntensity: 0.28f);
            Carpet = MakeLit("Level0_Carpet", carpetColor, carpetNormal,
                Level0Palette.CarpetTint, metallic: 0f, smoothness: 0.07f, bumpScale: 0.55f, envIntensity: 0.18f);
            CeilingTile = MakeLit("Level0_CeilingTile", ceilingColor, ceilingNormal,
                Level0Palette.CeilingTint, metallic: 0f, smoothness: 0.16f, bumpScale: 0.4f, envIntensity: 0.22f);

            Baseboard = MakeLit("Level0_Baseboard", null, null,
                Level0Palette.Baseboard, metallic: 0.05f, smoothness: 0.42f, bumpScale: 0f, envIntensity: 0.35f);
            CeilingRail = MakeLit("Level0_CeilingRail", null, null,
                Level0Palette.CeilingRail, metallic: 0.65f, smoothness: 0.45f, bumpScale: 0f, envIntensity: 0.6f);
            LampHousing = MakeLit("Level0_LampHousing", null, null,
                Level0Palette.LampMetal, metallic: 0.8f, smoothness: 0.5f, bumpScale: 0f, envIntensity: 0.7f);

            TubeOn = MakeLit("Level0_TubeOn", null, null,
                Level0Palette.TubeOnColor, metallic: 0f, smoothness: 0.35f, bumpScale: 0f, envIntensity: 0.4f);
            EnableEmission(TubeOn, new Color(1.0f, 0.93f, 0.76f, 1f), 2.8f);

            TubeDead = MakeLit("Level0_TubeDead", null, null,
                Level0Palette.TubeDeadColor, metallic: 0.1f, smoothness: 0.3f, bumpScale: 0f, envIntensity: 0.3f);

            Puddle = MakeLit("Level0_Puddle", null, null,
                new Color(0.045f, 0.052f, 0.038f, 0.9f), metallic: 0f, smoothness: 0.95f, bumpScale: 0f, envIntensity: 1.4f);
            MakeTransparent(Puddle);

            WetCarpet = MakeLit("Level0_WetCarpet", carpetColor, null,
                new Color(0.32f, 0.29f, 0.15f, 0.55f), metallic: 0f, smoothness: 0.55f, bumpScale: 0f, envIntensity: 0.5f);
            MakeTransparent(WetCarpet);

            CeilingStain = MakeLit("Level0_CeilingStain", ceilingColor, null,
                new Color(0.62f, 0.52f, 0.34f, 0.92f), metallic: 0f, smoothness: 0.5f, bumpScale: 0f, envIntensity: 0.1f);
            MakeTransparent(CeilingStain);

            OutletPlastic = MakeLit("Level0_Outlet", null, null,
                Level0Palette.OutletPlastic, metallic: 0f, smoothness: 0.35f, bumpScale: 0f, envIntensity: 0.3f);
            DarkSlot = MakeLit("Level0_DarkSlot", null, null,
                Level0Palette.DarkSlot, metallic: 0f, smoothness: 0.2f, bumpScale: 0f, envIntensity: 0.05f);

            ApplyAnisotropy(QualityTier.AnisotropyLevel);
            SetReflectionIntensity(QualityTier.ReflectionProbesEnabled ? 1f : 0.14f);
        }

        /// <summary>Ищет текстуру ambientCG по приоритету разрешений 4K → 2K → 1K в Resources.</summary>
        private Texture2D LoadSurface(string assetName, string kind, bool srgbExpected)
        {
            string[] resolutions = { "_4K-JPG_", "_2K-JPG_", "_1K-JPG_" };
            for (int i = 0; i < resolutions.Length; i++)
            {
                string path = "Textures/Surfaces/" + assetName + resolutions[i] + kind;
                var tex = Resources.Load<Texture2D>(path);
                if (tex != null)
                {
                    RegisterTexture(tex);
                    Debug.Log($"[BAKroom] Текстура {path} ({tex.width}x{tex.height})");
                    return tex;
                }
            }

            Debug.LogWarning($"[BAKroom] Не найдена текстура {assetName} ({kind}) ни в 4K, ни в 2K, ни в 1K. " +
                             "Запусти Tools/download_cc0_textures.py — материал уйдёт в одноцветный фолбэк.");
            return null;
        }

        private void RegisterTexture(Texture2D tex)
        {
            if (tex == null || _loadedTextures.Contains(tex)) return;
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.filterMode = FilterMode.Trilinear;
            _loadedTextures.Add(tex);
        }

        public void ApplyAnisotropy(int level)
        {
            level = Mathf.Clamp(level, 1, 16);
            for (int i = 0; i < _loadedTextures.Count; i++)
            {
                if (_loadedTextures[i] != null) _loadedTextures[i].anisoLevel = level;
            }
        }

        public void SetReflectionIntensity(float intensity)
        {
            if (Puddle != null) Puddle.SetFloat("_EnvMapIntensity", Mathf.Lerp(0.05f, 1.5f, Mathf.Clamp01(intensity)));
            if (WetCarpet != null) WetCarpet.SetFloat("_EnvMapIntensity", Mathf.Lerp(0.05f, 0.7f, Mathf.Clamp01(intensity)));
            if (Wallpaper != null) Wallpaper.SetFloat("_EnvMapIntensity", Mathf.Lerp(0.08f, 0.38f, Mathf.Clamp01(intensity)));
            if (Carpet != null) Carpet.SetFloat("_EnvMapIntensity", Mathf.Lerp(0.05f, 0.25f, Mathf.Clamp01(intensity)));
        }

        private Material MakeLit(string name, Texture2D baseMap, Texture2D normalMap, Color color,
            float metallic, float smoothness, float bumpScale, float envIntensity)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            bool urp = shader != null;
            if (shader == null) shader = Shader.Find("Standard");
            var mat = new Material(shader) { name = name };
            _ownedMaterials.Add(mat);
            mat.color = color;

            if (baseMap != null)
            {
                mat.SetTexture("_BaseMap", baseMap);
                mat.SetTexture("_MainTex", baseMap);
            }
            if (urp && normalMap != null)
            {
                mat.SetTexture("_BumpMap", normalMap);
                mat.SetFloat("_BumpScale", bumpScale);
            }

            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Glossiness", smoothness); // фолбэк для Standard
            mat.SetFloat("_EnvMapIntensity", envIntensity);
            return mat;
        }

        private static void EnableEmission(Material mat, Color emissionColor, float intensity)
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor",
                new Color(emissionColor.r * intensity, emissionColor.g * intensity, emissionColor.b * intensity, 1f));
        }

        private static void MakeTransparent(Material mat)
        {
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_AlphaClip", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        }

        private static void ShaderFallbackWarn(Shader urp)
        {
            if (urp == null)
            {
                Debug.LogWarning("[BAKroom] URP/Lit не найден, материалы делаются на Standard. " +
                                 "В билде добавь URP Lit в Always Included Shaders (это делает редактор-скрипт BootstrapLevel0).");
            }
        }

        public void Dispose()
        {
            for (int i = 0; i < _ownedMaterials.Count; i++)
            {
                if (_ownedMaterials[i] != null) Object.Destroy(_ownedMaterials[i]);
            }
            _ownedMaterials.Clear();
            _loadedTextures.Clear();
        }
    }
}
