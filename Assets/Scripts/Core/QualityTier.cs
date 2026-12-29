using System;
using UnityEngine;

namespace BAKroom.Core
{
    /// <summary>
    /// Уровни качества по итогам опроса: ультра, высокие, средние, низкие, «карточные» для слабых ПК.
    /// Управляет тенями, дальностью света, отражениями, плотностью луж и звуком.
    /// Графика/звук как клиентские настройки — переключение также доступно в меню старта.
    /// </summary>
    public static class QualityTier
    {
        public enum Tier
        {
            Ultra,
            High,
            Medium,
            Low,
            Card
        }

        public static Tier Current { get; private set; } = Tier.High;

        /// <summary>Множитель дальности света помещений (фонарик не трогает).</summary>
        public static float LightRangeMultiplier { get; private set; } = 1f;

        /// <summary>Включить отражения (ReflectionProbe) в уровнях.</summary>
        public static bool ReflectionsEnabled { get; private set; } = true;

        /// <summary>Шансы и плотность луж (отражения на влажных поверхностях).</summary>
        public static float PuddleDensity { get; private set; } = 0.25f;

        /// <summary>Шанс дрожания света в помещении (давящая атмосфера).</summary>
        public static float FlickerBase { get; private set; } = 0.2f;

        public static void Apply(Tier tier)
        {
            Current = tier;
            switch (tier)
            {
                case Tier.Ultra:
                    QualitySettings.shadows = ShadowQuality.All;
                    QualitySettings.shadowDistance = 80f;
                    LightRangeMultiplier = 1.25f;
                    ReflectionsEnabled = true;
                    PuddleDensity = 0.4f;
                    FlickerBase = 0.25f;
                    break;
                case Tier.High:
                    QualitySettings.shadows = ShadowQuality.All;
                    QualitySettings.shadowDistance = 50f;
                    LightRangeMultiplier = 1f;
                    ReflectionsEnabled = true;
                    PuddleDensity = 0.25f;
                    FlickerBase = 0.2f;
                    break;
                case Tier.Medium:
                    QualitySettings.shadows = ShadowQuality.HardOnly;
                    QualitySettings.shadowDistance = 30f;
                    LightRangeMultiplier = 0.85f;
                    ReflectionsEnabled = true;
                    PuddleDensity = 0.15f;
                    FlickerBase = 0.18f;
                    break;
                case Tier.Low:
                    QualitySettings.shadows = ShadowQuality.SoftOnly;
                    QualitySettings.shadowDistance = 15f;
                    LightRangeMultiplier = 0.7f;
                    ReflectionsEnabled = false;
                    PuddleDensity = 0.08f;
                    FlickerBase = 0.15f;
                    break;
                case Tier.Card:
                    QualitySettings.shadows = ShadowQuality.None;
                    QualitySettings.shadowDistance = 0f;
                    LightRangeMultiplier = 0.55f;
                    ReflectionsEnabled = false;
                    PuddleDensity = 0.03f;
                    FlickerBase = 0.12f;
                    break;
            }
        }
    }
}
