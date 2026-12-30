using System.Collections.Generic;
using UnityEngine;
using BAKroom.Core;

namespace BAKroom.Level
{
    /// <summary>Детерминированная кривая неисправности лампы: одинаковый сид даёт одинаковое поведение.</summary>
    public static class FlickerCurve
    {
        public static float Evaluate(int seed, float phase, float time)
        {
            float t = time + phase * 17.13f;
            int mode = Mathf.Abs(seed) % 3;
            if (mode == 0)
            {
                int step = Mathf.FloorToInt(t * 14f);
                float n = Hash01(seed, step);
                if (n < 0.16f) return 0.07f;
                if (n < 0.27f) return 0.45f;
                return 1f;
            }
            if (mode == 1)
            {
                int step = Mathf.FloorToInt(t * 23f);
                float n = Hash01(seed + 777, step);
                float v = 0.74f + 0.26f * n;
                if (n > 0.94f) v *= 0.35f;
                return v;
            }
            float pulse = 0.5f + 0.5f * Mathf.Sin(t * 1.7f + phase * 6.2831f);
            int slowStep = Mathf.FloorToInt(t * 1.6f);
            float drop = Hash01(seed + 31337, slowStep) < 0.16f ? 0.14f : 1f;
            return Mathf.Clamp01((0.32f + 0.68f * pulse) * drop + 0.1f);
        }

        private static float Hash01(int a, int b)
        {
            unchecked
            {
                uint h = (uint)a;
                h ^= (uint)b * 668265263u;
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFFu) * (1f / 16777216f);
            }
        }
    }

    /// <summary>
    /// Трубки светятся все (эмиссия материалов), но настоящие источники света в сцене —
    /// ограниченный пул спотов. Риг назначает свет ближайшим живым светильникам вокруг
    /// игрока; тени — только нескольким самым близким и только если пресет их разрешает
    /// (на Potato пул без теней: свет есть, а цены теней нет).
    ///
    /// «Настоящая трассировка лучей» на железе без RT недоступна физически, поэтому
    /// реализм здесь покупается запечённым/плоским ambient-фолбэком, эмиссией трубок,
    /// bloom'ом и отражениями от reflection probe — это и есть фейк-RT для слабых машин.
    /// На Potatо всё это частично отключается пресетами, но картинка не рассыпается.
    /// </summary>
    public class Level0LightingRig : MonoBehaviour
    {
        private const int MaxPool = 32;

        private LevelGenerator _level;
        private Transform _player;
        private readonly Light[] _pool = new Light[MaxPool];
        private readonly LevelGenerator.PanelRecord[] _assigned = new LevelGenerator.PanelRecord[MaxPool];
        private readonly List<LevelGenerator.PanelRecord> _candidates = new List<LevelGenerator.PanelRecord>();

        private float _assignTimer;
        private int _assignedVersion = -1;
        private readonly Color _lightColor = new Color(0.95f, 0.91f, 0.81f, 1f);

        public int ActiveLightCount { get; private set; }

        private void Awake()
        {
            for (int i = 0; i < _pool.Length; i++)
            {
                var go = new GameObject("PooledSpot_" + i);
                go.transform.SetParent(transform, false);
                var light = go.AddComponent<Light>();
                light.type = LightType.Spot;
                light.renderMode = LightRenderMode.ForcePixel;
                light.spotAngle = 118f;
                light.innerSpotAngle = 78f;
                light.color = _lightColor;
                light.range = 20f;
                light.intensity = 0f;
                light.bounceIntensity = 0.2f;
                light.shadowBias = 0.02f;
                light.shadowNormalBias = 0.35f;
                light.shadows = LightShadows.None;
                light.enabled = false;
                _pool[i] = light;
            }
        }

        public void Init(LevelGenerator level, Transform player)
        {
            _level = level;
            _player = player;
            _assignTimer = 0f;
            Reassign();
        }

        public void RefreshNow()
        {
            _assignTimer = 0f;
            Reassign();
        }

        private void Update()
        {
            if (_level == null || _player == null) return;

            _assignTimer -= Time.deltaTime;
            if (_assignTimer <= 0f || _level.PanelsVersion != _assignedVersion)
            {
                _assignTimer = 0.18f;
                Reassign();
            }
            UpdateIntensities();
        }

        private void Reassign()
        {
            if (_level == null || _player == null) return;
            _assignedVersion = _level.PanelsVersion;

            int poolCount = Mathf.Min(MaxPool, QualityTier.RealLightPool);
            float radius = QualityTier.LightSelectionRadius;
            float radiusSq = radius * radius;
            Vector3 playerPos = _player.position;

            _candidates.Clear();
            var panels = _level.Panels;
            for (int i = 0; i < panels.Count; i++)
            {
                var p = panels[i];
                if (p.State == LevelGenerator.PanelState.Dead) continue;
                Vector3 d = p.Position - playerPos;
                if (d.sqrMagnitude <= radiusSq) _candidates.Add(p);
            }

            _candidates.Sort((a, b) => (a.Position - playerPos).sqrMagnitude.CompareTo((b.Position - playerPos).sqrMagnitude));

            ActiveLightCount = 0;
            for (int i = 0; i < _pool.Length; i++)
            {
                Light light = _pool[i];
                if (i < poolCount && i < _candidates.Count)
                {
                    var panel = _candidates[i];
                    _assigned[i] = panel;
                    light.transform.position = panel.Position;
                    light.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
                    light.color = _lightColor;
                    light.range = QualityTier.LightRange;
                    light.spotAngle = 118f;
                    light.innerSpotAngle = 78f;
                    light.shadows = i < QualityTier.ShadowCastingLights ? LightShadows.Soft : LightShadows.None;
                    light.shadowStrength = 0.72f;
                    light.enabled = true;
                    ActiveLightCount++;
                }
                else
                {
                    _assigned[i] = null;
                    light.enabled = false;
                    light.intensity = 0f;
                }
            }
        }

        private void UpdateIntensities()
        {
            for (int i = 0; i < _pool.Length; i++)
            {
                var panel = _assigned[i];
                if (panel == null || !_pool[i].enabled) continue;

                float v;
                if (panel.State == LevelGenerator.PanelState.Flicker)
                {
                    v = FlickerCurve.Evaluate(panel.Seed, panel.Phase, Time.time);
                }
                else
                {
                    v = 0.97f + 0.03f * Mathf.Sin(Time.time * 11f + panel.Phase * 39f);
                }
                _pool[i].intensity = 16f * panel.BaseIntensity * v;
            }
        }
    }
}
