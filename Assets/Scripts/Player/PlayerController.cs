using System;
using UnityEngine;
using BAKroom.Audio;
using BAKroom.Core;

namespace BAKroom.Player
{
    /// <summary>
    /// Первое лицо в логике головной камеры: тело поворачивается с небольшим отставанием,
    /// голова быстрее, будущий ArmsPivot — ещё медленнее. Плюс лёгкое покачивание и крен
    /// от скорости поворота/стрейфа.
    ///
    /// Сейчас в сцене видимых рук нет: камерный проп и руки — следующим слоем. Логика
    /// отставания для ArmsPivot уже заложена и включитcя, как только появится вьюмодель.
    /// </summary>
    public class PlayerController : MonoBehaviour
    {
        public static PlayerController Instance { get; private set; }

        [Header("Визор")]
        public Transform Head;
        public Transform ArmsPivot;
        public float MouseSensitivity = 2.1f;

        [Header("Движение")]
        public float WalkSpeed = 4.3f;
        public float SprintMultiplier = 1.6f;
        public float CrouchMultiplier = 0.52f;
        public float Acceleration = 10f;
        public float Gravity = -22f;
        public float JumpSpeed = 5.2f;

        public bool ControlsEnabled { get; set; }
        public float MoveSpeedMultiplier { get; set; } = 1f;
        public bool GhostMode { get; private set; }
        public bool IsSprinting { get; private set; }
        public float DistanceFromOrigin => new Vector2(transform.position.x, transform.position.z).magnitude;

        public event Action<Vector3, bool> Footstepped;

        private CharacterController _cc;
        private float _targetYaw;
        private float _bodyYaw;
        private float _headYaw;
        private float _pitch;
        private float _headPitch;
        private float _armsYaw;
        private float _armsPitch;
        private float _velocityY;
        private Vector3 _horizontalVelocity;
        private float _crouchAmount;
        private float _bobPhase;
        private float _stepDistance;
        private float _roll;
        private bool _jumpQueued;
        private Vector2 _smoothLook;
        private Camera _camera;
        private float _baseFov = 72f;
        private float _landDip;
        private bool _wasGrounded;

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            _cc = GetComponent<CharacterController>();
            _camera = GetComponentInChildren<Camera>(true);
            if (_camera != null) _baseFov = _camera.fieldOfView;
            _targetYaw = _bodyYaw = _headYaw = transform.eulerAngles.y;
            if (Head == null) Head = transform;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void SetLookYaw(float yawDegrees, float pitchDegrees = 0f)
        {
            _targetYaw = _bodyYaw = _headYaw = _armsYaw = yawDegrees;
            _pitch = _headPitch = _armsPitch = Mathf.Clamp(pitchDegrees, -85f, 85f);
            transform.rotation = Quaternion.Euler(0f, yawDegrees, 0f);
            ApplyHeadPose(0f, 0f, 0f, 0f);
        }

        public void SetGhostMode(bool ghost)
        {
            GhostMode = ghost;
            if (_cc != null) _cc.enabled = !ghost;
            _velocityY = 0f;
            _horizontalVelocity = Vector3.zero;
        }

        public void Teleport(Vector3 position, float? yawDegrees = null)
        {
            bool wasEnabled = _cc != null && _cc.enabled;
            if (_cc != null) _cc.enabled = false;
            transform.position = position;
            _horizontalVelocity = Vector3.zero;
            _velocityY = 0f;
            _stepDistance = 0f;
            if (_cc != null) _cc.enabled = wasEnabled && !GhostMode;
            if (yawDegrees.HasValue) SetLookYaw(yawDegrees.Value, _pitch);
        }

