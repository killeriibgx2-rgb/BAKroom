using UnityEngine;
using BAKroom.Core;
using BAKroom.Level;

namespace BAKroom.UI
{
    /// <summary>
    /// Админ-панель на F1 (IMGUI, только для разработки/отладки):
    /// ghost-полёт, скорость, заморозка мигания, графические режимы, телепорты в глубину,
    /// пересоздание мира и отладочная информация.
    /// </summary>
    public class AdminPanel : MonoBehaviour
    {
        public bool IsOpen { get; private set; }

        private GameManager _game;
        private Rect _windowRect = new Rect(18f, 18f, 380f, 560f);
        private GUIStyle _labelStyle;
        private bool _showDebug = true;
        private bool _freezeFlicker;
        private bool _soundOn = true;
        private float _fps;
        private float _fpsAccum;
        private int _fpsFrames;
        private float _fpsTimer;

        public void Init(GameManager game)
        {
            _game = game;
        }

        public void SetOpen(bool open)
        {
            IsOpen = open;
        }

        public void Close()
        {
            SetOpen(false);
        }

        private void Update()
        {
            _fpsAccum += Time.unscaledDeltaTime;
            _fpsFrames++;
            _fpsTimer += Time.unscaledDeltaTime;
            if (_fpsTimer >= 0.5f)
            {
                _fps = _fpsFrames / Mathf.Max(0.0001f, _fpsAccum);
                _fpsAccum = 0f;
                _fpsFrames = 0;
                _fpsTimer = 0f;
            }

            if (Input.GetKeyDown(KeyCode.F1)) SetOpen(!IsOpen);
        }

        private void OnGUI()
        {
            EnsureStyles();

            if (_showDebug && _game != null && _game.Player != null && !_game.MenuVisible)
            {
                GUI.Label(new Rect(12f, 12f, 420f, 96f), BuildDebugText(), _labelStyle);
            }

            if (!IsOpen) return;
            _windowRect = GUILayout.Window(101, _windowRect, DrawWindow, "BAKroom Admin — F1");
        }

        private void DrawWindow(int id)
        {
            var player = _game != null ? _game.Player : null;
            var level = _game != null ? _game.Level : null;

            GUILayout.Label(BuildDebugText(), _labelStyle);
            GUILayout.Space(6f);

            if (player != null)
            {
                bool ghost = GUILayout.Toggle(player.GhostMode, "Призрак / полёт (ghost)");
                if (ghost != player.GhostMode) player.SetGhostMode(ghost);

                float speed = player.MoveSpeedMultiplier;
                float newSpeed = GUILayout.HorizontalSlider(speed, 0.5f, 6f);
                if (!Mathf.Approximately(newSpeed, speed)) player.MoveSpeedMultiplier = newSpeed;
                GUILayout.Label("Скорость перемещения: " + newSpeed.ToString("0.0") + "x");
            }

            _freezeFlicker = GUILayout.Toggle(_freezeFlicker, "Заморозить мигание ламп");
            Level0LightingRig.FreezeFlicker = _freezeFlicker;

            GUILayout.Space(6f);
            GUILayout.Label("Графический режим:");
            string[] labels = { "Ultra", "High", "Medium", "Low", "Card" };
            int selected = (int)QualityTier.Current;
            int newSelected = GUILayout.Toolbar(selected, labels);
            if (newSelected != selected) QualityTier.Apply((QualityTier.Tier)newSelected);

            GUILayout.Space(6f);
            GUILayout.Label("Телепорт по глубине (на восток от центра):");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Центр")) Teleport(0f);
            if (GUILayout.Button("+75 м")) Teleport(75f);
            if (GUILayout.Button("+200 м")) Teleport(200f);
            if (GUILayout.Button("+500 м")) Teleport(500f);
            GUILayout.EndHorizontal();

            GUILayout.Space(6f);
            GUILayout.Label("Мир: seed " + (level != null ? level.WorldSeed.ToString() : "?"));
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Пересоздать мир") && level != null) level.RebuildAll(level.WorldSeed);
            if (GUILayout.Button("Новый сид") && level != null) level.RebuildAll(Random.Range(1, int.MaxValue));
            GUILayout.EndHorizontal();

            GUILayout.Space(6f);
            bool sound = GUILayout.Toggle(_soundOn, "Звук");
            if (sound != _soundOn)
            {
                _soundOn = sound;
                if (_game != null && _game.Audio != null) _game.Audio.SetMuted(!_soundOn);
            }
            _showDebug = GUILayout.Toggle(_showDebug, "Отладочная плашка");

            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Закрыть (F1)")) SetOpen(false);

            GUI.DragWindow();
        }

        private void Teleport(float distanceEast)
        {
            if (_game == null || _game.Player == null) return;
            _game.Player.Teleport(new Vector3(distanceEast, 0.5f, 0f), 90f);
        }

        private string BuildDebugText()
        {
            if (_game == null || _game.Player == null) return "FPS: " + _fps.ToString("0");
            var level = _game.Level;
            var lighting = _game.Lighting;
            Vector3 pos = _game.Player.transform.position;
            float degradation = level != null ? level.DegradationAt(pos) : 0f;
            return "FPS " + _fps.ToString("0")
                   + " | pos " + pos.x.ToString("0") + ", " + pos.z.ToString("0")
                   + " | от центра " + _game.Player.DistanceFromOrigin.ToString("0") + " м"
                   + "\nглубина " + degradation.ToString("0.00")
                   + " | чанки " + (level != null ? level.LoadedChunkCount.ToString() : "?")
                   + " | свет " + (lighting != null ? lighting.ActiveLightCount.ToString() : "?")
                   + " | " + QualityTier.Current;
        }

        private void EnsureStyles()
        {
            if (_labelStyle != null) return;
            _labelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                richText = false
            };
            _labelStyle.normal.textColor = new Color(0.92f, 0.89f, 0.76f, 1f);
        }
    }
}
