using UnityEngine;
using UnityEngine.UI;
using BAKroom.Core;
using BAKroom.Player;
using BAKroom.Level;
using BAKroom.Entity;
using BAKroom.Audio;
using BAKroom.UI;

namespace BAKroom
{
    /// <summary>
    /// Главный контроллер: сборка Level 0, визор игрока, сущность, HUD,
    /// админ-панель F1, смерть и респаун по настройке.
    /// </summary>
    public class GameManager : MonoBehaviour
    {
        public static GameManager Instance { get; private set; }

        [Header("Ссылки")]
        public PlayerController Player;
        public LevelGenerator Level;
        public Entity Entity;
        public HUD HUD;
        public AdminPanel Admin;
        public StartMenu StartMenu;

        private bool _started;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            if (Player == null) Player = FindObjectOfType<PlayerController>();
            if (Level == null) Level = FindObjectOfType<LevelGenerator>();
            if (Entity == null) Entity = FindObjectOfType<Entity>();
            if (HUD == null) HUD = FindObjectOfType<HUD>();
            if (Admin == null) Admin = FindObjectOfType<AdminPanel>();
            if (StartMenu == null) StartMenu = FindObjectOfType<StartMenu>();

            AudioManager.Instance ??= FindObjectOfType<AudioManager>();
        }

        private void Start()
        {
            Level.Init(Player);
            Entity.Init(Player);
            HUD.Init(Player, Entity);
            Admin.Init(Player, Entity, HUD, AudioManager.Instance);
            StartMenu.Init(this);

            Player.OnDeath += OnPlayerDeath;
            Player.OnFootstep += (pos, vol) => Entity.OnSound(pos, vol);
            StartMenu.Show();
        }

        public void StartGame(QualityTier.Tier tier, bool respawnAtStart)
        {
            QualityTier.Apply(tier);
            _respawnAtStart = respawnAtStart;
            StartMenu.Hide();
            Player.LockCursor();
            _started = true;
        }

        private bool _respawnAtStart = true;

        private void OnPlayerDeath(Vector3 position)
        {
            if (!_started) return;
            StartMenu.Show();
            // Кнопка старта в меню после смерти действует как респаун
            StartMenu.StartButton.onClick.RemoveAllListeners();
            StartMenu.StartButton.onClick.AddListener(() =>
            {
                Player.Respawn(_respawnAtStart);
                StartMenu.Hide();
            });
        }
    }
}
