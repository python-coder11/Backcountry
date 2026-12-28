using UnityEngine;

namespace Backcountry
{
    sealed class ChaseCamera
    {
        readonly Camera camera;
        float yaw, orbit, pitch, tilt, roll, lift, distance = 5.65f;

        public ChaseCamera(Camera camera) => this.camera = camera;

        public void Follow(Vector3 p, SkiMotor motor, ISnow field, bool firstPerson, float dt,
            bool reset, Vector2 look, bool looking, float scroll)
        {
            if (reset)
            {
                yaw = motor.Heading;
                orbit = pitch = roll = 0;
            }
            float smooth = reset ? 1 : 1 - Mathf.Exp(-7 * dt);
            if (looking)
            {
                orbit += look.x;
                if (firstPerson) orbit = Mathf.Clamp(orbit,-100,100);
                pitch = Mathf.Clamp(pitch - look.y,-30,36);
            }
            else
            {
                orbit = Mathf.LerpAngle(orbit,0,smooth);
                pitch = Mathf.Lerp(pitch,0,smooth);
            }

            float speed = Mathf.Clamp01(motor.Speed / 28);
            yaw = Mathf.LerpAngle(yaw,Mathf.LerpAngle(motor.Travel,motor.Heading,firstPerson ? .48f : .22f),reset ? 1 : 1 - Mathf.Exp((firstPerson ? -13 : -7) * dt));
            Vector3 forward = Quaternion.Euler(0,yaw,0) * Vector3.forward;
            Vector3 ahead = p + forward * 9;
            float grade = Mathf.Atan2(field.Height(p.x,p.z) - field.Height(ahead.x,ahead.z),9) * Mathf.Rad2Deg;
            tilt = Mathf.Lerp(tilt,Mathf.Clamp(grade,-12,38),smooth);
            float fov = (firstPerson ? 70 : 61) + speed * 8;
            camera.fieldOfView = Mathf.Lerp(camera.fieldOfView,fov,smooth);

            if (firstPerson)
            {
                lift = Mathf.Lerp(lift,1.59f - .055f * Mathf.Clamp(motor.Load - 1,-1,2) - .24f * motor.Tuck - .12f * motor.Compression,smooth);
                roll = Mathf.Lerp(roll,-motor.Edge * speed * 3,smooth);
                camera.transform.SetPositionAndRotation(p + Vector3.up * lift - forward * .12f,
                    Quaternion.Euler(tilt * .95f + 5 + pitch,yaw + orbit,roll));
                return;
            }

            distance = Mathf.Clamp(distance - scroll * .015f,3,10);
            Vector3 aim = p + Vector3.up * 1.05f;
            float elevation = 22 + (tilt - 19) * .52f + pitch;
            Vector3 eye = aim - Quaternion.Euler(elevation,yaw + orbit,0) * Vector3.forward * distance;
            eye.y = Mathf.Max(eye.y,field.Height(eye.x,eye.z) + 1.05f);
            camera.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(aim-eye)*Quaternion.Euler(-10,0,0));
        }
    }
}
