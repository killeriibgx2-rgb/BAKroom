using UnityEngine;

namespace BAKroom.Level
{
    /// <summary>
    /// Мигание потолочных ламп — часть давящей атмосферы.
    /// Чем глубже уровень, тем мигание ярче и чаще.
    /// </summary>
    public class FlickerLight : MonoBehaviour
    {
        private Light _light;
        private float _baseIntensity;
        private float _flickerChance;
        private float _nextFlicker;

        public void Init(Light light, float flickerChance)
        {
            _light = light;
            _baseIntensity = light.intensity;
            _flickerChance = flickerChance;
            _nextFlicker = Random.Range(0.5f, 4f);
        }

        private void Update()
        {
            _nextFlicker -= Time.deltaTime;
            if (_nextFlicker <= 0f)
            {
                _nextFlicker = Random.Range(0.2f, 3f);
                if (Random.value < _flickerChance)
                {
                    float dip = Random.Range(0.05f, 0.4f);
                    _light.intensity = _baseIntensity * dip;
                }
                else
                {
                    _light.intensity = _baseIntensity;
                }
            }
            else
            {
                _light.intensity = Mathf.Lerp(_light.intensity, _baseIntensity, Time.deltaTime * 6f);
            }
        }
    }
}
