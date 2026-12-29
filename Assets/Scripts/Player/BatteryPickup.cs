using UnityEngine;
using BAKroom.Player;

namespace BAKroom.Player
{
    /// <summary>
    /// Аккумулятор в уровне — подбирается при подходе, подзаряжает фонарик.
    /// </summary>
    public class BatteryPickup : MonoBehaviour
    {
        public float RefillAmount = 45f;
        private PlayerController _player;

        private void OnTriggerStay(Collider other)
        {
            if (_player == null)
                _player = other.GetComponent<PlayerController>();
            if (_player == null || _player.IsDead) return;

            _player.Flashlight?.Refill(RefillAmount);
            Destroy(gameObject);
        }
    }
}
