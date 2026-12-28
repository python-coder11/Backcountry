using UnityEngine;

namespace Backcountry
{
    // Each run uses the same fixed ticks, terrain and controls as interactive skiing.
    public enum Trial { Acceleration, LinkedTurns, Braking, Traverse, Rollers, Moguls, Banks, Jump, Lips, Powder, Ice, GentleArc, SteepArc, TuckedArc, Skid, IceArc, PowderArc, UprightArc }

    public static class SkiTrial
    {
        public const int Hz = 120, Ticks = 10 * Hz;

        public static int Start(Trial trial) => trial switch
        {
            Trial.GentleArc => 0,
            Trial.SteepArc => 680,
            Trial.PowderArc or Trial.Powder => 340,
            Trial.IceArc or Trial.Ice => 500,
            Trial.Rollers => 800,
            Trial.Moguls => 900,
            Trial.Banks => 1000,
            Trial.Lips => 1160,
            _ => 180
        };

        public static SkiInput Input(Trial trial, int tick)
        {
            var input = new SkiInput { Tuck = tick < 6 * Hz ? 1 : 0 };
            switch (trial)
            {
                case Trial.LinkedTurns:
                    if (tick >= 4 * Hz) input.Turn = ((tick - 4 * Hz + Hz / 2) / Hz) % 2 == 0 ? 1 : -1;
                    break;
                case Trial.UprightArc:
                case Trial.GentleArc:
                case Trial.SteepArc:
                case Trial.PowderArc:
                case Trial.IceArc:
                case Trial.TuckedArc:
                case Trial.Skid:
                    if (trial == Trial.UprightArc) input.Tuck = 0;
                    if (tick >= 4 * Hz && tick < 5 * Hz) input.Turn = trial == Trial.Skid ? 1 : .64f;
                    if (trial == Trial.Skid && tick >= 6 * Hz) input.Brake = 1;
                    break;
                case Trial.Traverse:
                    if (tick >= 5 * Hz && tick < 6 * Hz) input.Turn = 1;
                    break;
                case Trial.Braking:
                case Trial.Powder:
                case Trial.Ice:
                    if (tick >= 6 * Hz) input.Brake = 1;
                    break;
                case Trial.Jump:
                    input.Jump = tick == 6 * Hz;
                    break;
            }
            return input;
        }

        public struct Result
        {
            public float atSix, final, brakingDistance, peakSlip, airTime, impact, lateral;
            public int landings;
        }

        public static Result Measure(Trial trial, Snowfield snow, SkiTuning tuning, Telemetry log = null)
        {
            var motor = new SkiMotor(snow, tuning);
            int start = Start(trial);
            float x = Snowfield.Trail(start);
            motor.Reset(x, start);
            var result = new Result();
            for (int i = 0; i < Ticks; i++)
            {
                var input = Input(trial, i);
                Vector3 previous = motor.Position;
                motor.Step(input, 1f / Hz);
                log?.Sample(motor, input);
                if (i == 6 * Hz - 1) result.atSix = motor.Speed;
                if (input.Brake > 0) result.brakingDistance += Vector3.Distance(previous, motor.Position);
                if (!motor.Grounded) result.airTime += 1f / Hz;
                else result.peakSlip = Mathf.Max(result.peakSlip, Mathf.Abs(motor.Slip));
                if (motor.Impact > 0) result.landings++;
                result.impact = Mathf.Max(result.impact, motor.Impact);
                result.lateral = Mathf.Max(result.lateral, Mathf.Abs(motor.Position.x - x));
            }
            result.final = motor.Speed;
            return result;
        }
    }
}
