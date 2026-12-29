using UnityEngine;
using UnityEngine.InputSystem;

namespace Backcountry
{
    // One listener and one skier. Latch contacts across all 120 Hz steps in a rendered frame.
    sealed class SnowFeedback
    {
        public Surface surface;
        public SnowResponse snow;
        public float depth, skid, chatter, landing, impact, frost, cover, canopy, resort, rock;
        public Vector3 wind, tree, village;
        public bool takeoff, shed;
        public int step = -1;
        public ObstacleContact hit;
        int stride;
        float shedDelay, buzzDelay, buzz, previousRoughness;
        public Vector3 drift;
        Gamepad pad;

        public void Observe(SkiMotor m, bool wasGrounded)
        {
            if (wasGrounded && !m.Grounded) takeoff = true;
            if (!wasGrounded && m.Grounded) landing = Mathf.Max(landing, m.Compression);
            var contact = m.LastObstacleContact;
            if (contact.Hit && contact.ImpactSpeed > hit.ImpactSpeed) hit = contact;
        }

        public void Sample(SkiMotor m, Mountain mountain, VisualsConfig config, Vector3 p, float dt, bool reset)
        {
            var zone = mountain.Snow.ZoneDataAt(m.Position.x, m.Position.z);
            surface = zone.ContactSurface;
            snow = config ? config.Response(surface) : default;
            float blend = reset ? 1 : 1 - Mathf.Exp(-dt * 9);
            float density = mountain.CanopyDensityAt(p, out tree);
            canopy = Mathf.Lerp(canopy, Mathf.Max(density, zone.forestDensity * .7f), blend);
            rock = Mathf.Lerp(rock, zone.rockWeight, blend);
            village = Vector3.forward * 240;
            var villages = mountain.Snow.World?.Plan?.villages;
            if (villages != null)
                foreach (var v in villages)
                {
                    Vector3 offset = new(v.x - p.x, 0, v.z - p.z);
                    if (offset.sqrMagnitude < village.sqrMagnitude) village = offset;
                }
            resort = Mathf.Lerp(resort, Mathf.InverseLerp(240, 24, village.magnitude), blend);
            float exposure = Mathf.Lerp(.25f, 1, Mathf.InverseLerp(-1140, 430, p.y));
            if (zone.zone is MountainZone.PowderBowl or MountainZone.GlacierBowl) exposure *= .76f;
            float gust = .84f + .22f * Mathf.Sin(Time.time * .74f + p.x * .012f)
                + .14f * Mathf.Sin(Time.time * 1.7f + p.z * .023f);
            Vector3 prevailing = config ? config.ridgeWind : Vector3.zero;
            wind = Vector3.Lerp(wind, prevailing * (exposure * gust * (1 - .76f * canopy) * (1 - .4f * resort)), blend);
            drift += prevailing * (gust * dt * .00045f);
            Shader.SetGlobalVector("_SkierBrush", new Vector4(p.x, p.y + 1.15f, p.z, 11));
            Shader.SetGlobalVector("_AlpineWind", new Vector4(wind.x, wind.z, drift.x, drift.z));

            skid = Mathf.Clamp01(Mathf.Abs(m.Slip) / 5 + m.Brake * .5f + Mathf.Abs(m.HockeyStop) * .6f);
            float pace = Mathf.Clamp01(m.Speed / 12);
            float rough = zone.zone == MountainZone.MogulField ? .55f : rock * .4f;
            chatter = m.Grounded ? pace * Mathf.Clamp01((snow.roughness + rough) * (.25f + skid + Mathf.Abs(m.Edge))
                + Mathf.Abs(m.Load - 1) * .32f) : 0;
            depth = Mathf.Lerp(depth, snow.depth * (.8f + zone.snowVariation * .4f) * (1 - .35f * pace), blend);
            impact = Mathf.Clamp01(hit.ImpactSpeed * (.35f + .65f * hit.ImpactCos) / 14);
            float plume = m.Grounded && surface == Surface.Powder ? pace * (.32f + skid + landing) : 0;
            cover = Mathf.Clamp01(cover + dt * (plume * .58f - .018f - .05f * pace) - landing * .09f);
            frost = Mathf.Max(frost - dt * .72f, Mathf.Clamp01(plume * (.52f + landing)));
            Shader.SetGlobalFloat("_SkiSnowCover", cover);

            int halfStride = Mathf.FloorToInt(m.StridePhase / Mathf.PI + .5f);
            step = !reset && m.Grounded && halfStride != stride && m.Speed > .2f ? (halfStride - 1) & 1 : -1;
            stride = halfStride;
            shedDelay -= dt;
            float distance = (tree - p).magnitude;
            shed = shedDelay <= 0 && distance < 9 && ((distance < 2 && m.Speed > 2) || gust > 1.12f);
            if (shed) shedDelay = 2.7f;
        }

        public void Vibrate(float strength, float dt)
        {
            var device = Gamepad.current;
            if (device != pad || strength <= 0) Silence();
            if (device == null || strength <= 0) return;
            buzzDelay -= dt;
            float change = Mathf.Abs(snow.roughness - previousRoughness);
            previousRoughness = snow.roughness;
            if (buzzDelay <= 0 && (chatter > .12f || change > .15f && chatter > 0))
            {
                buzz = Mathf.Min(.28f, chatter * .21f + change * .25f);
                buzzDelay = .32f - .2f * chatter;
            }
            buzz = Mathf.Max(buzz, Mathf.Max(landing * .7f, impact * .85f));
            if (buzz > 0 || pad != null)
            {
                device.SetMotorSpeeds(buzz * strength, Mathf.Clamp01(buzz * strength * (.3f + snow.roughness)));
                pad = buzz > 0 ? device : null;
                buzz = Mathf.Max(0, buzz - dt * 4.8f);
            }
        }

        public void Silence()
        {
            if (pad != null && pad.added) pad.ResetHaptics();
            pad = null;
            buzz = 0;
        }

        public void Consume()
        {
            hit = default;
            takeoff = false;
            landing = impact = 0;
        }
    }
}
