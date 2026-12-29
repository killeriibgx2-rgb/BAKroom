using UnityEngine;
using UnityEngine.UI;
using BAKroom.Core;

namespace BAKroom.UI
{
    /// <summary>
    /// Главное меню и пауза (Esc): выбор графического режима и старт/продолжение.
    /// Интерфейс собирается кодом в рантайме, поэтому отдельная сцена не нужна —
    /// достаточно компонента Level0Bootstrap.
    /// </summary>
    public class StartMenu : MonoBehaviour
    {
        public GameObject Panel { get; private set; }
        public bool IsVisible => Panel != null && Panel.activeSelf;
        public QualityTier.Tier SelectedTier { get; private set; } = QualityTier.Current;

        private GameManager _game;
        private bool _wired;
        private Button[] _tierButtons;
        private Text _startButtonText;
        private Button _menuButton;
        private readonly QualityTier.Tier[] _tiers =
        {
            QualityTier.Tier.Ultra,
            QualityTier.Tier.High,
            QualityTier.Tier.Medium,
            QualityTier.Tier.Low,
            QualityTier.Tier.Card
        };
        private readonly string[] _tierLabels =
        {
            "Ultra — максимум",
            "High — качественно",
            "Medium — баланс",
            "Low — легче",
            "Card — слабый ноутбук"
        };

        private void Awake()
        {
            BuildUi();
            SelectTier(QualityTier.Current);
        }

        private void Start()
        {
            if (_game == null) _game = FindAnyObjectByType<GameManager>();
            Init(_game);
        }

        public void Init(GameManager game)
        {
            _game = game;
            if (_wired || game == null || _tierButtons == null) return;
            _wired = true;

            for (int i = 0; i < _tierButtons.Length; i++)
            {
                int idx = i;
                _tierButtons[idx].onClick.AddListener(() => SelectTier(_tiers[idx]));
            }
            WireMainButtons();
        }

