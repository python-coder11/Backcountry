using UnityEngine;

namespace Backcountry
{
    // Procedural filtered noise. The audio thread only sees scalar targets.
    [RequireComponent(typeof(AudioSource))]
    public sealed class SkiSound : MonoBehaviour
    {
        volatile float wind, scrape, brightness;
        float bass, hiss, air, edge;
        uint seed = 1539;

        void Awake()
        {
            var source = GetComponent<AudioSource>();
            source.loop = true;
            source.spatialBlend = 0;
            source.Play();
        }

        public void Drive(SkiMotor m, bool moving)
        {
            float pace = moving ? Mathf.Clamp01(m.Speed / 28) : 0;
            wind = pace * pace;
            scrape = m.Grounded ? Mathf.Sqrt(pace) * (.14f + .3f*m.Edge*m.Edge +
                .5f*Mathf.Clamp01(Mathf.Abs(m.Slip)/3 + m.Brake) + m.Compression) * Mathf.Clamp01(m.Load) : 0;
            brightness = m.Surface == Surface.Ice ? .76f : m.Surface == Surface.Powder ? .07f : .29f;
        }

        void OnAudioFilterRead(float[] data, int channels)
        {
            for (int i = 0; i < data.Length; i += channels)
            {
                seed = unchecked(seed * 1664525u + 1013904223u);
                float noise = (seed >> 8) / 8388608f - 1;
                bass += .022f * (noise - bass);
                hiss += brightness * (noise - hiss);
                air += .002f * (wind - air);
                edge += .002f * (scrape - edge);
                float sample = .64f * air * bass + .22f * edge * (hiss - bass);
                for (int c = 0; c < channels; c++) data[i+c] = sample;
            }
        }
    }
}