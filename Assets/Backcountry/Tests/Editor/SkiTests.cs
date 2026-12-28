using NUnit.Framework;
using UnityEngine;

namespace Backcountry.Tests
{
    public class SkiTests
    {
        sealed class Slope : ISnow
        {
            public Surface surface;
            public Surface SurfaceAt(float x, float z) => surface;
            public float Height(float x, float z) => -.36f * z;
        }

        const float Dt = 1f / 120;
        SkiMotor skier;

        readonly SkiTuning tuning = UnityEditor.AssetDatabase.LoadAssetAtPath<SkiTuning>(
            "Assets/Backcountry/Settings/SkiTuning.asset");
        Slope slope;

        [SetUp] public void Setup()
        {
            slope = new Slope();
            skier = new SkiMotor(slope, tuning);
        }

        void Ride(int frames, SkiInput input = default)
        {
            for (int i = 0; i < frames; i++) skier.Step(input, Dt);
        }

        [Test]
        public void EdgeReleaseAndSurfaceLimit()
        {
            Ride(600);
            Ride(60,new SkiInput { Turn = 1 });
            Assert.Greater(skier.LeftPressure,.8f);
            Ride(24,new SkiInput { Turn = -1 });
            Assert.That(skier.LeftPressure,Is.EqualTo(.5f).Within(.01f));
            Assert.Greater(skier.Velocity.x,1);
            var hill = new Snowfield(true);
            var ice = SkiTrial.Measure(Trial.IceArc,hill,tuning);
            var packed = SkiTrial.Measure(Trial.TuckedArc,hill,tuning);
            Assert.Greater(ice.peakSlip,packed.peakSlip + .5f);
        }

        [Test]
        public void UngrippedSkisCannotSteerMomentum()
        {
            var local = Object.Instantiate(tuning);
            try
            {
                local.groomed.edgeGrip = 0;
                skier = new SkiMotor(slope,local);
                Ride(600);
                Ride(60,new SkiInput { Turn = 1 });
                Assert.Greater(skier.Heading,5);
                Assert.That(skier.Velocity.x,Is.EqualTo(0).Within(.001f));
                Assert.Zero(skier.SideForce);
                Ride(1,new SkiInput { Jump = true });
                Assert.Zero(skier.Load);
            }
            finally { Object.DestroyImmediate(local); }
        }

        [Test] public void GravityBuildsSpeedAndDragLimitsIt()
        {
            Ride(240);
            Assert.That(skier.Speed, Is.InRange(5f, 7f));
            Ride(6000);
            Assert.That(skier.Speed, Is.InRange(19f, 21f));
        }

        [Test] public void BrakingStopsAndHoldsOnSlope()
        {
            Ride(1200);
            Ride(360, new SkiInput { Brake = 1 });
            Assert.That(skier.Speed, Is.Zero);
            Vector3 stop = skier.Position;
            Ride(120, new SkiInput { Brake = 1 });
            Assert.That(skier.Position, Is.EqualTo(stop));
        }

        [TestCase(-1)]
        [TestCase(1)]
        public void CarvingRedirectsMomentum(int direction)
        {
            Ride(600);
            Ride(80, new SkiInput { Turn = direction });
            Assert.Greater(skier.Velocity.x * direction, 6);
            Assert.Greater(skier.Velocity.z, 6);
            Ride(360);
            Assert.Less(Mathf.Abs(skier.Heading), 5);
        }

        [Test] public void TuckReducesDrag()
        {
            Ride(2400, new SkiInput { Tuck = 1 });
            Assert.Greater(skier.Speed, 23);
        }

        [Test] public void AirborneInputCannotChangeTrajectoryAndLandingRestoresGrip()
        {
            Ride(500);
            Ride(1, new SkiInput { Jump = true });
            float launch = skier.Velocity.y;
            Assert.IsFalse(skier.Grounded);
            Ride(48, new SkiInput { Jump = true, Turn = 1, Brake = 1 });
            Assert.AreEqual(launch - .4f * 9.81f, skier.Velocity.y, .001f);
            Assert.AreEqual(0, skier.Velocity.x);
            Ride(90);
            Assert.IsTrue(skier.Grounded);
            Assert.AreEqual(-.36f * skier.Position.z, skier.Position.y, .001f);
        }

        [Test] public void MountainSupportsFullRunAndReset()
        {
            var field = new Snowfield();
            skier = new SkiMotor(field, tuning);
            for (int i = 0; i < 12000 && skier.Position.z < Snowfield.Finish; i++)
            {
                skier.Step(new SkiInput { Jump = i == 500 }, Dt);
                var p = skier.Position;
                Assert.GreaterOrEqual(p.y, field.Height(p.x, p.z));
                Assert.Less(Mathf.Abs(p.x), 12);
            }
            Assert.GreaterOrEqual(skier.Position.z, Snowfield.Finish);
            skier.Reset(0, 0);
            Assert.AreEqual(0, skier.Speed);
            Assert.IsTrue(skier.Grounded);
            Assert.AreEqual(field.Height(0, 0), skier.Position.y);
        }

