using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Backcountry
{
    // Both cameras see the same pose. Hide the head, torso and pack from the goggle camera.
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
        readonly Quaternion[] footBindDelta = new Quaternion[2], handBindDelta = new Quaternion[2];
        readonly Vector3[] ankleTargets = new Vector3[2], kneeHints = new Vector3[2];
        readonly Quaternion[] footRots = new Quaternion[2];
        readonly bool hasRig;

        float lean, crouch, brakeBlend, tuckBlend, loadCompression, armSpread;
        bool skisOnPack;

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
                        handBindDelta[i] = Quaternion.Inverse(root.rotation) * hands[i].rotation;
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
                    if (i == 1 && topMat && topMat.HasProperty("_PowderOffset"))
                    {
                        var powder = new MaterialPropertyBlock();
                        powder.SetFloat("_PowderOffset", 37.5f);
                        mr.SetPropertyBlock(powder, 0);
                    }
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
            float targetCrouch = onFoot ? 0.05f : touring ? 0.16f : (motor.Grounded ? Mathf.Max(motor.Preload, motor.Tuck * speedFactor) : .68f + motor.Grab * .3f);
            crouch = Mathf.MoveTowards(crouch, targetCrouch, dt * 4.5f);
            brakeBlend = Mathf.Lerp(brakeBlend, motor.Brake, exp);
            tuckBlend = Mathf.Lerp(tuckBlend, motor.Grounded && !onFoot && !touring ? motor.Tuck * speedFactor : 0f, exp);
            float targetLoadComp = Mathf.Clamp((motor.Load - 1f) * 0.14f, -0.04f, 0.24f) + motor.Compression * 0.30f;
            loadCompression = Mathf.Lerp(loadCompression, targetLoadComp, exp);
            armSpread = Mathf.Lerp(armSpread, motor.Grounded ? Mathf.Abs(lean) * 0.45f + brakeBlend * 0.35f : 0.88f, exp);

            Vector3 up = rotation * Vector3.up;
            Vector3 fwd = rotation * Vector3.forward;
            Vector3 right = rotation * Vector3.right;

            // Conform each ski to the local snow height and slope normal.
            float stanceHalf = onFoot ? 0.125f : Mathf.Lerp(0.165f, 0.195f, Mathf.Abs(lean) * 0.55f + brakeBlend * 0.45f);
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
                    foreOff = 0.22f * (0.5f - share) + side * lean * 0.045f;
                    liftOff = .032f * Mathf.Abs(lean) + motor.Grab * .28f;
                    foreOff += motor.Grab * .18f;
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
                float plowYaw = onFoot || touring ? 0f : -brakeBlend * side * 5.5f;
                float airPitch = motor.Grounded ? footPitch : -14f - motor.Grab * 15;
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

            // Solve from bind pose each frame.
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

            // Flex across the slope normal. Keep the pelvis behind the bindings as the chest folds forward.
            float flex = Mathf.Clamp01(crouch * 0.78f + Mathf.Abs(lean) * 0.32f + loadCompression);
            float hipLift = onFoot ? .73f : Mathf.Lerp(.73f, .52f, flex) - motor.Grab * .28f;
            float hipBack = onFoot ? 0.03f : Mathf.Lerp(0.135f, 0.26f, flex) + brakeBlend * 0.04f;
            hips.position = (ankleTargets[0] + ankleTargets[1]) * 0.5f
                + up * hipLift - fwd * hipBack + right * (lean * 0.24f);

            float pitch = onFoot ? 4f : touring ? 12f : Mathf.Lerp(12f, 36f, flex);
            Quaternion inverse = Quaternion.Inverse(rotation);
            ApplyWorldDelta(hips, rotation * Quaternion.Euler(pitch * 0.35f, -lean * 9f, -lean * 18f) * inverse);
            ApplyWorldDelta(spine, rotation * Quaternion.Euler(pitch * 0.4f, -lean * 5f, lean * 6f) * inverse);
            ApplyWorldDelta(chest, rotation * Quaternion.Euler(pitch * 0.25f, -lean * 5f, lean * 8f) * inverse);
            ApplyWorldDelta(head, rotation * Quaternion.Euler(-pitch * 0.88f, lean * 18f, lean * 3f) * inverse);
            FirstPersonEyePos = head.position + up * 0.12f + fwd * 0.09f;

            // Keep the boot soles aligned with the edged skis.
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

            // Reach for the plant on edge change, then carry the outside hand forward through the arc.
            float stride = onFoot || touring ? Mathf.Clamp01(motor.Speed / 2.4f) : motor.PolePush;
            float tuck = tuckBlend * (1f - Mathf.Abs(lean) * 0.74f);
            float glide = motor.Grounded && !touring && !onFoot ? speedFactor : 0f;
            float transition = Mathf.Clamp((motor.Edge * glide - lean) * 2f, -1f, 1f);
            float terrain = Mathf.Clamp((motor.Load - 1f) * 0.024f, -0.018f, 0.018f);
            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? -1f : 1f;
                float swing = side * Mathf.Sin(motor.StridePhase) * stride;
                float give = glide * (terrain + 0.008f * Mathf.Sin(position.z * 0.65f + side * 1.2f));
                float reach = side * lean;
                float plant = Mathf.Max(0f, side * transition) * glide;
                Vector3 wrist = upperArms[i].position + rotation * new Vector3(
                    side * (0.16f + armSpread * 0.13f - tuck * 0.11f - reach * 0.015f),
                    -0.295f + 0.08f * tuck + 0.005f * reach + 0.045f * swing + give + loadCompression * 0.14f,
                    0.36f + 0.012f * reach + 0.14f * swing + 0.065f * tuck + 0.075f * plant - (onFoot ? 0.14f : 0f));
                if (motor.Grab > 0)
                    wrist = Vector3.Lerp(wrist, skis[i].position + fwd * .24f + up * .11f, motor.Grab);
                SolveBoneTwoBoneIK(upperArms[i], forearms[i], hands[i], wrist,
                    right * (side * 0.63f) - up - fwd * 0.65f, armLenA[i], armLenB[i]);

                // Match the grip offset in build_skinned_skier.py.
                float sweep = onFoot || touring ? 22f - 28f * swing
                    : 33f + 14f * speedFactor + 24f * tuck - reach * 15f - 22f * swing + give * 180f;
                // Sweep back just enough to keep the basket above the local snow plane.
                if (motor.Grounded && !onFoot && !touring)
                {
                    float clearance = Vector3.Dot(hands[i].position - position, up);
                    // The basket is 0.985 m below the wrist and 4 degrees forward in grip space.
                    float minSweep = Mathf.Acos(Mathf.Clamp01((clearance - 0.055f) / 0.985f)) * Mathf.Rad2Deg + 4f;
                    sweep = Mathf.Max(sweep - plant * 22f, minSweep);
                }
                Quaternion grip = rotation * Quaternion.Euler(sweep, -side * (12f + 14f * tuck), side * 11f);
                hands[i].rotation = grip * handBindDelta[i];
                poles[i].SetPositionAndRotation(hands[i].position + grip * new Vector3(0f, 0.055f, 0.065f), grip);
            }
        }

        public void Dispose() { }
    }
}
