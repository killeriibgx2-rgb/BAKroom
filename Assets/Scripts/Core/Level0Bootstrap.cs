using System.Text;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using BAKroom.Level;
using BAKroom.Player;

namespace BAKroom.Core
{
    /// <summary>
    /// Рантайм-сборка Level 0: игрок, генератор мира, пул света, постобработка и
    /// отладочный HUD создаются кодом. В редакторе достаточно пустой сцены с этим
    /// компонентом — её создаёт Assets/Editor/BootstrapLevel0.cs.
    ///
    /// Это первый рабочий срез после пересборки проекта: текстуры, объёмные стены/
    /// плинтусы/потолок/лампы, бесконечная генерация и ходьба. Меню, звук и сущности
    /// — следующие слои поверх этого каркаса, а не внутри него.
    /// </summary>
    public class Level0Bootstrap : MonoBehaviour
    {
        private static readonly Vector3 SpawnPoint = new Vector3(1.5f, 0.02f, 1.5f);
        private const float SpawnYaw = 20f;

        private bool _isFullscreen;
        private Vector2Int _windowedSize;

        private PlayerController _player;
        private LevelGenerator _level;
        private Level0LightingRig _lighting;
        private Bloom _bloom;
        private Text _hudText;
        private GameObject _pauseHint;
        private float _hudTimer;
        private readonly StringBuilder _hudBuilder = new StringBuilder(512);

        private void Awake()
        {
            QualityTier.Apply(QualityTier.Current);
            QualityTier.Changed += OnQualityChanged;
            CreatePostProcessing();

            _player = CreatePlayer();
            _player.ControlsEnabled = false;

            var worldGo = new GameObject("Level0World");
            _level = worldGo.AddComponent<LevelGenerator>();
            _level.Init(_player.transform);

            _lighting = worldGo.AddComponent<Level0LightingRig>();
            _lighting.Init(_level, _player.transform);

            CreateHud();
            LockCursor();
        }

        private void OnDestroy()
        {
            QualityTier.Changed -= OnQualityChanged;
        }

        private void Update()
        {
            if (GameInput.FullscreenTogglePressed()) ToggleFullscreen();

            bool locked = Cursor.lockState == CursorLockMode.Locked;

            if (GameInput.EscapePressed() && locked) UnlockCursor();
            if (!locked && GameInput.MouseClicked()) LockCursor();
            locked = Cursor.lockState == CursorLockMode.Locked;

            if (_player != null) _player.ControlsEnabled = locked;
            if (_pauseHint != null) _pauseHint.SetActive(!locked);

            if (locked)
            {
                if (GameInput.QualityCyclePressed()) QualityTier.CycleNext();
                if (GameInput.GhostTogglePressed() && _player != null)
                    _player.SetGhostMode(!_player.GhostMode);
                if (GameInput.ResetPressed() && _player != null)
                    _player.Teleport(SpawnPoint, SpawnYaw);
            }

            _hudTimer -= Time.deltaTime;
            if (_hudTimer <= 0f)
            {
                _hudTimer = 0.25f;
                RefreshHud();
            }
        }

        private void OnQualityChanged(QualityTier.Tier tier)
        {
            if (_bloom != null)
            {
                // Bloom — одна из самых дорогих пост-обработок на встройке, на Potato почти глушим.
                _bloom.intensity.value = tier switch
                {
                    QualityTier.Tier.Ultra => 0.42f,
                    QualityTier.Tier.High => 0.34f,
                    QualityTier.Tier.Medium => 0.26f,
                    QualityTier.Tier.Low => 0.18f,
                    _ => 0.10f
                };
            }
            if (_lighting != null) _lighting.RefreshNow();
        }

        /// <summary>
        /// Полный экран для собранной игры (F11 / Alt+Enter), безрамочный FullScreenWindow.
        /// В редакторе Screen.SetResolution ничего не делает — там фуллскрин делается
        /// максимизацией окна Game View (клавиша F при фокусе на Game, окно редактора на весь экран).
        /// </summary>
        private void ToggleFullscreen()
        {
            if (Application.isEditor) return;
            _isFullscreen = !_isFullscreen;
            if (_isFullscreen)
            {
                _windowedSize = new Vector2Int(Screen.width, Screen.height);
                Screen.SetResolution(Display.main.systemWidth, Display.main.systemHeight,
                    FullScreenMode.FullScreenWindow);
            }
            else
            {
                var size = _windowedSize.x > 0 ? _windowedSize : new Vector2Int(1280, 720);
                Screen.SetResolution(size.x, size.y, FullScreenMode.Windowed);
            }
        }

        private void LockCursor()
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        private void UnlockCursor()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private PlayerController CreatePlayer()
        {
            var root = new GameObject("Player");
            var cc = root.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.35f;
            cc.center = new Vector3(0f, 0.9f, 0f);
            cc.slopeLimit = 45f;
            cc.stepOffset = 0.35f;
            cc.skinWidth = 0.08f;

            var controller = root.AddComponent<PlayerController>();

            var headGo = new GameObject("Head");
            headGo.transform.SetParent(root.transform, false);
            headGo.transform.localPosition = new Vector3(0f, 1.58f, 0.08f);

            var cam = headGo.AddComponent<Camera>();
            cam.fieldOfView = 72f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 220f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.030f, 0.028f, 0.020f, 1f);

            var additional = headGo.AddComponent<UniversalAdditionalCameraData>();
            additional.renderPostProcessing = true;

