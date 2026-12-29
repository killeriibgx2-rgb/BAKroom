using UnityEngine;
using BAKroom.Audio;

namespace BAKroom.Player
{
    /// <summary>
    /// Игрок в визии нагрудной камеры (как в Bodycam):
    /// голова смотрит мышью, руки двигаются отдельно и отстают при резком повороте.
    /// WASD — движение, F — фонарик с батареей, Shift — шаг (громкие шаги).
    /// Смерть — рестарт по настройке (на Level 0 или с начала урона).
    /// </summary>
    public class PlayerController : MonoBehaviour
    {
        public static PlayerController Instance { get; private set; }

        [Header("Визор")]
        public Transform Head;
        public Transform ArmsPivot;
        public float MouseSensitivity = 2.5f;
        public float ArmsLag = 4f;

        [Header("Движение")]
        public float WalkSpeed = 4.2f;
        public float StepInterval = 0.46f;

        [Header("Фонарик")]
        public Flashlight Flashlight;

        [Header("Здоровье")]
        public float MaxHealth = 100f;
        public float DamagePerHit = 35f;

        private CharacterController _cc;
        private float _yaw, _pitch;
        private float _health;
        private float _stepTimer;
        private Vector3 _armsEuler;
        private Vector3 _spawnPos;
        private Vector3 _damageStartPos;
        private bool _dead;
        private float _damageTimer;

        public bool IsDead => _dead;
        public bool GodMode { get; set; }
        public bool RecentlyDamaged => _damageTimer > 0f;
        public float Health => _health;
        public Vector3 SpawnPosition => _spawnPos;
        public Vector3 DamageStartPosition => _damageStartPos;

        public System.Action<Vector3> OnDeath;
        public System.Action<Vector3, float> OnFootstep;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            _cc = GetComponent<CharacterController>();
            _health = MaxHealth;
            _spawnPos = transform.position;
            _damageStartPos = transform.position;
            if (Head == null) Head = transform;
            if (ArmsPivot == null) ArmsPivot = transform;
            // Фонарик создаётся bootstrap на Head — он смотрит в ту же сторону, что голова.
        }

        private void Start()
        {
            // Курсор блокируется только после старта — иначе нельзя кликать по меню.
            Cursor.lockState = CursorLockMode.Unlocked;
            Cursor.visible = true;
        }

        public void LockCursor()
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        private void Update()
        {
            if (_dead) return;

            if (_damageTimer > 0f) _damageTimer -= Time.deltaTime;

            if (Cursor.lockState != CursorLockMode.Locked && Input.GetMouseButtonDown(0))
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }

            // Визр: голова
            _yaw -= Input.GetAxis("Mouse X") * MouseSensitivity;
            _pitch -= Input.GetAxis("Mouse Y") * MouseSensitivity;
            _pitch = Mathf.Clamp(_pitch, -70f, 70f);
            Head.rotation = Quaternion.Euler(_pitch, _yaw, 0f);

            // Руки отстают от головы (bodycam-эффект)
            Vector3 targetArms = new Vector3(_pitch * 0.6f, _yaw, 0f);
            _armsEuler = Vector3.Lerp(_armsEuler, targetArms, Time.deltaTime * ArmsLag);
            ArmsPivot.rotation = Quaternion.Euler(_armsEuler);

            // Движение
            Vector3 forward = new Vector3(Mathf.Sin(_yaw * Mathf.Deg2Rad), 0f, Mathf.Cos(_yaw * Mathf.Deg2Rad));
            Vector3 right = new Vector3(Mathf.Sin((_yaw + 90f) * Mathf.Deg2Rad), 0f, Mathf.Cos((_yaw + 90f) * Mathf.Deg2Rad));
            Vector3 move = forward * Input.GetAxis("Vertical") + right * Input.GetAxis("Horizontal");

            if (move.sqrMagnitude > 0.01f)
            {
                bool sprint = Input.GetKey(KeyCode.LeftShift) && move.sqrMagnitude > 0.01f;
                float speed = sprint ? WalkSpeed * 1.55f : WalkSpeed;
                move = move.normalized * speed;
                _cc.Move(move * Time.deltaTime);

                _stepTimer -= Time.deltaTime;
                if (_stepTimer <= 0f)
                {
                    _stepTimer = StepInterval;
                    AudioManager.Instance?.PlayFootstep(transform.position, sprint ? 1.2f : 1f);
                    OnFootstep?.Invoke(transform.position, sprint ? 1.2f : 1f);
                }
            }

            if (Input.GetKeyDown(KeyCode.F) && Flashlight != null)
                Flashlight.Toggle();
        }

        public void TakeDamage(float amount)
        {
            if (_dead || GodMode) return;
            if (_health >= MaxHealth)
                _damageStartPos = transform.position;
            _health -= amount;
            _damageTimer = 0.8f;
            if (_health <= 0f)
            {
                _health = 0f;
                Die();
            }
        }

        private void Die()
        {
            _dead = true;
            AudioManager.Instance?.PlayDeath();
            Cursor.lockState = CursorLockMode.Unlocked;
            Cursor.visible = true;
            OnDeath?.Invoke(transform.position);
        }

        /// <summary>Респаун: mode=true — на начало Level 0, false — на позицию начала урона.</summary>
        public void Respawn(bool toLevelStart)
        {
            _dead = false;
            _health = MaxHealth;
            transform.position = toLevelStart ? _spawnPos : _damageStartPos;
            _yaw = 0f;
            _pitch = 0f;
            _armsEuler = Vector3.zero;
            LockCursor();
        }
    }
}
