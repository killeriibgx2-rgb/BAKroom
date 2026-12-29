using UnityEngine;

namespace BAKroom.Audio
{
    /// <summary>
    /// Процедурные звуковые клипы без ассетов. Важно: каждый клип обязательно
    /// заполняется через SetData — просто создать AudioClip недостаточно.
    /// </summary>
    public static class AudioSynth
    {
        private const int Rate = 44100;

        private static AudioClip _drone;
        private static AudioClip _step;
        private static AudioClip _stepSprint;
        private static AudioClip _drip;
        private static AudioClip _uiClick;

        public static AudioClip Drone => _drone ?? (_drone = CreateDrone());
        public static AudioClip Step => _step ?? (_step = CreateStep(false));
        public static AudioClip StepSprint => _stepSprint ?? (_stepSprint = CreateStep(true));
        public static AudioClip Drip => _drip ?? (_drip = CreateDrip());
        public static AudioClip UiClick => _uiClick ?? (_uiClick = CreateClick());

        private struct DeterministicRng
        {
            private uint _s;
            public DeterministicRng(int seed)
            {
                _s = unchecked((uint)seed);
                if (_s == 0) _s = 2166136261u;
            }
            public float NextFloat()
            {
                _s ^= _s << 13;
                _s ^= _s >> 17;
                _s ^= _s << 5;
                return (_s >> 8) * (1f / 16777216f);
            }
        }

        private static AudioClip Finish(string name, float[] data)
        {
            var clip = AudioClip.Create(name, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateDrone()
        {
            const int seconds = 8;
            int n = Rate * seconds;
            var data = new float[n];
            var rng = new DeterministicRng(4409);
            float noiseState = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                // Все частоты подобраны целым числом циклов на 8 секунд — петля без щелчка.
                float tone = Mathf.Sin(2f * Mathf.PI * 50f * t) * 0.22f
                           + Mathf.Sin(2f * Mathf.PI * 100f * t) * 0.11f
                           + Mathf.Sin(2f * Mathf.PI * 150f * t + 1.3f) * 0.045f
                           + Mathf.Sin(2f * Mathf.PI * 212f * t) * 0.018f;
                noiseState = noiseState * 0.94f + (rng.NextFloat() * 2f - 1f) * 0.06f;
                float env = 0.82f + 0.18f * Mathf.Sin(2f * Mathf.PI * 4f * t / seconds);
                data[i] = (tone * 0.75f + noiseState * 0.35f) * env * 0.55f;
            }
            return Finish("BAKroom_DroneHum", data);
        }

        private static AudioClip CreateStep(bool sprint)
        {
            float seconds = sprint ? 0.13f : 0.18f;
            int n = Mathf.CeilToInt(Rate * seconds);
            var data = new float[n];
            var rng = new DeterministicRng(sprint ? 7107 : 6203);
            float phase = 0f;
            float lowState = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float freq = Mathf.Lerp(105f, 58f, t / seconds);
                phase += 2f * Mathf.PI * freq / Rate;
                float noise = rng.NextFloat() * 2f - 1f;
                lowState = lowState * 0.72f + noise * 0.28f;
                float env = Mathf.Exp(-t * (sprint ? 30f : 24f));
                data[i] = (Mathf.Sin(phase) * 0.35f + lowState * 0.75f + noise * 0.18f) * env * (sprint ? 0.75f : 0.58f);
            }
            return Finish(sprint ? "BAKroom_StepSprint" : "BAKroom_Step", data);
        }

        private static AudioClip CreateDrip()
        {
            int n = Mathf.CeilToInt(Rate * 0.42f);
            var data = new float[n];
            var rng = new DeterministicRng(5511);
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float freq = 240f + 680f * Mathf.Exp(-t * 7f);
                phase += 2f * Mathf.PI * freq / Rate;
                float env = Mathf.Exp(-t * 11f);
                float click = t < 0.004f ? (rng.NextFloat() * 2f - 1f) * (1f - t / 0.004f) * 0.25f : 0f;
                data[i] = (Mathf.Sin(phase) * 0.55f + click) * env;
            }
            return Finish("BAKroom_Drip", data);
        }

        private static AudioClip CreateClick()
        {
            int n = Mathf.CeilToInt(Rate * 0.07f);
            var data = new float[n];
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float freq = Mathf.Lerp(1750f, 850f, t / 0.07f);
                phase += 2f * Mathf.PI * freq / Rate;
                data[i] = Mathf.Sin(phase) * Mathf.Exp(-t * 55f) * 0.35f;
            }
            return Finish("BAKroom_UIClick", data);
        }
    }
}
