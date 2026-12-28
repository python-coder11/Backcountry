using UnityEngine;

namespace Backcountry
{
    sealed class ChaseCamera
    {
        readonly Camera camera;
        float yaw, orbit, pitch, tilt, roll, lift, lookLead, distance = 5.45f;

        public ChaseCamera(Camera camera) => this.camera = camera;

        public void Follow(Vector3 p, SkiMotor motor, ISnow field, bool firstPerson, float dt,
            bool reset, Vector2 look, bool looking, float scroll)
        {
            if (reset)
            {
                yaw = motor.Heading;
                orbit = pitch = roll = lookLead = 0;
            }
            float smooth = reset ? 1 : 1 - Mathf.Exp(-7.5f * dt);
            if (looking)
            {
                orbit += look.x;
                if (firstPerson) orbit = Mathf.Clamp(orbit, -105, 105);
                pitch = Mathf.Clamp(pitch - look.y, -32, 38);
            }
            else
            {
                orbit = Mathf.LerpAngle(orbit, 0, smooth);
                pitch = Mathf.Lerp(pitch, 0, smooth);
            }

            float speed = Mathf.Clamp01(motor.Speed / 28f);
            bool touringOrFoot = motor.Mode != TraversalMode.AlpineSkiing;
            float targetHeading = touringOrFoot
                ? motor.Heading
                : Mathf.LerpAngle(motor.Travel, motor.Heading, firstPerson ? .46f : .26f);

            yaw = Mathf.LerpAngle(yaw, targetHeading,
                reset ? 1 : 1 - Mathf.Exp((firstPerson ? -14f : -7.5f) * dt));

            // Look ahead at two distances so the camera smoothly anticipates convex crests & rollers!
            Vector3 forward = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
            Vector3 nearAhead = p + forward * 8f;
            Vector3 farAhead = p + forward * 20f;
            float hNow = field.Height(p.x, p.z);
            float gradeNear = Mathf.Atan2(hNow - field.Height(nearAhead.x, nearAhead.z), 8f) * Mathf.Rad2Deg;
            float gradeFar = Mathf.Atan2(hNow - field.Height(farAhead.x, farAhead.z), 20f) * Mathf.Rad2Deg;
            float targetGrade = Mathf.Lerp(gradeNear, gradeFar, 0.35f);
            tilt = Mathf.Lerp(tilt, Mathf.Clamp(targetGrade, -24f, 38f), smooth);

            // Natural FOV breathing with speed (never distorted fisheye)
            float fov = (firstPerson ? 68f : 58f) + speed * (firstPerson ? 9f : 8.5f);
            camera.fieldOfView = Mathf.Lerp(camera.fieldOfView, fov, smooth);

            if (firstPerson)
            {
                float strideBob = touringOrFoot
                    ? Mathf.Sin(motor.StridePhase * 2f) * 0.025f * Mathf.Clamp01(motor.Speed / 2.5f)
                    : 0f;
                float targetLift = (motor.Mode == TraversalMode.OnFoot ? 1.64f : 1.54f)
                    - .055f * Mathf.Clamp(motor.Load - 1f, -1f, 2f)
                    - .22f * motor.Tuck - .12f * motor.Compression + strideBob;
                lift = Mathf.Lerp(lift, targetLift, smooth);
                // Keep first-person horizon clean & natural while framing the rockered ski tips below!
                roll = Mathf.Lerp(roll, touringOrFoot ? 0f : -motor.Edge * speed * 2.2f, smooth);
                Vector3 eyeFp = p + Vector3.up * lift - forward * 0.22f;
                camera.transform.SetPositionAndRotation(eyeFp,
                    Quaternion.Euler(tilt * .96f + 10.5f + pitch, yaw + orbit, roll));
                return;
            }

            // Third-person chase camera: athletic framing with subtle carve look-lead & terrain clearance
            distance = Mathf.Clamp(distance - scroll * .015f, 3.0f, 10.5f);
            float dynamicDist = distance + speed * 0.55f - motor.Tuck * 0.25f;
            lookLead = Mathf.Lerp(lookLead, touringOrFoot ? 0f : motor.Edge * speed * 0.55f, smooth);

            Vector3 right = Quaternion.Euler(0, yaw + orbit, 0) * Vector3.right;
            Vector3 aim = p + Vector3.up * 1.12f + right * lookLead;
            float elevation = 20.5f + (tilt - 18f) * .48f + pitch;
            Vector3 eye = aim - Quaternion.Euler(elevation, yaw + orbit, 0) * Vector3.forward * dynamicDist;
            // Ensure camera stays comfortably above terrain crests & snowdrifts
            float minEyeY = field.Height(eye.x, eye.z) + 1.15f;
            if (eye.y < minEyeY) eye.y = Mathf.Lerp(eye.y, minEyeY, 1f);
            camera.transform.SetPositionAndRotation(eye,
                Quaternion.LookRotation(aim - eye) * Quaternion.Euler(-8.5f, 0, 0));
        }
    }
}