        [Test]
        public void SteeringAtRestDoesNotPivotAndEdgeChangesTakeTime()
        {
            Ride(120, new SkiInput { Brake = 1, Turn = 1 });
            Assert.That(skier.Heading, Is.Zero);
            Assert.That(skier.Speed, Is.Zero);
            Ride(6, new SkiInput { Turn = -1 });
            Assert.That(skier.Edge, Is.InRange(.7f, .8f));
            Ride(42, new SkiInput { Turn = -1 });
            Assert.That(skier.Edge, Is.EqualTo(-1).Within(.001f));
        }

        [Test]
        public void AnalogInputsInterpolate()
        {
            (float speed, float turn, float brake) Measure(float amount)
            {
                skier.Reset(0, 0);
                Ride(1200, new SkiInput { Tuck = amount });
                float speed = skier.Speed;
                Ride(60, new SkiInput { Turn = amount });
                float heading = skier.Heading;
                Ride(120, new SkiInput { Brake = amount });
                return (speed, heading, skier.Speed);
            }
            var low = Measure(0);
            var mid = Measure(.5f);
            var high = Measure(1);
            Assert.That(mid.speed, Is.InRange(low.speed + .1f, high.speed - .1f));
            Assert.That(mid.turn, Is.InRange(low.turn + 5, high.turn - 5));
            Assert.That(mid.brake, Is.InRange(high.brake + 1, low.brake - 1));
        }

        [Test]
        public void SurfaceChangesStoppingDistanceAndSlip()
        {
            (float stop, float slip) Measure(Surface type)
            {
                slope.surface = type;
                skier.Reset(0, 0);
                for (int i = 0; i < 1200 && skier.Speed < 12; i++) Ride(1);
                Assert.That(skier.Speed, Is.EqualTo(12).Within(.04f));
                Vector3 start = skier.Position;
                Ride(480, new SkiInput { Brake = 1 });
                Assert.That(skier.Speed, Is.Zero);
                float stop = Vector3.Distance(start, skier.Position);
                skier.Reset(0, 0);
                Ride(600);
                Ride(60, new SkiInput { Turn = 1 });
                float slip = Vector3.Angle(skier.Velocity, skier.Rotation * Vector3.forward);
                TestContext.WriteLine($"{type} from 12 m/s: {stop:F2} m, turn slip {slip:F2} deg");
                return (stop, slip);
            }
            var packed = Measure(Surface.Groomed);
            var powder = Measure(Surface.Powder);
            var ice = Measure(Surface.Ice);
            Assert.That(packed.stop, Is.InRange(6f, 10f));
            Assert.Less(powder.stop, packed.stop);
            Assert.Greater(ice.stop, packed.stop * 1.5f);
            Assert.Greater(ice.slip, packed.slip + 4);
        }

        [Test]
        public void FasterTurnsHaveLargerRadius()
        {
            float Radius(int ticks)
            {
                skier.Reset(0, 0);
                Ride(ticks);
                Ride(36, new SkiInput { Turn = 1 });
                var start = skier.Position;
                var v = skier.Velocity;
                Ride(48, new SkiInput { Turn = 1 });
                float angle = Vector3.Angle(v, skier.Velocity) * Mathf.Deg2Rad;
                float radius = Vector3.Distance(start, skier.Position) / (2 * Mathf.Sin(angle / 2));
                TestContext.WriteLine($"{v.magnitude:F2} m/s: {radius:F2} m radius");
                return radius;
            }
            float slow = Radius(300), fast = Radius(1800);
            Assert.That(slow, Is.InRange(4, 12));
            Assert.That(fast, Is.InRange(slow * 2, 40));
        }

        [Test]
        public void LandingAbsorbsImpactThenRecovers()
        {
            Ride(540);
            Ride(1, new SkiInput { Jump = true });
            var launch = skier.Velocity;
            Ride(45, new SkiInput { Turn = 1 });
            Assert.Greater(skier.Heading, 5);
            Assert.AreEqual(launch.z, skier.Velocity.z);
            for (int i = 0; i < 120 && !skier.Grounded; i++) Ride(1);
            Assert.IsTrue(skier.Grounded);
            Assert.Greater(skier.Compression, .5f);
            Assert.Less(skier.Speed, launch.magnitude + 4);
            Ride(60);
            Assert.That(skier.Compression, Is.Zero);
        }

        [Test]
        public void PracticeStartsAndConvexTakeoffs()
        {
            var field = new Snowfield(true);
            skier = new SkiMotor(field, tuning);
            foreach (var start in Practice.Starts)
            {
                skier.Reset(Snowfield.Trail(start.z), start.z);
                int air = 0, longest = 0, landings = 0;
                int end = start.name == "Jumps" ? Snowfield.Finish : start.z + 112;
                for (int i = 0; i < 2400 && skier.Position.z < end; i++)
                {
                    Ride(1, new SkiInput { Tuck = 1 });
                    var p = skier.Position;
                    Assert.GreaterOrEqual(p.y, field.Height(p.x, p.z));
                    if (!skier.Grounded) air++;
                    else if (air > 0)
                    {
                        TestContext.WriteLine($"{start.name} at {p.z:F1} m: {air} ticks");
                        Assert.Greater(air, 8, "Chattering contact on " + start.name);
                        longest = Mathf.Max(air, longest);
                        landings++;
                        air = 0;
                    }
                }
                TestContext.WriteLine($"{start.name}: {landings} landings, longest {longest} ticks");
                Assert.Greater(skier.Position.z, start.z + 100, start.name);
                if (start.z < 680) Assert.Zero(landings);
                if (start.name == "Jumps")
                {
                    Assert.Greater(longest, 40);
                    Assert.AreEqual(2, landings, "Both lips should land before the finish");
                    Assert.IsTrue(skier.Grounded);
                }
            }
        }

