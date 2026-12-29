using UnityEngine;
using BAKroom.Audio;

namespace BAKroom.Player
{
    /// <summary>
    /// Фонарик на F: аккумулятор, дрожание света, экономия.
    /// Аккумуляторы находить в уровне — через пикап.
    /// </summary>
    public class Flashlight : MonoBehaviour
    {
        [Header("Батарея")]
        public float MaxBattery = 100f;
        public float DrainPerSecond = 1.8f;
        public float LowBatteryThreshold = 20f;

        private Light _light;
        private float _battery;
        private bool _on = true;

        public float Battery => _battery;
        public bool IsOn => _on;

        private void Awake()
        {
            _light = GetComponent<Light>();
            if (_light == null)
            {
                _light = gameObject.AddComponent<Light>();
                _light.type = LightType.Spot;
                _light.range = 22f;
                _light.spotAngle = 55f;
                _light.intensity = 6f;
                _light.shadows = LightShadows.None;
            }
            _battery = MaxBattery;
        }

        private void Update()
        {
            if (!_on) return;

            _battery -= DrainPerSecond * Time.deltaTime;
            if (_battery <= 0f)
            {
                _battery = 0f;
                _on = false;
                _light.enabled = false;
                return;
            }

            // Легкое дрожание — атмосфера
            float flicker = 1f;
            if (_battery < LowBatteryThreshold)
                flicker = 0.7f + 0.3f * Mathf.PerlinNoise(Time.time * 12f, 0f);
            _light.intensity = 6f * flicker;
        }

        public void Toggle()
        {
            if (_battery <= 0f && !_on) return;
            _on = !_on;
            _light.enabled = _on;
        }

        public void Refill(float amount)
        {
            _battery = Mathf.Min(MaxBattery, _battery + amount);
            if (_battery > 0f && !_on)
            {
                _on = true;
                _light.enabled = true;
            }
            AudioManager.Instance?.PlayBattery();
        }
    }
}
