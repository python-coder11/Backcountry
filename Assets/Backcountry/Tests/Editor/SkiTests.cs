using NUnit.Framework;
using UnityEngine;

namespace Backcountry.Tests
{
    public class SkiTests
    {
        sealed class Slope : ISnow
        {
            public float Height(float x, float z) => -.36f * z;
        }

        const float Dt = 1f / 120;
        SkiMotor skier;

        [SetUp] public void Setup() => skier = new SkiMotor(new Slope());

        void Ride(int frames, SkiInput input = default)
        {
            for (int i = 0; i < frames; i++) skier.Step(input, Dt);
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
            Ride(360, new SkiInput { Brake = true });
            Assert.That(skier.Speed, Is.Zero);
            Vector3 stop = skier.Position;
            Ride(120, new SkiInput { Brake = true });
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
            Ride(2400, new SkiInput { Tuck = true });
            Assert.Greater(skier.Speed, 23);
        }

        [Test] public void AirborneInputCannotChangeTrajectoryAndLandingRestoresGrip()
        {
            Ride(500);
            Ride(1, new SkiInput { Jump = true });
            float launch = skier.Velocity.y;
            Assert.IsFalse(skier.Grounded);
            Ride(48, new SkiInput { Jump = true, Turn = 1, Brake = true });
            Assert.AreEqual(launch - .4f * 9.81f, skier.Velocity.y, .001f);
            Assert.AreEqual(0, skier.Velocity.x);
            Ride(90);
            Assert.IsTrue(skier.Grounded);
            Assert.AreEqual(-.36f * skier.Position.z, skier.Position.y, .001f);
        }

        [Test] public void MountainSupportsFullRunAndReset()
        {
            var field = new Snowfield();
            skier = new SkiMotor(field);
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
    }
}
