using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Backcountry
{
    sealed class ChaseCamera
    {
        readonly Camera camera;
        float yaw, orbit, pitch, tilt, roll, lookLead, distance = 4.65f;
        float filteredSpeed, gaze;
        float smoothDynDist = 4.65f, smoothTerrainLift;
        Vector3 eyeOffset;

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
                yaw = gaze = pose.Heading;
                orbit = pitch = roll = lookLead = smoothTerrainLift = 0f;
                filteredSpeed = pose.Speed;
                smoothDynDist = distance;
            }
            float smooth = reset ? 1f : 1f - Mathf.Exp(-7.5f * clampedDt);
            float fastSmooth = reset ? 1f : 1f - Mathf.Exp(-14f * clampedDt);
            float camMotion = settings != null ? settings.cameraMovement : 0.85f;
            float baseFov = settings != null ? settings.baseFov : 70f;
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

            if (pose.FreeExplore && !pose.Grounded && pose.Speed > 3)
                targetHeading = pose.Travel;
            // Suppress fixed-step changes in ski heading before they reach the camera motion vectors.
            gaze = Mathf.LerpAngle(gaze, targetHeading, fastSmooth);
            yaw = Mathf.LerpAngle(yaw, gaze, firstPerson ? fastSmooth : smooth);

            Vector3 forward = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            // Speed-scaled look-ahead (~1.0-1.5 s ahead) lets the skier read rollovers and steep drops naturally!
            float nearDistance = 9f + 11f * speed;
            float farDistance = 26f + 22f * speed;
            Vector3 nearAhead = p + forward * nearDistance;
            Vector3 farAhead = p + forward * farDistance;
            float hNow = field.Height(p.x, p.z);
            float gradeNear = Mathf.Atan2(hNow - field.Height(nearAhead.x, nearAhead.z), nearDistance) * Mathf.Rad2Deg;
            float gradeFar = Mathf.Atan2(hNow - field.Height(farAhead.x, farAhead.z), farDistance) * Mathf.Rad2Deg;
            float targetGrade = Mathf.Lerp(gradeNear, gradeFar, 0.44f);
            tilt = Mathf.Lerp(tilt, Mathf.Clamp(targetGrade, -24f, 44f), smooth);

            // Restrained dynamic FOV avoids GoPro fisheye compression that flattens steep alpine terrain!
            float rush = Mathf.SmoothStep(0f, 1f, speed);
            float speedBoost = dynFov ? rush * (firstPerson ? 5.5f : 6.0f) * (0.4f + 0.6f * camMotion) : 0f;
            float targetFov = (firstPerson ? baseFov : Mathf.Clamp(baseFov - 10f, 52f, 68f)) + speedBoost;
            float nextFov = Mathf.Lerp(camera.fieldOfView, targetFov, reset ? 1f : 1f - Mathf.Exp(-4f * clampedDt));
            if (reset || Mathf.Abs(nextFov - camera.fieldOfView) > 0.04f) camera.fieldOfView = nextFov;

            // Subtle dynamic peripheral vignette at high skiing speeds (restrained, photographic)
            if (volume != null && volume.sharedProfile != null && volume.sharedProfile.TryGet<Vignette>(out var vig))
            {
                vig.active = true;
                vig.intensity.overrideState = true;
                vig.intensity.value = Mathf.Lerp(0.08f, 0.22f, speed * speed * camMotion);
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
                // Filter the head relative to the skis. Filtering world position leaves the camera
                // behind the shoulders by almost a metre at downhill speeds.
                float bob = touringOrFoot
                    ? Mathf.Sin(pose.StridePhase * 2f) * 0.022f * Mathf.Clamp01(pose.Speed / 2.5f) * camMotion
                    : 0f;
                Vector3 offset = skier.FirstPersonEyePos - p;
                eyeOffset = Vector3.Lerp(eyeOffset, offset, reset ? 1f : 1f - Mathf.Exp(-20f * clampedDt));
                Vector3 eyePoint = p + offset + Vector3.ClampMagnitude(eyeOffset - offset, 0.055f) + Vector3.up * bob;
                float bank = touringOrFoot ? 0f : -(pose.Edge + pose.HockeyStop * 0.6f) * Mathf.Clamp01(pose.Speed / 7f) * 6.5f * camMotion;
                roll = Mathf.Lerp(roll, bank, smooth);
                // Natural horizon-anchored human gaze (~56% slope follow vs old 80%): lets steep faces visibly
                // drop away beneath your skis while distant mountains and vertical trees preserve scale!
                float fpPitch = tilt * 0.56f + 13.5f - 1.5f * rush * camMotion + pitch;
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