        [Test]
        public void LabScenariosAreReproducible()
        {
            var snow = new Snowfield(true);
            foreach (Trial trial in System.Enum.GetValues(typeof(Trial)))
            {
                var result = SkiTrial.Measure(trial,snow,tuning);
                Assert.AreEqual(result, SkiTrial.Measure(trial,snow,tuning));
                TestContext.WriteLine($"{trial} v6={result.atSix:F2} end={result.final:F2} brake={result.brakingDistance:F2} lateral={result.lateral:F2} slip={result.peakSlip:F2} air={result.airTime:F2} hits={result.landings} impact={result.impact:F2}");
                Assert.That(result.atSix,Is.InRange(5,30));
                if (trial == Trial.Jump || trial == Trial.Lips)
                {
                    Assert.Greater(result.airTime,.5f);
                    Assert.Greater(result.impact,2);
                }
                if (trial == Trial.LinkedTurns) Assert.That(result.lateral,Is.InRange(4f,14f));
                if (trial == Trial.Traverse) Assert.Greater(result.lateral,15);
                if (trial == Trial.Rollers || trial == Trial.Moguls) Assert.Zero(result.airTime);
                if (trial == Trial.Braking || trial == Trial.Ice || trial == Trial.Powder)
                {
                    Assert.Zero(result.final);
                    Assert.Greater(result.brakingDistance,3);
                }
            }
        }

        [Test]
        public void OpenWorldTraversalSupportsUphillTouringBootpackingAndFlats()
        {
            // 1. Pole-assisted movement across completely flat terrain
            var flat = new Snowfield(new float[40, 40], -40, -40);
            skier = new SkiMotor(flat, tuning) { FreeExplore = true };
            skier.Reset(0, 0, 0);
            Ride(240, new SkiInput { Tuck = 1 });
            Assert.Greater(skier.Position.z, 5f, "Pole pushing should move skier across flat terrain");

            // 2. Full 360-degree low-speed pivot beyond +-90 degrees
            skier.Reset(0, 0, 0);
            Ride(240, new SkiInput { Turn = 1 });
            Assert.Greater(Mathf.Abs(skier.Heading), 100f, "FreeExplore should allow 360-degree pivoting");

            // 3. Uphill SkiTouring climbs against a 20-degree slope without sliding backward
            skier = new SkiMotor(slope, tuning) { FreeExplore = true };
            skier.Reset(0, 20, 180f); // Face straight uphill (-Z)
            Assert.IsTrue(skier.SetMode(TraversalMode.SkiTouring));
            float startY = skier.Position.y;
            Ride(360, new SkiInput { Tuck = 1 });
            Assert.Greater(skier.Position.y, startY + 1.5f, "SkiTouring should climb uphill");
            Assert.Less(skier.Position.z, 15f, "SkiTouring should advance along -Z uphill");

            // 4. OnFoot bootpacking climbs uphill and allows stepping back into skis
            skier.Reset(0, 20, 180f);
            Assert.IsTrue(skier.SetMode(TraversalMode.OnFoot));
            float footStartY = skier.Position.y;
            Ride(360, new SkiInput { Tuck = 1 });
            Assert.Greater(skier.Position.y, footStartY + 2.5f, "OnFoot bootpacking should climb steeper slopes");
            Assert.IsTrue(skier.SetMode(TraversalMode.AlpineSkiing));
            Assert.AreEqual(TraversalMode.AlpineSkiing, skier.Mode);
        }

        [Test]
        public void AlpineMassifExposesDistinctSkiZonesAndDemImport()
        {
            var massif = new Snowfield(false);
            Assert.AreEqual(MountainZone.GroomedMain, massif.ZoneDataAt(Snowfield.Trail(300f), 300f).zone);
            Assert.AreEqual(MountainZone.PowderBowl, massif.ZoneDataAt(-130f, 380f).zone);
            Assert.AreEqual(MountainZone.ForestTrail, massif.ZoneDataAt(TerrainBlueprint.ForestTrailX(520f), 520f).zone);
            Assert.AreEqual(MountainZone.MogulField, massif.ZoneDataAt(-76f, 920f).zone);

            // Verify 16-bit DEM heightfield importer works cleanly
            var dem = new ushort[16, 16];
            dem[8, 8] = 65535;
            var heights = TerrainBlueprint.FromDemHeightmap(dem, 1000f, 2000f);
            Assert.AreEqual(1000f, heights[0, 0], 0.01f);
            Assert.AreEqual(2000f, heights[8, 8], 0.01f);
        }
    }
}
