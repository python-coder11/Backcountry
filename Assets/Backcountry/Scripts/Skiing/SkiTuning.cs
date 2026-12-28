using UnityEngine;

namespace Backcountry
{
    public enum Surface { Groomed, Powder, Ice }

    [CreateAssetMenu(menuName = "Backcountry/Ski tuning")]
    public sealed class SkiTuning : ScriptableObject
    {
        [System.Serializable]
        public struct Snow
        {
            [Min(0)] public float friction;
            [Min(0)] public float speedDrag;
            [Min(0)] public float edgeGrip;
            [Min(0)] public float braking;

            public Snow(float friction, float speedDrag, float edgeGrip, float braking)
            {
                this.friction = friction;
                this.speedDrag = speedDrag;
                this.edgeGrip = edgeGrip;
                this.braking = braking;
            }
        }

        [Header("Gravity and glide")]
        [Min(.1f)] public float gravity = 9.81f;
        [Min(0)] public float uprightDrag = .008f;
        [Min(0)] public float tuckDrag = .0048f;

        [Header("Carving")]
        [Min(0)] public float weightTransfer = 5;
        [Min(0)] public float shortTurnRate = 90;
        [Min(0)] public float fastTurnRate = 36;
        [Min(.1f)] public float fastSpeed = 30;
        [Min(0)] public float recenter = 1;

        [Header("Air and landing")]
        [Min(0)] public float jumpSpeed = 4.15f;
        [Min(0)] public float airTurnRate = 24;
        [Min(.01f)] public float recoverySeconds = .32f;

        [Header("Snow")]
        public Snow groomed = new(.017f, 0, 12, 13);
        public Snow powder = new(.065f, .005f, 8, 16);
        public Snow ice = new(.006f, 0, 3, 8);

        public Snow For(Surface surface) => surface switch
        {
            Surface.Powder => powder,
            Surface.Ice => ice,
            _ => groomed
        };
    }
}
