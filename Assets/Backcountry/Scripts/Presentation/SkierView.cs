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
        public readonly float Speed, Slip, Acceleration;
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
            Vector3 pos, Quaternion rot, Vector3 vel, float speed, float slip, float acceleration, float heading, float travel,
            float edge, float hockeyStop, float load, float compression, float leftPressure,
            float tuck, float brake, float preload, float grab, float polePush, float stridePhase,
            float airTime, bool grounded, bool freeExplore, bool sw, TraversalMode mode, Surface surf)
        {
            Position = pos; Rotation = rot; Velocity = vel; Speed = speed; Slip = slip; Acceleration = acceleration; Heading = heading; Travel = travel;
            Edge = edge; HockeyStop = hockeyStop; Load = load; Compression = compression; LeftPressure = leftPressure;
            Tuck = tuck; Brake = brake; Preload = preload; Grab = grab; PolePush = polePush; StridePhase = stridePhase;
            AirTime = airTime; Grounded = grounded; FreeExplore = freeExplore; Switch = sw; Mode = mode; Surface = surf;
        }

        public static SkierPoseState Capture(SkiMotor m) => new(
            m.Position, m.Rotation, m.Velocity, m.Speed, m.Slip, m.Acceleration, m.Heading, m.Travel,
            m.Edge, m.HockeyStop, m.Load, m.Compression, m.LeftPressure,
            m.Tuck, m.Brake, m.Preload, m.Grab, m.PolePush, m.StridePhase,
            m.AirTime, m.Grounded, m.FreeExplore, m.Switch, m.Mode, m.Surface);

        public static SkierPoseState Lerp(in SkierPoseState a, in SkierPoseState b, float t) => new(
            Vector3.Lerp(a.Position, b.Position, t),
            Quaternion.Slerp(a.Rotation, b.Rotation, t),
            Vector3.Lerp(a.Velocity, b.Velocity, t),
            Mathf.Lerp(a.Speed, b.Speed, t),
            Mathf.Lerp(a.Slip, b.Slip, t),
            Mathf.Lerp(a.Acceleration, b.Acceleration, t),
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

    readonly struct SkiContact
    {
        public readonly Vector3 Point, Forward, Right, Up;
        public readonly float Pressure;
        public readonly Surface Surface;

        public SkiContact(Vector3 point, Quaternion plane, float pressure, Surface surface)
        {
            Point = point;
            Forward = plane * Vector3.forward;
            Right = plane * Vector3.right;
            Up = plane * Vector3.up;
            Pressure = pressure;
            Surface = surface;
        }
    }

    // Both cameras see the same pose. Hide the head, collar and pack from the goggle camera.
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
        public readonly SkiContact[] Contacts = new SkiContact[2];
        readonly MeshRenderer[] skiRenderers = new MeshRenderer[2];
        readonly MaterialPropertyBlock skiBlock = new();
        readonly float[] snowCover = new float[2];
        readonly float[] powderDepth = new float[2];
        readonly float[] sweepAngles = new float[2];
        static readonly int FlexId = Shader.PropertyToID("_SkiFlex");
        static readonly int SnowId = Shader.PropertyToID("_SnowCover");
        static readonly int OffsetId = Shader.PropertyToID("_PowderOffset");
        float idleTime, push, recoil, switchLook;
        readonly bool[] planted = new bool[2];
        public float PoleStrike { get; private set; }
        public Vector3 LastPoleTipPos { get; private set; }
        public bool LastPoleSoft { get; private set; }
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
                    smr.motionVectorGenerationMode = MotionVectorGenerationMode.Object;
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
                    mr.motionVectorGenerationMode = MotionVectorGenerationMode.Object;
                    skiRenderers[i] = mr;
                }
                skis[i] = skiGo.transform;

                var poleGo = new GameObject(i == 0 ? "Pole_L" : "Pole_R");
                poleGo.transform.SetParent(root, false);
                if (visuals != null && visuals.freeridePole != null)
                {
                    poleGo.AddComponent<MeshFilter>().sharedMesh = visuals.freeridePole;
                    var mr = poleGo.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = equipMat;
                    mr.motionVectorGenerationMode = MotionVectorGenerationMode.Object;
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

            float still = pose.Grounded ? 1f - Mathf.Clamp01(pose.Speed / 1.5f) : 0f;
            idleTime = snap ? 0f : idleTime + clampedDt;
            float breath = still * Mathf.Sin(idleTime * 1.45f);
            push = Mathf.Lerp(push, pose.PolePush, exp);
            recoil = Mathf.Lerp(recoil, pose.Compression, softExp);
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
                targetAirLift = 0.06f + 0.20f * apexTuck + pose.Grab * 0.18f;
                targetAirCrouch = 0.34f + 0.44f * apexTuck + pose.Grab * 0.22f;
                // Natural tip-up on launch & apex, smoothly pitching down toward the landing slope as descent builds.
                targetAirPitch = Mathf.Lerp(-13f, 8f, landingReach) - pose.Grab * 14f;
            }
            // Reach for the landing before contact, even on a descending trajectory.
            if (!pose.Grounded && snow != null)
            {
                float clearance = position.y - snow.Height(position.x, position.z);
                float extension = Mathf.Clamp01(clearance / .38f);
                targetAirLift *= extension;
                targetAirPitch *= extension;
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
                    liftOff = pose.Grounded ? 0f : airKneeLift + airFootLead;
                    foreOff += side * .017f * still * Mathf.Sin(idleTime * .62f);
                }

                Vector3 skiCenter = position + right * (side * stanceHalf) + fwd * foreOff + up * liftOff;
                float slowPlow = pose.Grounded ? brakeBlend * (1f - Mathf.InverseLerp(1.5f, 4f, pose.Speed)) * (1f - hockeyMag) : 0f;
                float skid = Mathf.Clamp01(Mathf.Abs(pose.Slip) / 4f);
                float yaw = onFoot || touring ? 0f : side * (.9f * still - slowPlow * 6.5f
                    + combinedLean * (1.5f + skid) + airBlend * (2f - 3f * pose.Grab));
                Quaternion heading = rotation * Quaternion.Euler(0, yaw, 0);
                Vector3 axis = heading * Vector3.forward;
                Surface surface = pose.Surface;
                Quaternion plane = heading;
                float curve = 0f;
                if (pose.Grounded && snow != null)
                {
                    float ground = snow.Height(skiCenter.x, skiCenter.z);
                    skiCenter.y = ground + liftOff;
                    if (!onFoot)
                    {
                        surface = snow.SurfaceAt(skiCenter.x, skiCenter.z);
                        Vector3 front = skiCenter + axis * .65f;
                        Vector3 back = skiCenter - axis * .65f;
                        front.y = snow.Height(front.x, front.z);
                        back.y = snow.Height(back.x, back.z);
                        curve = (front.y + back.y) * .5f - ground;
                        Vector3 cross = heading * Vector3.right * .24f;
                        cross.y = .5f * (snow.Height(skiCenter.x + cross.x, skiCenter.z + cross.z)
                            - snow.Height(skiCenter.x - cross.x, skiCenter.z - cross.z));
                        Vector3 normal = Vector3.Cross(front - back, cross).normalized;
                        plane = Quaternion.LookRotation(front - back, normal);
                    }
                }
                smoothSkiLocalRot[i] = Quaternion.Slerp(smoothSkiLocalRot[i], Quaternion.Inverse(heading) * plane, skiExp);
                plane = heading * smoothSkiLocalRot[i];
                bool soft = surface == Surface.Powder;
                float targetPowder = pose.Grounded && soft && !onFoot ? 1f : 0f;
                powderDepth[i] = snap ? targetPowder : Mathf.Lerp(powderDepth[i], targetPowder, softExp);

                float edgeRoll = onFoot || touring ? 0f : -combinedLean * (32f + share * 13f - skid * 7f) * (1f - airBlend * .72f);
                // In deep powder, rockered freeride tips gently plane upward (+3.5..8.5 deg) as speed builds!
                float powderPlanePitch = -(3.5f + 5.0f * speedFactor + 1.8f * Mathf.Sin(idleTime * 3.8f + side)) * powderDepth[i];
                float skiPitch = onFoot ? footPitch : pose.Grounded ? powderPlanePitch : airSkiPitch + side * airBlend * 3f;
                Quaternion finalSkiRot = plane * Quaternion.Euler(skiPitch, 0, edgeRoll);
                float bite = Mathf.Sin(edgeRoll * Mathf.Deg2Rad);
                Vector3 edge = skiCenter - (plane * Vector3.right) * (.052f * Mathf.Clamp(bite * 5f, -1f, 1f));
                Contacts[i] = new SkiContact(edge, plane, share, surface);
                if (!onFoot)
                {
                    float pressure = pose.Grounded ? Mathf.Clamp01(share * pose.Load) : 0f;
                    // True knee-deep powder sink (~4.8..9.2 cm underfoot) with soft buoyant bounce so skis carve THROUGH snow!
                    float floatBob = Mathf.Sin(idleTime * 4.2f + side * 1.1f) * 0.008f * speedFactor * powderDepth[i];
                    float sink = powderDepth[i] * (0.048f + 0.044f * pressure + floatBob);
                    if (pose.Grounded)
                        skiCenter += (plane * Vector3.up) * (.052f * Mathf.Abs(bite) - sink);
                    skis[i].SetPositionAndRotation(skiCenter, finalSkiRot);
                    // Visibly pile snow over front shovels in powder & heavy edge carves, then shed cleanly in air/hardpack!
                    float deposit = !pose.Grounded ? 0.04f
                        : soft ? Mathf.Clamp01(0.68f + 0.35f * pressure + 0.20f * speedFactor)
                        : Mathf.Clamp01(0.08f + 0.42f * skid + 0.24f * Mathf.Abs(combinedLean) * speedFactor);
                    float coverRate = !pose.Grounded ? 2.4f : (deposit > snowCover[i] ? (soft ? 2.1f : 0.85f) : 0.35f);
                    snowCover[i] = snap ? deposit : Mathf.MoveTowards(snowCover[i], deposit, clampedDt * coverRate);
                    float chatter = Mathf.Sin(idleTime * 77f + side) * skid * (soft ? .0012f : .0038f);
                    float bend = Mathf.Clamp(curve, -.018f, .023f) + pressure * (.011f + chatter) + powderDepth[i] * 0.008f;
                    if (skiRenderers[i])
                    {
                        skiBlock.SetFloat(OffsetId, i * 37.5f);
                        skiBlock.SetFloat(SnowId, snowCover[i]);
                        skiBlock.SetFloat(FlexId, bend);
                        skiRenderers[i].SetPropertyBlock(skiBlock);
                    }
                }

                float heelLift = touring
                    ? Mathf.Max(0f, -Mathf.Sin(pose.StridePhase + (i == 0 ? 0f : Mathf.PI))) * 18f * Mathf.Clamp01(pose.Speed / 2f)
                    : 0f;
                footRots[i] = finalSkiRot * Quaternion.Euler(heelLift, 0f, 0f);
                // Touring heel rotates around the toe pin. The boot sole is 110 mm below the ankle.
                Vector3 toe = skiCenter + finalSkiRot * new Vector3(0, onFoot ? 0f : .033f, .193f);
                ankleTargets[i] = toe + footRots[i] * new Vector3(0, .11f, -.203f);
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
            float hipBack = onFoot ? 0.03f : Mathf.Lerp(0.14f, 0.33f, flex) + brakeBlend * 0.03f + hockeyMag * 0.045f - airBlend * 0.04f;
            hips.position = (ankleTargets[0] + ankleTargets[1]) * 0.5f
                + up * hipLift - fwd * hipBack + right * (combinedLean * 0.24f);

            float downhill = Mathf.Clamp(-Mathf.Asin(Mathf.Clamp(fwd.y, -1f, 1f)) * Mathf.Rad2Deg, -24f, 36f);
            float pitch = onFoot ? 4f : touring ? 12f : Mathf.Lerp(10f, 24f, flex) + airBlend * 6f;
            pitch -= downhill * .36f * (1f - airBlend);
            pitch += .42f * breath + 4f * (pose.Compression - recoil);
            switchLook = Mathf.Lerp(switchLook, pose.Switch ? 1f : 0f, softExp);
            float chestCounterYaw = -lean * 5f - hockeyBlend * 14f + switchLook * 38f;
            Quaternion inverse = Quaternion.Inverse(rotation);
            ApplyWorldDelta(hips, rotation * Quaternion.Euler(pitch * 0.35f, -combinedLean * 9f, -combinedLean * 18f) * inverse);
            ApplyWorldDelta(spine, rotation * Quaternion.Euler(pitch * 0.4f, -combinedLean * 5f, combinedLean * 6f) * inverse);
            ApplyWorldDelta(chest, rotation * Quaternion.Euler(pitch * 0.25f, chestCounterYaw, combinedLean * 9f) * inverse);
            ApplyWorldDelta(head, rotation * Quaternion.Euler(-pitch * 0.86f, combinedLean * 16f + hockeyBlend * 12f + switchLook * 50f, combinedLean * 3f) * inverse);
            FirstPersonEyePos = head.position + up * .105f + rotation * (Quaternion.Euler(0, switchLook * 95f, 0) * Vector3.forward) * .07f;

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
            PoleStrike = 0f;
            float stride = onFoot || touring ? Mathf.Clamp01(pose.Speed / 2.4f) : push;
            float tuck = tuckBlend * (1f - Mathf.Abs(combinedLean) * 0.74f);
            float glide = pose.Grounded && !touring && !onFoot ? speedFactor : 0f;
            float transition = Mathf.Clamp((pose.Edge * glide - lean) * 2f, -1f, 1f);
            float terrain = Mathf.Clamp((pose.Load - 1f) * 0.024f, -0.018f, 0.018f);
            float airWave = airBlend * Mathf.Sin(pose.AirTime * 5.2f) * 0.032f * (1f - pose.Grab);
            float powderAvg = 0.5f * (powderDepth[0] + powderDepth[1]);
            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? -1f : 1f;
                float swing = side * Mathf.Sin(pose.StridePhase) * stride;
                float powBuoy = powderAvg * Mathf.Sin(idleTime * 3.6f + side * 0.9f) * 0.016f * speedFactor;
                float give = glide * terrain + .009f * breath + side * .012f * still * Mathf.Sin(idleTime * .84f)
                    - .055f * (pose.Compression - recoil) + powBuoy;
                float reach = side * combinedLean;
                float plant = Mathf.Max(Mathf.Max(0f, side * transition) * glide, Mathf.Max(0f, swing));
                // Subtle natural counter-balance pole readiness when carving or floating through deep powder
                float carveDrive = Mathf.Max(0f, -reach) * 0.042f * speedFactor;
                Vector3 wrist = upperArms[i].position + rotation * new Vector3(
                    side * (0.196f + armSpread * 0.145f - tuck * 0.045f - reach * 0.015f + airBlend * 0.05f + powderAvg * 0.025f),
                    -0.242f + 0.094f * tuck + 0.008f * reach + 0.045f * swing - .14f * plant + give + loadCompression * 0.14f + airBlend * 0.11f + side * airWave + powderAvg * 0.022f,
                    0.410f - 0.046f * reach + carveDrive + 0.13f * swing + 0.056f * tuck + 0.055f * plant + airBlend * 0.04f - (onFoot ? 0.14f : 0f) - .12f * still);
                if (pose.Grab > 0)
                    wrist = Vector3.Lerp(wrist, skis[i].position + fwd * .24f + up * .11f, pose.Grab);
                SolveBoneTwoBoneIK(upperArms[i], forearms[i], hands[i], wrist,
                    right * (side * 0.63f) - up - fwd * 0.65f, armLenA[i], armLenB[i]);

                // Match the grip offset in build_skinned_skier.py.
                float sweep = onFoot || touring ? 22f - 28f * swing
                    : 33f + 14f * speedFactor + 24f * tuck - reach * 15f - 22f * swing + give * 180f - airBlend * 12f;
                sweepAngles[i] = Mathf.Lerp(sweepAngles[i], sweep - plant * 22f, exp);
                sweep = sweepAngles[i];
                // Match the 1.14 m pole tip to the snow at the plant, keeping the basket clear.
                float gripYaw = -side * (12f + 14f * tuck);
                Quaternion grip = rotation * Quaternion.Euler(sweep, gripYaw, side * 11f);
                bool touching = false;
                if (pose.Grounded && snow != null)
                {
                    Vector3 wristToTip = new Vector3(0f, -1.085f, .065f);
                    Vector3 tip = hands[i].position + grip * wristToTip;
                    float gap = tip.y - snow.Height(tip.x, tip.z);
                    float depth = Mathf.Lerp(-.035f, .045f, plant);
                    if (gap < -depth)
                    {
                        float height = -Vector3.Dot(grip * wristToTip, up) + (gap + depth) * up.y;
                        float minSweep = Mathf.Acos(Mathf.Clamp01(height / 1.067f)) * Mathf.Rad2Deg + 3.5f;
                        grip = rotation * Quaternion.Euler(minSweep, gripYaw, side * 11f);
                    }
                    touching = plant > .45f && gap < .025f;
                    if (touching && !planted[i] && !snap)
                    {
                        PoleStrike = side;
                        LastPoleTipPos = tip;
                        LastPoleSoft = Contacts[i].Surface == Surface.Powder;
                    }
                }
                planted[i] = touching;
                hands[i].rotation = grip * handBindDelta[i];
                poles[i].SetPositionAndRotation(hands[i].position + grip * new Vector3(0f, 0.055f, 0.065f), grip);
            }
        }

        public void Dispose() { }
    }
}
