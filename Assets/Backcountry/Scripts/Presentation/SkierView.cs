using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Backcountry
{
    /// <summary>
    /// Physically responsive continuous-skinned humanoid skier & freeride equipment controller.
    /// Drives the split-mesh Blender-rigged Skier_Rigged.fbx (Skier_Body + Skier_Head sharing a
    /// 19-bone Unity Armature) so in First-Person mode only the helmet/head switches to ShadowsOnly
    /// while your physical jacket sleeves, freeride gloves, poles, legs, boots, and graphic skis
    /// remain 100% visible, connected, and responsive to carving, tucking, pole plants, and jumps!
    /// </summary>
    sealed class SkierView
    {
        readonly Transform root, rigRoot, skiCarryRack;
        readonly SkinnedMeshRenderer bodyRenderer, headRenderer;
        readonly Transform hips, spine, chest, neck, head;
        readonly Transform[] thighs = new Transform[2];
        readonly Transform[] shins = new Transform[2];
        readonly Transform[] feet = new Transform[2];
        readonly Transform[] shoulders = new Transform[2];
        readonly Transform[] upperArms = new Transform[2];
        readonly Transform[] forearms = new Transform[2];
        readonly Transform[] hands = new Transform[2];
        readonly Transform[] skis = new Transform[2];
        readonly Transform[] poles = new Transform[2];
        readonly List<Renderer> poleRenderers = new();

        readonly Dictionary<Transform, Quaternion> restLocalRot = new();
        readonly Dictionary<Transform, Vector3> restLocalPos = new();
        readonly float[] legLenA = new float[2], legLenB = new float[2];
        readonly float[] armLenA = new float[2], armLenB = new float[2];
        readonly Quaternion[] footBindDelta = new Quaternion[2];
        readonly bool hasRig;

        float lean, crouch, brakeBlend, tuckBlend, loadCompression, armSpread;
        bool skisOnPack, firstPersonMode;

        public Vector3 FirstPersonEyePos { get; private set; }

        public SkierView(Transform parent, Material fallbackMaterial, VisualsConfig visuals)
        {
            root = new GameObject("Skier").transform;
            root.SetParent(parent, false);

            Material equipMat = visuals && visuals.equipmentPbr ? visuals.equipmentPbr : fallbackMaterial;
            Material topMat = visuals && visuals.skiTopsheet ? visuals.skiTopsheet : equipMat;

            if (visuals != null && visuals.skierRigPrefab != null)
            {
                var inst = Object.Instantiate(visuals.skierRigPrefab, root);
                inst.name = "SkierRig";
                inst.transform.localPosition = Vector3.zero;
                // Blender Armature FBX faces -Z in Unity -> rotate 180 deg around Y so goggles/toes
                // face +Z forward, pack/hood face -Z chase camera, and L/R match -X/+X!
                inst.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                rigRoot = inst.transform;

                var smrs = inst.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                foreach (var smr in smrs)
                {
                    smr.sharedMaterial = equipMat;
                    smr.updateWhenOffscreen = true;
                    if (smr.name.Contains("Head")) headRenderer = smr;
                    else bodyRenderer = smr;
                }

                hips = FindBone(rigRoot, "Hips");
                spine = FindBone(rigRoot, "Spine");
                chest = FindBone(rigRoot, "Chest");
                neck = FindBone(rigRoot, "Neck");
                head = FindBone(rigRoot, "Head");

                string[] sides = { "L", "R" };
                for (int i = 0; i < 2; i++)
                {
                    thighs[i] = FindBone(rigRoot, $"Thigh_{sides[i]}");
                    shins[i] = FindBone(rigRoot, $"Shin_{sides[i]}");
                    feet[i] = FindBone(rigRoot, $"Foot_{sides[i]}");
                    shoulders[i] = FindBone(rigRoot, $"Shoulder_{sides[i]}");
                    upperArms[i] = FindBone(rigRoot, $"UpperArm_{sides[i]}");
                    forearms[i] = FindBone(rigRoot, $"Forearm_{sides[i]}");
                    hands[i] = FindBone(rigRoot, $"Hand_{sides[i]}");
                }

                hasRig = hips && spine && chest && head && thighs[0] && shins[0] && feet[0] && upperArms[0] && forearms[0] && hands[0];
                if (hasRig)
                {
                    RecordRestPose(rigRoot);
                    for (int i = 0; i < 2; i++)
                    {
                        legLenA[i] = Vector3.Distance(thighs[i].position, shins[i].position);
                        legLenB[i] = Vector3.Distance(shins[i].position, feet[i].position);
                        armLenA[i] = Vector3.Distance(upperArms[i].position, forearms[i].position);
                        armLenB[i] = Vector3.Distance(forearms[i].position, hands[i].position);
                        footBindDelta[i] = Quaternion.Inverse(root.rotation) * feet[i].rotation;
                    }
                }
            }

            skiCarryRack = new GameObject("SkiCarryRack").transform;
            skiCarryRack.SetParent(root, false);

            for (int i = 0; i < 2; i++)
            {
                var skiGo = new GameObject(i == 0 ? "Ski_L" : "Ski_R");
                skiGo.transform.SetParent(root, false);
                if (visuals != null && visuals.freerideSki != null)
                {
                    skiGo.AddComponent<MeshFilter>().sharedMesh = visuals.freerideSki;
                    var mr = skiGo.AddComponent<MeshRenderer>();
                    mr.sharedMaterials = visuals.freerideSki.subMeshCount > 1
                        ? new[] { topMat, equipMat }
                        : new[] { topMat };
                }
                skis[i] = skiGo.transform;

                var poleGo = new GameObject(i == 0 ? "Pole_L" : "Pole_R");
                poleGo.transform.SetParent(root, false);
                if (visuals != null && visuals.freeridePole != null)
                {
                    poleGo.AddComponent<MeshFilter>().sharedMesh = visuals.freeridePole;
                    var mr = poleGo.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = equipMat;
                    poleRenderers.Add(mr);
                }
                poles[i] = poleGo.transform;
            }
        }

        static Transform FindBone(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
            return null;
        }

        void RecordRestPose(Transform t)
        {
            restLocalPos[t] = t.localPosition;
            restLocalRot[t] = t.localRotation;
            for (int i = 0; i < t.childCount; i++) RecordRestPose(t.GetChild(i));
        }

        void ResetBoneToRest(Transform t)
        {
            if (t == null) return;
            if (restLocalPos.TryGetValue(t, out var lp)) t.localPosition = lp;
            if (restLocalRot.TryGetValue(t, out var lr)) t.localRotation = lr;
        }

        void ApplyWorldDelta(Transform bone, Quaternion worldDelta)
        {
            if (bone == null) return;
            bone.rotation = worldDelta * bone.rotation;
        }

        static void SolveBoneTwoBoneIK(Transform upper, Transform lower, Transform end,
            Vector3 targetPos, Vector3 poleDir, float lenA, float lenB)
        {
            Vector3 rootPos = upper.position;
            Vector3 toTarget = targetPos - rootPos;
            float dist = toTarget.magnitude;
            float maxReach = lenA + lenB - 0.005f;
            float minReach = Mathf.Abs(lenA - lenB) + 0.08f;
            float clamped = Mathf.Clamp(dist, minReach, maxReach);
            Vector3 dir = dist > 1e-4f ? toTarget / dist : Vector3.down;

            Vector3 bendAxis = Vector3.Cross(dir, poleDir);
            if (bendAxis.sqrMagnitude < 1e-5f) bendAxis = Vector3.right;
            bendAxis.Normalize();
            Vector3 fwdPlane = Vector3.Cross(bendAxis, dir).normalized;

            float cosA = Mathf.Clamp((lenA * lenA + clamped * clamped - lenB * lenB) / (2f * lenA * clamped), -1f, 1f);
            float sinA = Mathf.Sqrt(Mathf.Max(0f, 1f - cosA * cosA));
            Vector3 midPos = rootPos + (dir * cosA + fwdPlane * sinA) * lenA;

            Vector3 curDirA = (lower.position - upper.position).normalized;
            Vector3 wantDirA = (midPos - upper.position).normalized;
            upper.rotation = Quaternion.FromToRotation(curDirA, wantDirA) * upper.rotation;

            Vector3 curDirB = (end.position - lower.position).normalized;
            Vector3 wantDirB = (targetPos - lower.position).normalized;
            lower.rotation = Quaternion.FromToRotation(curDirB, wantDirB) * lower.rotation;
        }

        public void SetFirstPerson(bool active)
        {
            firstPersonMode = active;
            // In First-Person: ONLY hide helmet/head mesh (still casts shadows!) while keeping the
            // skier's real physical jacket sleeves, gloves, poles, legs, boots & skis visible!
            if (headRenderer != null)
            {
                headRenderer.shadowCastingMode = active ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
                if (bodyRenderer != null) bodyRenderer.shadowCastingMode = ShadowCastingMode.On;
                for (int i = 0; i < poleRenderers.Count; i++) poleRenderers[i].shadowCastingMode = ShadowCastingMode.On;
            }
            else
            {
                // Fallback if a single-mesh rig is ever loaded
                var mode = active ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
                if (bodyRenderer != null) bodyRenderer.shadowCastingMode = mode;
                for (int i = 0; i < poleRenderers.Count; i++) poleRenderers[i].shadowCastingMode = mode;
            }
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
                    skis[i].localPosition = new Vector3(i == 0 ? -0.045f : 0.045f, 0f, 0.03f);
                    skis[i].localRotation = Quaternion.Euler(0f, 0f, i == 0 ? 5f : -5f);
                }
                else
                {
                    skis[i].SetParent(root, false);
                }
            }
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
            float targetCrouch = onFoot ? 0.05f : touring ? 0.16f : (motor.Grounded ? motor.Tuck : 0.68f);
            crouch = Mathf.MoveTowards(crouch, targetCrouch, dt * 4.5f);
            brakeBlend = Mathf.Lerp(brakeBlend, motor.Brake, exp);
            tuckBlend = Mathf.Lerp(tuckBlend, onFoot || touring ? 0f : motor.Tuck, exp);
            float targetLoadComp = Mathf.Clamp((motor.Load - 1f) * 0.14f, -0.04f, 0.24f) + motor.Compression * 0.30f;
            loadCompression = Mathf.Lerp(loadCompression, targetLoadComp, exp);
            armSpread = Mathf.Lerp(armSpread, motor.Grounded ? Mathf.Abs(lean) * 0.45f + brakeBlend * 0.35f : 0.88f, exp);

            Vector3 up = rotation * Vector3.up;
            Vector3 fwd = rotation * Vector3.forward;
            Vector3 right = rotation * Vector3.right;

            // 1. Independently conform both freeride skis to local snow height & slope normal
            float stanceHalf = onFoot ? 0.125f : Mathf.Lerp(0.135f, 0.165f, Mathf.Abs(lean) * 0.55f + brakeBlend * 0.45f);
            Vector3[] ankleTargets = new Vector3[2];
            Quaternion[] footRots = new Quaternion[2];
            Vector3[] kneeHints = new Vector3[2];

            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? -1f : 1f;
                float share = i == 0 ? motor.LeftPressure : 1f - motor.LeftPressure;

                float foreOff = 0f, liftOff = 0f, footPitch = 0f;
                if (onFoot)
                {
                    float phase = motor.StridePhase + (i == 0 ? 0f : Mathf.PI);
                    float amp = Mathf.Clamp01(motor.Speed / 3.2f);
                    foreOff = Mathf.Sin(phase) * 0.26f * amp;
                    liftOff = Mathf.Max(0f, Mathf.Cos(phase)) * 0.14f * amp;
                    footPitch = -Mathf.Cos(phase) * 16f * amp;
                }
                else if (touring)
                {
                    float phase = motor.StridePhase + (i == 0 ? 0f : Mathf.PI);
                    float amp = Mathf.Clamp01(motor.Speed / 2.6f);
                    foreOff = Mathf.Sin(phase) * 0.24f * amp;
                    liftOff = Mathf.Max(0f, Mathf.Cos(phase)) * 0.03f * amp;
                }
                else
                {
                    foreOff = 0.18f * (0.5f - share);
                    liftOff = 0.032f * Mathf.Abs(lean) * Mathf.Clamp01(1f - share * 1.25f);
                }

                Vector3 skiCenter = position + right * (side * stanceHalf) + fwd * foreOff + up * liftOff;
                Quaternion skiRot = rotation;
                if (motor.Grounded && snow != null)
                {
                    skiCenter.y = snow.Height(skiCenter.x, skiCenter.z) + liftOff + (onFoot ? 0.01f : 0.012f);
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

                float edgeRoll = onFoot || touring ? 0f : -lean * 44f;
                float plowYaw = onFoot || touring ? 0f : -brakeBlend * side * 8.5f;
                float airPitch = motor.Grounded ? footPitch : -14f;
                Quaternion finalSkiRot = skiRot * Quaternion.Euler(airPitch, plowYaw, edgeRoll);

                if (!onFoot) skis[i].SetPositionAndRotation(skiCenter, finalSkiRot);

                float heelLift = touring
                    ? Mathf.Max(0f, -Mathf.Sin(motor.StridePhase + (i == 0 ? 0f : Mathf.PI))) * 18f * Mathf.Clamp01(motor.Speed / 2f)
                    : 0f;
                footRots[i] = finalSkiRot * Quaternion.Euler(heelLift, 0f, 0f);
                ankleTargets[i] = skiCenter + (finalSkiRot * Vector3.up) * (onFoot ? 0.11f : 0.132f) - (finalSkiRot * Vector3.forward) * 0.01f;
                kneeHints[i] = skiCenter + (finalSkiRot * Vector3.up) * 0.52f + (finalSkiRot * Vector3.forward) * 0.65f + right * (lean * 0.25f);
            }

            if (!hasRig)
            {
                FirstPersonEyePos = position + Vector3.up * 1.54f;
                return;
            }

            // 2. Reset skeleton to clean bind pose before physics-driven IK
            ResetBoneToRest(hips);
            ResetBoneToRest(spine);
            ResetBoneToRest(chest);
            ResetBoneToRest(neck);
            ResetBoneToRest(head);
            for (int i = 0; i < 2; i++)
            {
                ResetBoneToRest(thighs[i]); ResetBoneToRest(shins[i]); ResetBoneToRest(feet[i]);
                ResetBoneToRest(shoulders[i]); ResetBoneToRest(upperArms[i]); ResetBoneToRest(forearms[i]); ResetBoneToRest(hands[i]);
            }

            // 3. Athletic low freeride pelvis & counter-angulated spine
            float avgAnkleY = 0.5f * (ankleTargets[0].y + ankleTargets[1].y);
            float hipLift = onFoot ? 0.80f : Mathf.Lerp(0.68f, 0.54f, crouch) - Mathf.Abs(lean) * 0.06f - loadCompression * 0.34f;
            float hipLatShift = lean * 0.24f;
            float hipForeShift = Mathf.Lerp(-0.07f, -0.02f, crouch) - brakeBlend * 0.06f;

            Vector3 hipsWorld = position + right * hipLatShift + fwd * hipForeShift;
            hipsWorld.y = avgAnkleY + Mathf.Clamp(hipLift, 0.48f, 0.82f);
            hips.position = hipsWorld;

            float pelvisPitch = onFoot ? 3f : Mathf.Lerp(10f, 24f, crouch) - brakeBlend * 4f;
            float pelvisRoll = -lean * 22f;
            float pelvisYaw = -lean * 12f;
            ApplyWorldDelta(hips, rotation * Quaternion.Euler(pelvisPitch, pelvisYaw, pelvisRoll) * Quaternion.Inverse(rotation));

            float spinePitch = onFoot ? 2f : touring ? 10f : Mathf.Lerp(10f, 26f, crouch);
            float chestPitch = onFoot ? 2f : touring ? 8f : Mathf.Lerp(10f, 24f, crouch);
            ApplyWorldDelta(spine, rotation * Quaternion.Euler(spinePitch, -lean * 8f, lean * 9f) * Quaternion.Inverse(rotation));
            ApplyWorldDelta(chest, rotation * Quaternion.Euler(chestPitch, -lean * 10f, lean * 9f) * Quaternion.Inverse(rotation));

            float totalTorsoPitch = pelvisPitch + spinePitch + chestPitch;
            ApplyWorldDelta(head, rotation * Quaternion.Euler(-totalTorsoPitch * 0.72f, lean * 14f, lean * 8f) * Quaternion.Inverse(rotation));

            // Physical goggle eye-level anchor cleanly above/forward of collar so vibrant orange-chevron ski tips
            // ride heroically in the lower-center frame while staying completely clear of the torso/collar!
            FirstPersonEyePos = head.position + up * 0.14f + fwd * 0.06f;

            // 4. Solve 2-Bone Analytical Leg IK
            for (int i = 0; i < 2; i++)
            {
                Vector3 poleDir = (kneeHints[i] - thighs[i].position).normalized;
                SolveBoneTwoBoneIK(thighs[i], shins[i], feet[i], ankleTargets[i], poleDir, legLenA[i], legLenB[i]);
                feet[i].rotation = footRots[i] * footBindDelta[i];
            }

            if (onFoot)
            {
                Vector3 packBack = chest.position - fwd * 0.27f + up * 0.12f;
                Quaternion carryRot = rotation * Quaternion.Euler(0f, 0f, -18f) * Quaternion.Euler(-82f, 0f, 0f);
                skiCarryRack.SetPositionAndRotation(packBack, carryRot);
            }

            // 5. Solve 2-Bone Analytical Arm IK + Freeride Poles (ergonomic peripheral framing in First-Person!)
            Vector3 chestPos = chest.position;
            Quaternion chestFrame = rotation * Quaternion.Euler(totalTorsoPitch * 0.65f, -lean * 12f, -lean * 4f);
            float poleCycle = motor.StridePhase;
            float activeStride = onFoot || touring ? Mathf.Clamp01(motor.Speed / 2.4f) : motor.PolePush;

            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? -1f : 1f;
                float pushWave = Mathf.Sin(poleCycle + (i == 0 ? Mathf.PI : 0f));

                Vector3 handTarget;
                if (firstPersonMode)
                {
                    // Natural waist-level peripheral freeride hand & pole framing: gloves & ski poles stay
                    // discreetly in the bottom-left/bottom-right corners, never crowding the center view!
                    float swingZ = pushWave * 0.16f * activeStride;
                    float swingY = Mathf.Max(0f, pushWave) * 0.06f * activeStride;
                    float turnPlant = Mathf.Clamp(lean * side, 0f, 1f) * 0.10f;
                    Vector3 fpLocal = new Vector3(
                        side * (0.50f + armSpread * 0.06f),
                        -0.52f + swingY + turnPlant * 0.26f - tuckBlend * 0.03f,
                        0.48f + swingZ + turnPlant + tuckBlend * 0.05f);
                    handTarget = FirstPersonEyePos + rotation * fpLocal;
                }
                else
                {
                    Vector3 handOffsetLocal;
                    if (tuckBlend > 0.15f && !onFoot && !touring)
                    {
                        Vector3 ready = new Vector3(side * (0.28f + armSpread * 0.09f), -0.14f, 0.30f);
                        Vector3 tuck = new Vector3(side * 0.14f, 0.04f, 0.34f);
                        handOffsetLocal = Vector3.Lerp(ready, tuck, tuckBlend);
                    }
                    else
                    {
                        float swingZ = pushWave * 0.22f * activeStride;
                        float swingY = Mathf.Max(0f, pushWave) * 0.07f * activeStride;
                        handOffsetLocal = new Vector3(
                            side * (0.28f + armSpread * 0.10f - (onFoot ? 0.05f : 0f)),
                            -0.15f + swingY - (onFoot ? 0.08f : 0f),
                            0.28f + swingZ - (onFoot ? 0.12f : 0f));
                    }
                    handTarget = chestPos + chestFrame * handOffsetLocal;
                }

                Vector3 elbowHint = chestPos + chestFrame * new Vector3(side * (0.34f + armSpread * 0.06f), -0.30f, -0.18f);
                SolveBoneTwoBoneIK(upperArms[i], forearms[i], hands[i], handTarget,
                    (elbowHint - upperArms[i].position).normalized, armLenA[i], armLenB[i]);

                float poleSweepBack = onFoot || touring
                    ? 24f - pushWave * 28f * activeStride
                    : Mathf.Lerp(firstPersonMode ? 14f : 46f, firstPersonMode ? 48f : 78f, tuckBlend) + speedFactor * 10f - pushWave * 22f * activeStride;
                float poleFlairOut = side * Mathf.Lerp(18f, 8f, tuckBlend);
                Quaternion poleRot = rotation * Quaternion.Euler(poleSweepBack, -lean * 10f, poleFlairOut);
                poles[i].SetPositionAndRotation(hands[i].position, poleRot);
            }
        }

        public void Dispose() { }
    }
}
