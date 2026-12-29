using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using BAKroom;
using BAKroom.Core;

namespace BAKroom.UI
{
    /// <summary>
    /// Меню старта: выбор уровня качества (ультра/высокие/средние/низкие/карточные),
    /// режим респауна (на Level 0 или с начала урона), кнопка старта.
    /// Клиентские настройки графики/звука — в Esc, как договаривалось.
    /// </summary>
    public class StartMenu : MonoBehaviour
    {
        public GameObject Panel;
        public Button[] TierButtons;
        public Toggle RespawnAtStartToggle;
        public Toggle RespawnAtDamageToggle;
        public Button StartButton;

        private GameManager _game;
        private List<QualityTier.Tier> _tiers = new List<QualityTier.Tier>
        {
            QualityTier.Tier.Ultra,
            QualityTier.Tier.High,
            QualityTier.Tier.Medium,
            QualityTier.Tier.Low,
            QualityTier.Tier.Card
        };
        private int _selectedTier = 1; // по умолчанию — высокие

        private void Start()
        {
            RespawnAtStartToggle.onValueChanged.AddListener(v =>
            {
                if (v) RespawnAtDamageToggle.isOn = false;
            });
            RespawnAtDamageToggle.onValueChanged.AddListener(v =>
            {
                if (v) RespawnAtStartToggle.isOn = false;
            });
            RespawnAtStartToggle.isOn = true;

            for (int i = 0; i < TierButtons.Length && i < _tiers.Count; i++)
            {
                int idx = i;
                TierButtons[i].onClick.AddListener(() => SelectTier(idx));
            }
            SelectTier(_selectedTier);

            StartButton.onClick.AddListener(() => _game?.StartGame(_tiers[_selectedTier], RespawnAtStartToggle.isOn));
        }

        private void SelectTier(int idx)
        {
            _selectedTier = idx;
            for (int i = 0; i < TierButtons.Length; i++)
            {
                var btn = TierButtons[i];
                if (btn == null) continue;
                var colors = btn.GetComponent<Image>().colors;
                colors.highlightedColor = i == idx ? new Color(0.3f, 0.6f, 0.3f) : colors.highlightedColor;
                btn.GetComponent<Image>().colors = colors;
            }
        }

        public void Show()
        {
            Panel.SetActive(true);
            // Курсор нужен, чтобы кликать по меню
            Cursor.lockState = CursorLockMode.Unlocked;
            Cursor.visible = true;
        }

        public void Hide()
        {
            Panel.SetActive(false);
            if (GameManager.Instance != null) GameManager.Instance.Player?.LockCursor();
        }

        public void Init(GameManager game) => _game = game;
    }
}
