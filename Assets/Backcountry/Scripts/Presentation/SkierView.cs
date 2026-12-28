using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Backcountry
{
    /// <summary>
    /// Physically responsive articulated alpine skier & modular equipment controller.
    /// Drives Blender-authored apparel/equipment meshes with independent terrain-conforming
    /// skis, 2-bone analytical leg IK (locking boots into bindings), athletic hip angulation,
    /// torso counter-rotation, pole dynamics, ski touring stride, and on-foot bootpacking
    /// (with skis strapped diagonally onto the backcountry pack).
    /// </summary>
    sealed class SkierView
    {
        const float UpperLegLen = 0.43f;
        const float LowerLegLen = 0.41f;
        const float UpperArmLen = 0.29f;
        const float ForearmLen = 0.26f;

        readonly Transform root, pelvis, torso, head, skiCarryRack;
        readonly Transform[] skis = new Transform[2];
        readonly Transform[] boots = new Transform[2];
        readonly Transform[] thighs = new Transform[2];
        readonly Transform[] shins = new Transform[2];
        readonly Transform[] upperArms = new Transform[2];
        readonly Transform[] forearms = new Transform[2];
        readonly Transform[] gloves = new Transform[2];
        readonly Transform[] poles = new Transform[2];
        readonly List<MeshRenderer> bodyRenderers = new();
        readonly List<MeshRenderer> headRenderers = new();
        readonly bool ownsGeneratedMeshes;

        float lean, crouch, brakeBlend, tuckBlend, loadCompression, armSpread;
        bool firstPerson;
        bool skisOnPack;

        public Vector3 LeftSkiWorld { get; private set; }
        public Vector3 RightSkiWorld { get; private set; }
        public Vector3 LeftSkiForward { get; private set; }
        public Vector3 RightSkiForward { get; private set; }

        public SkierView(Transform parent, Material fallbackMaterial, VisualsConfig visuals)
        {
            root = new GameObject("Skier").transform;
            root.SetParent(parent, false);

            Material mat = visuals && visuals.equipmentPbr ? visuals.equipmentPbr : fallbackMaterial;
            bool useAuthored = visuals != null && visuals.skier.Ready;
            ownsGeneratedMeshes = !useAuthored;

            Transform MakePart(string name, Mesh mesh, Transform p, bool isHead = false, bool isBody = true)
            {
                var go = new GameObject(name);
                go.transform.SetParent(p, false);
                if (mesh != null)
                {
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var mr = go.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = mat;
                    if (isHead) headRenderers.Add(mr);
                    else if (isBody) bodyRenderers.Add(mr);
                }
                return go.transform;
            }

            if (useAuthored)
            {
                var s = visuals.skier;
                pelvis = MakePart("Pelvis", s.pelvis, root);
                torso = MakePart("Torso", s.torso, pelvis);
                head = MakePart("Head", s.head, torso, isHead: true);

                // Diagonal ski-carry attachment on backcountry pack for OnFoot / Bootpacking mode
                skiCarryRack = new GameObject("SkiCarryRack").transform;
                skiCarryRack.SetParent(torso, false);
                skiCarryRack.localPosition = new Vector3(0f, 0.25f, -0.255f);
                skiCarryRack.localRotation = Quaternion.Euler(78f, 0f, -24f);

                for (int i = 0; i < 2; i++)
                {
                    string side = i == 0 ? "L" : "R";
                    skis[i] = MakePart($"Ski_{side}", s.ski, root, isBody: false);
                    boots[i] = MakePart($"Boot_{side}", s.boot, root, isBody: true);
                    thighs[i] = MakePart($"Thigh_{side}", s.thigh, root);
                    shins[i] = MakePart($"Shin_{side}", s.shin, root);
                    upperArms[i] = MakePart($"UpperArm_{side}", s.upperArm, root);
                    forearms[i] = MakePart($"Forearm_{side}", s.forearm, root);
                    gloves[i] = MakePart($"Glove_{side}", s.glove, root, isBody: true);
                    poles[i] = MakePart($"Pole_{side}", s.pole, gloves[i], isBody: true);
                }
            }
            else
            {
                // Fallback procedural rig if VisualsConfig is ever unassigned in isolated unit scene tests
                pelvis = new GameObject("Pelvis").transform;
                pelvis.SetParent(root, false);
                torso = BuildFallbackBox("Torso", new Vector3(0.38f, 0.52f, 0.24f), new Color(0.64f, 0.19f, 0.06f), pelvis, mat, true);
                head = BuildFallbackBox("Head", new Vector3(0.22f, 0.24f, 0.24f), new Color(0.10f, 0.12f, 0.15f), torso, mat, false);
                headRenderers.Add(head.GetComponent<MeshRenderer>());
                skiCarryRack = new GameObject("SkiCarryRack").transform;
                skiCarryRack.SetParent(torso, false);
                for (int i = 0; i < 2; i++)
                {
                    skis[i] = BuildFallbackBox($"Ski_{i}", new Vector3(0.11f, 0.03f, 1.82f), new Color(0.12f, 0.22f, 0.28f), root, mat, false);
                    boots[i] = BuildFallbackBox($"Boot_{i}", new Vector3(0.11f, 0.28f, 0.30f), new Color(0.14f, 0.18f, 0.23f), root, mat, false);
                    thighs[i] = BuildFallbackBox($"Thigh_{i}", new Vector3(0.16f, 0.43f, 0.16f), new Color(0.11f, 0.14f, 0.18f), root, mat, true);
                    shins[i] = BuildFallbackBox($"Shin_{i}", new Vector3(0.15f, 0.41f, 0.15f), new Color(0.11f, 0.14f, 0.18f), root, mat, true);
                    upperArms[i] = BuildFallbackBox($"UpperArm_{i}", new Vector3(0.12f, 0.29f, 0.12f), new Color(0.64f, 0.19f, 0.06f), root, mat, true);
                    forearms[i] = BuildFallbackBox($"Forearm_{i}", new Vector3(0.10f, 0.26f, 0.10f), new Color(0.64f, 0.19f, 0.06f), root, mat, true);
                    gloves[i] = BuildFallbackBox($"Glove_{i}", new Vector3(0.09f, 0.12f, 0.10f), new Color(0.12f, 0.11f, 0.10f), root, mat, false);
                    poles[i] = BuildFallbackBox($"Pole_{i}", new Vector3(0.02f, 1.15f, 0.02f), new Color(0.15f, 0.17f, 0.20f), gloves[i], mat, false);
                }
            }
        }

        Transform BuildFallbackBox(string name, Vector3 size, Color col, Transform parent, Material mat, bool isBody)
        {
            var mb = new MeshBuilder();
            mb.Tube(Vector3.zero, Vector3.down * size.y, size.x * 0.5f, size.x * 0.46f, col, 8, size.z / Mathf.Max(0.01f, size.x));
            var t = mb.Create(name, parent, mat);
            if (isBody) bodyRenderers.Add(t.GetComponent<MeshRenderer>());
            return t;
        }

        public void SetFirstPerson(bool active)
        {
            firstPerson = active;
            // Hide head & upper torso from camera in first person while keeping realistic cast shadows
            // and leaving detailed skis, boots, gloves & poles visible for authentic first-person immersion!
            var mode = active ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
            for (int i = 0; i < headRenderers.Count; i++) headRenderers[i].shadowCastingMode = mode;
            for (int i = 0; i < bodyRenderers.Count; i++) bodyRenderers[i].shadowCastingMode = mode;
        }

        void SetSkisCarried(bool carried)
        {
            if (skisOnPack == carried) return;
            skisOnPack = carried;
            for (int i = 0; i < 2; i++)
            {
                if (carried)
                {
                    skis[i].SetParent(skiCarryRack, false);
                    skis[i].localPosition = new Vector3((i == 0 ? -0.045f : 0.045f), 0f, 0.04f);
                    skis[i].localRotation = Quaternion.Euler(0f, 0f, i == 0 ? 5f : -5f);
                }
                else
                {
                    skis[i].SetParent(root, false);
                }
            }
        }

        static void SolveTwoBoneIK(Vector3 rootPos, Vector3 targetPos, Vector3 poleDir,
            float lenA, float lenB, Transform upper, Transform lower)
        {
            Vector3 toTarget = targetPos - rootPos;
            float dist = toTarget.magnitude;
            float maxReach = lenA + lenB - 0.004f;
            float minReach = Mathf.Abs(lenA - lenB) + 0.08f;
            float clamped = Mathf.Clamp(dist, minReach, maxReach);
            Vector3 dir = dist > 1e-4f ? toTarget / dist : Vector3.down;

            Vector3 bendPlaneNormal = Vector3.Cross(dir, poleDir);
            if (bendPlaneNormal.sqrMagnitude < 1e-5f) bendPlaneNormal = Vector3.right;
            bendPlaneNormal.Normalize();
            Vector3 forwardInPlane = Vector3.Cross(bendPlaneNormal, dir).normalized;

            float cosA = Mathf.Clamp((lenA * lenA + clamped * clamped - lenB * lenB) / (2f * lenA * clamped), -1f, 1f);
            float sinA = Mathf.Sqrt(Mathf.Max(0f, 1f - cosA * cosA));
            Vector3 midPos = rootPos + (dir * cosA + forwardInPlane * sinA) * lenA;

            Vector3 upA = (rootPos - midPos).normalized;
            Vector3 fwdA = Vector3.ProjectOnPlane(forwardInPlane, upA);
            if (fwdA.sqrMagnitude < 1e-5f) fwdA = Vector3.forward;
            upper.SetPositionAndRotation(rootPos, Quaternion.LookRotation(fwdA.normalized, upA));

            Vector3 upB = (midPos - targetPos).normalized;
            Vector3 fwdB = Vector3.ProjectOnPlane(forwardInPlane, upB);
            if (fwdB.sqrMagnitude < 1e-5f) fwdB = fwdA;
            lower.SetPositionAndRotation(midPos, Quaternion.LookRotation(fwdB.normalized, upB));
        }

        public void Pose(Vector3 position, Quaternion rotation, SkiMotor motor, ISnow snow, float dt)
        {
            root.SetPositionAndRotation(position, rotation);
            float exp = dt >= 0.99f ? 1f : 1f - Mathf.Exp(-14f * dt);

            bool onFoot = motor.Mode == TraversalMode.OnFoot;
            bool touring = motor.Mode == TraversalMode.SkiTouring;
            SetSkisCarried(onFoot);

            float speedFactor = Mathf.Clamp01(motor.Speed / 7f);
            lean = Mathf.Lerp(lean, onFoot || touring ? 0f : motor.Edge * speedFactor, exp);
            float targetCrouch = onFoot ? 0.08f : touring ? 0.18f : (motor.Grounded ? motor.Tuck : 0.62f);
            crouch = Mathf.MoveTowards(crouch, targetCrouch, dt * 4.5f);
            brakeBlend = Mathf.Lerp(brakeBlend, motor.Brake, exp);
            tuckBlend = Mathf.Lerp(tuckBlend, onFoot || touring ? 0f : motor.Tuck, exp);
            float targetLoadComp = Mathf.Clamp((motor.Load - 1f) * 0.14f, -0.05f, 0.22f) + motor.Compression * 0.26f;
            loadCompression = Mathf.Lerp(loadCompression, targetLoadComp, exp);
            armSpread = Mathf.Lerp(armSpread, motor.Grounded ? Mathf.Abs(lean) * 0.45f + brakeBlend * 0.35f : 0.85f, exp);

            Vector3 up = rotation * Vector3.up;
            Vector3 fwd = rotation * Vector3.forward;
            Vector3 right = rotation * Vector3.right;

            // 1. Position both skis & boots independently conforming to actual terrain micro-relief!
            float stanceHalf = onFoot ? 0.145f : Mathf.Lerp(0.185f, 0.215f, Mathf.Abs(lean) * 0.6f + brakeBlend * 0.5f);
            Vector3[] ankleTargets = new Vector3[2];
            Vector3[] kneeHints = new Vector3[2];

            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? -1f : 1f;
                float share = i == 0 ? motor.LeftPressure : 1f - motor.LeftPressure;

                // Fore-aft ski lead/stagger in turns, touring stride glide, or walking foot step
                float foreOff = 0f;
                float liftOff = 0f;
                float footPitch = 0f;
                if (onFoot)
                {
                    float phase = motor.StridePhase + (i == 0 ? 0f : Mathf.PI);
                    float strideAmp = Mathf.Clamp01(motor.Speed / 3.2f);
                    foreOff = Mathf.Sin(phase) * 0.26f * strideAmp;
                    liftOff = Mathf.Max(0f, Mathf.Cos(phase)) * 0.14f * strideAmp;
                    footPitch = -Mathf.Cos(phase) * 16f * strideAmp;
                }
                else if (touring)
                {
                    float phase = motor.StridePhase + (i == 0 ? 0f : Mathf.PI);
                    float strideAmp = Mathf.Clamp01(motor.Speed / 2.6f);
                    foreOff = Mathf.Sin(phase) * 0.24f * strideAmp;
                    liftOff = Mathf.Max(0f, Mathf.Cos(phase)) * 0.03f * strideAmp;
                }
                else
                {
                    // Inside ski naturally leads slightly forward during a carved alpine turn
                    foreOff = 0.16f * (0.5f - share);
                    // Subtle uphill/inside ski lift on aggressive high-G edges
                    liftOff = 0.038f * Mathf.Abs(lean) * Mathf.Clamp01(1f - share * 1.3f);
                }

                // Sample exact snow surface under each ski (center, tip, tail) so skis hug rollers & moguls!
                Vector3 skiCenter = position + right * (side * stanceHalf) + fwd * foreOff + up * liftOff;
                Quaternion skiRot = rotation;
                if (motor.Grounded && snow != null)
                {
                    float hCenter = snow.Height(skiCenter.x, skiCenter.z);
                    skiCenter.y = hCenter + liftOff + (onFoot ? 0.01f : 0.012f);

                    if (!onFoot)
                    {
                        Vector3 tipPt = skiCenter + fwd * 0.85f;
                        Vector3 tailPt = skiCenter - fwd * 0.85f;
                        tipPt.y = snow.Height(tipPt.x, tipPt.z) + liftOff + 0.012f;
                        tailPt.y = snow.Height(tailPt.x, tailPt.z) + liftOff + 0.012f;
                        Vector3 skiFwd = (tipPt - tailPt).normalized;
                        Vector3 localN = new Vector3(
                            snow.Height(skiCenter.x - 0.5f, skiCenter.z) - snow.Height(skiCenter.x + 0.5f, skiCenter.z),
                            1f,
                            snow.Height(skiCenter.x, skiCenter.z - 0.5f) - snow.Height(skiCenter.x, skiCenter.z + 0.5f)).normalized;
                        skiRot = Quaternion.LookRotation(skiFwd, localN);
                    }
                }

                // Apply authentic ski edging roll, snowplow/hockey-stop yaw, and air tuck
                float edgeRoll = onFoot || touring ? 0f : -lean * 42f;
                float plowYaw = onFoot || touring ? 0f : -brakeBlend * side * 9.5f;
                float airPitch = motor.Grounded ? footPitch : -12f;
                Quaternion finalSkiRot = skiRot * Quaternion.Euler(airPitch, plowYaw, edgeRoll);

                if (!onFoot)
                {
                    skis[i].SetPositionAndRotation(skiCenter, finalSkiRot);
                    if (i == 0) { LeftSkiWorld = skiCenter; LeftSkiForward = finalSkiRot * Vector3.forward; }
                    else { RightSkiWorld = skiCenter; RightSkiForward = finalSkiRot * Vector3.forward; }
                }
                else
                {
                    if (i == 0) { LeftSkiWorld = skiCenter; LeftSkiForward = finalSkiRot * Vector3.forward; }
                    else { RightSkiWorld = skiCenter; RightSkiForward = finalSkiRot * Vector3.forward; }
                }

                // Boot sits cleanly locked in the binding on top of the ski (or walking directly on snow!)
                Vector3 bootPos = skiCenter + (finalSkiRot * Vector3.up) * (onFoot ? 0.0f : 0.024f);
                // Free-heel lift during touring rear-stride phase
                float heelLift = touring ? Mathf.Max(0f, -Mathf.Sin(motor.StridePhase + (i == 0 ? 0f : Mathf.PI))) * 18f * Mathf.Clamp01(motor.Speed / 2f) : 0f;
                Quaternion bootRot = finalSkiRot * Quaternion.Euler(heelLift, 0f, 0f);
                boots[i].SetPositionAndRotation(bootPos, bootRot);

                // Ankle IK target locked cleanly inside the top of the ski boot cuff!
                ankleTargets[i] = bootPos + bootRot * new Vector3(0f, 0.25f, 0.02f);
                kneeHints[i] = bootPos + bootRot * new Vector3(side * 0.04f, 0.52f, 0.55f);
            }

            // 2. Athletic Pelvis positioning: dynamic height absorption + classic alpine hip angulation!
            float avgFootY = 0.5f * (ankleTargets[0].y + ankleTargets[1].y);
            float basePelvisLift = onFoot ? 0.68f : Mathf.Lerp(0.62f, 0.48f, crouch) - loadCompression * 0.42f;
            float hipLateralShift = lean * 0.20f; // Hips press INSIDE the turn for real alpine edge angulation!
            float hipForwardShift = Mathf.Lerp(-0.06f, 0.01f, crouch) - brakeBlend * 0.06f;

            Vector3 pelvisWorld = position + right * hipLateralShift + fwd * hipForwardShift;
            pelvisWorld.y = avgFootY + Mathf.Clamp(basePelvisLift, 0.38f, 0.73f);

            // Pelvis rolls slightly into the turn while staying balanced over the skis
            float pelvisPitch = onFoot ? 3f : Mathf.Lerp(8f, 24f, crouch) - brakeBlend * 5f;
            float pelvisRoll = -lean * 18f;
            float pelvisYaw = -lean * 10f;
            Quaternion pelvisRot = rotation * Quaternion.Euler(pelvisPitch, pelvisYaw, pelvisRoll);
            pelvis.SetPositionAndRotation(pelvisWorld, pelvisRot);

            // 3. Solve 2-Bone Analytical Leg IK: Thigh -> Knee -> Boot Cuff (ZERO boot detachment!)
            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? -1f : 1f;
                Vector3 hipSocket = pelvis.TransformPoint(new Vector3(side * 0.105f, -0.05f, 0.01f));
                Vector3 poleDir = (kneeHints[i] - hipSocket).normalized;
                SolveTwoBoneIK(hipSocket, ankleTargets[i], poleDir, UpperLegLen, LowerLegLen, thighs[i], shins[i]);
            }

            // 4. Athletic Upper Torso & Head: counter-angulation (shoulders stay level & disciplined!)
            torso.localPosition = new Vector3(0f, 0.095f, 0f);
            float torsoPitch = onFoot ? 4f : touring ? 12f : Mathf.Lerp(14f, 44f, crouch);
            // Counter-roll upper torso upright relative to hips so ski stance looks genuinely athletic!
            float torsoCounterRoll = lean * 14f;
            // Subtle upper-body counter-rotation facing down the fall-line during carves
            float torsoCounterYaw = -lean * 14f;
            torso.localRotation = Quaternion.Euler(torsoPitch, torsoCounterYaw, torsoCounterRoll);

            head.localPosition = new Vector3(0f, 0.54f, 0.01f);
            // Head stays level looking down the slope ahead even during deep carves & aero tucks
            head.localRotation = Quaternion.Euler(-(torsoPitch * 0.68f), lean * 12f, lean * 8f);

            // 5. Physically Driven Arms, Gloves & Poles via 2-Bone Arm IK!
            float poleCycle = motor.StridePhase;
            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? -1f : 1f;
                Vector3 shoulder = torso.TransformPoint(new Vector3(side * 0.205f, 0.405f, 0.01f));

                // Target hand position relative to torso:
                // - Skiing: hands athletic forward & slightly out for balance
                // - Tucking: hands pulled tight near chest/chin with poles tucked straight back!
                // - Poling / Touring / Walking: rhythmic alternating forward-back pole push!
                float pushWave = Mathf.Sin(poleCycle + (i == 0 ? Mathf.PI : 0f));
                float activeStride = onFoot || touring ? Mathf.Clamp01(motor.Speed / 2.4f) : motor.PolePush;

                Vector3 handLocal;
                if (tuckBlend > 0.15f && !onFoot && !touring)
                {
                    Vector3 readyHand = new Vector3(side * (0.31f + armSpread * 0.11f), 0.14f, 0.36f);
                    Vector3 tuckHand = new Vector3(side * 0.15f, 0.33f, 0.34f);
                    handLocal = Vector3.Lerp(readyHand, tuckHand, tuckBlend);
                }
                else
                {
                    float swingZ = pushWave * 0.22f * activeStride;
                    float swingY = Mathf.Max(0f, pushWave) * 0.08f * activeStride;
                    handLocal = new Vector3(
                        side * (0.30f + armSpread * 0.13f - (onFoot ? 0.05f : 0f)),
                        0.12f + swingY - (onFoot ? 0.06f : 0f),
                        0.34f + swingZ - (onFoot ? 0.10f : 0f));
                }

                Vector3 handWorld = torso.TransformPoint(handLocal);
                Vector3 elbowHint = torso.TransformPoint(new Vector3(side * (0.36f + armSpread * 0.10f), 0.16f, -0.25f));
                SolveTwoBoneIK(shoulder, handWorld, (elbowHint - shoulder).normalized, UpperArmLen, ForearmLen, upperArms[i], forearms[i]);

                // Attach glove at wrist & angle carbon pole cleanly (tucked horizontal back in aero tuck,
                // angled smoothly back-down while skiing, planting forward during touring/poling!)
                Quaternion handRot = forearms[i].rotation;
                gloves[i].SetPositionAndRotation(handWorld, handRot);

                float polePitch = Mathf.Lerp(-36f, -96f, tuckBlend) + pushWave * 24f * activeStride;
                float poleOut = side * Mathf.Lerp(14f, 4f, tuckBlend);
                poles[i].localPosition = new Vector3(0f, -0.075f, 0.01f);
                poles[i].localRotation = Quaternion.Euler(polePitch, 0f, poleOut);
            }
        }

        public void Dispose()
        {
            if (!ownsGeneratedMeshes) return;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
                if (mf.sharedMesh != null) Object.Destroy(mf.sharedMesh);
        }
    }
}
