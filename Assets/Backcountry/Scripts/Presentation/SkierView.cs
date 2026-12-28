using UnityEngine;

namespace Backcountry
{
    sealed class SkierView
    {
        readonly Transform root, torso;
        readonly MeshRenderer legs;
        readonly Transform[] skis = new Transform[2];
        float lean, crouch;
        static readonly Color Ink = new(.009f,.02f,.04f);
        static readonly Color Pants = new(.023f,.052f,.09f);
        static readonly Color Shell = new(1,.103f,.012f);
        static readonly Color Gold = new(1,.37f,.012f);
        static readonly Color Pack = new(.012f,.21f,.24f);
        static readonly Vector3 Up = Vector3.up;

        public SkierView(Transform parent, Material material)
        {
            root = new GameObject("Skier").transform;
            root.SetParent(parent,false);
            var lower = new MeshBuilder();
            var upper = new MeshBuilder();
            for (int i = 0; i < 2; i++)
            {
                float s = 2*i-1;
                var ski = new MeshBuilder();
                ski.Tube(new(0,.046f,-.91f), new(0,.046f,1),.078f,.072f,Ink,8,.35f);
                ski.Tube(new(0,.046f,1), new(0,.127f,1.13f),.072f,.048f,Gold,8,.35f);
                ski.Tube(new(0,.05f,-.93f), new(0,.045f,-.62f),.079f,.079f,Gold,8,.36f);
                ski.Tube(new(0,.05f,-.68f), new(0,.05f,-.58f),.08f,.08f,Pack,8,.36f);
                ski.Tube(new(0,.13f,-.17f),new(0,.13f,.21f),.088f,.084f,Ink);
                ski.Tube(Up*.14f, new(0,.38f,.045f),.09f,.093f,Pack);
                ski.Tube(Up*.22f, new(0,.26f,.03f),.099f,.099f,Gold);
                skis[i] = ski.Create("Ski " + i,root,material);
                skis[i].localPosition = Vector3.right * s * .19f;
                Vector3 knee = new(s*.18f,.58f,.17f);
                lower.Tube(new(s*.19f,.28f,.03f),knee,.115f,.12f,Pants);
                lower.Tube(knee,new(s*.124f,.87f,-.12f),.122f,.15f,Pants);
                lower.Tube(knee-Up*.05f,knee+Up*.063f,.119f,.124f,Pants);
                Vector3 elbow = new(.375f*s,.19f,.025f);
                Vector3 hand = new(.45f*s,.15f,.32f);
                upper.Tube(new(.208f*s,.46f,0),elbow,.121f,.098f,Shell);
                upper.Tube(elbow,hand,.102f,.085f,Shell);
                upper.Tube(elbow,Vector3.Lerp(elbow,hand,.29f),.104f,.102f,Gold);
                upper.Tube(hand-Up*.073f,hand+Up*.073f,.085f,.072f,Ink);
                Vector3 tip = new(s*.68f,-.59f,-.79f);
                upper.Tube(hand+Up*.13f,tip,.017f,.011f,Ink,6);
                upper.Tube(Vector3.Lerp(tip,hand,.065f),Vector3.Lerp(tip,hand,.083f),.067f,.066f,Ink);
            }
            legs = lower.Create("Legs",root,material).GetComponent<MeshRenderer>();
            upper.Tube(Up*-.06f,Up*.415f,.273f,.305f,Shell,12,.67f);
            upper.Tube(Up*.395f,Up*.56f,.307f,.22f,Shell,12,.69f);
            upper.Tube(Up*.49f,Up*.63f,.207f,.192f,Gold,12,.94f);
            upper.Tube(Up*.58f,Up*.75f,.14f,.175f,Ink,14);
            upper.Tube(Up*.74f,Up*.85f,.181f,.142f,Ink,14);
            upper.Tube(Up*.85f,Up*.89f,.142f,.075f,Ink,14);
            upper.Tube(Up*.68f,Up*.727f,.18f,.18f,Pack,14);
            upper.Tube(new(0,.656f,.103f),new(0,.75f,.094f),.142f,.153f,Gold,12,.73f);
            Vector3 bag = new(0,.077f,-.184f);
            upper.Tube(bag,bag+Up*.383f,.157f,.174f,Ink,10,.65f);
            upper.Tube(bag+Up*.02f-Vector3.forward*.039f,bag+Up*.362f-Vector3.forward*.039f,.147f,.151f,Pack,10,.68f);
            upper.Tube(bag+new Vector3(0,.12f,-.13f),bag+new Vector3(0,.268f,-.13f),.024f,.024f,Gold,6);
            torso = upper.Create("Jacket and poles",root,material);
            torso.localPosition = new(0,.86f,-.105f);
        }

        public void SetFirstPerson(bool active) =>
            legs.shadowCastingMode = torso.GetComponent<MeshRenderer>().shadowCastingMode = active
                ? UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly
                : UnityEngine.Rendering.ShadowCastingMode.On;

        public void Pose(Vector3 position, Quaternion rotation, SkiMotor motor, float dt)
        {
            root.SetPositionAndRotation(position,rotation);
            lean = Mathf.Lerp(lean,motor.Edge * Mathf.Clamp01(motor.Speed / 6),1-Mathf.Exp(-12*dt));
            crouch = Mathf.MoveTowards(crouch,motor.Grounded ? motor.Tuck : .72f,dt*5);
            torso.localPosition = new(0,.86f - .14f * motor.Compression,-.105f);
            torso.localRotation = Quaternion.Euler(10+34*crouch, -lean*14,-lean*27);
            for (int i = 0; i < 2; i++)
            {
                float share = i == 0 ? motor.LeftPressure : 1 - motor.LeftPressure;
                float side = 2*i - 1;
                skis[i].localPosition = new(side*.19f,.045f*Mathf.Abs(lean),.14f*(.5f-share));
                skis[i].localRotation = Quaternion.Euler(0,-motor.Brake * side*7,-lean*34);
            }
        }
    }
}
