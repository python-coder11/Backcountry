using System;
using System.IO;
using UnityEngine;

namespace Backcountry
{
    // Buffer numeric values during play. Format and write only after recording stops.
    public sealed class Telemetry
    {
        struct Frame
        {
            public Vector3 position, velocity;
            public SkiInput input;
            public Surface surface;
            public bool grounded;
            public float speed, acceleration, slope, friction, heading, edge, slip, compression, impact, travel, load, pressure, force;
        }

        readonly Frame[] frames;
        readonly string settings;
        int count;
        public bool Full => count == frames.Length;
        public float Seconds => count / (float)SkiTrial.Hz;

        public Telemetry(SkiTuning tuning, int seconds)
        {
            settings = JsonUtility.ToJson(tuning, true);
            frames = new Frame[seconds * SkiTrial.Hz];
        }

        public void Sample(SkiMotor m, SkiInput input)
        {
            frames[count++] = new Frame {
                input = input, position = m.Position, velocity = m.Velocity, speed = m.Speed,
                acceleration = m.Acceleration, slope = m.Slope, surface = m.Surface, friction = m.Friction,
                heading = m.Heading, edge = m.Edge, slip = m.Slip, grounded = m.Grounded,
                compression = m.Compression, impact = m.Impact, travel = m.Travel, load = m.Load, pressure = m.LeftPressure, force = m.SideForce
            };
        }

        public void Write(string path)
        {
            File.WriteAllText(path + ".json", settings);
            using var writer = new StreamWriter(path + ".csv");
            writer.WriteLine("seconds,x,y,z,vx,vy,vz,speed,acceleration,slope_deg,surface,friction,turn,tuck,brake,jump,heading_deg,edge,slip,grounded,compression,impact,travel_deg,load_g,left_share,lateral_mps2");
            for (int i = 0; i < count; i++)
            {
                var f = frames[i];
                var p = f.position;
                var v = f.velocity;
                var a = f.input;
                writer.WriteLine(FormattableString.Invariant(
                    $"{(i+1)/(double)SkiTrial.Hz:F6},{p.x},{p.y},{p.z},{v.x},{v.y},{v.z},{f.speed},{f.acceleration},{f.slope},{f.surface},{f.friction},{a.Turn},{a.Tuck},{a.Brake},{(a.Jump ? 1 : 0)},{f.heading},{f.edge},{f.slip},{(f.grounded ? 1 : 0)},{f.compression},{f.impact},{f.travel},{f.load},{f.pressure},{f.force}"));
            }
        }
    }
}
