using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Backcountry
{
    sealed class ChaseCamera
    {
        readonly Camera camera;
        float yaw, orbit, pitch, tilt, roll, lookLead, distance = 4.65f;
        float filteredSpeed, inertia, trickBlend, shoulderCheck;
        float smoothDynDist = 4.65f, smoothTerrainLift;
        Vector3 eyeOffset;

        public static float LensBlend(float dt) => 1f - Mathf.Exp(-4f * Mathf.Min(dt, .05f));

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

        public void Follow(in SkierPoseState pose, ISnow field, SkierView skier, bool firstPerson,
            float dt, bool reset, Vector2 look, bool looking, float scroll,
            GameSettings settings, Volume volume)
        {
            Vector3 p = pose.Position;
            float clampedDt = reset ? 1f : Mathf.Min(dt, 0.05f);
            if (reset)
            {
                yaw = pose.Heading;
                inertia = trickBlend = shoulderCheck = 0f;
                orbit = pitch = roll = lookLead = smoothTerrainLift = 0f;
                filteredSpeed = pose.Speed;
                smoothDynDist = distance;
            }
            float smooth = reset ? 1f : 1f - Mathf.Exp(-7.5f * clampedDt);
            float fastSmooth = reset ? 1f : 1f - Mathf.Exp(-14f * clampedDt);
            float camMotion = settings != null ? settings.cameraMovement : 0.85f;
            float baseFov = settings != null ? settings.baseFov : 80f;
            bool dynFov = settings == null || settings.dynamicFov;

            if (looking)
            {
                float lookSens = settings != null ? settings.lookSensitivity : 1.0f;
                float invY = settings != null && settings.invertLookY ? -1f : 1f;
                orbit += look.x * lookSens;
                if (firstPerson) orbit = Mathf.Clamp(orbit, -110f, 110f);
                pitch = Mathf.Clamp(pitch - look.y * lookSens * invY, firstPerson ? -58f : -32f, firstPerson ? 75f : 38f);
            }
            else
            {
                orbit = Mathf.LerpAngle(orbit, 0f, smooth);
                pitch = Mathf.Lerp(pitch, 0f, smooth);
            }

            filteredSpeed = Mathf.Lerp(filteredSpeed, pose.Speed, smooth);
            float speed = Mathf.Clamp01(filteredSpeed / 30f);
            bool touringOrFoot = pose.Mode != TraversalMode.AlpineSkiing;
            float facing = pose.Heading;
            if (pose.FreeExplore && pose.Switch) facing += 180;
            float targetHeading = touringOrFoot
                ? pose.Heading
                : Mathf.LerpAngle(pose.Travel, facing, firstPerson ? 0.46f : 0.24f);

            // During a hockey stop keep the camera aligned smoothly along downhill travel instead of whipping sideways!
            float hockeyAmt = Mathf.Abs(pose.HockeyStop);
            if (!touringOrFoot && hockeyAmt > 0.1f && pose.Speed > 2.2f)
                targetHeading = Mathf.LerpAngle(targetHeading, pose.Travel, hockeyAmt * 0.65f);

            bool inFlight = pose.FreeExplore && !pose.Grounded && pose.Speed > 3f;
            bool steady = !firstPerson || settings == null || settings.stabilizeTricks;
            if (inFlight) targetHeading = steady ? pose.Travel : pose.Heading;
            // Interpolation already removes fixed-step quantization. Filter only the body contribution.
            yaw = Mathf.LerpAngle(yaw, targetHeading, firstPerson ? fastSmooth : smooth);
            trickBlend = Mathf.Lerp(trickBlend, inFlight ? 1f : 0f, fastSmooth);

            Vector3 forward = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            // Speed-scaled look-ahead (~1.0-1.5 s ahead) lets the skier read rollovers and steep drops naturally!
            float nearDistance = 5f + 14f * speed;
            float farDistance = 16f + 32f * speed;
            Vector3 nearAhead = p + forward * nearDistance;
            Vector3 farAhead = p + forward * farDistance;
            float hNow = field.Height(p.x, p.z);
            float gradeNear = Mathf.Atan2(hNow - field.Height(nearAhead.x, nearAhead.z), nearDistance) * Mathf.Rad2Deg;
            float gradeFar = Mathf.Atan2(hNow - field.Height(farAhead.x, farAhead.z), farDistance) * Mathf.Rad2Deg;
            // A rollover should reveal the valley before the head follows the landing.
            float targetGrade = Mathf.Lerp(gradeNear, gradeFar, 0.35f + 0.18f * speed);
            if (firstPerson) targetGrade = Mathf.Lerp(targetGrade, tilt, 0.62f * trickBlend);
            tilt = Mathf.Lerp(tilt, Mathf.Clamp(targetGrade, -24f, 44f), smooth);

            float rush = Mathf.SmoothStep(0f, 1f, speed);
            float speedBoost = dynFov ? rush * (firstPerson ? 3.5f : 6.0f) * (0.4f + 0.6f * camMotion) : 0f;
            float targetFov = (firstPerson ? baseFov : Mathf.Clamp(baseFov - 10f, 52f, 68f)) + speedBoost;
            float nextFov = Mathf.Lerp(camera.fieldOfView, targetFov, reset ? 1f : LensBlend(dt));
            if (reset || Mathf.Abs(nextFov - camera.fieldOfView) > 0.12f || (Mathf.Abs(targetFov - camera.fieldOfView) > 0.001f && Mathf.Abs(nextFov - targetFov) < 0.02f))
                camera.fieldOfView = nextFov;

            // Subtle dynamic peripheral vignette at high skiing speeds (ultra-restrained, photographic)
            if (volume != null && volume.sharedProfile != null && volume.sharedProfile.TryGet<Vignette>(out var vig))
            {
                vig.active = true;
                vig.intensity.overrideState = true;
                vig.intensity.value = Mathf.Lerp(0.05f, 0.16f, speed * speed * camMotion);
            }

            if (settings != null && volume != null && volume.sharedProfile != null &&
                volume.sharedProfile.TryGet<MotionBlur>(out var blur))
            {
                // URP scales screen displacement per frame. Limit long exposures on slow frames and cuts.
                float shutter = reset || dt <= 0f || looking ? 0f : Mathf.Min(1.5f, 1f / (60f * dt));
                blur.intensity.value = settings.MotionBlurIntensity * rush * shutter * (1f - 0.65f * hockeyAmt);
            }

            if (firstPerson)
            {
                // Keep downhill translation exact. Dampen only movement relative to the boots.
                Vector3 offset = skier.FirstPersonEyePos - p;
                float inverted = Mathf.InverseLerp(0.55f, -0.15f, (pose.Rotation * Vector3.up).y);
                offset = Vector3.Lerp(offset, Vector3.up * 1.22f, inverted);
                eyeOffset = Vector3.Lerp(eyeOffset, offset, reset ? 1f : 1f - Mathf.Exp(-11f * clampedDt));
                Vector3 absorbed = Vector3.ClampMagnitude(eyeOffset - offset, .095f);
                float accel = Mathf.Clamp(pose.Acceleration / 12f, -1f, 1f);
                inertia = Mathf.Lerp(inertia, pose.Grounded ? accel : 0f, smooth);
                shoulderCheck = Mathf.Lerp(shoulderCheck, pose.Switch ? 1f : 0f, fastSmooth);
                float glance = Mathf.InverseLerp(15f, 60f, pitch);
                Vector3 eyePoint = p + offset + absorbed + forward * (.075f * glance - .044f * inertia * camMotion)
                    + shoulderCheck * (forward * .115f + Vector3.up * .047f);
                eyePoint.y = Mathf.Max(eyePoint.y, field.Height(eyePoint.x, eyePoint.z) + .54f);
                float bank = touringOrFoot ? 0f : -(pose.Edge + pose.HockeyStop * .4f)
                    * Mathf.Clamp01(pose.Speed / 7f) * 7f * (settings?.cameraBank ?? .45f) * (1f - trickBlend);
                roll = Mathf.Lerp(roll, bank, smooth);

                float active = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(pose.Speed / 5f));
                float neutral = Mathf.Lerp(12f, 22f, active) + tilt * .52f - 4f * shoulderCheck;
                float response = -1.3f * inertia + 1.6f * pose.Compression + 2f * trickBlend;
                float fpPitch = Mathf.Clamp(neutral + response * camMotion + pitch, -70f, 81f);
                camera.transform.SetPositionAndRotation(eyePoint, Quaternion.Euler(fpPitch, yaw + orbit, roll));
                return;
            }

            // Optional heroic freeride third-person chase perspective with silky distance & terrain-clearance damping
            distance = Mathf.Clamp(distance - scroll * 0.015f, 2.8f, 9.5f);
            float targetDynDist = distance - rush * 0.38f - pose.Tuck * 0.25f;
            smoothDynDist = Mathf.Lerp(smoothDynDist, targetDynDist, smooth);
            lookLead = Mathf.Lerp(lookLead, touringOrFoot ? 0f : pose.Edge * speed * 0.65f * camMotion, smooth);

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
