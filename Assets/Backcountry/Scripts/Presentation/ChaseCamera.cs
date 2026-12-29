using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Backcountry
{
    sealed class ChaseCamera
    {
        readonly Camera camera;
        float yaw, orbit, pitch, tilt, roll, lookLead, distance = 4.65f;
        Vector3 eyeOffset;

        public float CurrentHeading => Mathf.Repeat(yaw + orbit, 360f);

        public ChaseCamera(Camera camera) => this.camera = camera;

        /// <summary>
        /// Live cinematic sweeping camera over sunlit Juniper Summit, snow-draped conifers,
        /// and the blazing Grand Teton panorama for the Main Menu!
        /// </summary>
        public void FollowMenu(ISnow field, float time)
        {
            // Gentle sweeping alpine crane arc above the upper ridge looking downrange toward the blazing sun!
            float sway = Mathf.Sin(time * 0.14f);
            float driftZ = Mathf.Cos(time * 0.10f) * 14f;
            Vector3 eye = new Vector3(-24f + sway * 18f, 0f, -18f + driftZ);
            eye.y = field.Height(eye.x, eye.z) + 11.5f + Mathf.Sin(time * 0.19f) * 1.4f;

            Vector3 target = new Vector3(14f + sway * 10f, field.Height(14f, 160f) + 49f, 160f);
            camera.fieldOfView = Mathf.Lerp(camera.fieldOfView, 52f, Time.unscaledDeltaTime * 3f);
            camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation((target - eye).normalized, Vector3.up));
        }

        public void Follow(Vector3 p, SkiMotor motor, ISnow field, SkierView skier, bool firstPerson,
            float dt, bool reset, Vector2 look, bool looking, float scroll,
            GameSettings settings, Volume volume)
        {
            if (reset)
            {
                yaw = motor.Heading;
                orbit = pitch = roll = lookLead = 0f;
            }
            float smooth = reset ? 1f : 1f - Mathf.Exp(-7.5f * dt);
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
                : Mathf.LerpAngle(motor.Travel, facing, firstPerson ? 0.52f : 0.26f);

            if (motor.FreeExplore && !motor.Grounded && motor.Speed > 3)
                targetHeading = motor.Travel;
            yaw = Mathf.LerpAngle(yaw, targetHeading,
                reset ? 1f : 1f - Mathf.Exp((firstPerson ? -13f : -7.5f) * dt));

            Vector3 forward = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            Vector3 nearAhead = p + forward * 8f;
            Vector3 farAhead = p + forward * 24f;
            float hNow = field.Height(p.x, p.z);
            float gradeNear = Mathf.Atan2(hNow - field.Height(nearAhead.x, nearAhead.z), 8f) * Mathf.Rad2Deg;
            float gradeFar = Mathf.Atan2(hNow - field.Height(farAhead.x, farAhead.z), 24f) * Mathf.Rad2Deg;
            float targetGrade = Mathf.Lerp(gradeNear, gradeFar, 0.38f);
            tilt = Mathf.Lerp(tilt, Mathf.Clamp(targetGrade, -24f, 38f), smooth);

            // Configurable Field of View with smooth speed-dependent peripheral expansion!
            float speedBoost = dynFov ? speed * (firstPerson ? 11.5f : 9.5f) * (0.4f + 0.6f * camMotion) : 0f;
            float targetFov = (firstPerson ? baseFov : Mathf.Clamp(baseFov - 16f, 52f, 70f)) + speedBoost;
            camera.fieldOfView = Mathf.Lerp(camera.fieldOfView, targetFov, smooth);

            // Subtle dynamic peripheral vignette at high skiing speeds (restrained, photographic)
            if (volume != null && volume.sharedProfile != null && volume.sharedProfile.TryGet<Vignette>(out var vig))
            {
                vig.active = true;
                vig.intensity.overrideState = true;
                vig.intensity.value = Mathf.Lerp(0.08f, 0.22f, speed * speed * camMotion);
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
                eyeOffset = Vector3.Lerp(eyeOffset, offset, reset ? 1f : 1f - Mathf.Exp(-23f * dt));
                Vector3 eyePoint = p + offset + Vector3.ClampMagnitude(eyeOffset - offset, 0.055f) + Vector3.up * bob;
                float bank = touringOrFoot ? 0f : -motor.Edge * Mathf.Clamp01(motor.Speed / 7f) * 7f * camMotion;
                roll = Mathf.Lerp(roll, bank, smooth);
                float fpPitch = tilt * 0.80f + 20f + pitch;
                camera.transform.SetPositionAndRotation(eyePoint, Quaternion.Euler(fpPitch, yaw + orbit, roll));
                return;
            }

            // Optional heroic freeride third-person chase perspective
            distance = Mathf.Clamp(distance - scroll * 0.015f, 2.8f, 9.5f);
            float dynamicDist = distance + speed * 0.50f - motor.Tuck * 0.25f;
            lookLead = Mathf.Lerp(lookLead, touringOrFoot ? 0f : motor.Edge * speed * 0.65f * camMotion, smooth);

            Vector3 right = Quaternion.Euler(0f, yaw + orbit, 0f) * Vector3.right;
            Vector3 aim = p + Vector3.up * 1.10f + right * lookLead;
            float elevation = 16.5f + (tilt - 18f) * 0.48f + pitch;
            Vector3 eye = aim - Quaternion.Euler(elevation, yaw + orbit, 0f) * Vector3.forward * dynamicDist;
            float minEyeY = field.Height(eye.x, eye.z) + 1.05f;
            if (eye.y < minEyeY) eye.y = minEyeY;
            camera.transform.SetPositionAndRotation(eye,
                Quaternion.LookRotation(aim - eye) * Quaternion.Euler(-7.0f, 0f, 0f));
        }
    }
}
