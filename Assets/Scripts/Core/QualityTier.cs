using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace BAKroom.Core
{
    /// <summary>
    /// Графические пресеты BAKroom: Potato / Low / Medium / High / Ultra.
    ///
    /// Potato — не «урезанная игра», а тот же мир, отрендеренный дешевле всех:
    /// четверть разрешения текстур, рендер вполсилы, тени и realtime-отражения
    /// выключены, живые источники света — только несколько ближайших.
    /// Целевое железо Potato — старый ноутбук со встроенной графикой
    /// (Intel HD/UHD/Iris, Radeon Graphics/Vega): памяти у встройки нет
    /// отдельной, поэтому текстуры и постобработка для неё дороже всего.
    ///
    /// Пресет — только база. Разрешение текстур и масштаб рендера можно
    /// переопределить отдельно (OverrideTexture... / OverrideRenderScale...):
    /// движок обязан оставаться играбельным при любом сочетании «включено/выключено»,
    /// поэтому у дорогих эффектов всегда есть дешёвый фолбэк, а не чёрный экран.
    /// </summary>
    public static class QualityTier
    {
        public enum Tier
        {
            Potato = 0,
            Low = 1,
            Medium = 2,
            High = 3,
            Ultra = 4,
            Custom = 5
        }

        private const string PlayerPrefKey = "BAKroom.QualityTier.v3";

        private static bool _hasApplied;

        public static Tier Current { get; private set; } = DetectDefault();

        public static event Action<Tier> Changed;

        public static float RenderScale { get; private set; } = 0.55f;
        public static float ShadowDistance { get; private set; }
        public static int ChunkRadius { get; private set; } = 1;
        public static int RealLightPool { get; private set; } = 4;
        public static int ShadowCastingLights { get; private set; }
        public static float LightSelectionRadius { get; private set; } = 15f;
        public static float LightRange { get; private set; } = 11f;
        public static bool ReflectionProbesEnabled { get; private set; }
        public static float ReflectionRefreshSeconds { get; private set; } = 2f;

        /// <summary>
        /// Лимит мипмапов текстур: 0 — полный размер, 1 — 1/2, 2 — 1/4, 3 — 1/8.
        /// </summary>
        public static int TextureMipmapLimit { get; private set; } = 2;

        public static float FogDensity { get; private set; } = 0.024f;
        public static int MaxAdditionalLightsPerObject { get; private set; } = 2;
        public static int AnisotropyLevel { get; private set; } = 1;

        /// <summary>
        /// Первый запуск без сохранённого выбора: встроенная графика — сразу Potato.
        /// </summary>
        private static Tier DetectDefault()
        {
            int saved = PlayerPrefs.GetInt(PlayerPrefKey, -1);
            if (saved >= 0 && saved <= (int)Tier.Ultra && Enum.IsDefined(typeof(Tier), saved))
                return (Tier)saved;

            string gpu = (SystemInfo.graphicsDeviceName ?? string.Empty).ToLowerInvariant();
            bool integrated =
                gpu.Contains("intel") ||
                gpu.Contains("radeon graphics") ||
                gpu.Contains("radeon(tm) graphics") ||
                gpu.Contains("radeon vega") ||
                gpu.Contains("vega") ||
                gpu.Contains("apple");
            return integrated ? Tier.Potato : Tier.Medium;
        }

        public static void Apply(Tier tier)
        {
            if (tier == Tier.Custom) throw new ArgumentOutOfRangeException(nameof(tier),
                "Custom — не пресет, а состояние после ручной правки параметров.");
            if (_hasApplied && tier == Current) return;
            _hasApplied = true;
            Current = tier;
            PlayerPrefs.SetInt(PlayerPrefKey, (int)tier);
            PlayerPrefs.Save();

            switch (tier)
            {
                case Tier.Ultra:
                    RenderScale = 1.0f;
                    ShadowDistance = 85f;
                    ChunkRadius = 3;
                    RealLightPool = 28;
                    ShadowCastingLights = 6;
                    LightSelectionRadius = 52f;
                    LightRange = 26f;
                    ReflectionProbesEnabled = true;
                    ReflectionRefreshSeconds = 0.35f;
                    TextureMipmapLimit = 0;
                    FogDensity = 0.007f;
                    MaxAdditionalLightsPerObject = 16;
                    AnisotropyLevel = 16;
                    break;
                case Tier.High:
                    RenderScale = 1.0f;
                    ShadowDistance = 60f;
                    ChunkRadius = 3;
                    RealLightPool = 20;
                    ShadowCastingLights = 4;
                    LightSelectionRadius = 42f;
                    LightRange = 22f;
                    ReflectionProbesEnabled = true;
                    ReflectionRefreshSeconds = 0.8f;
                    TextureMipmapLimit = 0;
                    FogDensity = 0.010f;
                    MaxAdditionalLightsPerObject = 12;
                    AnisotropyLevel = 16;
                    break;
                case Tier.Medium:
                    RenderScale = 0.85f;
                    ShadowDistance = 36f;
                    ChunkRadius = 2;
                    RealLightPool = 12;
                    ShadowCastingLights = 2;
                    LightSelectionRadius = 30f;
                    LightRange = 18f;
                    ReflectionProbesEnabled = true;
                    ReflectionRefreshSeconds = 1.5f;
                    TextureMipmapLimit = 0;
                    FogDensity = 0.014f;
                    MaxAdditionalLightsPerObject = 8;
                    AnisotropyLevel = 8;
                    break;
                case Tier.Low:
                    RenderScale = 0.7f;
                    ShadowDistance = 18f;
                    ChunkRadius = 2;
                    RealLightPool = 6;
                    ShadowCastingLights = 1;
                    LightSelectionRadius = 22f;
                    LightRange = 15f;
                    ReflectionProbesEnabled = false;
                    ReflectionRefreshSeconds = 2f;
                    TextureMipmapLimit = 1;
                    FogDensity = 0.018f;
                    MaxAdditionalLightsPerObject = 4;
                    AnisotropyLevel = 4;
                    break;
                default: // Potato
                    RenderScale = 0.55f;
                    ShadowDistance = 0f;
                    ChunkRadius = 1;
                    RealLightPool = 4;
                    ShadowCastingLights = 0;
                    LightSelectionRadius = 15f;
                    LightRange = 11f;
                    ReflectionProbesEnabled = false;
                    ReflectionRefreshSeconds = 2f;
                    TextureMipmapLimit = 2;
                    FogDensity = 0.024f;
                    MaxAdditionalLightsPerObject = 2;
                    AnisotropyLevel = 1;
                    break;
            }

            ApplyToEngines();
            Changed?.Invoke(tier);
        }

        /// <summary>Следующий пресет по кругу (F1 в отладочном HUD). Custom после цикла возвращается к Potato.</summary>
        public static void CycleNext()
        {
            int next = Current == Tier.Custom ? 0 : ((int)Current + 1) % 5;
            Apply((Tier)next);
        }

        /// <summary>
        /// Ручное переопределение разрешения текстур (0=Full, 1=1/2, 2=1/4, 3=1/8).
        /// Работает при любом пресете; текущий пресет при этом становится Custom.
        /// </summary>
        public static void OverrideTextureMipmapLimit(int limit)
        {
            limit = Mathf.Clamp(limit, 0, 3);
            if (limit == TextureMipmapLimit && _hasApplied) return;
            TextureMipmapLimit = limit;
            MarkCustom();
            QualitySettings.globalTextureMipmapLimit = limit;
        }

        /// <summary>Ручное переопределение масштаба рендера (0.4–1.5).</summary>
        public static void OverrideRenderScale(float scale)
        {
            scale = Mathf.Clamp(scale, 0.4f, 1.5f);
            if (Mathf.Approximately(scale, RenderScale) && _hasApplied) return;
            RenderScale = scale;
            MarkCustom();
            var urp = GraphicsSettings.defaultRenderPipeline as UniversalRenderPipelineAsset;
            if (urp != null) urp.renderScale = scale;
        }

        private static void MarkCustom()
        {
            _hasApplied = true;
            Current = Tier.Custom;
            Changed?.Invoke(Current);
        }

        private static void ApplyToEngines()
        {
            var urp = GraphicsSettings.defaultRenderPipeline as UniversalRenderPipelineAsset;
            if (urp != null)
            {
                urp.renderScale = RenderScale;
                urp.shadowDistance = ShadowDistance;
                urp.maxAdditionalLightsCount = MaxAdditionalLightsPerObject;
            }

            QualitySettings.shadows = ShadowCastingLights > 0
                ? UnityEngine.ShadowQuality.All
                : UnityEngine.ShadowQuality.Disable;
            QualitySettings.shadowDistance = ShadowDistance;
            QualitySettings.shadowResolution =
                Current == Tier.Ultra ? UnityEngine.ShadowResolution.VeryHigh :
                Current == Tier.High ? UnityEngine.ShadowResolution.High :
                Current == Tier.Medium ? UnityEngine.ShadowResolution.Medium :
                UnityEngine.ShadowResolution.Low;
            QualitySettings.pixelLightCount = Mathf.Max(2, RealLightPool);
            QualitySettings.globalTextureMipmapLimit = TextureMipmapLimit;
            QualitySettings.antiAliasing = Current == Tier.Ultra ? 8 : Current == Tier.Potato ? 0 : 4;
            QualitySettings.lodBias = Current >= Tier.High ? 1.25f : 0.8f;
            QualitySettings.anisotropicFiltering = AnisotropyLevel > 1
                ? UnityEngine.AnisotropicFiltering.ForceEnable
                : UnityEngine.AnisotropicFiltering.Disable;

            // Базовый фолбэк-свет на случай, когда настоящих ламп рядом нет:
            // плоский тёплый ambient не даёт стенам уйти в чистый чёрный.
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.36f, 0.32f, 0.235f, 1f);

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = FogDensity;
            RenderSettings.fogColor = new Color(0.23f, 0.20f, 0.135f, 1f);
        }
    }
}
