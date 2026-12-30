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
        public void CameraPreferencesUpgradeAndRoundTripIndependently()
        {
            var s = new GameSettings();
            JsonUtility.FromJsonOverwrite("{\"baseFov\":71,\"cameraMovement\":0}", s);
            Assert.IsTrue(s.stabilizeTricks);
            Assert.IsFalse(s.goggleTint);
            s.cameraBank = 2;
            s.goggleTint = true;
            s.controllerVibration = s.dynamicFov = s.stabilizeTricks = false;
            s = JsonUtility.FromJson<GameSettings>(JsonUtility.ToJson(s));
            s.ClampAll();
            Assert.AreEqual(1f, s.cameraBank);
            Assert.AreEqual(0f, s.cameraMovement);
            Assert.AreEqual(71f, s.baseFov);
            Assert.IsTrue(s.goggleTint);
            Assert.IsFalse(s.controllerVibration || s.dynamicFov || s.stabilizeTricks);
        }

        [Test]
        public void LensPresetsAndCustomCurvaturePersistWithoutChangingComfort()
        {
            var s = new GameSettings { dynamicFov = false, cameraBank = 0 };
            Assert.AreEqual(1, s.LensIndex);
            float previous = 0f;
            for (int i = 0; i < GameSettings.Lenses.Length; i++)
            {
                s.SelectLens(i);
                s = JsonUtility.FromJson<GameSettings>(JsonUtility.ToJson(s));
                s.ClampAll();
                Assert.AreEqual(i, s.LensIndex);
                Assert.Greater(s.baseFov, previous);
                previous = s.baseFov;
            }
            s.lensCurvature = .33f;
            Assert.AreEqual(-1, s.LensIndex);
            Assert.IsFalse(s.dynamicFov);
            Assert.AreEqual(0, s.cameraBank);
            s.baseFov = 160;
            s.lensCurvature = -1;
            s.ClampAll();
            Assert.AreEqual(120f, s.baseFov);
            Assert.Zero(s.lensCurvature);
        }

        [Test]
        public void DisplayChoicesPreserveNativeAndRoundTrip4K()
        {
            var settings = GameSettings.Load(automated: true);
            settings.resolutionIndex = 4;
            Assert.AreEqual("Native", settings.ResolutionLabel());
            settings.resolutionIndex = System.Array.IndexOf(GameSettings.Resolutions, new Vector2Int(3840, 2160));
            settings.ApplyPreset(GraphicsPreset.High);
            var saved = JsonUtility.FromJson<GameSettings>(JsonUtility.ToJson(settings));
            saved.ClampAll();
            StringAssert.Contains("4K", saved.ResolutionLabel());
            Assert.AreEqual(1f, saved.renderScale);
        }

        [Test]
        public void ProductionTreesKeepSnowGeometryAtBothNearLevels()
        {
            var visuals = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualsConfig>(
                "Assets/Backcountry/Settings/BackcountryVisuals.asset");
            Assert.IsTrue(visuals.HasForestAssets);
            foreach (var tree in new[] { visuals.spruceTall, visuals.spruceBroad, visuals.pineWindblown, visuals.firSapling })
            foreach (var mesh in new[] { tree.lod0, tree.lod1 })
            {
                Assert.AreEqual(3, mesh.subMeshCount, mesh.name);
                Assert.Greater(mesh.GetIndexCount(2), 0u, mesh.name);
                Assert.IsTrue(mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Tangent), mesh.name);
            }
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

        [Test] public void FreeSkiTuckGainsSpeedAndRockSlidesWithHighFriction()
        {
            var tuck = new SkiInput { Tuck = 1f };
            Ride(2400, tuck);
            float baseline = skier.Speed;
            skier.Reset(0f, 0f);
            skier.FreeExplore = true;
            Ride(2400, tuck);
            Assert.Greater(skier.Speed, baseline * 1.15f, "True low aero tuck should outpace upright/baseline downhill purely via lower drag");
            Assert.Greater(skier.AeroTuck, 0.85f, "Holding tuck at high downhill speed should engage full AeroTuck");
            TestContext.WriteLine($"20 s tuck: reference {baseline:F2}, free ski {skier.Speed:F2} m/s");

            // Skiing onto exposed rock must SLIDE & SCRAPE smoothly under gravity instead of freezing into a brick wall!
            var before = skier.Position;
            float enterSpeed = skier.Speed;
            slope.surface = Surface.Rock;
            Ride(120, tuck); // 1 second sliding on 20 deg rock slab
            Assert.Greater(skier.Position.z, before.z + 5f, "Skier must slide smoothly across steep rock instead of freezing dead");
            Assert.Less(skier.Speed, enterSpeed - 2f, "High granite friction must scrub speed noticeably faster than snow");
            Assert.Greater(skier.RockScrape, 0.1f, "Sliding on rock should expose active RockScrape feedback");

            // Stopping and switching to OnFoot boots on rock still walks smoothly
            Ride(360, new SkiInput { Brake = 1f });
            Assert.IsTrue(skier.SetMode(TraversalMode.OnFoot));
            Vector3 bootStart = skier.Position;
            Ride(120, tuck);
            Assert.Greater(Vector3.Distance(skier.Position, bootStart), 3f, "OnFoot boots must walk freely across rock");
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
        public void LoadedSpinKeepsMomentumAndLandsSwitch()
        {
            skier.FreeExplore = true;
            Ride(240, new SkiInput { Tuck = 1 });
            Ride(45, new SkiInput { PreloadHold = true });
            Ride(1, new SkiInput { Jump = true, Technical = true });
            Vector3 launch = skier.Velocity;
            Assert.Greater(Vector3.Dot(launch, skier.Rotation * Vector3.up), tuning.jumpSpeed);
            Ride(56, new SkiInput { Turn = 1, Technical = true, Grab = true });
            Assert.AreEqual(launch.x, skier.Velocity.x, .001f, "Mid-air steering must not shift sideways trajectory");
            Assert.That(skier.Velocity.z, Is.InRange(launch.z * 0.85f, launch.z + 0.001f),
                "Airborne trajectory must respect real aerodynamic drag without gaining free forward speed");
            Assert.Greater(skier.Grab, .9f);
            for (int i = 0; i < 100 && !skier.Grounded; i++) Ride(1);
            Assert.IsTrue(skier.Grounded && skier.Switch && !skier.Crash);
            Assert.Zero(skier.LandingDrop);
            Ride(1);
            float first = skier.LandingDrop;
            Assert.That(first, Is.InRange(.005f, .045f));
            Ride(13);
            float peak = skier.LandingDrop;
            Assert.That(peak, Is.InRange(.12f, .24f));
            Ride(18);
            Assert.That(skier.LandingDrop, Is.InRange(first, peak));
            Ride(65);
            Assert.Less(skier.LandingDrop, .01f);
            Assert.AreEqual(180, skier.Spin, 3);
        }

        [Test]
        public void HeldTuckDoesNotStartAFlipAndFullRotationRecovers()
        {
            skier.FreeExplore = true;
            Ride(1, new SkiInput { Jump = true, Tuck = 1, AirPitch = 1 });
            Ride(12, new SkiInput { Technical = true, Tuck = 1, AirPitch = 1 });
            Assert.Zero(skier.Flip);
            skier.Reset(0, 0);
            Ride(45, new SkiInput { PreloadHold = true });
            Ride(1, new SkiInput { Jump = true, Technical = true });
            Ride(91, new SkiInput { Technical = true, AirPitch = 1 });
            Ride(21);
            Assert.AreEqual(360, skier.Flip, 2);
            Ride(40);
            Assert.IsTrue(skier.Grounded && !skier.Crash);
        }

        [Test]
        public void InvertedLandingFallsAndAllowsRestart()
        {
            skier.FreeExplore = true;
            Ride(1, new SkiInput { Jump = true });
            Ride(46, new SkiInput { AirPitch = 1, Technical = true });
            Ride(80);
            Assert.IsTrue(skier.Grounded && skier.Crash);
            Assert.Zero(skier.Flip);
            Ride(120, new SkiInput { Tuck = 1 });
            Assert.Greater(skier.Speed, 2);
        }

        [Test]
        public void AcrossHillStepAndUnassistedTraverse()
        {
            skier.FreeExplore = true;
            skier.Reset(0, 0, 60);
            Ride(80);
            Assert.AreEqual(60, skier.Heading, .01f);
            skier.Reset(0, 0, 90);
            Ride(120, new SkiInput { Brake = 1, Turn = 1 });
            Assert.Less(skier.Position.z, -.4f);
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

        [Test]
        public void SweptObstacleCollisionsDeflectGlancingAndStopDirectWithoutTunneling()
        {
            var obs = new SpatialObstacleIndex();
            // Place a realistic 0.27m tree trunk straight ahead at (0, z=40)
            float trunkY = slope.Height(0f, 40f);
            obs.AddCapsule(new Vector3(0f, trunkY - 0.5f, 40f), new Vector3(0f, trunkY + 12f, 40f),
                0.27f, 0.14f, ObstacleKind.TreeTrunk);

            // 1. High-speed direct head-on hit at ~19 m/s: NEVER tunnels through trunk, loses major speed cleanly!
            skier = new SkiMotor(slope, tuning) { FreeExplore = true, Obstacles = obs };
            skier.Reset(0f, 0f, 0f);
            bool hitDirect = false;
            float preImpactSpeed = 0f;
            float postImpactSpeed = 0f;
            for (int i = 0; i < 600; i++)
            {
                float beforeSpeed = skier.Speed;
                skier.Step(new SkiInput { Tuck = 1f }, Dt);
                if (skier.LastObstacleContact.Hit)
                {
                    hitDirect = true;
                    preImpactSpeed = beforeSpeed;
                    postImpactSpeed = skier.Speed;
                    break;
                }
            }
            Assert.IsTrue(hitDirect, "High-speed skier must collide with solid trunk ahead");
            Assert.Greater(preImpactSpeed, 10f, "Skier should reach high speed before impact");
            Assert.Less(postImpactSpeed, 2.5f, "Direct head-on trunk impact should cause strong speed loss");
            Assert.Less(skier.Position.z, 40.0f, "Swept collision must prevent tunneling past trunk center");
            Assert.IsTrue(skier.Grounded, "Direct trunk impact must not launch skier into the air");

            // 2. Glancing graze off trunk side (offset X = 0.48m vs combined radius 0.61m): deflects & retains momentum!
            skier.Reset(0.48f, 12f, 0f);
            bool hitGlancing = false;
            float preGlance = 0f, postGlance = 0f;
            for (int i = 0; i < 500; i++)
            {
                float beforeSpeed = skier.Speed;
                skier.Step(new SkiInput { Tuck = 0.6f }, Dt);
                if (skier.LastObstacleContact.Hit)
                {
                    hitGlancing = true;
                    preGlance = beforeSpeed;
                    postGlance = skier.Speed;
                    break;
                }
            }
            Assert.IsTrue(hitGlancing, "Skier grazing trunk shoulder should trigger glancing contact");
            Assert.Greater(postGlance, preGlance * 0.45f, "Glancing graze should deflect rather than dead-stop");
            Assert.Greater(skier.Velocity.x, 0.3f, "Glancing graze on +X side should deflect skier outward to +X");

            // 3. Passing 1.25m beside trunk (under outer tree foliage): ZERO invisible walls!
            skier.Reset(1.25f, 12f, 0f);
            for (int i = 0; i < 600; i++)
            {
                skier.Step(new SkiInput { Tuck = 0.8f }, Dt);
                Assert.IsFalse(skier.LastObstacleContact.Hit, "Outer branches 1.25m from trunk must NOT create invisible walls");
            }
            Assert.Greater(skier.Position.z, 45f, "Skier should pass cleanly beside trunk under foliage");
        }

        [Test]
        public void RockAndLogCollisionsWorkAcrossTraversalModesAndAllowJumpingLogs()
        {
            var obs = new SpatialObstacleIndex();
            // Solid boulder at (0, z=10)
            float by = slope.Height(0f, 10f);
            obs.AddSphere(new Vector3(0f, by + 0.5f, 10f), 1.1f, ObstacleKind.Rock);
            // Low fallen log across trail at (0, z=28), top ~0.48m above snow
            float ly = slope.Height(0f, 28f);
            obs.AddCapsule(new Vector3(-2.4f, ly + 0.22f, 28f), new Vector3(2.4f, ly + 0.22f, 28f),
                0.24f, 0.24f, ObstacleKind.FallenLog);

            // 1. OnFoot bootpacking into boulder cannot pass through it & slides smoothly without sticking
            skier = new SkiMotor(slope, tuning) { FreeExplore = true, Obstacles = obs };
            skier.Reset(0.3f, 7.0f, 0f);
            Assert.IsTrue(skier.SetMode(TraversalMode.OnFoot));
            for (int i = 0; i < 240; i++)
                skier.Step(new SkiInput { Tuck = 1f }, Dt);
            // Verify skier never penetrated inside the 1.1m rock core
            float distFromBoulder = Vector2.Distance(new Vector2(skier.Position.x, skier.Position.z), new Vector2(0f, 10f));
            Assert.GreaterOrEqual(distFromBoulder, 1.1f + 0.30f, "OnFoot must stay outside solid boulder volume");

            // 2. SkiTouring uphill into boulder also blocks cleanly
            skier.Reset(-0.2f, 13.0f, 180f);
            Assert.IsTrue(skier.SetMode(TraversalMode.SkiTouring));
            for (int i = 0; i < 240; i++)
                skier.Step(new SkiInput { Tuck = 1f }, Dt);
            float distTour = Vector2.Distance(new Vector2(skier.Position.x, skier.Position.z), new Vector2(0f, 10f));
            Assert.GreaterOrEqual(distTour, 1.1f + 0.30f, "SkiTouring must stay outside solid boulder volume");

            // 3. Jumping cleanly clears a low fallen log!
            skier.Reset(0f, 14f, 0f);
            bool hitLog = false;
            for (int i = 0; i < 360 && skier.Position.z < 33f; i++)
            {
                bool jump = skier.Position.z > 24.5f && skier.Position.z < 25.5f && skier.Grounded;
                skier.Step(new SkiInput { Tuck = 0.8f, Jump = jump }, Dt);
                if (skier.LastObstacleContact.Hit && skier.LastObstacleContact.Kind == ObstacleKind.FallenLog)
                    hitLog = true;
            }
            Assert.IsFalse(hitLog, "Jumping over a low fallen log should clear cleanly without snagging");
            Assert.Greater(skier.Position.z, 31f, "Skier should land beyond the jumped fallen log");
        }

        [Test]
        public void AdaptiveGraphicsDistinguishesGpuVsCpuBottlenecksAndRecoversSmoothly()
        {
            var settings = new GameSettings();
            settings.ApplyPreset(GraphicsPreset.Adaptive);
            settings.targetFrameRate = 60;

            var ctrl = new AdaptivePerformanceController();
            ctrl.SyncBaseline(settings, 1920, 1080);
            float initialScale = ctrl.EffectiveRenderScale;
            float initialLod = ctrl.EffectiveLodBias;
            int initialTier = ctrl.EffectiveShaderTier;

            // 1. Sustained GPU bottleneck (simulating responsive GPU relief as levers engage):
            //    should step ShaderTier/Atmos -> LOD1Shadows -> SSAO -> ShadowDist -> RenderScale, NOT vegetation LOD!
            float simP90 = 26.0f;
            bool adapted = false;
            for (int i = 0; i < 650; i++)
            {
                var gpuLoad = new PerformanceSnapshot {
                    averageFps = 1000f / (simP90 - 1.5f), frameTimeMs = simP90 - 1.5f,
                    p90FrameMs = simP90, p95FrameMs = simP90 + 1.0f,
                    activeCpuMs = 5.5f, cpuFrameMs = 5.5f, gpuFrameMs = simP90 - 1.2f,
                    cpuTimingValid = true, gpuTimingValid = true,
                    steadySamples = 90, targetBudgetMs = 16.67f, vSyncActive = false,
                    gpuBound = true, cpuBound = false
                };
                if (ctrl.Step(gpuLoad, settings, 0.02f))
                {
                    adapted = true;
                    simP90 = Mathf.Max(18.5f, simP90 - 1.4f); // each step improves GPU pacing
                }
            }
            Assert.IsTrue(adapted, "Sustained GPU overload must trigger adaptive step-down");
            Assert.Less(ctrl.EffectiveShaderTier, initialTier, "GPU ladder should drop shader tier before aggressive downscaling");
            Assert.Less(ctrl.EffectiveRenderScale, initialScale, "Continued GPU bottleneck should also engage renderScale");
            Assert.AreEqual(initialLod, ctrl.EffectiveLodBias, 0.001f, "GPU ladder must not degrade vegetation LOD bias");

            // 2. Sustained CPU bottleneck: must NEVER reduce renderScale; should reduce LOD1 shadows / LOD bias / particles!
            ctrl.SyncBaseline(settings, 1920, 1080);
            float initialParticles = ctrl.EffectiveParticles;
            float cpuP90 = 25.0f;
            for (int i = 0; i < 550; i++)
            {
                var cpuLoad = new PerformanceSnapshot {
                    averageFps = 44f, frameTimeMs = 22.7f, p90FrameMs = cpuP90, p95FrameMs = cpuP90 + 1.0f,
                    activeCpuMs = 20.5f, cpuFrameMs = 20.5f, gpuFrameMs = 8.2f,
                    cpuTimingValid = true, gpuTimingValid = true,
                    steadySamples = 90, targetBudgetMs = 16.67f, vSyncActive = false,
                    gpuBound = false, cpuBound = true
                };
                if (ctrl.Step(cpuLoad, settings, 0.02f))
                    cpuP90 = Mathf.Max(18.5f, cpuP90 - 1.2f);
            }
            Assert.AreEqual(initialScale, ctrl.EffectiveRenderScale, 0.001f, "CPU bottleneck must NOT reduce renderScale");
            Assert.IsFalse(ctrl.EffectiveLod1Shadows, "CPU bottleneck should disable LOD1 tree shadows first");
            Assert.Less(ctrl.EffectiveLodBias, initialLod, "Sustained CPU bottleneck should reduce vegetation LOD bias");

            // 3. Sustained VSync-locked headroom (avg 16.67 ms, activeCpu 4.2 ms, presentWait 7.5 ms!)
            //    must cleanly unwind the reversible step stack all the way back to baseline!
            var vsyncHeadroom = new PerformanceSnapshot {
                averageFps = 60f, frameTimeMs = 16.67f, p90FrameMs = 16.8f, p95FrameMs = 17.0f,
                activeCpuMs = 4.2f, cpuFrameMs = 4.2f, presentWaitMs = 7.5f, gpuFrameMs = 9.0f,
                cpuTimingValid = true, gpuTimingValid = true,
                steadySamples = 120, targetBudgetMs = 16.67f, vSyncActive = true,
                spikesOver33Ms = 0, gpuBound = false, cpuBound = false
            };
            for (int i = 0; i < 2000; i++)
                ctrl.Step(vsyncHeadroom, settings, 0.02f);
            Assert.AreEqual(0, ctrl.AdaptationLevel, "Reversible step stack must unwind completely under VSync headroom");
            Assert.IsTrue(ctrl.EffectiveLod1Shadows, "Sustained VSync headroom should restore LOD1 shadows");
            Assert.AreEqual(initialLod, ctrl.EffectiveLodBias, 0.001f, "Sustained VSync headroom should restore LOD bias");
            Assert.AreEqual(initialParticles, ctrl.EffectiveParticles, 0.001f, "Sustained VSync headroom must restore particles without leakage");
        }

        [Test]
        public void AdaptiveGraphicsGuardsAgainstSpikesUnknownTimingExternalLimitsAndManualMinima()
        {
            var settings = new GameSettings();
            settings.ApplyPreset(GraphicsPreset.Adaptive);
            settings.shadowDistance = 120f; // lower than default adaptive floor (135m)
            settings.renderScale = 0.65f;   // lower than default adaptive floor (0.70)

            var ctrl = new AdaptivePerformanceController();
            ctrl.SyncBaseline(settings, 1920, 1080);

            // 1. Isolated single-frame 55 ms spike with clean p90/p95 must NEVER trigger downgrade
            var isolatedSpike = new PerformanceSnapshot {
                averageFps = 59.4f, frameTimeMs = 16.8f, p90FrameMs = 16.9f, p95FrameMs = 17.1f, maxFrameMs = 55f,
                activeCpuMs = 5.0f, cpuFrameMs = 5.0f, gpuFrameMs = 10.2f,
                cpuTimingValid = true, gpuTimingValid = true,
                steadySamples = 120, targetBudgetMs = 16.67f, vSyncActive = true,
                spikesOver33Ms = 1, gpuBound = false, cpuBound = false
            };
            for (int i = 0; i < 300; i++)
                Assert.IsFalse(ctrl.Step(isolatedSpike, settings, 0.02f), "Isolated 55 ms spike must not trigger adaptation");
            Assert.AreEqual(0, ctrl.AdaptationLevel);

            // 2. Unknown CPU/GPU timing must hold steady rather than guessing
            var unknownTiming = new PerformanceSnapshot {
                averageFps = 45f, frameTimeMs = 22.2f, p90FrameMs = 23.0f, p95FrameMs = 24.0f,
                cpuTimingValid = false, gpuTimingValid = false,
                steadySamples = 90, targetBudgetMs = 16.67f, vSyncActive = false
            };
            for (int i = 0; i < 200; i++)
                Assert.IsFalse(ctrl.Step(unknownTiming, settings, 0.02f), "Unknown timing must hold quality steady");
            Assert.AreEqual(0, ctrl.AdaptationLevel);

            // 3. Streaming-only bottleneck throttles stream budget without touching visual settings
            var streamSpike = new PerformanceSnapshot {
                averageFps = 54f, frameTimeMs = 18.5f, p90FrameMs = 19.5f, p95FrameMs = 21.0f,
                activeCpuMs = 9.0f, cpuFrameMs = 9.0f, gpuFrameMs = 8.0f, totalStreamingMs = 3.2f,
                cpuTimingValid = true, gpuTimingValid = true,
                steadySamples = 90, targetBudgetMs = 16.67f, vSyncActive = true,
                streamBound = true, gpuBound = false, cpuBound = false
            };
            for (int i = 0; i < 120; i++) ctrl.Step(streamSpike, settings, 0.02f);
            Assert.Less(ctrl.EffectiveStreamBudgetScale, 1.0f, "Streaming bottleneck should throttle stream budget");
            Assert.AreEqual(0.65f, ctrl.EffectiveRenderScale, 0.001f, "Streaming throttle must preserve user renderScale");
            Assert.AreEqual(120f, ctrl.EffectiveShadowDistance, 0.01f, "Adaptive must strictly respect manual lower shadowDistance");

            // 4. Observed-effect guard: if 3 consecutive downgrades fail to improve p90, stop degrading!
            ctrl.SyncBaseline(settings, 1920, 1080);
            var stubbornLoad = new PerformanceSnapshot {
                averageFps = 38f, frameTimeMs = 26.3f, p90FrameMs = 27.0f, p95FrameMs = 28.0f,
                activeCpuMs = 5.0f, cpuFrameMs = 5.0f, gpuFrameMs = 25.0f,
                cpuTimingValid = true, gpuTimingValid = true,
                steadySamples = 90, targetBudgetMs = 16.67f, vSyncActive = false,
                gpuBound = true
            };
            for (int i = 0; i < 1200; i++) ctrl.Step(stubbornLoad, settings, 0.02f);
            Assert.AreEqual("Held (external limit)", ctrl.StatusLabel, "Ineffective downgrades must trip observed-effect guard");
            Assert.LessOrEqual(ctrl.AdaptationLevel, 4, "Observed-effect guard must prevent degrading all levers to the floor");
        }

        [Test]
        public void DisplayPacingResolvesExactVSyncDivisorsAcrossRefreshRates()
        {
            // 120 Hz ProMotion / external display: 60 FPS MUST resolve to VSync divisor 2!
            var p120to60 = GameSettings.ResolveDisplayPacing(60, 120.0);
            Assert.AreEqual(2, p120to60.VSyncCount);
            Assert.AreEqual(60.0, p120to60.AttainableFps, 0.1);

            var p120to30 = GameSettings.ResolveDisplayPacing(30, 120.0);
            Assert.AreEqual(4, p120to30.VSyncCount);
            Assert.AreEqual(30.0, p120to30.AttainableFps, 0.1);

            var p120to120 = GameSettings.ResolveDisplayPacing(120, 120.0);
            Assert.AreEqual(1, p120to120.VSyncCount);
            Assert.AreEqual(120.0, p120to120.AttainableFps, 0.1);

            // 60 Hz panel requesting 120 FPS honestly reports 60 Hz panel cap
            var p60to120 = GameSettings.ResolveDisplayPacing(120, 60.0);
            Assert.AreEqual(1, p60to120.VSyncCount);
            Assert.AreEqual(60.0, p60to120.AttainableFps, 0.1);
            StringAssert.Contains("panel cap", p60to120.CadenceLabel);

            // 144 Hz panel requesting 60 FPS uses timed pacing (vSync 0, target 60)
            var p144to60 = GameSettings.ResolveDisplayPacing(60, 144.0);
            Assert.AreEqual(0, p144to60.VSyncCount);
            Assert.AreEqual(60, p144to60.ApplicationTargetFps);

            // Uncapped disables VSync and removes software cap
            var uncapped = GameSettings.ResolveDisplayPacing(0, 120.0);
            Assert.AreEqual(0, uncapped.VSyncCount);
            Assert.AreEqual(-1, uncapped.ApplicationTargetFps);
        }

        [Test]
        public void GraphicsPresetsDifferentiateMeaningfulRenderingTiers()
        {
            var perf = new GameSettings(); perf.ApplyPreset(GraphicsPreset.Performance);
            var bal  = new GameSettings(); bal.ApplyPreset(GraphicsPreset.Balanced);
            var high = new GameSettings(); high.ApplyPreset(GraphicsPreset.High);
            var ultra = new GameSettings(); ultra.ApplyPreset(GraphicsPreset.Ultra);
            var adapt = new GameSettings(); adapt.ApplyPreset(GraphicsPreset.Adaptive);
            var custom = new GameSettings(); custom.ApplyPreset(GraphicsPreset.Custom);

            Assert.IsFalse(perf.ssaoEnabled, "Performance preset must disable SSAO");
            Assert.IsFalse(perf.lod1TreeShadows, "Performance preset must disable LOD1 tree shadows");
            Assert.AreEqual(0, perf.shaderTier, "Performance preset must use shaderTier 0");
            Assert.AreEqual(1, bal.shaderTier, "Balanced preset must use shaderTier 1");
            Assert.AreEqual(2, high.shaderTier, "High preset must use shaderTier 2");
            Assert.Less(perf.shadowCascades, bal.shadowCascades);
            Assert.Less(bal.shadowCascades, high.shadowCascades);
            Assert.Less(perf.shadowResolution, high.shadowResolution);
            Assert.Less(high.shadowResolution, ultra.shadowResolution);
            Assert.Less(perf.renderScale, bal.renderScale);
            Assert.Less(bal.renderScale, high.renderScale);
            Assert.IsTrue(adapt.adaptiveGraphics, "Adaptive preset must enable adaptiveGraphics");
            Assert.AreEqual((int)GraphicsPreset.Custom, custom.preset, "Custom preset must persist as Custom");
        }

        [Test]
        public void SkiMotorPhysicsIsDeterministicAcrossRenderFrameRates()
        {
            var field = new Snowfield(false);
            SkiMotor RunAtRate(int ticksPerFrame)
            {
                var m = new SkiMotor(field, tuning) { FreeExplore = true };
                m.Reset(0f, 80f, 0f);
                int totalTicks = 600; // 5 seconds at 120 Hz
                int done = 0;
                while (done < totalTicks)
                {
                    int batch = Mathf.Min(ticksPerFrame, totalTicks - done);
                    for (int k = 0; k < batch; k++)
                    {
                        float t = (done + k) * Dt;
                        var input = new SkiInput {
                            Tuck = t < 3.5f ? 0.85f : 0f,
                            Turn = Mathf.Sin(t * 2.1f) * 0.6f,
                            Brake = t >= 3.5f ? 0.45f : 0f
                        };
                        m.Step(input, Dt);
                    }
                    done += batch;
                }
                return m;
            }

            var at120 = RunAtRate(1);
            var at60  = RunAtRate(2);
            var at30  = RunAtRate(4);
            Assert.AreEqual(at120.Position, at60.Position, "60 FPS fixed-step chunks must match 120 FPS exactly");
            Assert.AreEqual(at120.Position, at30.Position, "30 FPS fixed-step chunks must match 120 FPS exactly");
            Assert.AreEqual(at120.Speed, at30.Speed, 1e-5f);
            Assert.AreEqual(at120.Heading, at30.Heading, 1e-5f);
        }

        [Test]
        public void ThreadSafeSnowfieldHeightMatchesAcrossParallelQueriesAndGridFastPath()
        {
            var field = new Snowfield(false);
            // Sample representative world coordinates: summit, classic spine, mogul field, terrain park, bowls, base
            Vector2[] probes = {
                new(0f, -740f), new(12f, 240f), new(-84f, 612f), new(432f, 2510f),
                new(-1550f, -920f), new(120f, 5140f), new(-2100f, 1850f), new(1680f, 820f)
            };
            float[] mainHeights = new float[probes.Length];
            for (int i = 0; i < probes.Length; i++)
                mainHeights[i] = field.Height(probes[i].x, probes[i].y);

            // Evaluate exact same coordinates on background Task thread (proves zero UnityEngine main-thread calls!)
            float[] workerHeights = System.Threading.Tasks.Task.Run(() =>
            {
                var arr = new float[probes.Length];
                for (int i = 0; i < probes.Length; i++)
                    arr[i] = field.Height(probes[i].x, probes[i].y);
                return arr;
            }).GetAwaiter().GetResult();

            for (int i = 0; i < probes.Length; i++)
            {
                Assert.AreEqual(mainHeights[i], workerHeights[i], 0.0001f,
                    $"Worker-thread height must match main-thread height bit-for-bit at {probes[i]}");
                // Also check exact-vertex fast-path continuity against 1 mm neighbor offset
                float tinyOffset = field.Height(probes[i].x + 0.001f, probes[i].y + 0.001f);
                Assert.That(Mathf.Abs(mainHeights[i] - tinyOffset), Is.LessThan(0.01f),
                    $"Grid fast-path at {probes[i]} must be continuous with interior interpolation");
            }
        }

        [TestCase(0f)]
        [TestCase(1f)]
        [TestCase(-1f)]
        public void HockeyStopSlashesTransverseWithoutContinuousSpinning(float steer)
        {
            skier.FreeExplore = true;
            skier.Reset(0f, 0f, 0f);
            Ride(420, new SkiInput { Tuck = 1f });
            Assert.Greater(skier.Speed, 11f);

            float entry = skier.Speed;
            Vector3 start = skier.Position;
            float peakHockey = 0f;
            float maxTransverse = 0f;
            for (int i = 0; i < 300; i++)
            {
                Ride(1, new SkiInput { Brake = 1f, Turn = steer });
                if (i == 59)
                {
                    Assert.Greater(skier.Speed, entry * .55f, "Retain momentum through the first half second");
                    Assert.Greater(Mathf.Abs(skier.Slip), 4f, "Skis must slide sideways before biting");
                }
                peakHockey = Mathf.Max(peakHockey, Mathf.Abs(skier.HockeyStop));
                if (skier.Speed > 2.0f)
                {
                    float delta = Mathf.Abs(Mathf.DeltaAngle(skier.Travel, skier.Heading));
                    maxTransverse = Mathf.Max(maxTransverse, delta);
                }
            }
            TestContext.WriteLine($"From {entry:F1} m/s, stopped over {Vector3.Distance(start, skier.Position):F1} m");
            Assert.Greater(Vector3.Distance(start, skier.Position), entry * .62f);
            Assert.Greater(peakHockey, 0.45f, "Braking at speed should commit to a transverse hockey stop");
            Assert.That(maxTransverse, Is.InRange(45f, 92f), "Hockey stop must slash sideways without spinning continuously past 90 deg");
            Assert.Less(skier.Speed, 0.5f, "Hockey stop should bring the skier to a clean halt");
        }

        [Test]
        public void NormalCarvingAndCasualJumpsPreventContinuousSpinning()
        {
            // 1. Holding full Turn at speed on snow without Shift carves smoothly without helicopter spinning
            skier.FreeExplore = true;
            skier.Reset(0f, 0f, 0f);
            Ride(240, new SkiInput { Tuck = 1f });
            float maxDrift = 0f;
            for (int i = 0; i < 180; i++)
            {
                Ride(1, new SkiInput { Turn = 1f });
                if (skier.Speed > 3f)
                    maxDrift = Mathf.Max(maxDrift, Mathf.Abs(Mathf.DeltaAngle(skier.Travel, skier.Heading)));
            }
            Assert.Less(maxDrift, 65f, "Normal steering on snow must not spin detached from travel");

            // A full steer over a lip is a small correction unless the trick button is down.
            skier.Reset(0f, 0f, 0f);
            Ride(240, new SkiInput { Tuck = 1f });
            Ride(50, new SkiInput { PreloadHold = true, Tuck = 1f });
            Ride(1, new SkiInput { Jump = true });
            float peakNoShiftSpin = 0f;
            for (int i = 0; i < 140 && !skier.Grounded; i++)
            {
                Ride(1, new SkiInput { Turn = 1f });
                peakNoShiftSpin = Mathf.Max(peakNoShiftSpin, Mathf.Abs(skier.Spin));
            }
            Assert.That(peakNoShiftSpin, Is.InRange(5f, 24f));
            Assert.IsFalse(skier.Crash || skier.Switch);
        }

        [Test]
        public void TuckBrakeAndGrabCannotStartRotationsOrScoreOrdinaryAir()
        {
            skier.FreeExplore = true;
            Ride(240, new SkiInput { Tuck = 1f });
            Ride(55, new SkiInput { Technical = true, Tuck = 1f });
            Assert.Zero(skier.Preload);
            Assert.Zero(skier.Butter);
            Ride(48, new SkiInput { PreloadHold = true });
            Ride(1, new SkiInput { Jump = true });
            var tracker = new TrickTracker();
            for (int i = 0; i < 170 && !skier.Grounded; i++)
            {
                Ride(1, new SkiInput { Brake = 1, AirPitch = -1, Turn = 1 });
                tracker.Step(skier, Dt);
                Assert.Zero(skier.Flip);
                Assert.Zero(skier.Roll);
                Assert.IsFalse(tracker.IsActive);
            }
            Assert.IsTrue(skier.Grounded && !skier.Crash);
            Assert.Zero(tracker.SessionScore);
            skier.Reset(0, 0);
            Ride(1, new SkiInput { Jump = true });
            Ride(28, new SkiInput { Grab = true, GrabType = GrabStyle.Mute, Turn = -1 });
            Ride(8, new SkiInput { Grab = true, GrabType = GrabStyle.Indy, Turn = 1 });
            Assert.AreEqual(GrabStyle.Mute, skier.ActiveGrab);
            Assert.Zero(skier.Spin);
        }

        [Test]
        public void ChargedPopPreservesCarveAndHeldControlsAcrossLip()
        {
            skier.FreeExplore = true;
            Ride(240, new SkiInput { Tuck = 1 });
            var input = new SkiInput { Turn = -.7f, Brake = .3f, AirPitch = -.3f, PreloadHold = true };
            Ride(45, input);
            input.Jump = true;
            Ride(1, input);
            Assert.IsFalse(skier.Grounded);
            input.Jump = false;
            input.Technical = true;
            Ride(36, input);
            Assert.Zero(skier.Flip);
            Assert.Zero(skier.Spin);
            Ride(2);
            Ride(20, new SkiInput { Technical = true, Turn = -1, AirPitch = -1 });
            Assert.Less(skier.Spin, -15f);
            Assert.Less(skier.Flip, -15f);
        }

        [Test]
        public void DropPointsMatchMapAndBothBackValleysDrainAwayFromSummits()
        {
            var field = new Snowfield();
            var plan = field.World.Plan;
            Assert.AreEqual(60, plan.trails.Length);
            Assert.AreEqual(TerrainBlueprint.Spawns.Length, plan.spawns.Length);
            for (int i = 0; i < plan.spawns.Length; i++)
            {
                var sp = TerrainBlueprint.Spawns[i];
                Assert.AreEqual(plan.spawns[i].x, sp.x, 0.01f, sp.name);
                Assert.AreEqual(plan.spawns[i].z, sp.z, 0.01f, sp.name);
                Assert.AreNotEqual(Surface.Rock, field.SurfaceAt(sp.x, sp.z), sp.name);
            }
            foreach (int id in new[] { 49, 50, 51, 56, 57, 58 })
            {
                var trail = field.World.GetTrail((byte)id);
                float previous = field.Height(trail.start[0], trail.start[1]);
                for (int i = 0; i < trail.poles.Length; i += 3)
                {
                    float x = trail.poles[i], z = trail.poles[i + 1];
                    float y = field.Height(x, z);
                    Assert.Less(y, previous, trail.name);
                    Assert.AreNotEqual(Surface.Rock, field.SurfaceAt(x, z), trail.name);
                    previous = y;
                }
            }
        }

        [Test]
        public void ExpandedOpenWorldHasEightKmScaleMultiPeaksTrailsAndLongContinuousDescent()
        {
            var field = new Snowfield(false);
            Assert.IsTrue(field.IsOpenWorld, "Open-world Snowfield should back onto WorldData");
            Assert.GreaterOrEqual(field.MaxX - field.MinX, 8000, "World X span should be >= 8 km");
            Assert.GreaterOrEqual(field.MaxZ - field.MinZ, 8000, "World Z span should be >= 8 km");

            var plan = field.World.Plan;
            Assert.GreaterOrEqual(plan.peaks.Length, 5, "Master plan must define >= 5 distinct summits/peaks");
            Assert.GreaterOrEqual(plan.bowls.Length, 8, "Master plan must define >= 8 alpine bowls");
            Assert.GreaterOrEqual(plan.trails.Length, 40, "Master plan must define >= 40 named ski runs");
            Assert.GreaterOrEqual(plan.backcountryRegions.Length, 10, "Master plan must define >= 10 backcountry regions");
            Assert.GreaterOrEqual(plan.villages.Length, 5, "Master plan must define base clearings and trail junctions");
            Assert.GreaterOrEqual(plan.lifts.Length, 5, "Master plan must define future chairlift corridors");

            // Verify real vertical relief between highest summit (Glacier Horn) and Juniper Base!
            float glacierElev = WorldData.ElevDatum + field.Height(-1550f, -920f);
            float baseElev = WorldData.ElevDatum + field.Height(120f, 5180f);
            float relief = glacierElev - baseElev;
            TestContext.WriteLine($"Glacier Horn {glacierElev:F1} m -> Juniper Base {baseElev:F1} m (Relief: {relief:F1} m)");
            Assert.That(relief, Is.InRange(1200f, 2000f), "Playable summit-to-base relief must be 1,200..2,000 m");

            // Measure an actual continuous flagship descent using SkiMotor at 120 Hz from Mount Juniper Summit
            // down Upper Juniper Express -> Juniper Boulevard -> Juniper Junction -> Cascade Highway -> Juniper Base!
            Vector2[] flagshipRoute = {
                new(0f, -740f), new(54f, -620f), new(158f, -478f), new(136f, -365f), new(32f, -234f), new(-42f, -108f),
                new(0f, 0f), new(0f, 1280f),
                new(-85f, 1700f), new(65f, 2120f), new(180f, 2560f), new(75f, 3060f),
                new(210f, 3580f), new(110f, 4140f), new(165f, 4660f), new(120f, 5140f)
            };
            int wp = 1;
            var motor = new SkiMotor(field, tuning) { FreeExplore = true };
            motor.Reset(0f, -740f, 20f);
            float startY = motor.Position.y;
            float totalDist = 0f;
            float elapsed = 0f;
            Vector3 prev = motor.Position;
            for (int tick = 0; tick < 72000 && motor.Position.z < 5080f; tick++)
            {
                while (wp < flagshipRoute.Length - 1 && motor.Position.z > flagshipRoute[wp].y) wp++;
                float lookZ = Mathf.Min(flagshipRoute[wp].y, motor.Position.z + 55f);
                float lookT = Mathf.Clamp01((lookZ - flagshipRoute[wp - 1].y) / Mathf.Max(1f, flagshipRoute[wp].y - flagshipRoute[wp - 1].y));
                float targetX = motor.Position.z >= 0f && motor.Position.z < 1280f
                    ? TerrainBlueprint.MainTrailX(motor.Position.z + 40f)
                    : Mathf.Lerp(flagshipRoute[wp - 1].x, flagshipRoute[wp].x, lookT);
                float routeDeg = Mathf.Atan2(targetX - motor.Position.x, 55f) * Mathf.Rad2Deg;
                float desiredHeading = Mathf.Clamp(routeDeg, -62f, 62f);
                float turnCmd = Mathf.Clamp(Mathf.DeltaAngle(motor.Heading, desiredHeading) / 20f, -0.85f, 0.85f);
                // Relaxed cruising pace (~16–23 m/s) with mild braking on steep pitches
                float brakeCmd = motor.Speed > 23f ? 0.35f : 0f;
                float tuckCmd = motor.Speed < 16f ? 0.70f : 0f;
                motor.Step(new SkiInput { Turn = turnCmd, Brake = brakeCmd, Tuck = tuckCmd }, Dt);
                totalDist += Vector3.Distance(prev, motor.Position);
                prev = motor.Position;
                elapsed += Dt;
            }
            float drop = startY - motor.Position.y;
            TestContext.WriteLine($"Flagship Mount Juniper Descent: dist={totalDist:F0} m, drop={drop:F0} m, time={elapsed:F1} s, endPos={motor.Position}");
            Assert.Greater(totalDist, 5400f, "Flagship summit-to-base descent must exceed 5.4 km continuous skiing");
            Assert.Greater(drop, 1250f, "Flagship descent must exceed 1,250 m continuous vertical drop");
            Assert.Greater(elapsed, 180f, "Flagship descent at cruising speed should provide 3+ minutes of continuous skiing");
        }

        [Test]
        public void TerrainParkKickersLaunchAirborneCleanly()
        {
            var field = new Snowfield(false);
            var motor = new SkiMotor(field, tuning) { FreeExplore = true };
            // Drop cleanly into Cascade Terrain Park Progression Kicker Lane A (lx ~ -22 m -> x ~ 431 m, z = 2505)
            motor.Reset(431f, 2505f, 0f);
            int maxAirTicks = 0, curAir = 0;
            for (int i = 0; i < 1800 && motor.Position.z < 2680f; i++)
            {
                motor.Step(new SkiInput { Tuck = 0.85f }, Dt);
                if (!motor.Grounded) { curAir++; maxAirTicks = Mathf.Max(maxAirTicks, curAir); }
                else curAir = 0;
            }
            TestContext.WriteLine($"Cascade Park Kicker #1 max air ticks: {maxAirTicks} ({maxAirTicks * Dt:F2} s)");
            Assert.Greater(maxAirTicks, 20, "Sculpted Cascade Terrain Park kicker lip should naturally launch skier cleanly into flight");
        }

        [Test]
        public void MountainTerrainSteepnessVarietyAndNaturalMicroSwellsMeetAlpineTargets()
        {
            var field = new Snowfield(false);
            var world = field.World;
            var plan = world.Plan;

            // 1. Verify trail difficulty distribution has ~10% gentle Green runs (not 40% flat!)
            int greenCount = 0, totalTrails = plan.trails.Length;
            int steepTrails = 0;
            foreach (var tr in plan.trails)
            {
                if (tr.difficulty == 0) greenCount++;
                if (tr.maxSlopeDeg >= 25f) steepTrails++;
            }
            Assert.LessOrEqual(greenCount, 8, "Gentle green trails should be ~10% of the network, not dominating the mountain");
            Assert.GreaterOrEqual(steepTrails, 36, "Most trails must feature genuinely exciting >25 deg alpine pitches");

            // 2. Verify natural 2 m snow swells are active in alpine bowls while classic Juniper Boulevard stays exact!
            float classicDelta = world.EvaluateMicroFeatures(0f, 300f);
            Assert.AreEqual(0f, classicDelta, 0.0001f, "Classic Juniper Boulevard corridor must stay untouched by off-piste swells");

            float maxBowlSwell = 0f;
            for (int iz = -240; iz <= -40; iz += 16)
            for (int ix = -1520; ix <= -1320; ix += 16)
                maxBowlSwell = Mathf.Max(maxBowlSwell, Mathf.Abs(world.EvaluateMicroFeatures(ix, iz)));
            Assert.Greater(maxBowlSwell, 0.25f, "Glacier Cirque Bowl must have natural 2 m wind-drifted snow swells");

            // 3. Verify lower-mountain Cascade Highway drops substantially more than old flat 670 m apron
            float juncY = field.Height(15f, 1350f);
            float baseY = field.Height(120f, 5140f);
            float lowerDrop = juncY - baseY;
            TestContext.WriteLine($"Lower Juniper Valley drop (z=1350..5140): {lowerDrop:F1} m; Greens={greenCount}/{totalTrails}; SteepTrails={steepTrails}/{totalTrails}; MaxBowlSwell={maxBowlSwell:F2} m");
            Assert.Greater(lowerDrop, 820f, "Lower mountain below Juniper Junction must drop >820 m (ending flat apron)");
        }

        [Test]
        public void UpperMountainBedrockHasRideableRelief()
        {
            var snow = new Snowfield(false);
            var world = snow.World;
            int samples = 0;
            for (int z = -1200; z < -100; z += 32)
            for (int x = -3000; x < 3000; x += 32)
            {
                world.SampleMasks(x, z, out float groomed, out _, out float rock, out byte flags);
                if (rock < .68f || groomed > .05f || flags >= 192 || WorldData.EvaluateMogulMask(x, z) > 0) continue;
                Assert.Greater(snow.Height(x, z) - world.SampleBaseHeight(x, z), .60f);
                Assert.AreEqual(world.SampleVertexHeight(x, z), snow.Height(x, z), .001f);
                samples++;
            }
            Assert.Greater(samples, 10);
        }

        [Test]
        public void UnitsDefaultToUSAndPersistWithoutRescalingSettings()
        {
            var s = new GameSettings();
            JsonUtility.FromJsonOverwrite("{\"shadowDistance\":150}", s);
            Assert.IsFalse(s.metricUnits);
            Assert.AreEqual("MPH", s.SpeedUnit);
            Assert.AreEqual(60, s.Speed(26.8224f));
            Assert.AreEqual(5280, s.Length(1609.344f));
            Assert.AreEqual(1f, s.Distance(1609.344f), .0001f);
            s.metricUnits = true;
            var saved = JsonUtility.FromJson<GameSettings>(JsonUtility.ToJson(s));
            Assert.AreEqual(150f, saved.shadowDistance);
            saved.ApplyPreset(GraphicsPreset.Balanced);
            saved.ClampAll();
            Assert.AreEqual("KM/H", saved.SpeedUnit);
            Assert.AreEqual(36, saved.Speed(10));
            Assert.AreEqual(1000, saved.Length(1000));
            Assert.AreEqual(1f, saved.Distance(1000));
        }

        [Test]
        public void GustsBuildAtRestAndCanopySheltersSnow()
        {
            var clear = AlpineAtmosphere.ClearColdMorning;
            var calm = AlpineAtmosphere.WindAt(clear, 0, 0);
            var gust = AlpineAtmosphere.WindAt(clear, 2, 0);
            Assert.Greater(gust.magnitude, calm.magnitude * 5);
            Assert.Less(AlpineAtmosphere.WindAt(clear, 2, 1).magnitude, gust.magnitude * .6f);
            Assert.Greater(AlpineAtmosphere.WindAt(AlpineAtmosphere.Conditions[3].light, 2, 0).magnitude, gust.magnitude);
        }

        [Test]
        public void LooseSnowTurnsDownhillAndSettlesOnRunout()
        {
            var heights = new float[64,64];
            for (int x = 0; x < 64; x++)
            for (int z = 0; z < 64; z++) heights[x,z] = Mathf.Max(0, 32 - 2*x);
            var snow = new Snowfield(heights, 0, 0);
            var slide = new LooseSnow { position = new Vector3(20,12,20), velocity = Vector3.forward * 2, remaining = 10 };
            for (int i = 0; i < 30; i++) slide.Step(snow, .05f);
            Assert.Greater(slide.velocity.x, 2);
            Assert.AreEqual(snow.Height(slide.position.x, slide.position.z), slide.position.y);
            for (int i = 0; i < 150 && slide.remaining > 0; i++) slide.Step(snow, .05f);
            Assert.Greater(slide.position.x, 32);
            Assert.AreEqual(0, slide.remaining);
            Assert.Less(slide.velocity.magnitude, .21f);
        }

        [Test]
        public void WeatherWrapsAndSurvivesQualityAndSaveChanges()
        {
            var settings = new GameSettings();
            Assert.AreEqual("Clear", settings.WeatherName);
            settings.CycleWeather(-1);
            Assert.AreEqual("Alpenglow", settings.WeatherName);
            settings.CycleWeather(1);
            Assert.AreEqual("Clear", settings.WeatherName);
            settings.weather = 3;
            settings.ApplyPreset(GraphicsPreset.Balanced);
            var saved = JsonUtility.FromJson<GameSettings>(JsonUtility.ToJson(settings));
            saved.ClampAll();
            Assert.AreEqual("Snowfall", saved.WeatherName);
            saved.weather = -10;
            saved.ClampAll();
            Assert.AreEqual("Clear", saved.WeatherName);
        }

        [Test]
        public void AlpineRenderingPresetsAndSmoothTrailInterpolation()
        {
            // 1. Verify Q5 AA & motion-blur preset hierarchy preserves coherent visual identity across tiers
            var perf = new GameSettings(); perf.ApplyPreset(GraphicsPreset.Performance);
            var bal  = new GameSettings(); bal.ApplyPreset(GraphicsPreset.Balanced);
            var adap = new GameSettings(); adap.ApplyPreset(GraphicsPreset.Adaptive);
            var high = new GameSettings(); high.ApplyPreset(GraphicsPreset.High);
            var ult  = new GameSettings(); ult.ApplyPreset(GraphicsPreset.Ultra);

            Assert.AreEqual((int)AntiAliasingChoice.FXAA, perf.antiAliasing);
            Assert.AreEqual((int)MotionBlurChoice.Off, perf.motionBlur);
            Assert.AreEqual((int)AntiAliasingChoice.SMAA, bal.antiAliasing);
            Assert.AreEqual((int)AntiAliasingChoice.SMAA, adap.antiAliasing);
            Assert.AreEqual((int)AntiAliasingChoice.MSAA4x, high.antiAliasing);
            Assert.AreEqual((int)AntiAliasingChoice.MSAA4x, ult.antiAliasing);
            Assert.Greater(adap.MotionBlurIntensity, 0.04f);
            Assert.Less(adap.MotionBlurIntensity, 0.12f, "Default Low motion blur must stay subtle and crisp");

            // Verify ClampAll preserves SMAA (4) and clamps invalid values
            bal.antiAliasing = 99;
            bal.colorGrade = 99;
            bal.ClampAll();
            Assert.AreEqual((int)AntiAliasingChoice.SMAA, bal.antiAliasing);
            Assert.AreEqual((int)ColorGradePreset.KodakFilm, bal.colorGrade);

            // Verify all 5 cinematic Color Grade presets have distinct labels and survive Quality Preset switches
            var gradeTest = new GameSettings();
            Assert.AreEqual((int)ColorGradePreset.AlpineCinema, gradeTest.colorGrade);
            gradeTest.colorGrade = (int)ColorGradePreset.GoldenMorning;
            gradeTest.ApplyPreset(GraphicsPreset.Performance);
            Assert.AreEqual((int)ColorGradePreset.GoldenMorning, gradeTest.colorGrade,
                "Switching graphics quality tier must preserve the player's chosen Color Grade preset");
            Assert.AreEqual("Golden Morning", gradeTest.ColorGradeName);
            Assert.AreEqual("Alpine Cinema", GameSettings.ColorGradeLabel(ColorGradePreset.AlpineCinema));
            Assert.AreEqual("Crisp Natural", GameSettings.ColorGradeLabel(ColorGradePreset.CrispNatural));
            Assert.AreEqual("Glacier Cold", GameSettings.ColorGradeLabel(ColorGradePreset.GlacierCold));
            Assert.AreEqual("Kodak Film", GameSettings.ColorGradeLabel(ColorGradePreset.KodakFilm));

            // 2. Verify WorldData.SampleTrailData smoothly interpolates trailCross inside a single run
            //    and smoothly drops trailCoherence at a multi-trail Y-junction (preventing V-chevron corduroy seams!)
            var field = new Snowfield(false);
            var world = field.World;
            // Sample across Cascade Highway clean interior (z = 2580, x = 186..190 m — single run id=7)
            world.SampleTrailData(186f, 2580f, out float cA, out _, out byte idA, out _, out float cohA);
            world.SampleTrailData(188f, 2580f, out float cB, out _, out byte idB, out _, out _);
            world.SampleTrailData(190f, 2580f, out float cC, out _, out byte idC, out _, out _);
            Assert.Greater(idA, 0, "Cascade Highway interior sample must resolve to a valid trail");
            Assert.AreEqual(idA, idB);
            Assert.AreEqual(idA, idC);
            Assert.Greater(cohA, 0.5f, "Interior of single trail must have high corduroy coherence");
            Assert.Greater(Mathf.Abs(cB - cA), 0.2f, "Sub-8 m trailCross must vary smoothly rather than flat nearest-neighbor steps");
            Assert.Greater(Mathf.Abs(cC - cB), 0.2f, "Sub-8 m trailCross must stay monotonic across 2 m vertex steps");
            Assert.Less(Mathf.Abs((cC - cB) - (cB - cA)), 1.5f, "Smoothed trailCross must avoid sudden 8 m stair-step jumps");

            // Sample directly on the Trail 23 / Trail 7 Y-junction (x = 60, z = 2120): coherence must drop to blend corduroy cleanly
            world.SampleTrailData(60f, 2120f, out _, out _, out _, out _, out float cohJunction);
            Assert.Less(cohJunction, 0.5f, "Multi-trail Y-junction must attenuate corduroy coherence to avoid chevron seams");

            // 3. Verify ClearColdMorning reference atmosphere preset is physically valid for future weather scaling
            var morning = AlpineAtmosphere.ClearColdMorning;
            Assert.Greater(morning.sunRadiance.x, morning.sunRadiance.z, "Clear alpine morning sun must be slightly warm");
            Assert.Greater(morning.skyZenith.z, morning.skyZenith.x, "Clear alpine sky zenith must be cool blue");
            Assert.Greater(morning.mistScaleHeight, 100f);
            Assert.Greater(morning.cloudCoverage, 0.1f);

            // 4. Verify all 7 sculpted granite rock & mountain cliff archetypes and 2K granite PBR maps are wired cleanly
            var visuals = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualsConfig>(
                "Assets/Backcountry/Settings/BackcountryVisuals.asset");
            Assert.IsTrue(visuals.HasRockAssets);
            foreach (var rock in new[] {
                visuals.boulderA, visuals.boulderB, visuals.boulderC,
                visuals.crag, visuals.outcrop, visuals.cliffButtress, visuals.ridgeSpire })
            {
                Assert.IsNotNull(rock.lod0, "Rock archetype missing LOD0 mesh");
                Assert.IsNotNull(rock.lod1, "Rock archetype missing LOD1 mesh");
                Assert.Greater(rock.lod0.vertexCount, 200, rock.lod0.name);
                Assert.IsTrue(rock.lod0.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Color), rock.lod0.name);
                Assert.IsTrue(rock.lod0.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Normal), rock.lod0.name);
            }
            Assert.IsNotNull(visuals.alpineRock.GetTexture("_DetailNormal"), "AlpineRock material must bind 2K detail normal");
            Assert.IsNotNull(visuals.snowTerrain.GetTexture("_RockNormal"), "SnowTerrain material must bind 2K granite normal+height");
        }

        [Test]
        public void JumpSpamCannotAccelerateOrOutpaceNormalSkiing()
        {
            // 1. On a 20 deg slope: spamming Space every tick must NEVER beat gliding or tucking!
            var glideMotor = new SkiMotor(slope, tuning) { FreeExplore = true };
            var tuckMotor = new SkiMotor(slope, tuning) { FreeExplore = true };
            var spamMotor = new SkiMotor(slope, tuning) { FreeExplore = true };

            for (int i = 0; i < 1800; i++) // 15 full seconds
            {
                glideMotor.Step(default, Dt);
                tuckMotor.Step(new SkiInput { Tuck = 1f }, Dt);
                spamMotor.Step(new SkiInput { Jump = true }, Dt);
            }
            TestContext.WriteLine($"15s on 20 deg slope: glide={glideMotor.Speed:F2} m/s, tuck={tuckMotor.Speed:F2} m/s, jumpSpam={spamMotor.Speed:F2} m/s");
            Assert.Less(spamMotor.Speed, glideMotor.Speed, "Jump-spamming must NEVER be faster than simply gliding downhill");
            Assert.Less(spamMotor.Speed, tuckMotor.Speed * 0.75f, "Jump-spamming must stay far slower than an aero tuck");
            Assert.Less(spamMotor.Position.z, glideMotor.Position.z, "Jump-spamming must cover less distance than gliding");

            // 2. At high speed (already cruising at 22 m/s), spamming Jump with W held must still lose speed vs pure tuck!
            tuckMotor.Reset(0f, 0f);
            spamMotor.Reset(0f, 0f);
            for (int i = 0; i < 960; i++)
            {
                tuckMotor.Step(new SkiInput { Tuck = 1f }, Dt);
                spamMotor.Step(new SkiInput { Tuck = 1f }, Dt);
            }
            for (int i = 0; i < 1200; i++)
            {
                tuckMotor.Step(new SkiInput { Tuck = 1f }, Dt);
                spamMotor.Step(new SkiInput { Tuck = 1f, Jump = true }, Dt);
            }
            TestContext.WriteLine($"High-speed 10s check: pureTuck={tuckMotor.Speed:F2} m/s, tuck+jumpSpam={spamMotor.Speed:F2} m/s");
            Assert.Less(spamMotor.Speed, tuckMotor.Speed - 2f, "Spamming Jump while tucked must scrub speed instead of boosting");

            // 3. On flat snow: jumping from glide slows you down and enforces post-landing cooldown
            var flat = new Snowfield(new float[60, 60], -40, -40);
            var flatMotor = new SkiMotor(flat, tuning) { FreeExplore = true };
            flatMotor.Reset(0f, 0f);
            for (int i = 0; i < 360; i++) flatMotor.Step(new SkiInput { Tuck = 1f }, Dt);
            float preFlatSpeed = flatMotor.Speed;
            for (int i = 0; i < 600; i++) flatMotor.Step(new SkiInput { Jump = true }, Dt);
            Assert.Less(flatMotor.Speed, preFlatSpeed, "Jumping repeatedly on flat terrain must never create forward speed");
        }

        [Test]
        public void DoublePolingCapsAtHumanSpeedAndAeroTuckHasRealTurningTradeoff()
        {
            // 1. On flat ground, holding W cycles realistic double-pole strokes & caps at human poling speed (~6-8.5 m/s)
            var flat = new Snowfield(new float[80, 80], -40, -40);
            var holdMotor = new SkiMotor(flat, tuning) { FreeExplore = true };
            var tapMotor = new SkiMotor(flat, tuning) { FreeExplore = true };
            holdMotor.Reset(0f, 0f);
            tapMotor.Reset(0f, 0f);

            float maxHoldSpeed = 0f, maxTapSpeed = 0f;
            for (int i = 0; i < 1200; i++) // 10 seconds across flat
            {
                holdMotor.Step(new SkiInput { Tuck = 1f }, Dt);
                // Rhythmic tap every ~0.68 s (82 ticks)
                bool tapWindow = (i % 82) < 18;
                tapMotor.Step(new SkiInput { Tuck = tapWindow ? 1f : 0f }, Dt);
                maxHoldSpeed = Mathf.Max(maxHoldSpeed, holdMotor.Speed);
                maxTapSpeed = Mathf.Max(maxTapSpeed, tapMotor.Speed);
            }
            TestContext.WriteLine($"10s flat poling: holdMax={maxHoldSpeed:F2} m/s, rhythmicTapMax={maxTapSpeed:F2} m/s");
            Assert.That(maxHoldSpeed, Is.InRange(5.0f, 8.6f), "Holding W on flat must cap at realistic human double-poling speed");
            Assert.Greater(maxTapSpeed, maxHoldSpeed + 0.35f, "Rhythmic double-pole tapping should outpace passive holding on flats");
            Assert.Less(maxTapSpeed, 10.0f, "Even rhythmic poling on flats must respect human physical speed limits");

            // 2. Downhill AeroTuck has wider turn radius than upright carving (no consequence-free full-tuck slalom!)
            var upright = new SkiMotor(slope, tuning) { FreeExplore = true };
            var tucked = new SkiMotor(slope, tuning) { FreeExplore = true };
            for (int i = 0; i < 720; i++)
            {
                upright.Step(new SkiInput { Tuck = 1f }, Dt);
                tucked.Step(new SkiInput { Tuck = 1f }, Dt);
            }
            // Now carve right for 0.8 s: upright releases W, tucked holds W
            for (int i = 0; i < 96; i++)
            {
                upright.Step(new SkiInput { Turn = 1f, Tuck = 0f }, Dt);
                tucked.Step(new SkiInput { Turn = 1f, Tuck = 1f }, Dt);
            }
            TestContext.WriteLine($"Carve heading delta: upright={upright.Heading:F1} deg, tucked={tucked.Heading:F1} deg");
            Assert.Greater(upright.Heading, tucked.Heading + 8f,
                "Standing up out of a tuck must carve noticeably tighter than staying tucked");
        }

        [Test]
        public void DenseOverlappingTreesAndRocksNeverTrapTheSkier()
        {
            var obs = new SpatialObstacleIndex();
            // Create a brutal multi-obstacle trap:
            // 1) A tight V-wedge of 3 overlapping tree trunks & boulders right in the fall line at z = 25
            float y25 = slope.Height(0f, 25f);
            obs.AddCapsule(new Vector3(-0.52f, y25 - 1f, 25f), new Vector3(-0.52f, y25 + 12f, 25f), 0.35f, 0.20f, ObstacleKind.TreeTrunk);
            obs.AddCapsule(new Vector3( 0.52f, y25 - 1f, 25f), new Vector3( 0.52f, y25 + 12f, 25f), 0.35f, 0.20f, ObstacleKind.TreeTrunk);
            obs.AddSphere(new Vector3(0.0f, y25 + 0.6f, 26.1f), 1.05f, ObstacleKind.Rock);

            // 2) A monumental overlapping 2-capsule cliff buttress at (0, z = 45)
            float y45 = slope.Height(0f, 45f);
            obs.AddCapsule(new Vector3(-5.0f, y45 + 1f, 45f), new Vector3(5.0f, y45 + 1f, 45f), 3.2f, 3.2f, ObstacleKind.Rock);
            obs.AddCapsule(new Vector3(0f, y45 + 1f, 45f), new Vector3(0f, y45 + 8f, 45f), 3.5f, 2.2f, ObstacleKind.Rock);

            // Test A: Ski at high speed straight into the tight V-wedge, then steer right to escape
            var motor = new SkiMotor(slope, tuning) { FreeExplore = true, Obstacles = obs };
            motor.Reset(0f, 4f, 0f);
            for (int i = 0; i < 420; i++)
                motor.Step(new SkiInput { Tuck = 1f }, Dt);
            // Skier must NOT be trapped inside any trunk/rock core!
            Assert.IsFalse(obs.HitObstacle(motor.Position, motor.Position),
                "Skier driven into a tight V-wedge must resolve cleanly outside all obstacles");

            // Now steer right + pole off — skier must freely escape past the obstacle cluster!
            Vector3 trappedCheck = motor.Position;
            for (int i = 0; i < 360; i++)
                motor.Step(new SkiInput { Tuck = 1f, Turn = 0.85f }, Dt);
            Assert.Greater(Vector3.Distance(motor.Position, trappedCheck), 4.0f,
                "Skier must be able to steer freely away from dense obstacles without getting stuck");
            Assert.IsFalse(obs.HitObstacle(motor.Position, motor.Position),
                "Skier must remain outside all obstacles while escaping");

            // Test B: Drop skier directly INSIDE the center of a massive cliff buttress — guaranteed escape solver must eject cleanly!
            motor.Reset(0f, 45f, 0f);
            motor.Step(new SkiInput { Tuck = 0.5f }, Dt);
            Assert.IsFalse(obs.HitObstacle(motor.Position, motor.Position),
                "Guaranteed escape solver must cleanly eject skier even if dropped inside a huge rock buttress");
        }

        [Test]
        public void CascadeTerrainParkIsSteepWithSuperpipeAndPlayableRails()
        {
            var field = new Snowfield(false);
            var park = TerrainPark.CreateForTests(field);
            Assert.GreaterOrEqual(park.RailCount, 16, "Cascade + Silverhorn parks must expose >= 16 grindable 3D rails & boxes");

            // 1. Verify Cascade Terrain Park is genuinely steep (not the old flat 13 deg bench!)
            float topY = field.Height(WorldData.CascadeParkCenterX(2480f), 2480f);
            float botY = field.Height(WorldData.CascadeParkCenterX(3220f), 3220f);
            float drop = topY - botY;
            float avgSlopeDeg = Mathf.Atan2(drop, 740f) * Mathf.Rad2Deg;
            TestContext.WriteLine($"Cascade Park drop={drop:F1} m over 740 m (avg {avgSlopeDeg:F1} deg)");
            Assert.Greater(drop, 250f, "Rebuilt Cascade Terrain Park must drop >250 m over its 740 m canyon");
            Assert.Greater(avgSlopeDeg, 18.5f, "Cascade Terrain Park average pitch must be genuinely steep (>18.5 deg)");

            // 2. Verify symmetric 22-foot (6.9 m) Olympic Superpipe wall relief along Lane D (lx = +44 m)
            float pipeZ = 2780f;
            float pipeCx = WorldData.CascadeParkCenterX(pipeZ) + 44f;
            float pipeFloorY = field.Height(pipeCx, pipeZ);
            float pipeRightY = field.Height(pipeCx + 13.5f, pipeZ);
            float pipeLeftY  = field.Height(pipeCx - 13.5f, pipeZ);
            float pipeDepth = Mathf.Min(pipeRightY, pipeLeftY) - pipeFloorY;
            TestContext.WriteLine($"Cascade Olympic Superpipe wall heights at z={pipeZ}: L={pipeLeftY - pipeFloorY:F2} m, R={pipeRightY - pipeFloorY:F2} m");
            Assert.Greater(pipeDepth, 6.0f, "Both symmetric Olympic Superpipe walls must tower ~6.8 m (22 ft) above the pipe floor");
            Assert.Less(Mathf.Abs(pipeRightY - pipeLeftY), 0.35f, "Left & right Superpipe coping lips must be level with each other");

            Assert.IsTrue(park.SampleRail(0, 6f, out var deck));
            Vector3 across = Vector3.Cross(Vector3.up, deck.Tangent).normalized;
            Assert.IsFalse(park.TryAcquireRail(deck.Position - across * .1f, deck.Position, across * 10, -1, out _));
            Assert.IsFalse(park.TryAcquireRail(deck.Position, deck.Position, -deck.Tangent * 10, -1, out _));
            Assert.IsTrue(TerrainPark.OnPipeWall(new Vector3(pipeCx + 11, 0, pipeZ)));
            Assert.IsFalse(TerrainPark.OnPipeWall(new Vector3(pipeCx, 0, pipeZ)));
            // Ride onto the first funbox, press the nose and pop out of a boardslide.
            var motor = new SkiMotor(field, tuning) { FreeExplore = true, Rails = park };
            float x0 = WorldData.CascadeParkCenterX(2498f) - 40f;
            float x1 = WorldData.CascadeParkCenterX(2536f) - 40f;
            float hdg = Mathf.Atan2(x1 - x0, 38f) * Mathf.Rad2Deg;
            motor.Reset(x0, 2498f, hdg);

            var tracker = new TrickTracker();
            bool everGrinded = false;
            float peakBoardslide = 0f, peakPress = 0f;
            int grindTicks = 0;
            bool poppedOff = false;
            for (int i = 0; i < 600 && motor.Position.z < 2575f; i++)
            {
                bool doPop = grindTicks == 42;
                var inp = new SkiInput {
                    Tuck = 0.85f,
                    Turn = motor.Grinding ? 1f : 0f,
                    AirPitch = motor.Grinding ? 1f : 0f,
                    Jump = doPop
                };
                motor.Step(inp, Dt);
                tracker.Step(motor, Dt);
                if (motor.Grinding)
                {
                    everGrinded = true;
                    grindTicks++;
                    peakBoardslide = Mathf.Max(peakBoardslide, Mathf.Abs(motor.GrindAngle));
                    peakPress = Mathf.Max(peakPress, Mathf.Abs(motor.GrindPress));
                }
                else if (doPop && !motor.Grounded)
                {
                    poppedOff = true;
                }
            }
            TestContext.WriteLine($"Rail grind ticks={grindTicks}, peakBoardslide={peakBoardslide:F1} deg, peakPress={peakPress:F2}, lastCallout='{tracker.BannerTitle}' / '{tracker.LiveTitle}'");
            Assert.IsTrue(everGrinded, "Skiing onto Cascade Lane A Ride-On Funbox must magnetically lock into a grind");
            Assert.Greater(grindTicks, 20, "Grind must hold cleanly along the box spline");
            Assert.Greater(peakBoardslide, 45f, "Steering A/D while grinding must pivot smoothly into a 90 deg Boardslide");
            Assert.Greater(peakPress, 0.4f, "Holding W/S while grinding must engage Nose/Tail Press");
            Assert.IsTrue(poppedOff, "Pressing Space while grinding must pop cleanly off the rail into the air");
            Assert.IsFalse(string.IsNullOrEmpty(tracker.BannerTitle) && string.IsNullOrEmpty(tracker.LiveTitle),
                "TrickTracker must name the rail/box grind");
        }

        [Test]
        public void FreestyleControlsSpinFlipCorkGrabButterAndTrackTricks()
        {
            skier.FreeExplore = true;
            var tracker = new TrickTracker();

            // 1. Hold Space (PreloadHold) to charge pop, then release into a deliberate backflip even out of a W tuck!
            skier.Reset(0f, 0f, 0f);
            Ride(240, new SkiInput { Tuck = 1f });
            Ride(54, new SkiInput { Tuck = 1f, PreloadHold = true });
            Assert.Greater(skier.Preload, 0.8f, "Holding Space on snow must charge big-air jump preload");
            Ride(1, new SkiInput { Jump = true, Tuck = 1f });
            Assert.IsFalse(skier.Grounded);
            float peakBackflip = 0f;
            for (int i = 0; i < 120 && !skier.Grounded; i++)
            {
                // Reverse pitch with the trick modifier to start a backflip.
                skier.Step(new SkiInput { Technical = true, AirPitch = -1f, Grab = true, GrabType = GrabStyle.Tail }, Dt);
                tracker.Step(skier, Dt);
                peakBackflip = Mathf.Min(peakBackflip, skier.Flip);
            }
            Assert.Less(peakBackflip, -160f, "A deliberate pitch command should rotate backward");

            // 2. Diagonal Cork (W + D) + Spread Eagle grab builds true 3D off-axis Roll and TrickTracker names Cork + Grab!
            skier.Reset(0f, 0f, 0f);
            tracker.Reset();
            Ride(300, new SkiInput { Tuck = 1f });
            Ride(55, new SkiInput { PreloadHold = true });
            Ride(1, new SkiInput { Jump = true });
            float peakRoll = 0f, peakSpin = 0f;
            bool sawGrab = false;
            for (int i = 0; i < 150 && !skier.Grounded; i++)
            {
                var airIn = new SkiInput {
                    Turn = 1f, Technical = true, AirPitch = 1f,
                    Grab = true, GrabType = GrabStyle.SpreadEagle
                };
                skier.Step(airIn, Dt);
                tracker.Step(skier, Dt);
                peakRoll = Mathf.Max(peakRoll, Mathf.Abs(skier.Roll));
                peakSpin = Mathf.Max(peakSpin, Mathf.Abs(skier.Spin));
                if (skier.ActiveGrab == GrabStyle.SpreadEagle) sawGrab = true;
            }
            TestContext.WriteLine($"Cork test: peakSpin={peakSpin:F1}, peakRoll={peakRoll:F1}, liveText='{tracker.LiveTitle}' banner='{tracker.BannerTitle}'");
            Assert.Greater(peakRoll, 18f, "Simultaneous spin + pitch in air must produce true 3D off-axis Cork roll");
            Assert.Greater(peakSpin, 180f, "Cork spin with the modifier must cleanly rotate past 180 deg");
            Assert.IsTrue(sawGrab, "Dedicated GrabStyle.SpreadEagle must activate cleanly");

            // 3. On-Snow Nose Butter (Shift + Q + W + D) pitches skis onto tips and registers a Butter!
            skier.Reset(0f, 0f, 0f);
            tracker.Reset();
            Ride(240, new SkiInput { Tuck = 1f });
            float peakButter = 0f;
            for (int i = 0; i < 100; i++)
            {
                skier.Step(new SkiInput { Tuck = 1f, Technical = true, Turn = 1f, ButterCmd = 1f }, Dt);
                tracker.Step(skier, Dt);
                peakButter = Mathf.Max(peakButter, skier.Butter);
            }
            Assert.Greater(peakButter, 0.7f, "A deliberate nose press must engage a butter");
            StringAssert.Contains("BUTTER", tracker.LiveTitle, "TrickTracker must call out an active Nose Butter");

            // 4. Assisted Auto-Stomp smoothly finishes a near-complete Backflip & Spin on key release (still bails if held upside down!)
            skier.Reset(0f, 0f, 0f);
            skier.LandingAssist = 1f;
            Ride(240, new SkiInput { Tuck = 1f });
            Ride(50, new SkiInput { PreloadHold = true });
            Ride(1, new SkiInput { Jump = true });
            // Hold S for ~305 deg of a backflip, then release — Auto-Stomp finishes smoothly to 360 & stomps!
            for (int i = 0; i < 160 && !skier.Grounded; i++)
            {
                bool holdFlip = Mathf.Abs(skier.Flip) < 305f;
                skier.Step(new SkiInput { AirPitch = holdFlip ? -1f : 0f, Technical = holdFlip }, Dt);
            }
            Assert.IsTrue(skier.Grounded && !skier.Crash, "Releasing flip near upright with Auto-Stomp must land cleanly");
        }
    }
}
