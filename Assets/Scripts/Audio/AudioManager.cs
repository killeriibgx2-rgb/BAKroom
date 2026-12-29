using System.Collections;
using UnityEngine;
using BAKroom.Audio;
using BAKroom.Player;

namespace BAKroom.Audio
{
    /// <summary>
    /// Атмосферный звук: дрон, случайные капли/шёпот/звуки из темноты,
    /// шаги игрока (слух сущности), сердцебиение по близости сущности, рёв, смерть.
    /// Всё процедурно — без внешних ассетов.
    /// </summary>
    public class AudioManager : MonoBehaviour
    {
        public static AudioManager Instance { get; internal set; }

        [Header("Громкость")]
        public float MasterVolume = 0.8f;

        private AudioSource _ambient, _sfx;
        private float _heartTimer;
        private bool _muted;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);

            _ambient = gameObject.AddComponent<AudioSource>();
            _ambient.clip = AudioSynth.Drone;
            _ambient.loop = true;
            _ambient.volume = 0.5f;
            _ambient.playOnAwake = true;

            _sfx = gameObject.AddComponent<AudioSource>();
            _sfx.spatialBlend = 1f;
            _sfx.minDistance = 1f;
            _sfx.maxDistance = 40f;

            StartCoroutine(AmbientLoop());
        }

        public void SetMuted(bool muted)
        {
            _muted = muted;
            _ambient.volume = muted ? 0f : 0.5f * MasterVolume;
        }

        private IEnumerator AmbientLoop()
        {
            while (true)
            {
                yield return new WaitForSeconds(Random.Range(2.5f, 7f));
                if (_muted) continue;
                float roll = Random.value;
                Vector3 center = PlayerController.Instance != null ? PlayerController.Instance.transform.position : Vector3.zero;
                Vector3 pos = RandomInCircle(center, 30f);
                if (roll < 0.5f)
                    PlayAt(AudioSynth.Drip, pos, Random.Range(0.4f, 0.8f));
                else if (roll < 0.8f)
                    PlayAt(AudioSynth.Whisper, pos, Random.Range(0.25f, 0.5f));
                else
                    PlayAt(AudioSynth.Step, pos, Random.Range(0.3f, 0.6f));
            }
        }

        public void PlayFootstep(Vector3 position, float volume)
        {
            if (_muted) return;
            PlayAt(AudioSynth.Step, position, Mathf.Clamp(volume, 0.5f, 1f));
        }

        public void PlayGrowl(Vector3 position, float volume)
        {
            if (_muted) return;
            PlayAt(AudioSynth.Growl, position, volume);
        }

        public void PlayDeath()
        {
            if (_muted) return;
            PlayAt(AudioSynth.Death, Vector3.zero, 1f);
        }

        public void PlayBattery()
        {
            if (_muted) return;
            PlayAt(AudioSynth.Battery, Vector3.zero, 0.7f);
        }

        /// <summary>Сердцебиение — давление при близости сущности (без таймеров, только по атмосфере).</summary>
        public void UpdateHeartbeat(bool entityNear, float intensity)
        {
            if (_muted || !entityNear) return;
            _heartTimer -= Time.deltaTime;
            if (_heartTimer <= 0f)
            {
                _heartTimer = Mathf.Lerp(1.1f, 0.4f, Mathf.Clamp01(intensity));
                PlayAt(AudioSynth.Heartbeat, Vector3.zero, 0.35f + intensity * 0.4f);
            }
        }

        private void PlayAt(AudioClip clip, Vector3 position, float volume)
        {
            _sfx.transform.position = position;
            _sfx.volume = volume * MasterVolume;
            _sfx.PlayOneShot(clip);
        }

        private static Vector3 RandomInCircle(Vector3 center, float radius)
        {
            float a = Random.Range(0f, Mathf.PI * 2f);
            float r = Random.Range(0.5f, radius);
            return center + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
        }
    }
}
