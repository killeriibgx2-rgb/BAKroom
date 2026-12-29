using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace BAKroom.Core
{
    /// <summary>
    /// Графические режимы. «Card» — отдельный щадящий режим для слабого ноутбука:
    /// проект при этом не упрощается по контенту, просто отключаются самые дорогие
    /// эффекты (тени от ламп, realtime-отражения, дальняя генерация).
    /// На мощном железе выбираются High/Ultra тем же механизмом.
    /// </summary>
    public static class QualityTier
    {
        public enum Tier
        {
            Ultra = 0,
            High = 1,
            Medium = 2,
            Low = 3,
            Card = 4
        }

        private const string PlayerPrefKey = "BAKroom.QualityTier.v2";
        private static bool _hasApplied;

        public static Tier Current { get; private set; } = LoadSaved();

        public static event Action<Tier> Changed;

        public static float RenderScale { get; private set; } = 0.6f;
        public static float ShadowDistance { get; private set; }
        public static int ChunkRadius { get; private set; } = 1;
        public static int RealLightPool { get; private set; } = 5;
        public static int ShadowCastingLights { get; private set; }
        public static float LightSelectionRadius { get; private set; } = 16f;
        public static float LightRange { get; private set; } = 12f;
        public static bool ReflectionProbesEnabled { get; private set; }
        public static float ReflectionRefreshSeconds { get; private set; } = 2f;
        public static int TextureMipmapLimit { get; private set; } = 2;
        public static float FogDensity { get; private set; } = 0.026f;
        public static int MaxAdditionalLightsPerObject { get; private set; } = 2;

        private static Tier LoadSaved()
        {
            int saved = PlayerPrefs.GetInt(PlayerPrefKey, (int)Tier.Card);
            return Enum.IsDefined(typeof(Tier), saved) ? (Tier)saved : Tier.Card;
        }

        public static void Apply(Tier tier)
        {
            if (_hasApplied && tier == Current) return;
            _hasApplied = true;
            Current = tier;
            PlayerPrefs.SetInt(PlayerPrefKey, (int)tier);
            PlayerPrefs.Save();

            switch (tier)
            {
                case Tier.Ultra:
                    RenderScale = 1.15f;
                    ShadowDistance = 100f;
                    ChunkRadius = 4;
                    RealLightPool = 32;
                    ShadowCastingLights = 6;
                    LightSelectionRadius = 55f;
                    LightRange = 26f;
                    ReflectionProbesEnabled = true;
                    ReflectionRefreshSeconds = 0.35f;
                    TextureMipmapLimit = 0;
                    FogDensity = 0.007f;
                    MaxAdditionalLightsPerObject = 16;
                    break;
                case Tier.High:
                    RenderScale = 1f;
                    ShadowDistance = 70f;
                    ChunkRadius = 3;
                    RealLightPool = 20;
                    ShadowCastingLights = 4;
                    LightSelectionRadius = 42f;
                    LightRange = 22f;
                    ReflectionProbesEnabled = true;
                    ReflectionRefreshSeconds = 0.6f;
                    TextureMipmapLimit = 0;
                    FogDensity = 0.009f;
                    MaxAdditionalLightsPerObject = 12;
                    break;
                case Tier.Medium:
                    RenderScale = 0.9f;
                    ShadowDistance = 42f;
                    ChunkRadius = 3;
                    RealLightPool = 12;
                    ShadowCastingLights = 2;
                    LightSelectionRadius = 30f;
                    LightRange = 18f;
                    ReflectionProbesEnabled = true;
                    ReflectionRefreshSeconds = 1.2f;
                    TextureMipmapLimit = 0;
                    FogDensity = 0.012f;
                    MaxAdditionalLightsPerObject = 8;
                    break;
                case Tier.Low:
                    RenderScale = 0.75f;
                    ShadowDistance = 24f;
                    ChunkRadius = 2;
                    RealLightPool = 8;
                    ShadowCastingLights = 1;
                    LightSelectionRadius = 22f;
                    LightRange = 15f;
                    ReflectionProbesEnabled = false;
                    ReflectionRefreshSeconds = 2f;
                    TextureMipmapLimit = 1;
                    FogDensity = 0.018f;
                    MaxAdditionalLightsPerObject = 4;
                    break;
                default: // Card
                    RenderScale = 0.6f;
                    ShadowDistance = 0f;
                    ChunkRadius = 1;
                    RealLightPool = 5;
                    ShadowCastingLights = 0;
                    LightSelectionRadius = 16f;
                    LightRange = 12f;
                    ReflectionProbesEnabled = false;
                    ReflectionRefreshSeconds = 2f;
                    TextureMipmapLimit = 2;
                    FogDensity = 0.026f;
                    MaxAdditionalLightsPerObject = 2;
                    break;
            }

            ApplyToEngines();
            Changed?.Invoke(tier);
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

            QualitySettings.shadows = Current == Tier.Card ? UnityEngine.ShadowQuality.Disable : UnityEngine.ShadowQuality.All;
            QualitySettings.shadowDistance = ShadowDistance;
            QualitySettings.shadowResolution = Current <= Tier.High ? UnityEngine.ShadowResolution.High
                : Current == Tier.Medium ? UnityEngine.ShadowResolution.Medium : UnityEngine.ShadowResolution.Low;
            QualitySettings.pixelLightCount = Mathf.Max(2, RealLightPool);
            QualitySettings.globalTextureMipmapLimit = TextureMipmapLimit;
            QualitySettings.antiAliasing = Current == Tier.Ultra ? 8 : Current == Tier.Card ? 0 : 4;
            QualitySettings.lodBias = Current <= Tier.High ? 1.25f : 0.8f;

            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.30f, 0.27f, 0.20f, 1f);

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = FogDensity;
            RenderSettings.fogColor = new Color(0.16f, 0.145f, 0.105f, 1f);
        }
    }
}
