using System.Collections;
using UnityEngine;
using BAKroom.Level;
using BAKroom.Player;

namespace BAKroom.Audio
{
    /// <summary>
    /// Атмосферный звук первого среза: низкий гул ламп/электрики, шаги по влажному ковру
    /// и капли из реальных протечек уровня. Всё позиционно и процедурно.
    /// </summary>
    public class AudioManager : MonoBehaviour
    {
        public static AudioManager Instance { get; private set; }

        public float MasterVolume = 0.85f;

        private AudioSource _ambient;
        private AudioSource _sfx;
        private bool _muted;

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;

            _ambient = gameObject.AddComponent<AudioSource>();
            _ambient.clip = AudioSynth.Drone;
            _ambient.loop = true;
            _ambient.playOnAwake = false;
            _ambient.spatialBlend = 0f;
            _ambient.volume = 0.34f * MasterVolume;
            _ambient.Play();

            _sfx = gameObject.AddComponent<AudioSource>();
            _sfx.spatialBlend = 1f;
            _sfx.rolloffMode = AudioRolloffMode.Logarithmic;
            _sfx.minDistance = 1f;
            _sfx.maxDistance = 48f;
            _sfx.dopplerLevel = 0f;
            _sfx.playOnAwake = false;

            StartCoroutine(AmbientLoop());
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void SetMuted(bool muted)
        {
            _muted = muted;
            AudioListener.volume = muted ? 0f : MasterVolume;
            if (_ambient != null) _ambient.volume = muted ? 0f : 0.34f * MasterVolume;
        }

        public void PlayFootstep(Vector3 position, bool sprint)
        {
            if (_muted) return;
            PlayAt(sprint ? AudioSynth.StepSprint : AudioSynth.Step, position, sprint ? 0.8f : 0.58f);
        }

        public void PlayDripAt(Vector3 position, float volume)
        {
            if (_muted) return;
            PlayAt(AudioSynth.Drip, position, Mathf.Clamp01(volume));
        }

        public void PlayUiClick()
        {
            if (_muted) return;
            PlayAt(AudioSynth.UiClick, transform.position, 0.5f);
        }

        private IEnumerator AmbientLoop()
        {
            while (true)
            {
                yield return new WaitForSeconds(Random.Range(2.2f, 6.5f));
                if (_muted) continue;

                Vector3 center = PlayerController.Instance != null ? PlayerController.Instance.transform.position : Vector3.zero;
                if (LevelGenerator.Instance != null &&
                    LevelGenerator.Instance.TryGetRandomLeakNear(center, 55f, out Vector3 leakPos))
                {
                    float dist = Vector3.Distance(center, leakPos);
                    float vol = Mathf.Clamp01(1f - dist / 55f) * 0.75f + 0.08f;
                    PlayDripAt(leakPos + Vector3.up * 0.2f, vol);
                }
            }
        }

        private void PlayAt(AudioClip clip, Vector3 position, float volume)
        {
            if (clip == null || _sfx == null) return;
            _sfx.transform.position = position;
            _sfx.volume = Mathf.Clamp01(volume) * MasterVolume;
            _sfx.PlayOneShot(clip);
        }
    }
}
