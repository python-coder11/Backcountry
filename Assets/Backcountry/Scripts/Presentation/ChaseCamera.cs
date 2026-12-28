using UnityEngine;
using UnityEngine.InputSystem;

namespace Backcountry
{
    sealed class ChaseCamera
    {
        readonly Camera camera;
        readonly ISnow field;
        float yaw, orbit, pitch, distance = 5.65f;

        public ChaseCamera(Camera camera, ISnow field)
        {
            this.camera = camera;
            this.field = field;
        }

        public void Follow(Vector3 p, float heading, float speed, float dt, bool reset, Mouse mouse)
        {
            bool dragging = mouse != null && mouse.rightButton.isPressed;
            if (reset)
            {
                yaw = heading;
                orbit = pitch = 0;
                distance = 5.65f;
            }
            else if (mouse != null)
            {
                distance = Mathf.Clamp(distance - mouse.scroll.ReadValue().y*.015f,3,10);
                if (dragging)
                {
                    Vector2 delta = mouse.delta.ReadValue();
                    orbit += delta.x*.23f;
                    pitch = Mathf.Clamp(pitch-delta.y*.18f,-15,36);
                }
                else
                {
                    orbit = Mathf.LerpAngle(orbit,0,1-Mathf.Exp(-5*dt));
                    pitch *= Mathf.Exp(-5*dt);
                }
            }
            yaw = Mathf.LerpAngle(yaw,heading,1-Mathf.Exp(-6*dt));
            float tilt = 22 + pitch;
            Vector3 aim = p + Vector3.up*1.05f;
            Vector3 eye = aim - Quaternion.Euler(tilt,yaw+orbit,0)*Vector3.forward*distance;
            eye.y = Mathf.Max(eye.y,field.Height(eye.x,eye.z)+1.05f);
            camera.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(aim-eye)*Quaternion.Euler(-11,0,0));
            camera.fieldOfView = 61 + Mathf.Min(9,speed*.36f);
        }
    }
}