        private void Update()
        {
            if (!ControlsEnabled) return;

            float dt = Mathf.Max(0.0001f, Time.deltaTime);
            float prevHeadYaw = _headYaw;

            Vector2 lookDelta = GameInput.LookDelta();
            float lookK = 1f - Mathf.Exp(-18f * dt);
            _smoothLook.x = Mathf.Lerp(_smoothLook.x, lookDelta.x, lookK);
            _smoothLook.y = Mathf.Lerp(_smoothLook.y, lookDelta.y, lookK);
            float mouseX = _smoothLook.x * MouseSensitivity;
            float mouseY = _smoothLook.y * MouseSensitivity;
            _targetYaw += mouseX;
            _pitch = Mathf.Clamp(_pitch - mouseY, -85f, 85f);

            _headYaw = DampAngle(_headYaw, _targetYaw, 20f, dt);
            _bodyYaw = DampAngle(_bodyYaw, _targetYaw, 8f, dt);
            _armsYaw = DampAngle(_armsYaw, _targetYaw, 5f, dt);
            _headPitch = Mathf.Lerp(_headPitch, _pitch, 1f - Mathf.Exp(-20f * dt));
            _armsPitch = Mathf.Lerp(_armsPitch, _pitch, 1f - Mathf.Exp(-6f * dt));

            float yawVelocity = Mathf.DeltaAngle(prevHeadYaw, _headYaw) / dt;

            Vector2 moveAxis = GameInput.MoveAxis();
            float inputX = moveAxis.x;
            float inputZ = moveAxis.y;
            bool crouchHeld = GameInput.CrouchHeld();
            bool sprintHeld = GameInput.SprintHeld();

            float crouchTarget = crouchHeld && !GhostMode ? 1f : 0f;
            _crouchAmount = Mathf.Lerp(_crouchAmount, crouchTarget, 1f - Mathf.Exp(-12f * dt));

            if (_cc != null)
            {
                float h = Mathf.Lerp(1.8f, 1.15f, _crouchAmount);
                if (!Mathf.Approximately(_cc.height, h))
                {
                    _cc.height = h;
                    _cc.center = new Vector3(0f, h * 0.5f, 0f);
                }
            }

            IsSprinting = sprintHeld && inputZ > 0.1f && _crouchAmount < 0.4f && !GhostMode;
            float speed = WalkSpeed * MoveSpeedMultiplier;
            if (IsSprinting) speed *= SprintMultiplier;
            speed *= Mathf.Lerp(1f, CrouchMultiplier, _crouchAmount);

            Quaternion bodyRot = Quaternion.Euler(0f, _bodyYaw, 0f);
            Vector3 forward = bodyRot * Vector3.forward;
            Vector3 right = bodyRot * Vector3.right;
            Vector3 desired = (forward * inputZ + right * inputX);
            if (desired.sqrMagnitude > 1f) desired.Normalize();
            desired *= speed;

            float accelRate = Acceleration;
            if (_cc != null && !_cc.isGrounded) accelRate *= 0.35f; // в воздухе разгон/торможение инерционнее
            float accelK = 1f - Mathf.Exp(-accelRate * dt);
            _horizontalVelocity = Vector3.Lerp(_horizontalVelocity, desired, accelK);

            if (GhostMode)
            {
                Quaternion lookRot = Quaternion.Euler(_headPitch, _headYaw, 0f);
                Vector3 flyForward = lookRot * Vector3.forward;
                Vector3 flyRight = Quaternion.Euler(0f, _headYaw, 0f) * Vector3.right;
                Vector3 flyVel = (flyForward * inputZ + flyRight * inputX) * speed;
                if (GameInput.JumpHeld()) flyVel.y += speed * 0.7f;
                if (GameInput.DownHeld()) flyVel.y -= speed * 0.7f;
                _horizontalVelocity = Vector3.Lerp(_horizontalVelocity, flyVel, 1f - Mathf.Exp(-8f * dt));
                transform.position += _horizontalVelocity * dt;
            }
            else if (_cc != null)
            {
                if (_cc.isGrounded)
                {
                    if (!_wasGrounded && _velocityY < -7f)
                        _landDip = Mathf.Clamp((-_velocityY - 7f) * 0.007f, 0.01f, 0.06f);
                    _wasGrounded = true;
                    if (_velocityY < 0f) _velocityY = -2f;
                    if (GameInput.JumpPressed()) _velocityY = JumpSpeed;
                }
                else
                {
                    _wasGrounded = false;
                }
                _velocityY += Gravity * dt;
                Vector3 velocity = _horizontalVelocity;
                velocity.y = _velocityY;
                _cc.Move(velocity * dt);
            }

            float planarSpeed = new Vector2(_horizontalVelocity.x, _horizontalVelocity.z).magnitude;
            if (planarSpeed > 0.2f && !GhostMode)
            {
                _bobPhase += dt * planarSpeed * 1.85f;
                _stepDistance += planarSpeed * dt;
                float stride = IsSprinting ? 2.7f : 2.1f;
                if (_stepDistance >= stride)
                {
                    _stepDistance = 0f;
                    Vector3 stepPos = transform.position + Vector3.up * 0.4f;
                    AudioManager.Instance?.PlayFootstep(stepPos, IsSprinting);
                    Footstepped?.Invoke(stepPos, IsSprinting);
                }
            }

            float rollTarget = Mathf.Clamp(-yawVelocity * 0.045f, -4f, 4f)
                                 - inputX * 1.4f
                                 + Mathf.Sin(_bobPhase * 0.5f) * 0.45f * Mathf.Clamp01(planarSpeed / 4f);
            _roll = Mathf.Lerp(_roll, rollTarget, 1f - Mathf.Exp(-9f * dt));

            float bobY = Mathf.Abs(Mathf.Sin(_bobPhase)) * 0.028f * Mathf.Clamp01(planarSpeed / 4f);
            float swayX = Mathf.Sin(_bobPhase * 0.5f) * 0.018f * Mathf.Clamp01(planarSpeed / 4f);
            if (_cc != null && _cc.isGrounded) bobY += 0f;

            _landDip *= Mathf.Exp(-6.5f * dt);
            if (_camera != null)
            {
                float fovTarget = _baseFov + (IsSprinting ? 7f : 0f) - _crouchAmount * 3.5f;
                _camera.fieldOfView = Mathf.Lerp(_camera.fieldOfView, fovTarget, 1f - Mathf.Exp(-8f * dt));
            }

            transform.rotation = Quaternion.Euler(0f, _bodyYaw, 0f);
            ApplyHeadPose(bobY, swayX, rollTarget, yawVelocity);
            ApplyArmsPose(dt);
        }

        private void ApplyHeadPose(float bobY, float swayX, float roll, float yawVelocity)
        {
            if (Head == null) return;
            float baseY = Mathf.Lerp(1.58f, 1.05f, _crouchAmount) - _landDip;
            float localYaw = Mathf.DeltaAngle(_bodyYaw, _headYaw);
            Head.localPosition = new Vector3(swayX, baseY + bobY, 0.08f);
            Head.localRotation = Quaternion.Euler(_headPitch, localYaw, roll);
        }

        private void ApplyArmsPose(float dt)
        {
            if (ArmsPivot == null) return;
            float localYaw = Mathf.DeltaAngle(_bodyYaw, _armsYaw);
            ArmsPivot.localRotation = Quaternion.Euler(_armsPitch, localYaw, _roll * 0.45f);
        }

        private static float DampAngle(float current, float target, float lambda, float dt)
        {
            return current + Mathf.DeltaAngle(current, target) * (1f - Mathf.Exp(-lambda * dt));
        }
    }
}