            headGo.AddComponent<AudioListener>();

            controller.Head = headGo.transform;
            root.transform.position = SpawnPoint;
            controller.SetLookYaw(SpawnYaw, 0f);
            return controller;
        }

        private void CreatePostProcessing()
        {
            var go = new GameObject("PostProcessingVolume");
            var volume = go.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 10f;

            var profile = ScriptableObject.CreateInstance<VolumeProfile>();

            var tone = profile.Add<Tonemapping>(true);
            tone.mode.overrideState = true;
            tone.mode.value = TonemappingMode.ACES;

            _bloom = profile.Add<Bloom>(true);
            _bloom.threshold.overrideState = true;
            _bloom.threshold.value = 0.9f;
            _bloom.intensity.overrideState = true;
            _bloom.intensity.value = 0.3f;
            _bloom.scatter.overrideState = true;
            _bloom.scatter.value = 0.55f;

            var vignette = profile.Add<Vignette>(true);
            vignette.intensity.overrideState = true;
            vignette.intensity.value = 0.32f;
            vignette.smoothness.overrideState = true;
            vignette.smoothness.value = 0.78f;

            var color = profile.Add<ColorAdjustments>(true);
            color.contrast.overrideState = true;
            color.contrast.value = 6f;
            color.saturation.overrideState = true;
            color.saturation.value = -8f;
            color.postExposure.overrideState = true;
            color.postExposure.value = 0.12f;

            volume.sharedProfile = profile;
        }

        private void CreateHud()
        {
            var canvasGo = new GameObject("DebugCanvas", typeof(Canvas));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);

            Font font = Font.CreateDynamicFontFromOSFont(new[] { "Arial", "DejaVu Sans", "Liberation Sans" }, 16);

            var hudGo = new GameObject("DebugHud", typeof(RectTransform));
            hudGo.transform.SetParent(canvasGo.transform, false);
            _hudText = hudGo.AddComponent<Text>();
            _hudText.font = font;
            _hudText.fontSize = 16;
            _hudText.color = new Color(1f, 0.95f, 0.8f, 0.92f);
            _hudText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _hudText.verticalOverflow = VerticalWrapMode.Overflow;
            var rt = hudGo.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(12f, -12f);
            rt.sizeDelta = new Vector2(640f, 220f);

            // Точка прицела по центру.
            var dotGo = new GameObject("Crosshair", typeof(RectTransform));
            dotGo.transform.SetParent(canvasGo.transform, false);
            var dot = dotGo.AddComponent<Image>();
            dot.color = new Color(1f, 1f, 1f, 0.55f);
            var drt = dotGo.GetComponent<RectTransform>();
            drt.anchorMin = drt.anchorMax = new Vector2(0.5f, 0.5f);
            drt.pivot = new Vector2(0.5f, 0.5f);
            drt.sizeDelta = new Vector2(3f, 3f);

            var hintGo = new GameObject("PauseHint", typeof(RectTransform));
            hintGo.transform.SetParent(canvasGo.transform, false);
            var hint = hintGo.AddComponent<Text>();
            hint.font = font;
            hint.fontSize = 28;
            hint.alignment = TextAnchor.MiddleCenter;
            hint.color = new Color(1f, 0.95f, 0.8f, 0.95f);
            hint.text = "Клик — продолжить\nEsc — отпустить курсор";
            var hrt = hintGo.GetComponent<RectTransform>();
            hrt.anchorMin = hrt.anchorMax = new Vector2(0.5f, 0.5f);
            hrt.pivot = new Vector2(0.5f, 0.5f);
            hrt.sizeDelta = new Vector2(700f, 120f);
            _pauseHint = hintGo;
            _pauseHint.SetActive(false);

            RefreshHud();
        }

        private void RefreshHud()
        {
            if (_hudText == null || _player == null) return;
            var b = _hudBuilder;
            b.Clear();
            Vector3 p = _player.transform.position;
            int fps = Time.deltaTime > 0f ? Mathf.RoundToInt(1f / Time.deltaTime) : 0;
            b.AppendLine("BAKroom — Level 0 (сборка заново: текстуры/стены/генерация/ходьба)");
            b.Append($"Пресет: {QualityTier.Current}  |  FPS: {fps}  |  RenderScale: {QualityTier.RenderScale:0.00}  |  Текстуры: мип-лимит {QualityTier.TextureMipmapLimit}");
            b.AppendLine();
            b.Append($"Позиция: {p.x:0.0}, {p.y:0.0}, {p.z:0.0}  |  От спауна: {_player.DistanceFromOrigin:0} м");
            b.AppendLine();
            if (_level != null)
                b.Append($"Чанков загружено: {_level.LoadedChunkCount}, в очереди: {_level.PendingChunkCount}");
            b.AppendLine();
            if (_lighting != null)
                b.Append($"Живых источников света: {_lighting.ActiveLightCount}");
            b.AppendLine();
            if (_player.GhostMode) b.AppendLine("РЕЖИМ ПРИЗРАКА (F8 — выключить)");
            b.Append("WASD — движение • Мышь — камера • Shift — спринт • Ctrl/C — присед • Пробел — прыжок");
            b.AppendLine();
            b.Append("F1 — граф. пресет • F11 — полный экран • F8 — полёт • R — к спауну • Esc — курсор");
            _hudText.text = b.ToString();
        }
    }
}
