using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Backcountry
{
    sealed class ChaseCamera
    {
        readonly Camera camera;
        float yaw, orbit, pitch, tilt, roll, lookLead, distance = 4.65f;
        float filteredSpeed, inertia, trickBlend;
        float smoothDynDist = 4.65f, smoothTerrainLift;
        float tactileTime, powderFeel, iceFeel, carveG, yawApexLead, landingDip;
        Vector3 eyeOffset;

        public static float LensBlend(float dt) => 1f - Mathf.Exp(-4f * Mathf.Min(dt, .05f));

        public float CurrentHeading => Mathf.Repeat(yaw + orbit, 360f);

        public ChaseCamera(Camera camera, float followDistance = 4.65f)
        {
            this.camera = camera;
            distance = followDistance;
        }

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
            GameSettings settings, Volume volume, float powderPlume = 0f, float sweep = 0f)
        {
            Vector3 p = pose.Position;
            float clampedDt = reset ? 1f : Mathf.Min(dt, 0.05f);
            if (reset)
            {
                yaw = pose.Heading;
                inertia = trickBlend = 0f;
                orbit = pitch = roll = lookLead = smoothTerrainLift = 0f;
                tactileTime = powderFeel = iceFeel = carveG = yawApexLead = landingDip = 0f;
                filteredSpeed = pose.Speed;
                smoothDynDist = distance;
            }
            tactileTime += clampedDt;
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
            float hockeyAmt = Mathf.Abs(pose.HockeyStop);
            bool inFlight = pose.FreeExplore && !pose.Grounded && !pose.Grinding && pose.Speed > 3f;
            bool steady = !firstPerson || settings == null || settings.stabilizeTricks;
            float travelYaw = pose.Velocity.sqrMagnitude > 0.5f
                ? Mathf.Atan2(pose.Velocity.x, pose.Velocity.z) * Mathf.Rad2Deg
                : yaw;
            // Let the head catch up through touchdown without snapping 180 degrees in a few frames.
            float spot = Mathf.SmoothStep(0f, 1f, pose.LandingReach);
            float targetHeading = pose.Grinding ? travelYaw :
                inFlight && !firstPerson ? Mathf.LerpAngle(yaw, pose.Heading, spot) : pose.Heading;
            // Goggle view follows the shoulders throughout a spin. Ease the lag out on touchdown.
            float responseYaw = firstPerson ? fastSmooth : smooth;
            if (firstPerson && steady) responseYaw = Mathf.Lerp(fastSmooth, smooth, trickBlend);
            float nextYaw = Mathf.LerpAngle(yaw, targetHeading, responseYaw);
            float turnLimit = firstPerson ? Mathf.Lerp(310f, 420f,
                Mathf.InverseLerp(65f, 95f, Mathf.Abs(Mathf.DeltaAngle(yaw, targetHeading)))) : 280f;
            yaw = steady && !reset && (inFlight || trickBlend > .00001f)
                ? Mathf.MoveTowardsAngle(yaw, nextYaw, turnLimit * clampedDt) : nextYaw;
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

            // Dynamic cinematic vignette: honors active Color Grade base, deepens gently with speed & powder plume immersion!
            if (volume != null && volume.sharedProfile != null && volume.sharedProfile.TryGet<Vignette>(out var vig))
            {
                float baseVig = settings != null ? settings.ColorGradeVignetteBase : 0.11f;
                float speedVig = 0.09f * speed * speed * camMotion;
                float plumeVig = firstPerson ? 0.075f * Mathf.Clamp01(powderPlume) * (0.4f + 0.6f * camMotion) : 0f;
                vig.active = true;
                vig.intensity.overrideState = true;
                vig.intensity.value = Mathf.Clamp(baseVig + speedVig + plumeVig, 0.04f, 0.34f);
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
                Vector3 offset = skier.HelmetCenter - p;
                float inverted = Mathf.InverseLerp(.55f, -.15f, (pose.Rotation * Vector3.up).y);
                offset = Vector3.Lerp(offset, Vector3.up * 1.55f, inverted);
                eyeOffset = Vector3.Lerp(eyeOffset, offset, reset ? 1f : 1f - Mathf.Exp(-15f * clampedDt));
                Vector3 absorbed = Vector3.ClampMagnitude(eyeOffset - offset, .055f);
                float accel = Mathf.Clamp(pose.Acceleration / 12f, -1f, 1f);
                inertia = Mathf.Lerp(inertia, pose.Grounded ? accel : 0f, smooth);

                // Tactile first-person surface feel: velvety float in powder, crisp hum on corduroy,
                // sharp chatter on ice, and gritty irregular granite rattle when sliding across rock!
                bool onGroundSki = pose.Grounded && !touringOrFoot;
                bool onSnow = onGroundSki && pose.Surface != Surface.Rock;
                powderFeel = Mathf.Lerp(powderFeel, onSnow && pose.Surface == Surface.Powder ? 1f : 0f, smooth);
                iceFeel    = Mathf.Lerp(iceFeel, onSnow && pose.Surface == Surface.Ice ? 1f : 0f, smooth);
                float targetG = onGroundSki ? Mathf.Clamp01((pose.Load - 0.85f) * 0.72f) : 0f;
                carveG = Mathf.Lerp(carveG, targetG, fastSmooth);
                float targetDip = onGroundSki ? Mathf.Clamp01(pose.Compression * 1.35f + pose.Stumble * 0.45f) : 0f;
                landingDip = Mathf.Lerp(landingDip, targetDip, targetDip > landingDip ? fastSmooth : smooth);

                float edgeAmt = Mathf.Abs(pose.Edge);
                float slipAmt = Mathf.Clamp01(Mathf.Abs(pose.Slip) / 4f + pose.Brake);
                float groundedScale = onSnow ? speed * (1f - trickBlend) * camMotion : 0f;

                // Soft buoyant low-frequency wave in deep powder vs crisp high-frequency chatter on hardpack/ice/rock
                float powBobY = powderFeel * Mathf.Sin(tactileTime * 3.8f) * 0.016f * groundedScale;
                float powRoll = powderFeel * Mathf.Sin(tactileTime * 2.9f + 0.7f) * 0.55f * groundedScale;
                float firmMask = (1f - powderFeel) * groundedScale;
                float rockAmp = pose.RockScrape * (1f - trickBlend) * camMotion * 1.25f;
                float chatterAmp = firmMask * (0.14f + 0.24f * edgeAmt + 0.28f * slipAmt) * (1f + 0.85f * iceFeel) + rockAmp;
                float microPitch = (Mathf.Sin(tactileTime * 31f) * 0.6f + Mathf.Sin(tactileTime * 53f) * 0.4f) * chatterAmp
                    + pose.Stumble * Mathf.Sin(tactileTime * 22f) * 1.8f * camMotion;
                float microRoll  = Mathf.Sin(tactileTime * 39f + 1.3f) * chatterAmp * 0.85f
                    + pose.Stumble * Mathf.Sin(tactileTime * 19f + 0.5f) * 2.4f * camMotion;

                // Gentle breathing cadence while stopped taking in a summit or glade vista
                float still = pose.Grounded ? 1f - Mathf.Clamp01(pose.Speed / 1.4f) : 0f;
                float breathWave = still * Mathf.Sin(tactileTime * 1.45f) * (0.35f + 0.65f * camMotion);

                // Subtle turn-apex head lead: eyes naturally look slightly into the turn like a real skier!
                float targetApexLead = touringOrFoot ? 0f : pose.Edge * speed * 4.4f * camMotion * (1f - trickBlend) * (1f - hockeyAmt * 0.6f);
                yawApexLead = Mathf.Lerp(yawApexLead, targetApexLead, smooth);

                float glance = Mathf.InverseLerp(15f, 60f, pitch);
                float bodyDipY = -(carveG * 0.032f + landingDip * 0.055f) * camMotion + powBobY + breathWave * 0.009f;
                Vector3 eyePoint = p + offset + absorbed + forward * (.075f * glance - .044f * inertia * camMotion)
                    + Vector3.up * bodyDipY;
                eyePoint.y = Mathf.Max(eyePoint.y, field.Height(eyePoint.x, eyePoint.z) + .54f);
                float bank = touringOrFoot ? 0f : -(pose.Edge + pose.HockeyStop * .42f)
                    * Mathf.Clamp01(pose.Speed / 6.5f) * 7.8f * (settings?.cameraBank ?? .45f) * (1f - trickBlend);
                roll = Mathf.Lerp(roll, bank, smooth);

                float active = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(pose.Speed / 5f));
                float neutral = Mathf.Lerp(12f, 22f, active) + tilt * .52f;
                float response = -1.35f * inertia + 2.25f * landingDip + 2f * trickBlend + 0.9f * carveG;
                float fpPitch = Mathf.Clamp(neutral + response * camMotion + microPitch + breathWave * 0.28f + pitch, -70f, 81f);
                float fpRoll = roll + powRoll + microRoll;
                Quaternion gaze = Quaternion.Euler(fpPitch, yaw + yawApexLead + orbit, fpRoll);
                Vector3 sight = gaze * Vector3.forward;
                // Keep the near plane outside the helmet even when looking back across a shoulder.
                eyePoint += Quaternion.Euler(0f, yaw + yawApexLead + orbit, 0f) * Vector3.forward * .132f;
                float clearance = Vector3.Dot(eyePoint - skier.HelmetCenter, sight) + camera.nearClipPlane;
                eyePoint += sight * Mathf.Max(0f, .194f - clearance);
                camera.transform.SetPositionAndRotation(eyePoint, gaze);
                return;
            }

            // Optional heroic freeride third-person chase perspective with silky distance & terrain-clearance damping
            distance = Mathf.Clamp(distance - scroll * 0.015f, 2.8f, 9.5f);
            float targetDynDist = distance - rush * 0.38f - pose.Tuck * 0.25f;
            smoothDynDist = Mathf.Lerp(smoothDynDist, targetDynDist, smooth);
            lookLead = Mathf.Lerp(lookLead, touringOrFoot ? 0f : pose.Edge * speed * 0.65f * camMotion, smooth);

            float bearing = yaw + orbit + sweep;
            Vector3 right = Quaternion.Euler(0f, bearing, 0f) * Vector3.right;
            Vector3 aim = p + Vector3.up * (1.10f - .72f * pose.LandingDrop) + right * lookLead;
            float elevation = 16.5f + (tilt - 18f) * 0.48f + pitch;
            Vector3 eye = aim - Quaternion.Euler(elevation, bearing, 0f) * Vector3.forward * smoothDynDist;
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
