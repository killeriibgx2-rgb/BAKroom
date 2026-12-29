using System;
using UnityEngine;

namespace BAKroom.Audio
{
    /// <summary>
    /// Процедурный звук без ассетов: дрон, шаги, капли, шёпот, сердцебиение, рёв.
    /// Создаются AudioClip из массивов float прямо в кодах.
    /// </summary>
    public static class AudioSynth
    {
        private static AudioClip _drone;
        private static AudioClip _step;
        private static AudioClip _stepSprint;
        private static AudioClip _drip;
        private static AudioClip _whisper;
        private static AudioClip _heartbeat;
        private static AudioClip _growl;
        private static AudioClip _battery;
        private static AudioClip _death;

        private const int Rate = 44100;

        public static AudioClip Drone => _drone ??= CreateDrone();
        public static AudioClip Step => _step ??= CreateStep(0.11f, 0.5f);
        public static AudioClip StepSprint => _stepSprint ??= CreateStep(0.09f, 0.8f);
        public static AudioClip Drip => _drip ??= CreateDrip();
        public static AudioClip Whisper => _whisper ??= CreateWhisper();
        public static AudioClip Heartbeat => _heartbeat ??= CreateHeartbeat();
        public static AudioClip Growl => _growl ??= CreateGrowl();
        public static AudioClip Battery => _battery ??= CreateBlip(600f, 950f, 0.16f, 0.5f);
        public static AudioClip Death => _death ??= CreateDeath();

        private static AudioClip CreateDrone()
        {
            int n = Rate * 6;
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                float s = Mathf.Sin(t * 46f * Mathf.Deg2Rad * 2f) * 0.30f
                        + Mathf.Sin(t * 49f * Mathf.Deg2Rad * 2f) * 0.22f
                        + Mathf.Sin(t * 23f * Mathf.Deg2Rad * 2f) * 0.18f;
                float noise = (UnityEngine.Random.value * 2f - 1f) * 0.05f;
                float fade = 0.5f + 0.5f * Mathf.Sin(t * 0.21f);
                data[i] = (s * 0.6f + noise) * fade * 0.5f;
            }
            return AudioClip.Create("BAK_Drone", n, 1, Rate);
        }

        private static AudioClip CreateStep(float seconds, float gain)
        {
            int n = Mathf.CeilToInt(Rate * seconds);
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                float env = Mathf.Exp(-t * 26f);
                data[i] = (UnityEngine.Random.value * 2f - 1f) * env * gain;
            }
            return AudioClip.Create("BAK_Step", n, 1, Rate);
        }

        private static AudioClip CreateDrip()
        {
            int n = Rate * 0.35;
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                float freq = Mathf.Lerp(900f, 240f, t);
                data[i] = Mathf.Sin(t * freq * Mathf.Deg2Rad * 2f) * Mathf.Exp(-t * 14f) * 0.4f;
            }
            return AudioClip.Create("BAK_Drip", n, 1, Rate);
        }

        private static AudioClip CreateWhisper()
        {
            int n = Rate * 1.4;
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                float lfo = 0.5f + 0.5f * Mathf.Sin(t * 3.1f);
                data[i] = (UnityEngine.Random.value * 2f - 1f) * lfo * Mathf.Exp(-t * 0.8f) * 0.3f;
            }
            return AudioClip.Create("BAK_Whisper", n, 1, Rate);
        }

        private static AudioClip CreateHeartbeat()
        {
            int n = Rate * 0.6;
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                float thump = Mathf.Exp(-t * 22f) * Mathf.Sin(t * 55f * Mathf.Deg2Rad * 2f);
                float second = t > 0.22f ? Mathf.Exp(-(t - 0.22f) * 26f) * Mathf.Sin((t - 0.22f) * 58f * Mathf.Deg2Rad * 2f) : 0f;
                data[i] = (thump + second * 0.7f) * 0.5f;
            }
            return AudioClip.Create("BAK_Heartbeat", n, 1, Rate);
        }

        private static AudioClip CreateGrowl()
        {
            int n = Rate * 0.9;
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                float freq = 70f + 30f * Mathf.Sin(t * 5f);
                float saw = 2f * (t * freq * Mathf.Deg2Rad - Mathf.Floor(t * freq * Mathf.Deg2Rad + 0.5f));
                data[i] = saw * Mathf.Exp(-t * 3f) * Mathf.Lerp(0.2f, 0.7f, t) * 0.35f;
            }
            return AudioClip.Create("BAK_Growl", n, 1, Rate);
        }

        private static AudioClip CreateBlip(float f0, float f1, float seconds, float gain)
        {
            int n = Mathf.CeilToInt(Rate * seconds);
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                float freq = Mathf.Lerp(f0, f1, t);
                data[i] = Mathf.Sin(t * freq * Mathf.Deg2Rad * 2f) * Mathf.Exp(-t * 18f) * gain;
            }
            return AudioClip.Create("BAK_Blip", n, 1, Rate);
        }

        private static AudioClip CreateDeath()
        {
            int n = Rate * 2.2;
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                float tone = Mathf.Sin(t * Mathf.Lerp(180f, 45f, t) * Mathf.Deg2Rad * 2f) * Mathf.Exp(-t * 1.5f) * 0.4f;
                float noise = (UnityEngine.Random.value * 2f - 1f) * Mathf.Exp(-t * 2.2f) * 0.25f;
                data[i] = tone + noise;
            }
            return AudioClip.Create("BAK_Death", n, 1, Rate);
        }
    }
}
