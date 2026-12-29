using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Backcountry
{
    sealed class ChaseCamera
    {
        readonly Camera camera;
        float yaw, orbit, pitch, tilt, roll, lookLead, distance = 4.65f;
        float smoothDynDist = 4.65f, smoothTerrainLift;
        Vector3 eyeOffset;
        float inertia, compression;

        public float CurrentHeading => Mathf.Repeat(yaw + orbit, 360f);

        public ChaseCamera(Camera camera) => this.camera = camera;

        /// <summary>
        /// Live cinematic sweeping camera over sunlit Mount Juniper Ridge, snow-draped conifers,
        /// alpine bowls, mid-mountain lodge, distant base valley, and the Grand Teton panorama!
        /// </summary>
        public void FollowMenu(ISnow field, float time)
        {
            float sway = Mathf.Sin(time * 0.13f);
            float driftZ = Mathf.Cos(time * 0.09f) * 18f;
            Vector3 eye = new Vector3(-28f + sway * 24f, 0f, -24f + driftZ);
            eye.y = field.Height(eye.x, eye.z) + 14.5f + Mathf.Sin(time * 0.18f) * 1.6f;

            Vector3 target = new Vector3(18f + sway * 16f, field.Height(18f, 220f) + 52f, 220f);
            camera.fieldOfView = Mathf.Lerp(camera.fieldOfView, 52f, Time.unscaledDeltaTime * 3f);
            camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation((target - eye).normalized, Vector3.up));
        }

        public void Follow(Vector3 p, SkiMotor motor, ISnow field, SkierView skier, bool firstPerson,
            float dt, bool reset, Vector2 look, bool looking, float scroll,
            GameSettings settings, Volume volume, SnowFeedback feedback)
        {
            float clampedDt = reset ? 1f : Mathf.Min(dt, 0.05f);
            if (reset)
            {
                yaw = motor.Heading;
                orbit = pitch = roll = lookLead = smoothTerrainLift = 0f;
                smoothDynDist = distance;
                inertia = compression = 0;
            }
            float smooth = reset ? 1f : 1f - Mathf.Exp(-7.5f * clampedDt);
            float fastSmooth = reset ? 1f : 1f - Mathf.Exp(-14f * clampedDt);
            float camMotion = settings != null ? settings.cameraMovement : 0.85f;
            float baseFov = settings != null ? settings.baseFov : 78f;
            bool dynFov = settings == null || settings.dynamicFov;

            if (looking)
            {
                float lookSens = settings != null ? settings.lookSensitivity : 1.0f;
                float invY = settings != null && settings.invertLookY ? -1f : 1f;
                orbit += look.x * lookSens;
                if (firstPerson) orbit = Mathf.Clamp(orbit, -110f, 110f);
                pitch = Mathf.Clamp(pitch - look.y * lookSens * invY, firstPerson ? -38f : -32f, 38f);
            }
            else
            {
                orbit = Mathf.LerpAngle(orbit, 0f, smooth);
                pitch = Mathf.Lerp(pitch, 0f, smooth);
            }

            float speed = Mathf.Clamp01(motor.Speed / 28f);
            bool touringOrFoot = motor.Mode != TraversalMode.AlpineSkiing;
            float facing = motor.Heading;
            if (motor.FreeExplore && motor.Switch) facing += 180;
            float targetHeading = touringOrFoot
                ? motor.Heading
                : Mathf.LerpAngle(motor.Travel, facing, firstPerson ? 0.46f : 0.24f);

            // During a hockey stop keep the camera aligned smoothly along downhill travel instead of whipping sideways!
            float hockeyAmt = Mathf.Abs(motor.HockeyStop);
            if (!touringOrFoot && hockeyAmt > 0.1f && motor.Speed > 2.2f)
                targetHeading = Mathf.LerpAngle(targetHeading, motor.Travel, hockeyAmt * 0.65f);

            if (motor.FreeExplore && !motor.Grounded && motor.Speed > 3)
                targetHeading = motor.Travel;
            yaw = Mathf.LerpAngle(yaw, targetHeading,
                reset ? 1f : 1f - Mathf.Exp((firstPerson ? -11.5f : -7.0f) * clampedDt));

            Vector3 forward = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            Vector3 nearAhead = p + forward * 8f;
            Vector3 farAhead = p + forward * 24f;
            float hNow = field.Height(p.x, p.z);
            float gradeNear = Mathf.Atan2(hNow - field.Height(nearAhead.x, nearAhead.z), 8f) * Mathf.Rad2Deg;
            float gradeFar = Mathf.Atan2(hNow - field.Height(farAhead.x, farAhead.z), 24f) * Mathf.Rad2Deg;
            float targetGrade = Mathf.Lerp(gradeNear, gradeFar, .38f + speed * .25f);
            if (!motor.Grounded && !reset) targetGrade = Mathf.Lerp(tilt, gradeFar, .18f);
            inertia = Mathf.Lerp(inertia, Mathf.Clamp(-motor.Acceleration / 12, -1, 1), smooth);
            compression = Mathf.Max(Mathf.Max(feedback.landing, feedback.impact), compression * Mathf.Exp(-7 * clampedDt));
            tilt = Mathf.Lerp(tilt, Mathf.Clamp(targetGrade, -24f, 38f), smooth);

            // Configurable Field of View with smooth speed-dependent peripheral expansion.
            // Deadband tiny sub-0.2 deg FOV drift so URP's texel-snapped directional shadow frustum stays rock-steady!
            float speedBoost = dynFov ? speed * (firstPerson ? 10.5f : 8.5f) * (0.4f + 0.6f * camMotion) : 0f;
            float targetFov = (firstPerson ? baseFov : Mathf.Clamp(baseFov - 16f, 52f, 70f)) + speedBoost;
            if (reset || Mathf.Abs(targetFov - camera.fieldOfView) > 0.22f)
            {
                float fovSmooth = reset ? 1f : 1f - Mathf.Exp(-3.2f * clampedDt);
                camera.fieldOfView = Mathf.Lerp(camera.fieldOfView, targetFov, fovSmooth);
            }

            // Subtle dynamic peripheral vignette at high skiing speeds (restrained, photographic)
            if (volume != null && volume.sharedProfile != null && volume.sharedProfile.TryGet<Vignette>(out var vig))
            {
                vig.active = true;
                vig.intensity.overrideState = true;
                bool lens = firstPerson && settings.goggles;
                vig.color.Override(lens ? Color.Lerp(new Color(.095f, .05f, .014f), new Color(.68f, .8f, .93f), feedback.frost) : Color.black);
                vig.intensity.value = Mathf.Lerp(.08f, .18f, speed * speed * camMotion)
                    + (lens ? .055f + feedback.frost * .14f : 0);
            }

            if (settings != null && volume != null && volume.sharedProfile != null &&
                volume.sharedProfile.TryGet<MotionBlur>(out var blur))
                blur.intensity.value = settings.MotionBlurIntensity * Mathf.SmoothStep(0f, 1f, speed * 1.3f);

            if (firstPerson)
            {
                // Filter the head relative to the skis. Filtering world position leaves the camera
                // behind the shoulders by almost a metre at downhill speeds.
                float bob = touringOrFoot
                    ? Mathf.Sin(motor.StridePhase * 2f) * 0.022f * Mathf.Clamp01(motor.Speed / 2.5f) * camMotion
                    : 0f;
                Vector3 offset = skier.FirstPersonEyePos - p;
                eyeOffset = Vector3.Lerp(eyeOffset, offset, reset ? 1f : 1f - Mathf.Exp(-20f * clampedDt));
                Vector3 lag = eyeOffset - offset;
                lag.y += bob - compression * .026f * camMotion;
                lag += forward * (inertia * .025f * camMotion);
                Vector3 eyePoint = p + offset + Vector3.ClampMagnitude(lag, .048f);
                float bank = touringOrFoot || !motor.Grounded ? 0 : -Mathf.Clamp(motor.Edge + motor.HockeyStop * .45f, -1, 1)
                    * Mathf.Clamp01(motor.Speed / 7) * 4.2f * camMotion;
                roll = Mathf.Lerp(roll, bank, smooth);
                float fpPitch = tilt * .8f + 18f + pitch + (inertia * 1.25f + compression * 1.65f) * camMotion;
                camera.transform.SetPositionAndRotation(eyePoint, Quaternion.Euler(fpPitch, yaw + orbit, roll));
                return;
            }

            // Optional heroic freeride third-person chase perspective with silky distance & terrain-clearance damping
            distance = Mathf.Clamp(distance - scroll * 0.015f, 2.8f, 9.5f);
            float targetDynDist = distance + speed * 0.50f - motor.Tuck * 0.25f;
            smoothDynDist = Mathf.Lerp(smoothDynDist, targetDynDist, smooth);
            lookLead = Mathf.Lerp(lookLead, touringOrFoot ? 0f : motor.Edge * speed * 0.65f * camMotion, smooth);

            Vector3 right = Quaternion.Euler(0f, yaw + orbit, 0f) * Vector3.right;
            Vector3 aim = p + Vector3.up * 1.10f + right * lookLead;
            float elevation = 16.5f + (tilt - 18f) * 0.48f + pitch;
            Vector3 eye = aim - Quaternion.Euler(elevation, yaw + orbit, 0f) * Vector3.forward * smoothDynDist;
            float minEyeY = field.Height(eye.x, eye.z) + 1.05f;
            float neededLift = Mathf.Max(0f, minEyeY - eye.y);
            smoothTerrainLift = neededLift > smoothTerrainLift
                ? Mathf.Lerp(smoothTerrainLift, neededLift, fastSmooth)
                : Mathf.Lerp(smoothTerrainLift, neededLift, smooth);
            eye.y = Mathf.Max(minEyeY - 0.12f, eye.y + smoothTerrainLift);
            camera.transform.SetPositionAndRotation(eye,
                Quaternion.LookRotation(aim - eye) * Quaternion.Euler(-7.0f, 0f, 0f));
        }
    }
}
