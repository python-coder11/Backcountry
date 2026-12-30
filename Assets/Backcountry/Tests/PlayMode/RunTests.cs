using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Backcountry.Tests
{
    public class RunTests
    {
        Gamepad pad;
        SkiRun run;

        [UnitySetUp]
        public IEnumerator Load()
        {
            pad = InputSystem.AddDevice<Gamepad>();
            yield return SceneManager.LoadSceneAsync("JuniperRidge");
            run = Object.FindAnyObjectByType<SkiRun>();
            Assert.AreEqual(SkiRun.Phase.Ready, run.State);
        }

        [TearDown] public void RemovePad() => InputSystem.RemoveDevice(pad);

        void Press(GamepadButton button) => InputSystem.QueueStateEvent(pad,new GamepadState().WithButton(button));

        [UnityTest]
        public IEnumerator ShouldersCanSwapDuringFreeSki()
        {
            run.EnterFreeSki(0);
            Assert.IsTrue(run.Motor.FreeExplore);
            run.Restart();
            Assert.IsTrue(run.Motor.FreeExplore);
            InputSystem.QueueStateEvent(pad, new GamepadState { rightTrigger = 1 }.WithButton(GamepadButton.LeftShoulder));
            yield return null;
            Assert.IsTrue(run.Controls.Technical && !run.Controls.Grab);
            run.Settings.swapTrickButtons = true;
            yield return null;
            Assert.IsTrue(run.Controls.Grab && !run.Controls.Technical);
            Press(GamepadButton.East);
            yield return null;
            Assert.AreEqual(TraversalMode.SkiTouring, run.Motor.Mode);
            Press(GamepadButton.LeftStick);
            yield return null;
            Assert.AreEqual(TraversalMode.OnFoot, run.Motor.Mode);
        }

        [UnityTest]
        public IEnumerator WalkingLeavesSeparateGroundedPrintsAcrossCameraCuts()
        {
            run.EnterFreeSki(0);
            Press(GamepadButton.LeftStick);
            yield return null;
            InputSystem.QueueStateEvent(pad, new GamepadState { rightTrigger = 1 });
            yield return new WaitForSeconds(.85f);
            run.ApplyPerspective(false);
            yield return new WaitForSeconds(.55f);
            Assert.AreEqual(TraversalMode.OnFoot, run.Motor.Mode);
            var tracks = run.transform.Find("Tracks").GetComponent<MeshFilter>().sharedMesh;
            var points = tracks.vertices;
            var colors = tracks.colors32;
            int prints = 0;
            for (int i = 0; i < points.Length; i += 4)
            {
                if (colors[i].r != 0 || colors[i].a == 0) continue;
                Assert.That(Vector3.Distance(points[i], points[i + 2]), Is.InRange(.38f, .55f));
                Assert.AreEqual(run.MainSnow.Height(points[i].x, points[i].z), points[i].y, .01f);
                prints++;
            }
            Assert.That(prints, Is.InRange(3, 9));
            run.Restart();
            Assert.IsTrue(System.Array.TrueForAll(tracks.vertices, v => v == Vector3.zero));
        }

        [UnityTest]
        public IEnumerator FreeSkiChargeAndTrickInputsStaySeparate()
        {
            run.EnterFreeSki(0);
            InputSystem.QueueStateEvent(pad, new GamepadState { rightTrigger = 1 }.WithButton(GamepadButton.LeftShoulder));
            yield return new WaitForSeconds(.45f);
            Assert.Zero(run.Motor.Preload);
            Assert.Zero(run.Motor.Butter);
            InputSystem.QueueStateEvent(pad, new GamepadState { rightTrigger = 1 }.WithButton(GamepadButton.South));
            yield return new WaitForSeconds(.45f);
            Assert.IsTrue(run.Motor.Grounded);
            Assert.Greater(run.Motor.Preload, .85f);
            InputSystem.QueueStateEvent(pad, new GamepadState { leftTrigger = 1 });
            yield return new WaitForSeconds(.25f);
            Assert.IsFalse(run.Motor.Grounded);
            Assert.Zero(run.Motor.Flip);
            InputSystem.QueueStateEvent(pad, new GamepadState { leftStick = Vector2.right }.WithButton(GamepadButton.RightShoulder));
            yield return new WaitForSeconds(.25f);
            Assert.AreEqual(GrabStyle.Indy, run.Motor.ActiveGrab);
            Assert.Zero(run.Motor.Spin);
        }

        [UnityTest]
        public IEnumerator AnalogRideJumpPauseAndRetry()
        {
            InputSystem.QueueStateEvent(pad,new GamepadState { rightTrigger = .62f, leftStick = new Vector2(-.55f,0) });
            yield return null;
            Assert.AreEqual(SkiRun.Phase.Skiing, run.State);
            Assert.That(run.Controls.Turn, Is.InRange(-.7f, -.3f));
            Assert.That(run.Controls.Tuck, Is.EqualTo(.62f).Within(.01f));
            yield return new WaitForSeconds(.3f);
            Assert.Greater(run.Motor.Speed, 0);
            var tracks = run.transform.Find("Tracks").GetComponent<MeshFilter>().sharedMesh;
            var marks = tracks.vertices;
            var colors = tracks.colors32;
            foreach (string side in new[] { "L", "R" })
            {
                Vector3 ski = run.transform.Find("Skier/Ski_" + side).position;
                float nearest = float.PositiveInfinity;
                for (int i = 2; i < marks.Length; i += 4)
                {
                    if (colors[i].r != 255 || marks[i] == marks[i + 1]) continue;
                    Vector3 center = (marks[i] + marks[i + 1]) * .5f;
                    nearest = Mathf.Min(nearest, Vector3.Distance(ski, center));
                }
                Assert.Less(nearest, .23f, "Each ski must leave its own track within one sample of the binding");
            }
            Press(GamepadButton.South);
            yield return null;
            InputSystem.QueueStateEvent(pad,new GamepadState { leftTrigger = .35f });
            yield return new WaitForSeconds(.08f);
            Assert.IsFalse(run.Motor.Grounded);
            Assert.That(run.Controls.Brake, Is.EqualTo(.35f).Within(.01f));
            Press(GamepadButton.Start);
            yield return null;
            Assert.AreEqual(SkiRun.Phase.Paused,run.State);
            var p = run.Motor.Position;
            yield return new WaitForSeconds(.1f);
            Assert.AreEqual(p,run.Motor.Position);
            Press(GamepadButton.North);
            yield return null;
            Assert.IsTrue(run.Motor.Grounded);
            Assert.AreEqual(0,run.Motor.Position.z);
            Assert.AreEqual(0,run.Motor.Speed);
        }

        [UnityTest]
        public IEnumerator SwitchCourseViewAndRecoverFromBoundary()
        {
            Press(GamepadButton.West);
            yield return null;
            Assert.AreEqual(0,run.StartIndex);
            Press(GamepadButton.DpadLeft);
            yield return null;
            Assert.AreEqual("Jumps",run.CourseName);
            Assert.IsTrue(run.Motor.FreeExplore);
            Press(GamepadButton.RightStick);
            yield return null;
            Assert.IsTrue(run.FirstPerson);
            yield return null;
            Assert.That(Vector3.Distance(run.chase.transform.position,run.Motor.Position),Is.InRange(1.2f,1.8f));
            run.Motor.Reset(Snowfield.HalfWidth - 7, 1160);
            InputSystem.QueueStateEvent(pad,new GamepadState { rightTrigger = 1 });
            yield return new WaitForSeconds(.1f);
            Assert.AreEqual(SkiRun.Phase.Collision,run.State);
            Assert.Zero(run.Motor.Speed);
            Press(GamepadButton.North);
            yield return null;
            Assert.AreEqual(1160,run.Motor.Position.z);
            Assert.IsTrue(run.Motor.FreeExplore);
            Assert.AreEqual(SkiRun.Phase.Ready,run.State);
            Press(GamepadButton.West);
            yield return null;
            Assert.AreEqual(-1,run.StartIndex);
        }

        [UnityTest]
        public IEnumerator GoggleCameraAndPoleGripsStayWithMovingRig()
        {
            run.ApplyPerspective(true);
            InputSystem.QueueStateEvent(pad, new GamepadState { rightTrigger = 1 });
            yield return new WaitForSeconds(3f);
            Assert.Greater(run.Motor.Speed, 4f);
            InputSystem.QueueStateEvent(pad, new GamepadState { rightTrigger = 1, leftStick = Vector2.right });
            yield return new WaitForSeconds(0.45f);
            Assert.Greater(run.Motor.Edge, 0.7f);
            var rig = run.transform.Find("Skier");
            var bones = rig.GetComponentsInChildren<Transform>();
            var head = System.Array.Find(bones, t => t.name == "Head");
            var helmet = System.Array.Find(rig.GetComponentsInChildren<SkinnedMeshRenderer>(), r => r.name.Contains("Head"));
            Assert.IsTrue(helmet && helmet.enabled);
            Assert.AreEqual(UnityEngine.Rendering.ShadowCastingMode.On, helmet.shadowCastingMode);
            Assert.Less(Vector3.Distance(head.position, run.chase.transform.position), 0.21f);
            foreach (var side in new[] { "L", "R" })
            {
                var wrist = System.Array.Find(bones, t => t.name == "Hand_" + side);
                var pole = rig.Find("Pole_" + side);
                var basket = pole.position - pole.up * 1.035f;
                Assert.Greater(basket.y, run.MainSnow.Height(basket.x, basket.z));
                Assert.That(Vector3.Distance(wrist.position, pole.position), Is.InRange(0.08f, 0.09f));
            }
        }

        [UnityTest]
        public IEnumerator FisheyeIsLimitedToTheFirstPersonCamera()
        {
            var volume = Object.FindAnyObjectByType<UnityEngine.Rendering.Volume>();
            Assert.IsTrue(volume.sharedProfile.TryGet<UnityEngine.Rendering.Universal.LensDistortion>(out var curve));
#if UNITY_EDITOR
            // URP strips distortion from the player if every source profile has zero intensity.
            var variants = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.VolumeProfile>(
                "Assets/Backcountry/Editor/FirstPersonLensVariants.asset");
            Assert.IsTrue(variants.TryGet<UnityEngine.Rendering.Universal.LensDistortion>(out var lens) && lens.IsActive());
#endif
            Assert.IsTrue(volume.sharedProfile.TryGet<UnityEngine.Rendering.Universal.ColorAdjustments>(out var grade));
            var clear = grade.colorFilter.value;
            run.Settings.goggleTint = true;
            run.Settings.colorGrade = (int)ColorGradePreset.GlacierCold;
            run.Settings.ApplyColorGrade(volume);
            float exposure = grade.postExposure.value;
            run.Settings.SelectLens(2);
            run.ApplyPerspective(true);
            Press(GamepadButton.Select);
            yield return null;
            Assert.AreEqual(3, run.Settings.LensIndex);
            run.ApplyPerspective(true);
            yield return null;
            yield return null;
            Assert.AreEqual(114f, run.chase.fieldOfView, .01f);
            Assert.Greater(curve.intensity.value, .5f);
            Assert.Greater(curve.scale.value, 1f);
            Assert.Less(grade.colorFilter.value.b, clear.b);
            run.ApplyPerspective(false);
            yield return null;
            Assert.Zero(curve.intensity.value);
            Assert.AreEqual(clear, grade.colorFilter.value);
            Assert.AreEqual(exposure, grade.postExposure.value);
            Assert.AreEqual(1f, curve.scale.value);
            Assert.Less(run.chase.fieldOfView, 75f);
        }

        [UnityTest]
        public IEnumerator LookDownKeepsBootsOnSkisAndFreeLookIndependent()
        {
            run.EnterFreeSki(0);
            run.Settings.dynamicFov = false;
            run.Settings.cameraBank = 0;
            var rig = run.transform.Find("Skier");
            var left = rig.Find("Ski_L");
            var right = rig.Find("Ski_R");
            var bones = rig.GetComponentsInChildren<Transform>();
            InputSystem.QueueStateEvent(pad, new GamepadState { rightStick = Vector2.down });
            yield return new WaitForSeconds(.85f);
            Assert.AreEqual(SkiRun.Phase.Ready, run.State);
            Assert.Less(run.chase.transform.forward.y, -.93f);
            Assert.AreEqual(run.Settings.baseFov, run.chase.fieldOfView, .01f);
            foreach (var ski in new[] { left, right })
            {
                var foot = System.Array.Find(bones, t => t.name == "Foot_" + ski.name[^1]);
                Assert.Less(Vector3.Distance(foot.position, ski.TransformPoint(0f, .143f, -.01f)), .012f);
                var tip = run.chase.WorldToViewportPoint(ski.TransformPoint(0, .09f, .98f));
                Assert.That(tip.y, Is.InRange(0f, 1f));
                Assert.Greater(tip.z, 0);
                Assert.That(ski.position.y - run.MainSnow.Height(ski.position.x, ski.position.z), Is.InRange(-.01f, .01f));
            }
            InputSystem.QueueStateEvent(pad, new GamepadState { rightStick = Vector2.right });
            yield return new WaitForSeconds(.42f);
            Assert.Greater(run.CompassHeading, 25f);
            Assert.AreEqual(0f, run.Motor.Heading, .01f);
        }

        [UnityTest]
        public IEnumerator RollingBackwardsDoesNotReverseEitherCamera()
        {
            run.TeleportFreeExplore(0, 100, 180);
            run.ApplyPerspective(true);
            InputSystem.QueueStateEvent(pad, new GamepadState { rightTrigger = 1 });
            yield return new WaitForSeconds(.08f);
            InputSystem.QueueStateEvent(pad, new GamepadState());
            yield return new WaitForSeconds(1.4f);
            Assert.IsTrue(run.Motor.Switch);
            Assert.Less(Mathf.Abs(Mathf.DeltaAngle(run.CompassHeading, run.Motor.Heading)), 5f);
            run.ApplyPerspective(false);
            yield return new WaitForSeconds(.4f);
            Assert.IsTrue(run.Motor.Switch);
            Assert.Less(Mathf.Abs(Mathf.DeltaAngle(run.CompassHeading, run.Motor.Heading)), 5f);
        }

        [UnityTest]
        public IEnumerator BoulderTopSupportsLandingAndSliding()
        {
            run.EnableEnvTestArea();
            var m = run.Motor;
            m.FreeExplore = true;
            m.Reset(-22f, 1345f);
            Assert.AreEqual(Surface.Rock, m.Surface);
            Assert.Greater(m.Position.y, run.MainSnow.Height(-22, 1345) + .25f);
            const float dt = 1f / 120;
            m.Step(new SkiInput { Jump = true }, dt);
            Assert.IsFalse(m.Grounded);
            for (int i = 0; i < 180 && !m.Grounded; i++) m.Step(default, dt);
            Assert.IsTrue(m.Grounded);
            Assert.AreEqual(Surface.Rock, m.Surface);
            Vector3 start = m.Position;
            for (int i = 0; i < 25; i++) m.Step(new SkiInput { Tuck = 1 }, dt);
            Assert.Greater(Vector3.Distance(start, m.Position), .01f);
            Assert.Greater(m.RockScrape, 0f);
            yield return null;
        }

        [UnityTest]
        public IEnumerator SeededTrunkStopsRun()
        {
            run.Motor.Reset(-103.6993f, -30.5595f);
            InputSystem.QueueStateEvent(pad,new GamepadState { rightTrigger = 1 });
            yield return new WaitForSeconds(.1f);
            Assert.AreEqual(SkiRun.Phase.Collision,run.State);
            Assert.Zero(run.Motor.Speed);
        }

        [UnityTest]
        public IEnumerator EnvTestAreaBouldersAndTrunksDeflectWithoutTunneling()
        {
            run.EnableEnvTestArea();
            run.Motor.FreeExplore = true;
            // Pole-push straight into EnvTestArea AlpineBoulderA at (-22, 1345) from (-22, 1341.5)
            run.Motor.Reset(-22f, 1341.5f, 0f);
            InputSystem.QueueStateEvent(pad, new GamepadState { rightTrigger = 1f });
            bool contactedRock = false;
            for (int i = 0; i < 240; i++)
            {
                yield return new WaitForFixedUpdate();
                if (run.Motor.LastObstacleContact.Hit && run.Motor.LastObstacleContact.Kind == ObstacleKind.Rock)
                    contactedRock = true;
            }
            Assert.IsTrue(contactedRock, "Player skiing into EnvTestArea boulder must physically collide with it");
            Assert.Less(run.Motor.Position.z, 1345.0f, "Skier must not pass through solid boulder core");
        }

        [UnityTest]
        public IEnumerator FormerLodgeFootprintAllowsFreeTravel()
        {
            run.EnterFreeSki(13); // Juniper Base (120, 5060)
            run.Motor.FreeExplore = true;
            // Approach Juniper Base Main Lodge (center 120, 5218; north wall ~5209.1) directly from (120, 5205)
            run.Motor.Reset(120f, 5205f, 0f);
            InputSystem.QueueStateEvent(pad, new GamepadState { rightTrigger = 1f });
            bool contactedBuilding = false;
            for (int i = 0; i < 600; i++)
            {
                yield return new WaitForFixedUpdate();
                if (run.Motor.LastObstacleContact.Hit && run.Motor.LastObstacleContact.Kind == ObstacleKind.Building)
                    contactedBuilding = true;
            }
            Assert.IsFalse(contactedBuilding, "Removed buildings must not leave invisible collisions");
            Assert.Greater(run.Motor.Position.z, 5218f, "The old lodge footprint should be open snow");
        }

        [UnityTest]
        public IEnumerator PresetsSurviveReloadAndComparisonLeavesRunAlone()
        {
            string folder = System.IO.Path.Combine(Application.temporaryCachePath, System.Guid.NewGuid().ToString());
            var original = run.tuning.tuckDrag;
            using (var lab = new PhysicsLab(run.tuning,folder))
            {
                lab.Save(0);
                lab.Live.tuckDrag *= 2;
                lab.Save(1);
                lab.Load(-1);
                Assert.AreEqual(original,lab.Live.tuckDrag);
                Assert.AreEqual(original,run.tuning.tuckDrag);
            }

            using (var lab = new PhysicsLab(run.tuning,folder))
            {
                lab.Load(1);
                Assert.AreEqual(original * 2,lab.Live.tuckDrag);
                lab.Compare(Trial.Braking,run.LabSnow);
                Assert.Greater(lab.Results[0].atSix,lab.Results[1].atSix);
                Assert.Greater(lab.Results[0].brakingDistance,lab.Results[1].brakingDistance);
                Assert.AreEqual(original * 2,lab.Live.tuckDrag);
                lab.StartRecording("Manual");
                lab.Sample(run.Motor,default);
                lab.StopRecording();
                var files = System.IO.Directory.GetFiles(folder,"*.csv");
                Assert.AreEqual(3,files.Length);
                foreach (var file in files)
                {
                    var rows = System.IO.File.ReadAllLines(file);
                    Assert.AreEqual(file.Contains("Manual") ? 2 : SkiTrial.Ticks + 1,rows.Length);
                    Assert.AreEqual(rows[0].Split(',').Length,rows[1].Split(',').Length);
                    Assert.IsTrue(System.IO.File.Exists(System.IO.Path.ChangeExtension(file,"json")));
                }
            }
            System.IO.Directory.Delete(folder,true);
            yield return null;
        }
    }
}
