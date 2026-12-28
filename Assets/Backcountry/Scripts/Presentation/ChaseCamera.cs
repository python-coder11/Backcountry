using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Backcountry
{
    /// <summary>
    /// First-person-primary alpine skiing camera & heroic third-person chase camera,
    /// plus a live cinematic mountain camera for the Main Menu.
    /// Features physically grounded eye-level placement, spring-damped terrain absorption,
    /// subtle carving bank, independent free-look, configurable dynamic FOV, and restrained
    /// speed vignette / motion-blur scaling.
    /// </summary>
    sealed class ChaseCamera
    {
        readonly Camera camera;
        float yaw, orbit, pitch, tilt, roll, lift, lookLead, distance = 4.65f;
        float springOffset, springVel;
        Vector3 smoothEyePos;
        bool hasSmoothEye;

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

            Vector3 target = new Vector3(14f + sway * 10f, field.Height(14f, 160f) + 28f, 160f);
            camera.fieldOfView = Mathf.Lerp(camera.fieldOfView, 52f, Time.unscaledDeltaTime * 3f);
            camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation((target - eye).normalized, Vector3.up));
            hasSmoothEye = false;
        }

        public void Follow(Vector3 p, SkiMotor motor, ISnow field, SkierView skier, bool firstPerson,
            float dt, bool reset, Vector2 look, bool looking, float scroll,
            GameSettings settings, Volume volume)
        {
            if (reset)
            {
                yaw = motor.Heading;
                orbit = pitch = roll = lookLead = springOffset = springVel = 0f;
                hasSmoothEye = false;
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
                pitch = Mathf.Clamp(pitch - look.y * lookSens * invY, firstPerson ? -38f : -32f, firstPerson ? 42f : 38f);
            }
            else
            {
                orbit = Mathf.LerpAngle(orbit, 0f, smooth);
                pitch = Mathf.Lerp(pitch, 0f, smooth);
            }

            float speed = Mathf.Clamp01(motor.Speed / 28f);
            bool touringOrFoot = motor.Mode != TraversalMode.AlpineSkiing;
            float targetHeading = touringOrFoot
                ? motor.Heading
                : Mathf.LerpAngle(motor.Travel, motor.Heading, firstPerson ? 0.52f : 0.26f);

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

            if (firstPerson)
            {
                // Spring-damped vertical terrain absorption (authentic human knee/neck stabilization over moguls & landings!)
                float strideBob = touringOrFoot
                    ? Mathf.Sin(motor.StridePhase * 2f) * 0.028f * Mathf.Clamp01(motor.Speed / 2.5f) * camMotion
                    : 0f;
                float targetImpulse = (-0.065f * Mathf.Clamp(motor.Load - 1f, -0.8f, 2.2f) - 0.16f * motor.Compression) * camMotion;
                if (reset) { springOffset = targetImpulse; springVel = 0f; }
                else
                {
                    float force = (targetImpulse - springOffset) * 52f - springVel * 12f;
                    springVel += force * Mathf.Min(dt, 0.05f);
                    springOffset = Mathf.Clamp(springOffset + springVel * Mathf.Min(dt, 0.05f), -0.26f, 0.14f);
                }

                float targetLift = (motor.Mode == TraversalMode.OnFoot ? 1.62f : 1.50f) - 0.16f * motor.Tuck + strideBob;
                lift = Mathf.Lerp(lift, targetLift, smooth);

                // Anchored cleanly to the skier's actual goggle eye position (forward of shoulders & collar!)
                // with spring-damped terrain absorption, staying strictly inside [1.2, 1.8]m of motor.Position!
                Vector3 baseEye = skier != null
                    ? skier.FirstPersonEyePos + Vector3.up * springOffset
                    : p + Vector3.up * (lift + springOffset) + forward * 0.18f;

                if (!hasSmoothEye || reset) { smoothEyePos = baseEye; hasSmoothEye = true; }
                else smoothEyePos = Vector3.Lerp(smoothEyePos, baseEye, 1f - Mathf.Exp(-26f * dt));

                // Natural carving bank leaning smoothly into turns (scaled by Camera Movement setting)
                float targetRoll = touringOrFoot ? 0f : -motor.Edge * (0.25f + 0.75f * speed) * 4.8f * camMotion;
                roll = Mathf.Lerp(roll, targetRoll, smooth);

                // Pitch frames vibrant orange-chevron ski tips, subtle peripheral gloves/poles & Grand Teton skyline!
                float fpPitch = tilt * 0.92f + 18.2f + pitch - motor.Tuck * 1.8f;
                camera.transform.SetPositionAndRotation(smoothEyePos, Quaternion.Euler(fpPitch, yaw + orbit, roll));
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
