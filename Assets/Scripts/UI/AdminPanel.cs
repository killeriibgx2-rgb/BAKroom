using UnityEngine;
using UnityEngine.UI;
using BAKroom.Player;
using BAKroom.Entity;
using BAKroom.Audio;

namespace BAKroom.UI
{
    /// <summary>
    /// Админ-панель F1 внутри игры (не клиентские настройки графики/звука — они в Esc).
    /// Режимы: Год-мод, Призрак, отключение сущностей, отключение звука, отключение HUD,
    /// мгновенный подбор аккумулятора.
    /// </summary>
    public class AdminPanel : MonoBehaviour
    {
        public GameObject Panel;
        public Toggle GodToggle;
        public Toggle GhostToggle;
        public Toggle EntityToggle;
        public Toggle SoundToggle;
        public Toggle HudToggle;
        public Button RefillButton;

        private PlayerController _player;
        private Entity _entity;
        private HUD _hud;
        private AudioManager _audio;
        private bool _open;

        public void Init(PlayerController player, Entity entity, HUD hud, AudioManager audio)
        {
            _player = player;
            _entity = entity;
            _hud = hud;
            _audio = audio;

            GodToggle.onValueChanged.AddListener(v => _player.GodMode = v);
            GhostToggle.onValueChanged.AddListener(v => _entity.SetGhost(v));
            EntityToggle.onValueChanged.AddListener(v => _entity.SetEnabled(v));
            SoundToggle.onValueChanged.AddListener(v => _audio.SetMuted(!v));
            HudToggle.onValueChanged.AddListener(v => _hud.SetVisible(v));
            RefillButton.onClick.AddListener(() => _player.Flashlight?.Refill(100f));
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.F1))
                _open = !_open;

            if (_open)
            {
                Panel.SetActive(true);
                // При открытии панели разблокируем курсор — чтобы toggles были кликабельны
                Cursor.lockState = CursorLockMode.Unlocked;
                Cursor.visible = true;
                // R — быстрая подзарядка, чтобы не зависать в панели
                if (Input.GetKeyDown(KeyCode.R))
                    _player.Flashlight?.Refill(100f);
            }
            else if (Panel.activeSelf)
            {
                Panel.SetActive(false);
                _player.LockCursor();
            }
        }
    }
}
