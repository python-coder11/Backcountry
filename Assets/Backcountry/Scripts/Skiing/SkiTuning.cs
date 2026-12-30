using UnityEngine;

namespace Backcountry
{
    public enum Surface { Groomed, Powder, Ice, Rock }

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
        [Min(1)] public float carveRadius = 14;
        [Range(0,70)] public float maxEdgeDegrees = 48;
        [Min(.1f)] public float lateralG = 1.65f;
        [Min(0)] public float recenter = .85f;

        [Header("Air and landing")]
        [Min(0)] public float jumpSpeed = 4.15f;
        [Min(0)] public float airTurnRate = 24;
        [Min(.01f)] public float recoverySeconds = .32f;

        [Header("Free ski • degrees per second and fractional pop gain")]
        [Range(0, 240)] public float pivotRate = 145;
        [Range(0, 720)] public float spinRate = 384;
        [Range(0, 720)] public float flipRate = 475;
        [Range(0, .6f)] public float loadBoost = .32f;

        [Header("Snow")]
        public Snow groomed = new(.017f, 0, 12, 13);
        public Snow powder = new(.065f, .005f, 8, 16);
        public Snow ice = new(.006f, 0, 3, 8);
        public Snow rock = new(.24f, .002f, 1.4f, 4.8f);

        public bool Valid()
        {
            bool Between(float v, float min, float max) => v >= min && v <= max;
            bool SurfaceValid(Snow s, float maxFriction = .2f) => Between(s.friction,0,maxFriction) && Between(s.speedDrag,0,.05f)
                && Between(s.edgeGrip,0,40) && Between(s.braking,0,30);
            return Between(pivotRate,0,240) && Between(spinRate,0,720) && Between(flipRate,0,720)
                && Between(loadBoost,0,.6f) && Between(maxEdgeDegrees,0,70) && Between(gravity,1,20) && Between(uprightDrag,0,.05f) && Between(tuckDrag,0,.05f)
                && Between(weightTransfer,.1f,20) && Between(carveRadius,1,50) && Between(lateralG,.1f,4)
                && Between(recenter,0,3) && Between(jumpSpeed,0,10) && Between(airTurnRate,0,120)
                && Between(recoverySeconds,.01f,2) && SurfaceValid(groomed) && SurfaceValid(powder) && SurfaceValid(ice)
                && SurfaceValid(rock, .5f);
        }

        public Snow For(Surface surface) => surface switch
        {
            Surface.Powder => powder,
            Surface.Ice => ice,
            Surface.Rock => rock,
            _ => groomed
        };
    }
}
