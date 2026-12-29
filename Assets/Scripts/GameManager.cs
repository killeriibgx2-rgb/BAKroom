using UnityEngine;
using BAKroom.Audio;
using BAKroom.Core;
using BAKroom.Level;
using BAKroom.Player;
using BAKroom.UI;

namespace BAKroom
{
    /// <summary>
    /// Состояния приложения первого среза: главное меню/пауза и игра.
    /// Выхода на следующий уровень пока нет — Esc возвращает в меню.
    /// </summary>
    public class GameManager : MonoBehaviour
    {
        public static GameManager Instance { get; private set; }

        public PlayerController Player;
        public LevelGenerator Level;
        public Level0LightingRig Lighting;
        public AudioManager Audio;
        public StartMenu Menu;
        public AdminPanel Admin;

        public bool IsPlaying { get; private set; }
        public bool MenuVisible => Menu != null && Menu.IsVisible;

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
        }

        private void Start()
        {
            if (Player == null) Player = FindFirstObjectByType<PlayerController>();
            if (Level == null) Level = FindFirstObjectByType<LevelGenerator>();
            if (Lighting == null) Lighting = FindFirstObjectByType<Level0LightingRig>();
            if (Audio == null) Audio = FindFirstObjectByType<AudioManager>();
            if (Menu == null) Menu = FindFirstObjectByType<StartMenu>();
            if (Admin == null) Admin = FindFirstObjectByType<AdminPanel>();

            if (Menu != null) Menu.Init(this);
            if (Admin != null) Admin.Init(this);
            if (Player != null) Player.ControlsEnabled = false;
            if (Menu != null) Menu.Show(false);
            IsPlaying = false;
        }

        public void Bind(PlayerController player, LevelGenerator level, Level0LightingRig lighting,
            AudioManager audio, StartMenu menu, AdminPanel admin)
        {
            Player = player;
            Level = level;
            Lighting = lighting;
            Audio = audio;
            Menu = menu;
            Admin = admin;
        }

        public void StartOrResume()
        {
            if (Menu != null) QualityTier.Apply(Menu.SelectedTier);
            if (Admin != null) Admin.Close();
            if (Menu != null) Menu.Hide();
            IsPlaying = true;
            if (Player != null) Player.ControlsEnabled = true;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        public void OpenPause()
        {
            if (!IsPlaying) return;
            IsPlaying = false;
            if (Player != null) Player.ControlsEnabled = false;
            if (Menu != null) Menu.Show(true);
        }

        public void ReturnToMainMenu()
        {
            IsPlaying = false;
            if (Admin != null) Admin.Close();
            if (Player != null)
            {
                Player.SetGhostMode(false);
                Player.Teleport(new Vector3(0f, 0.5f, 0f), 0f);
                Player.ControlsEnabled = false;
            }
            if (Menu != null) Menu.Show(false);
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (Admin != null && Admin.IsOpen) Admin.Close();
                else if (IsPlaying) OpenPause();
                else if (MenuVisible) StartOrResume();
            }

            SyncControlsAndCursor();
        }

        private void SyncControlsAndCursor()
        {
            bool adminOpen = Admin != null && Admin.IsOpen;
            bool controls = IsPlaying && !MenuVisible && !adminOpen;

            if (Player != null && Player.ControlsEnabled != controls)
            {
                Player.ControlsEnabled = controls;
            }

            if (controls)
            {
                if (Cursor.lockState != CursorLockMode.Locked)
                {
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                }
            }
            else if (Cursor.lockState == CursorLockMode.Locked)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }
    }
}
