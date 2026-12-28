using UnityEngine;

namespace Backcountry
{
    sealed class ChaseCamera
    {
        readonly Camera camera;
        float yaw, orbit, pitch, tilt, roll, lift, lookLead, distance = 4.65f;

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

            Vector3 forward = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
            Vector3 nearAhead = p + forward * 8f;
            Vector3 farAhead = p + forward * 22f;
            float hNow = field.Height(p.x, p.z);
            float gradeNear = Mathf.Atan2(hNow - field.Height(nearAhead.x, nearAhead.z), 8f) * Mathf.Rad2Deg;
            float gradeFar = Mathf.Atan2(hNow - field.Height(farAhead.x, farAhead.z), 22f) * Mathf.Rad2Deg;
            float targetGrade = Mathf.Lerp(gradeNear, gradeFar, 0.35f);
            tilt = Mathf.Lerp(tilt, Mathf.Clamp(targetGrade, -24f, 38f), smooth);

            // Dynamic athletic FOV (wider immersive freeride 1st-person like Steep Ref #1!)
            float fov = (firstPerson ? 74f : 60f) + speed * (firstPerson ? 10f : 9.5f);
            camera.fieldOfView = Mathf.Lerp(camera.fieldOfView, fov, smooth);

            if (firstPerson)
            {
                float strideBob = touringOrFoot
                    ? Mathf.Sin(motor.StridePhase * 2f) * 0.025f * Mathf.Clamp01(motor.Speed / 2.5f)
                    : 0f;
                float targetLift = (motor.Mode == TraversalMode.OnFoot ? 1.62f : 1.50f)
                    - .055f * Mathf.Clamp(motor.Load - 1f, -1f, 2f)
                    - .20f * motor.Tuck - .12f * motor.Compression + strideBob;
                lift = Mathf.Lerp(lift, targetLift, smooth);
                roll = Mathf.Lerp(roll, touringOrFoot ? 0f : -motor.Edge * speed * 3.0f, smooth);
                Vector3 eyeFp = p + Vector3.up * lift - forward * 0.20f;
                camera.transform.SetPositionAndRotation(eyeFp,
                    Quaternion.Euler(tilt * .96f + 11.5f + pitch, yaw + orbit, roll));
                return;
            }

            // Heroic lower freeride chase framing (closer & slightly lower like Steep Ref #5 & #7!)
            distance = Mathf.Clamp(distance - scroll * .015f, 2.8f, 9.5f);
            float dynamicDist = distance + speed * 0.50f - motor.Tuck * 0.25f;
            lookLead = Mathf.Lerp(lookLead, touringOrFoot ? 0f : motor.Edge * speed * 0.65f, smooth);

            Vector3 right = Quaternion.Euler(0, yaw + orbit, 0) * Vector3.right;
            Vector3 aim = p + Vector3.up * 1.10f + right * lookLead;
            float elevation = 16.5f + (tilt - 18f) * .48f + pitch;
            Vector3 eye = aim - Quaternion.Euler(elevation, yaw + orbit, 0) * Vector3.forward * dynamicDist;
            float minEyeY = field.Height(eye.x, eye.z) + 1.05f;
            if (eye.y < minEyeY) eye.y = minEyeY;
            camera.transform.SetPositionAndRotation(eye,
                Quaternion.LookRotation(aim - eye) * Quaternion.Euler(-7.0f, 0, 0));
        }
    }
}