        public void Show(bool pauseMode)
        {
            if (Panel == null) BuildUi();
            Panel.SetActive(true);
            if (_startButtonText != null) _startButtonText.text = pauseMode ? "Продолжить" : "Играть";
            if (_menuButton != null) _menuButton.gameObject.SetActive(pauseMode);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        public void Hide()
        {
            if (Panel != null) Panel.SetActive(false);
        }

        private Button _startButton;
        private bool _mainButtonsWired;

        private void WireMainButtons()
        {
            if (_mainButtonsWired) return;
            _mainButtonsWired = true;
            if (_startButton != null) _startButton.onClick.AddListener(() => _game?.StartOrResume());
            if (_menuButton != null) _menuButton.onClick.AddListener(() => _game?.ReturnToMainMenu());
        }

        private void SelectTier(QualityTier.Tier tier)
        {
            SelectedTier = tier;
            if (_tierButtons == null) return;
            for (int i = 0; i < _tierButtons.Length; i++)
            {
                var img = _tierButtons[i].GetComponent<Image>();
                if (img != null)
                {
                    img.color = _tiers[i] == tier ? new Color(0.48f, 0.39f, 0.16f, 1f) : new Color(0.13f, 0.125f, 0.1f, 1f);
                }
            }
        }

        private void BuildUi()
        {
            var rt = GetComponent<RectTransform>();
            if (rt != null)
            {
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
            }

            var overlay = CreateRect(transform, "Overlay", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var overlayImg = overlay.gameObject.AddComponent<Image>();
            overlayImg.color = new Color(0.035f, 0.033f, 0.025f, 0.82f);
            Panel = overlay.gameObject;

            var panel = CreateRect(overlay, "Panel", new Vector2(0.22f, 0.10f), new Vector2(0.78f, 0.90f), Vector2.zero, Vector2.zero);
            var panelImg = panel.gameObject.AddComponent<Image>();
            panelImg.color = new Color(0.075f, 0.07f, 0.045f, 0.97f);
            panelImg.raycastTarget = true;

            CreateText(panel, "BAKROOM", new Vector2(0.5f, 0.93f), 44, FontStyle.Bold, new Color(0.91f, 0.85f, 0.63f, 1f));
            CreateText(panel, "Level 0 — бесконечная генерация · глубже от центра темнее и хуже", new Vector2(0.5f, 0.865f), 16, FontStyle.Normal,
                new Color(0.72f, 0.68f, 0.55f, 1f));
            CreateText(panel, "Графический режим", new Vector2(0.5f, 0.79f), 18, FontStyle.Bold, new Color(0.82f, 0.77f, 0.58f, 1f));

            _tierButtons = new Button[_tiers.Length];
            for (int i = 0; i < _tiers.Length; i++)
            {
                float y = 0.705f - i * 0.082f;
                _tierButtons[i] = CreateButton(panel, _tierLabels[i], new Vector2(0.5f, y), new Vector2(360f, 62f));
            }

            _startButton = CreateButton(panel, "Играть", new Vector2(0.5f, 0.185f), new Vector2(320f, 64f), true);
            _startButtonText = _startButton.GetComponentInChildren<Text>(true);
            _menuButton = CreateButton(panel, "В главное меню", new Vector2(0.5f, 0.095f), new Vector2(320f, 52f));
            _menuButton.gameObject.SetActive(false);

            CreateText(panel, "WASD — движение · мышь — осмотр · Shift — бег · Ctrl/C — присед · F1 — админ · Esc — меню",
                new Vector2(0.5f, 0.035f), 14, FontStyle.Normal, new Color(0.62f, 0.58f, 0.47f, 1f));
        }

        private Button CreateButton(RectTransform parent, string label, Vector2 anchor, Vector2 size, bool accent = false)
        {
            var rect = CreateRect(parent, "Button_" + label, anchor, anchor, new Vector2(-size.x * 0.5f, -size.y * 0.5f), new Vector2(size.x * 0.5f, size.y * 0.5f));
            var img = rect.gameObject.AddComponent<Image>();
            img.color = accent ? new Color(0.42f, 0.34f, 0.14f, 1f) : new Color(0.13f, 0.125f, 0.1f, 1f);
            var btn = rect.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            var colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.12f, 1.08f, 0.92f, 1f);
            colors.pressedColor = new Color(0.72f, 0.66f, 0.5f, 1f);
            colors.selectedColor = Color.white;
            btn.colors = colors;

            var textRect = CreateRect(rect, "Label", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var txt = textRect.gameObject.AddComponent<Text>();
            txt.text = label;
            txt.fontSize = 19;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.color = new Color(0.93f, 0.89f, 0.74f, 1f);
            txt.raycastTarget = false;
            ApplyFont(txt);
            return btn;
        }

        private Text CreateText(RectTransform parent, string text, Vector2 anchor, int fontSize, FontStyle style, Color color)
        {
            var rect = CreateRect(parent, "Text", anchor, anchor,
                new Vector2(-420f, -24f), new Vector2(420f, 24f));
            var txt = rect.gameObject.AddComponent<Text>();
            txt.text = text;
            txt.fontSize = fontSize;
            txt.fontStyle = style;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.color = color;
            txt.raycastTarget = false;
            ApplyFont(txt);
            return txt;
        }

        private static Font _builtinFont;
        private static bool _builtinFontResolved;

        private static void ApplyFont(Text txt)
        {
            if (txt == null) return;
            if (!_builtinFontResolved)
            {
                _builtinFontResolved = true;
                // Unity 6 переименовал встроенный шрифт: запрос "Arial.ttf"
                // выбрасывает ArgumentException и убивал сборку меню.
                // Актуальное имя — LegacyRuntime.ttf; Arial оставлен запасным.
                try { _builtinFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } catch { }
                if (_builtinFont == null)
                {
                    try { _builtinFont = Resources.GetBuiltinResource<Font>("Arial.ttf"); } catch { }
                }
            }
            if (_builtinFont != null) txt.font = _builtinFont;
        }

        private static RectTransform CreateRect(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax,
            Vector2 offsetMin, Vector2 offsetMax)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
            return rect;
        }
    }
}
