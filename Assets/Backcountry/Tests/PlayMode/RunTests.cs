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
        public IEnumerator AnalogRideJumpPauseAndRetry()
        {
            InputSystem.QueueStateEvent(pad,new GamepadState { rightTrigger = .62f, leftStick = new Vector2(-.55f,0) });
            yield return null;
            Assert.AreEqual(SkiRun.Phase.Skiing, run.State);
            Assert.That(run.Controls.Turn, Is.InRange(-.7f, -.3f));
            Assert.That(run.Controls.Tuck, Is.EqualTo(.62f).Within(.01f));
            yield return new WaitForSeconds(.3f);
            Assert.Greater(run.Motor.Speed, 0);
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
        public IEnumerator TracksStayOnSnowAndDoNotBridgeDrops()
        {
            run.EnterFreeSki(0);
            run.Settings.particleDensity = 0;
            run.Settings.goggles = true;
            InputSystem.QueueStateEvent(pad, new GamepadState { rightTrigger = 1 });
            yield return new WaitForSeconds(1.25f);
            var mesh = run.transform.Find("Tracks").GetComponent<MeshFilter>().sharedMesh;
            var marks = mesh.vertices;
            Assert.Greater(marks[2].z, .1f);
            Assert.Less(marks[0].x, marks[4].x);
            Assert.AreEqual(0, run.transform.Find("Edge spray").GetComponent<ParticleSystem>().particleCount);
            run.EnterFreeSki(1);
            yield return new WaitForSeconds(1.25f);
            var next = mesh.vertices;
            Assert.AreEqual(marks[0], next[0]);
            bool west = false;
            for (int i = 0; i < next.Length; i += 4)
            {
                Vector3 v = next[i];
                if (v == Vector3.zero) continue;
                west |= v.x < -100;
                Assert.Less(Vector3.Distance(v, next[i + 2]), 1);
                Assert.That(v.y - run.MainSnow.Height(v.x, v.z), Is.InRange(.008f, .010f));
            }
            Assert.IsTrue(west);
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
        public IEnumerator BaseVillageLodgeBlocksWithoutTunneling()
        {
            run.EnterFreeSki(13); // Juniper Base Village (120, 5060)
            run.Motor.FreeExplore = true;
            // Approach Juniper Base Main Lodge (center 120, 5218; north wall ~5209.1) directly from (120, 5205)
            run.Motor.Reset(120f, 5205f, 0f);
            InputSystem.QueueStateEvent(pad, new GamepadState { rightTrigger = 1f });
            bool contactedBuilding = false;
            for (int i = 0; i < 320; i++)
            {
                yield return new WaitForFixedUpdate();
                if (run.Motor.LastObstacleContact.Hit && run.Motor.LastObstacleContact.Kind == ObstacleKind.Building)
                    contactedBuilding = true;
            }
            Assert.IsTrue(contactedBuilding, "Skiing into Juniper Base Main Lodge must register solid Building collision");
            Assert.Less(run.Motor.Position.z, 5216f, "Skier must not tunnel through solid lodge walls");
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
