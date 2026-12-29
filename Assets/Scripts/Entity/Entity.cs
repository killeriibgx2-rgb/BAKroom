using UnityEngine;
using BAKroom.Audio;
using BAKroom.Player;

namespace BAKroom.Entity
{
    /// <summary>
    /// Сущность Level 0 (одна, по канону): реагирует на звуки игрока.
    /// Не преследует со всех сторон — только одна может подобраться.
    /// Призрак-режим (admin) — игнорирует игрока и не виден.
    /// </summary>
    public class Entity : MonoBehaviour
    {
        [Header("Поведение")]
        public float HearingRange = 18f;
        public float ChaseSpeed = 2.6f;
        public float WanderSpeed = 0.8f;
        public float AttackRange = 2.2f;
        public float Damage = 35f;
        public float Cooldown = 1.2f;
        public float LoseInterest = 6f;

        private PlayerController _player;
        private CharacterController _cc;
        private float _alert;
        private Vector3 _wanderTarget;
        private float _cooldownTimer;
        private float _growlTimer;
        private bool _ghost;
        private bool _enabled = true;
        private Light _eyeLight;

        /// <summary>Уровень охоты (0..1) — для HUD и сердцебиения.</summary>
        public float AlertLevel => _alert;

        public void Init(PlayerController player)
        {
            _player = player;
            _cc = GetComponent<CharacterController>();
            _wanderTarget = transform.position + RandomInCircle(10f);

            var eyes = transform.Find("Eyes");
            if (eyes != null)
            {
                _eyeLight = eyes.GetComponent<Light>();
                if (_eyeLight == null) _eyeLight = eyes.AddComponent<Light>();
                _eyeLight.type = LightType.Point;
                _eyeLight.range = 6f;
                _eyeLight.intensity = 1.5f;
                _eyeLight.color = new Color(0.8f, 0.15f, 0.15f);
            }
        }

        public void SetGhost(bool ghost)
        {
            _ghost = ghost;
            var r = GetComponent<Renderer>();
            if (r != null) r.enabled = !ghost;
            if (_eyeLight != null) _eyeLight.enabled = !ghost;
        }

        public void SetEnabled(bool enabled)
        {
            _enabled = enabled;
            if (!enabled) _alert = 0f;
            var r = GetComponent<Renderer>();
            if (r != null) r.enabled = enabled;
            if (_eyeLight != null) _eyeLight.enabled = enabled && !_ghost;
        }

        /// <summary>Звук в уровне — сущность ориентируется на него.</summary>
        public void OnSound(Vector3 position, float volume)
        {
            if (_ghost) return;
            float dist = Vector3.Distance(transform.position, position);
            if (dist < HearingRange)
                _alert = Mathf.Max(_alert, Mathf.Clamp(1f - dist / HearingRange, 0.2f, 1f) * volume);
        }

        private void Update()
        {
            if (!_enabled || _ghost || _player == null || _player.IsDead) return;

            _alert = Mathf.Max(0f, _alert - Time.deltaTime / LoseInterest);
            _cooldownTimer -= Time.deltaTime;

            Vector3 toPlayer = _player.transform.position - transform.position;
            toPlayer.y = 0f;
            float dist = toPlayer.magnitude;

            Vector3 move = Vector3.zero;
            if (_alert > 0.15f && dist < HearingRange * 1.6f)
            {
                // Преследование — по звуку
                move = toPlayer.normalized * ChaseSpeed;
                transform.rotation = Quaternion.LookRotation(move, Vector3.up);

                // Рёв и шёпот при охоте — давление через звук
                _growlTimer -= Time.deltaTime;
                if (_growlTimer <= 0f)
                {
                    _growlTimer = Random.Range(2.5f, 5f);
                    AudioManager.Instance?.PlayGrowl(transform.position, Mathf.Clamp(_alert, 0.3f, 1f));
                }

                if (dist < AttackRange && _cooldownTimer <= 0f)
                {
                    _cooldownTimer = Cooldown;
                    _player.TakeDamage(Damage);
                    AudioManager.Instance?.PlayGrowl(transform.position, 0.9f);
                }
            }
            else
            {
                // Блуждание
                if ((_wanderTarget - transform.position).sqrMagnitude < 1f)
                    _wanderTarget = transform.position + RandomInCircle(12f);
                Vector3 toTarget = _wanderTarget - transform.position;
                toTarget.y = 0f;
                move = toTarget.normalized * WanderSpeed;
                if (move.sqrMagnitude > 0.01f)
                    transform.rotation = Quaternion.LookRotation(move, Vector3.up);
            }

            _cc.Move(move * Time.deltaTime);
        }

        private static Vector3 RandomInCircle(float radius)
        {
            float a = Random.Range(0f, Mathf.PI * 2f);
            float r = Random.Range(0.5f, radius);
            return new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
        }
    }
}
