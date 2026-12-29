using UnityEngine;
using UnityEngine.UI;
using BAKroom.Player;
using BAKroom.Entity;
using BAKroom.Audio;

namespace BAKroom.UI
{
    /// <summary>
    /// Минимальный HUD: индикатор батареи фонаря, предупреждение о сущности,
    /// вспышка при уроне. Всё остальное скрыто для атмосферы.
    /// </summary>
    public class HUD : MonoBehaviour
    {
        [Header("Элементы")]
        public Image BatteryFill;
        public Text BatteryText;
        public Image EntityWarning;
        public Image DamageFlash;
        public Text DepthText;

        private PlayerController _player;
        private Entity _entity;
        private float _damageFade;

        public void Init(PlayerController player, Entity entity)
        {
            _player = player;
            _entity = entity;
        }

        public void SetVisible(bool visible)
        {
            gameObject.SetActive(visible);
        }

        private void Update()
        {
            if (_player == null) return;

            if (_player.Flashlight != null)
            {
                float pct = Mathf.Clamp01(_player.Flashlight.Battery / _player.Flashlight.MaxBattery);
                if (BatteryFill != null) BatteryFill.fillAmount = pct;
                if (BatteryText != null)
                    BatteryText.text = Mathf.RoundToInt(pct * 100f) + "%";
            }

            if (_entity != null && EntityWarning != null)
            {
                float near = _entity.AlertLevel;
                EntityWarning.color = new Color(1f, 0.2f, 0.2f, Mathf.Clamp01(near * 1.5f));
                AudioManager.Instance?.UpdateHeartbeat(near > 0.2f, near);
            }

            if (_player.RecentlyDamaged)
                _damageFade = Mathf.Min(1f, _damageFade + Time.deltaTime * 3f);
            else
                _damageFade = Mathf.Max(0f, _damageFade - Time.deltaTime * 2f);

            if (DamageFlash != null)
                DamageFlash.color = new Color(0.7f, 0.05f, 0.05f, _damageFade * 0.6f);
        }
    }
}
