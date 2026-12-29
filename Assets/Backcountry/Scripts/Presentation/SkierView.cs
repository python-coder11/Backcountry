using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Backcountry
{
    /// <summary>
    /// Value-type snapshot of continuous skier simulation state captured before/after each 120 Hz
    /// SkiMotor.Step so SkierView and ChaseCamera interpolate ALL pose/camera scalars on the exact
    /// same clock as root position/rotation (eliminating fixed-step quantization micro-jitter!).
    /// </summary>
    readonly struct SkierPoseState
    {
        public readonly Vector3 Position;
        public readonly Quaternion Rotation;
        public readonly Vector3 Velocity;
        public readonly float Speed;
        public readonly float Heading;
        public readonly float Travel;
        public readonly float Edge;
        public readonly float HockeyStop;
        public readonly float Load;
        public readonly float Compression;
        public readonly float LeftPressure;
        public readonly float Tuck;
        public readonly float Brake;
        public readonly float Preload;
        public readonly float Grab;
        public readonly float PolePush;
        public readonly float StridePhase;
        public readonly float AirTime;
        public readonly bool Grounded;
        public readonly bool FreeExplore;
        public readonly bool Switch;
        public readonly TraversalMode Mode;
        public readonly Surface Surface;

        public SkierPoseState(
            Vector3 pos, Quaternion rot, Vector3 vel, float speed, float heading, float travel,
            float edge, float hockeyStop, float load, float compression, float leftPressure,
            float tuck, float brake, float preload, float grab, float polePush, float stridePhase,
            float airTime, bool grounded, bool freeExplore, bool sw, TraversalMode mode, Surface surf)
        {
            Position = pos; Rotation = rot; Velocity = vel; Speed = speed; Heading = heading; Travel = travel;
            Edge = edge; HockeyStop = hockeyStop; Load = load; Compression = compression; LeftPressure = leftPressure;
            Tuck = tuck; Brake = brake; Preload = preload; Grab = grab; PolePush = polePush; StridePhase = stridePhase;
            AirTime = airTime; Grounded = grounded; FreeExplore = freeExplore; Switch = sw; Mode = mode; Surface = surf;
        }

        public static SkierPoseState Capture(SkiMotor m) => new(
            m.Position, m.Rotation, m.Velocity, m.Speed, m.Heading, m.Travel,
            m.Edge, m.HockeyStop, m.Load, m.Compression, m.LeftPressure,
            m.Tuck, m.Brake, m.Preload, m.Grab, m.PolePush, m.StridePhase,
            m.AirTime, m.Grounded, m.FreeExplore, m.Switch, m.Mode, m.Surface);

        public static SkierPoseState Lerp(in SkierPoseState a, in SkierPoseState b, float t) => new(
            Vector3.Lerp(a.Position, b.Position, t),
            Quaternion.Slerp(a.Rotation, b.Rotation, t),
            Vector3.Lerp(a.Velocity, b.Velocity, t),
            Mathf.Lerp(a.Speed, b.Speed, t),
            Mathf.LerpAngle(a.Heading, b.Heading, t),
            Mathf.LerpAngle(a.Travel, b.Travel, t),
            Mathf.Lerp(a.Edge, b.Edge, t),
            Mathf.Lerp(a.HockeyStop, b.HockeyStop, t),
            Mathf.Lerp(a.Load, b.Load, t),
            Mathf.Lerp(a.Compression, b.Compression, t),
            Mathf.Lerp(a.LeftPressure, b.LeftPressure, t),
            Mathf.Lerp(a.Tuck, b.Tuck, t),
            Mathf.Lerp(a.Brake, b.Brake, t),
            Mathf.Lerp(a.Preload, b.Preload, t),
            Mathf.Lerp(a.Grab, b.Grab, t),
            Mathf.Lerp(a.PolePush, b.PolePush, t),
            Mathf.Lerp(a.StridePhase, b.StridePhase, t),
            Mathf.Lerp(a.AirTime, b.AirTime, t),
            b.Grounded, b.FreeExplore, b.Switch, b.Mode, b.Surface);
    }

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
        float airBlend, airKneeLift, airSkiPitch, hockeyBlend, smoothLeftPressure = 0.5f;
        readonly float[] smoothSkiYOffset = new float[2];
        readonly Quaternion[] smoothSkiLocalRot = { Quaternion.identity, Quaternion.identity };
        bool skiFilterInit;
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

        public void Pose(in SkierPoseState pose, ISnow snow, float dt)
        {
            Vector3 position = pose.Position;
            Quaternion rotation = pose.Rotation;
            root.SetPositionAndRotation(position, rotation);
            bool snap = dt >= 0.99f || !skiFilterInit;
            float clampedDt = snap ? 1f : Mathf.Min(dt, 0.05f);
            float exp = snap ? 1f : 1f - Mathf.Exp(-14f * clampedDt);
            float softExp = snap ? 1f : 1f - Mathf.Exp(-9.5f * clampedDt);
            float skiExp = snap ? 1f : 1f - Mathf.Exp((pose.Grounded ? -26f : -10f) * clampedDt);

            bool onFoot = pose.Mode == TraversalMode.OnFoot;
            bool touring = pose.Mode == TraversalMode.SkiTouring;
            SetSkisCarried(onFoot);

            float speedFactor = Mathf.Clamp01(pose.Speed / 7f);
            lean = Mathf.Lerp(lean, onFoot || touring ? 0f : pose.Edge * speedFactor, exp);
            hockeyBlend = Mathf.Lerp(hockeyBlend, onFoot || touring || !pose.Grounded ? 0f : pose.HockeyStop, exp);
            airBlend = Mathf.Lerp(airBlend, pose.Grounded || onFoot || touring ? 0f : 1f,
                snap ? 1f : 1f - Mathf.Exp((pose.Grounded ? -16f : -10.5f) * clampedDt));
            smoothLeftPressure = Mathf.Lerp(smoothLeftPressure, pose.LeftPressure, exp);

            // Multi-phase athletic jump dynamics: takeoff pop -> deep apex knee tuck -> landing extension.
            // Properly normalized with InverseLerp before SmoothStep(0, 1, t) so launch, apex & descent reach full range!
            float targetAirLift = 0f;
            float targetAirPitch = 0f;
            float targetAirCrouch = 0f;
            if (!pose.Grounded && !onFoot && !touring)
            {
                float vy = pose.Velocity.y;
                float takeoffPop = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.02f, 0.17f, pose.AirTime));
                float landingReach = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-1.6f, -6.5f, vy));
                float apexTuck = Mathf.Clamp01((1f - takeoffPop * 0.72f) * (1f - landingReach * 0.68f));
                targetAirLift = 0.06f + 0.20f * apexTuck + pose.Grab * 0.24f;
                targetAirCrouch = 0.34f + 0.44f * apexTuck + pose.Grab * 0.22f;
                // Natural tip-up on launch & apex, smoothly pitching down toward the landing slope as descent builds.
                targetAirPitch = Mathf.Lerp(-13f, 8f, landingReach) - pose.Grab * 14f;
            }
            airKneeLift = Mathf.Lerp(airKneeLift, targetAirLift, softExp);
            airSkiPitch = Mathf.Lerp(airSkiPitch, targetAirPitch, softExp);

            float hockeyMag = Mathf.Abs(hockeyBlend);
            float groundCrouch = Mathf.Max(pose.Preload, Mathf.Max(pose.Tuck * speedFactor, hockeyMag * 0.58f));
            // Flex through the edge change and extend on the loaded outside ski.
            groundCrouch = Mathf.Max(groundCrouch, speedFactor * (0.10f + 0.23f * Mathf.Abs(pose.Edge - lean)));
            float targetCrouch = onFoot ? 0.05f : touring ? 0.16f : Mathf.Lerp(groundCrouch, targetAirCrouch, airBlend);
            crouch = Mathf.Lerp(crouch, targetCrouch, snap ? 1f : 1f - Mathf.Exp(-11f * clampedDt));
            brakeBlend = Mathf.Lerp(brakeBlend, pose.Brake, exp);
            tuckBlend = Mathf.Lerp(tuckBlend, pose.Grounded && !onFoot && !touring ? pose.Tuck * speedFactor : 0f, exp);
            float targetLoadComp = Mathf.Clamp((pose.Load - 1f) * 0.14f, -0.04f, 0.24f) + pose.Compression * 0.32f;
            loadCompression = Mathf.Lerp(loadCompression, targetLoadComp, exp);
            float targetArmSpread = pose.Grounded
                ? Mathf.Abs(lean) * 0.45f + brakeBlend * 0.28f + hockeyMag * 0.48f
                : 0.74f + 0.18f * (1f - pose.Grab);
            armSpread = Mathf.Lerp(armSpread, targetArmSpread, softExp);

            Vector3 up = rotation * Vector3.up;
            Vector3 fwd = rotation * Vector3.forward;
            Vector3 right = rotation * Vector3.right;

            // Conform each ski smoothly to the local snow height and slope normal (eliminating 2 m triangle seam chatter).
            float stanceHalf = onFoot ? 0.125f : Mathf.Lerp(0.165f, 0.205f, Mathf.Abs(lean) * 0.45f + hockeyMag * 0.55f + airBlend * 0.18f);
            float combinedLean = Mathf.Clamp(lean + hockeyBlend * 0.88f, -1.15f, 1.15f);
            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? -1f : 1f;
                float share = i == 0 ? smoothLeftPressure : 1f - smoothLeftPressure;

                float foreOff = 0f, liftOff = 0f, footPitch = 0f;
                if (onFoot)
                {
                    float phase = pose.StridePhase + (i == 0 ? 0f : Mathf.PI);
                    float amp = Mathf.Clamp01(pose.Speed / 3.2f);
                    foreOff = Mathf.Sin(phase) * 0.26f * amp;
                    liftOff = Mathf.Max(0f, Mathf.Cos(phase)) * 0.14f * amp;
                    footPitch = -Mathf.Cos(phase) * 16f * amp;
                }
                else if (touring)
                {
                    float phase = pose.StridePhase + (i == 0 ? 0f : Mathf.PI);
                    float amp = Mathf.Clamp01(pose.Speed / 2.6f);
                    foreOff = Mathf.Sin(phase) * 0.24f * amp;
                    liftOff = Mathf.Max(0f, Mathf.Cos(phase)) * 0.03f * amp;
                }
                else
                {
                    float airStagger = side * 0.065f * airBlend * (1f - pose.Grab * 0.65f);
                    float airFootLead = (i == 0 ? 0.045f : -0.025f) * airBlend * (1f - pose.Grab * 0.5f);
                    foreOff = 0.22f * (0.5f - share) + side * combinedLean * 0.045f + airStagger + pose.Grab * 0.16f;
                    liftOff = 0.032f * Mathf.Abs(combinedLean) * (1f - airBlend) + airKneeLift + airFootLead;
                }

                Vector3 skiCenter = position + right * (side * stanceHalf) + fwd * foreOff + up * liftOff;
                Quaternion targetLocalSkiRot = Quaternion.identity;
                float targetYOff = 0f;
                if (pose.Grounded && snow != null)
                {
                    float rawGroundY = snow.Height(skiCenter.x, skiCenter.z) + liftOff + (onFoot ? 0.01f : 0.012f);
                    targetYOff = rawGroundY - skiCenter.y;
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
                        Quaternion rawWorldRot = Quaternion.LookRotation(skiFwd, localN);
                        targetLocalSkiRot = Quaternion.Inverse(rotation) * rawWorldRot;
                    }
                }
                smoothSkiYOffset[i] = Mathf.Lerp(smoothSkiYOffset[i], targetYOff, skiExp);
                smoothSkiLocalRot[i] = Quaternion.Slerp(smoothSkiLocalRot[i], targetLocalSkiRot, skiExp);
                skiCenter.y += smoothSkiYOffset[i];
                Quaternion skiRot = rotation * smoothSkiLocalRot[i];

                // Parallel uphill edge bite during hockey stop (no pizza-wedge snowplow at speed!).
                float edgeRoll = onFoot || touring ? 0f : -combinedLean * 42f * (1f - airBlend * 0.72f);
                float slowPlow = (!onFoot && !touring && pose.Grounded)
                    ? brakeBlend * (1f - Mathf.Clamp01((pose.Speed - 1.5f) / 2.2f)) * (1f - hockeyMag)
                    : 0f;
                float plowYaw = -slowPlow * side * 6.5f;
                float skiPitch = Mathf.Lerp(footPitch, airSkiPitch, airBlend);
                Quaternion finalSkiRot = skiRot * Quaternion.Euler(skiPitch, plowYaw, edgeRoll);

                if (!onFoot) skis[i].SetPositionAndRotation(skiCenter, finalSkiRot);

                float heelLift = touring
                    ? Mathf.Max(0f, -Mathf.Sin(pose.StridePhase + (i == 0 ? 0f : Mathf.PI))) * 18f * Mathf.Clamp01(pose.Speed / 2f)
                    : 0f;
                footRots[i] = finalSkiRot * Quaternion.Euler(heelLift, 0f, 0f);
                ankleTargets[i] = skiCenter + (finalSkiRot * Vector3.up) * (onFoot ? 0.11f : 0.132f) - (finalSkiRot * Vector3.forward) * 0.01f;
                kneeHints[i] = skiCenter + (finalSkiRot * Vector3.up) * 0.52f + (finalSkiRot * Vector3.forward) * (0.65f + airBlend * 0.14f)
                    + right * (combinedLean * 0.25f + side * airBlend * 0.06f);
            }
            skiFilterInit = true;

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

            // Flex across the slope normal. Draw knees up dynamically in flight and angulate uphill during hockey stops.
            float flex = Mathf.Clamp01(crouch * 0.78f + Mathf.Abs(combinedLean) * 0.30f + loadCompression);
            float hipLift = onFoot ? 0.73f : Mathf.Lerp(0.73f, 0.50f, flex) - airKneeLift * 0.55f - pose.Grab * 0.16f;
            hipLift = Mathf.Max(0.36f, hipLift);
            float hipBack = onFoot ? 0.03f : Mathf.Lerp(0.135f, 0.26f, flex) + brakeBlend * 0.03f + hockeyMag * 0.045f - airBlend * 0.04f;
            hips.position = (ankleTargets[0] + ankleTargets[1]) * 0.5f
                + up * hipLift - fwd * hipBack + right * (combinedLean * 0.24f);

            float pitch = onFoot ? 4f : touring ? 12f : Mathf.Lerp(12f, 38f, flex) + airBlend * 8f;
            float chestCounterYaw = -lean * 5f - hockeyBlend * 14f;
            Quaternion inverse = Quaternion.Inverse(rotation);
            ApplyWorldDelta(hips, rotation * Quaternion.Euler(pitch * 0.35f, -combinedLean * 9f, -combinedLean * 18f) * inverse);
            ApplyWorldDelta(spine, rotation * Quaternion.Euler(pitch * 0.4f, -combinedLean * 5f, combinedLean * 6f) * inverse);
            ApplyWorldDelta(chest, rotation * Quaternion.Euler(pitch * 0.25f, chestCounterYaw, combinedLean * 9f) * inverse);
            ApplyWorldDelta(head, rotation * Quaternion.Euler(-pitch * 0.86f, combinedLean * 16f + hockeyBlend * 12f, combinedLean * 3f) * inverse);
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

            // Reach for the plant on edge change, carry outside hand forward through carve/hockey stop,
            // and keep arms dynamically balanced (never frozen stiff!) during jumps.
            float stride = onFoot || touring ? Mathf.Clamp01(pose.Speed / 2.4f) : pose.PolePush;
            float tuck = tuckBlend * (1f - Mathf.Abs(combinedLean) * 0.74f);
            float glide = pose.Grounded && !touring && !onFoot ? speedFactor : 0f;
            float transition = Mathf.Clamp((pose.Edge * glide - lean) * 2f, -1f, 1f);
            float terrain = Mathf.Clamp((pose.Load - 1f) * 0.024f, -0.018f, 0.018f);
            float airWave = airBlend * Mathf.Sin(pose.AirTime * 5.2f) * 0.032f * (1f - pose.Grab);
            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? -1f : 1f;
                float swing = side * Mathf.Sin(pose.StridePhase) * stride;
                float give = glide * (terrain + 0.008f * Mathf.Sin(position.z * 0.65f + side * 1.2f));
                float reach = side * combinedLean;
                float plant = Mathf.Max(0f, side * transition) * glide;
                Vector3 wrist = upperArms[i].position + rotation * new Vector3(
                    side * (0.16f + armSpread * 0.14f - tuck * 0.11f - reach * 0.015f + airBlend * 0.05f),
                    -0.295f + 0.08f * tuck + 0.005f * reach + 0.045f * swing + give + loadCompression * 0.14f + airBlend * 0.11f + side * airWave,
                    0.36f + 0.012f * reach + 0.14f * swing + 0.065f * tuck + 0.075f * plant + airBlend * 0.04f - (onFoot ? 0.14f : 0f));
                if (pose.Grab > 0)
                    wrist = Vector3.Lerp(wrist, skis[i].position + fwd * .24f + up * .11f, pose.Grab);
                SolveBoneTwoBoneIK(upperArms[i], forearms[i], hands[i], wrist,
                    right * (side * 0.63f) - up - fwd * 0.65f, armLenA[i], armLenB[i]);

                // Match the grip offset in build_skinned_skier.py.
                float sweep = onFoot || touring ? 22f - 28f * swing
                    : 33f + 14f * speedFactor + 24f * tuck - reach * 15f - 22f * swing + give * 180f - airBlend * 12f;
                // Sweep back just enough to keep the basket above the local snow plane.
                if (pose.Grounded && !onFoot && !touring)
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
