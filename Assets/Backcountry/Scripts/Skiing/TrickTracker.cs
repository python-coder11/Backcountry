using UnityEngine;

namespace Backcountry
{
    /// <summary>
    /// Real-time freestyle ski trick recognizer & line combo tracker.
    /// Names spins (180..1440+), flips, off-axis Cork/Misty/Rodeo rotations, all 6 grab styles,
    /// snow Nose/Tail Butters, Superpipe airs, and 3D Terrain Park Rail/Box grinds with zero per-tick GC.
    /// </summary>
    public sealed class TrickTracker
    {
        public string LiveTitle { get; private set; } = "";
        public int LivePoints { get; private set; }
        public bool IsActive { get; private set; }

        public string BannerTitle { get; private set; } = "";
        public string BannerBadge { get; private set; } = "";
        public int BannerPoints { get; private set; }
        public bool BannerStomped { get; private set; }
        public float BannerTimer { get; private set; }
        public int ComboCount { get; private set; }
        public int ComboTotalPoints { get; private set; }
        public int SessionScore { get; private set; }

        // Per-trick accumulators
        bool trackingAir, trackingGrind, trackingButter;
        bool takeoffSwitch, fromPipe;
        float peakAbsSpin, signedSpin, peakAbsFlip, signedFlip, peakAbsRoll;
        float airDuration, grindDistAccum, butterDuration, butterStartHeading, butterSpinAccum;
        float butterDir, grindPressPeak, grindAnglePeak;
        bool grindWasBox;
        string grindFeatureName;
        GrabStyle bestGrab;
        float grabHoldSec;
        float comboWindow;

        int lastLiveHash;

        public void Reset()
        {
            LiveTitle = BannerTitle = BannerBadge = "";
            LivePoints = BannerPoints = ComboCount = ComboTotalPoints = 0;
            IsActive = BannerStomped = false;
            BannerTimer = comboWindow = 0f;
            ClearCurrent();
        }

        void ClearCurrent()
        {
            trackingAir = trackingGrind = trackingButter = false;
            takeoffSwitch = fromPipe = false;
            peakAbsSpin = signedSpin = peakAbsFlip = signedFlip = peakAbsRoll = 0f;
            airDuration = grindDistAccum = butterDuration = butterSpinAccum = 0f;
            butterDir = grindPressPeak = grindAnglePeak = 0f;
            grindWasBox = false;
            grindFeatureName = null;
            bestGrab = GrabStyle.None;
            grabHoldSec = 0f;
            IsActive = false;
            LiveTitle = "";
            LivePoints = 0;
            lastLiveHash = 0;
        }

        public void Step(SkiMotor motor, float dt)
        {
            if (motor == null || !motor.FreeExplore || motor.Mode != TraversalMode.AlpineSkiing)
            {
                ClearCurrent();
                return;
            }

            if (BannerTimer > 0f) BannerTimer = Mathf.Max(0f, BannerTimer - dt);
            if (comboWindow > 0f)
            {
                comboWindow -= dt;
                if (comboWindow <= 0f && !trackingAir && !trackingGrind && !trackingButter)
                {
                    ComboCount = 0;
                    ComboTotalPoints = 0;
                }
            }

            // 1. RAIL / BOX GRIND TRACKING
            if (motor.Grinding)
            {
                // If we jumped directly from air onto a rail, bank the spin-on & transition cleanly into grind!
                if (trackingAir && (peakAbsSpin >= 140f || grabHoldSec > 0.15f))
                {
                    BankTrick(stomped: true, motorSwitch: motor.Switch, landedOnRail: true);
                }
                if (!trackingGrind)
                {
                    ClearCurrent();
                    trackingGrind = true;
                    grindFeatureName = motor.ActiveRailName ?? (motor.GrindIsBox ? "Box" : "Rail");
                    grindWasBox = motor.GrindIsBox;
                }
                grindDistAccum = Mathf.Max(grindDistAccum, motor.GrindDistance);
                grindAnglePeak = Mathf.Max(grindAnglePeak, motor.GrindAngle);
                if (Mathf.Abs(motor.GrindPress) > Mathf.Abs(grindPressPeak))
                    grindPressPeak = motor.GrindPress;

                UpdateLiveGrindDisplay();
                return;
            }
            else if (trackingGrind)
            {
                // Just exited the rail/box -> bank rail trick cleanly and extend combo window!
                if (grindDistAccum >= 1.2f)
                    BankTrick(stomped: true, motorSwitch: motor.Switch, landedOnRail: false);
                else
                    ClearCurrent();
            }

            // 2. AIRBORNE TRICK TRACKING
            if (!motor.Grounded)
            {
                if (trackingButter)
                {
                    if (butterDuration >= 0.45f)
                        BankTrick(stomped: true, motorSwitch: motor.Switch, landedOnRail: false);
                    else
                        ClearCurrent();
                }

                if (!trackingAir)
                {
                    ClearCurrent();
                    trackingAir = true;
                    takeoffSwitch = motor.Switch;
                    fromPipe = motor.PipeAir;
                }

                airDuration += dt;
                signedSpin = motor.Spin;
                signedFlip = motor.Flip;
                peakAbsSpin = Mathf.Max(peakAbsSpin, Mathf.Abs(signedSpin));
                peakAbsFlip = Mathf.Max(peakAbsFlip, Mathf.Abs(signedFlip));
                peakAbsRoll = Mathf.Max(peakAbsRoll, Mathf.Abs(motor.Roll));

                if (motor.Grab > 0.35f && motor.ActiveGrab != GrabStyle.None)
                {
                    grabHoldSec += dt;
                    if (bestGrab == GrabStyle.None || motor.ActiveGrab != GrabStyle.Safety)
                        bestGrab = motor.ActiveGrab;
                }

                UpdateLiveAirDisplay();
                return;
            }
            else if (trackingAir)
            {
                // Just touched down!
                bool meaningful = peakAbsSpin >= 135f || peakAbsFlip >= 240f || grabHoldSec >= 0.16f || (fromPipe && airDuration >= .95f);
                if (meaningful)
                    BankTrick(stomped: !motor.Crash, motorSwitch: motor.Switch, landedOnRail: false);
                else
                    ClearCurrent();
            }

            // 3. ON-SNOW BUTTER TRACKING
            if (motor.Grounded && Mathf.Abs(motor.Butter) > 0.35f && motor.Speed > 2.2f)
            {
                if (!trackingButter)
                {
                    ClearCurrent();
                    trackingButter = true;
                    butterStartHeading = motor.Heading;
                    butterDir = Mathf.Sign(motor.Butter);
                }
                butterDuration += dt;
                float dHead = Mathf.DeltaAngle(butterStartHeading, motor.Heading);
                butterStartHeading = motor.Heading;
                butterSpinAccum += dHead;
                if (butterDuration >= 0.22f)
                    UpdateLiveButterDisplay();
            }
            else if (trackingButter)
            {
                if (butterDuration >= 0.45f || Mathf.Abs(butterSpinAccum) >= 135f)
                    BankTrick(stomped: !motor.Crash, motorSwitch: motor.Switch, landedOnRail: false);
                else
                    ClearCurrent();
            }
        }

        void UpdateLiveGrindDisplay()
        {
            int stance = grindAnglePeak >= 55f && grindAnglePeak <= 125f ? 1 : (grindAnglePeak > 125f ? 2 : 0);
            int press = grindPressPeak > 0.45f ? 1 : (grindPressPeak < -0.45f ? -1 : 0);
            int distInt = Mathf.FloorToInt(grindDistAccum);
            int hash = 10000 + stance * 100 + (press + 2) * 10 + distInt;
            IsActive = true;
            LivePoints = Mathf.RoundToInt(220 + grindDistAccum * (grindWasBox ? 28f : 42f) + (stance == 1 ? 160 : 0) + (press != 0 ? 140 : 0));
            if (hash == lastLiveHash) return;
            lastLiveHash = hash;

            string stanceName = stance == 1 ? "BOARDSLIDE" : (stance == 2 ? "SWITCH 50-50" : "50-50");
            string pressTag = press > 0 ? "  •  NOSE PRESS" : (press < 0 ? "  •  TAIL PRESS" : "");
            LiveTitle = $"{stanceName}{pressTag}  ({grindFeatureName.ToUpper()})";
        }

        void UpdateLiveButterDisplay()
        {
            int spinSteps = Mathf.RoundToInt(Mathf.Abs(butterSpinAccum) / 180f) * 180;
            int hash = 20000 + (butterDir > 0 ? 1 : 0) * 1000 + spinSteps;
            IsActive = true;
            LivePoints = 180 + spinSteps + Mathf.RoundToInt(butterDuration * 90f);
            if (hash == lastLiveHash) return;
            lastLiveHash = hash;

            string baseName = butterDir > 0 ? "NOSE BUTTER" : "TAIL BUTTER";
            LiveTitle = spinSteps >= 180 ? $"{baseName} {spinSteps}" : baseName;
        }

        void UpdateLiveAirDisplay()
        {
            int spinDeg = Mathf.FloorToInt((Mathf.Abs(signedSpin) + 35f) / 180f) * 180;
            int flipCount = Mathf.FloorToInt((Mathf.Abs(signedFlip) + 50f) / 360f);
            bool hasFlip = flipCount > 0;
            bool shifty = spinDeg == 0 && peakAbsSpin >= 48f && airDuration > 0.35f;
            bool hasGrab = grabHoldSec >= 0.10f && bestGrab != GrabStyle.None;

            if (spinDeg == 0 && !hasFlip && !hasGrab && !shifty && !(fromPipe && airDuration >= .75f))
            {
                IsActive = false;
                LiveTitle = "";
                LivePoints = lastLiveHash = 0;
                return;
            }

            IsActive = true;
            int pts = spinDeg * 2 + flipCount * 650 + (hasGrab ? 260 + Mathf.RoundToInt(grabHoldSec * 220f) : 0)
                    + (takeoffSwitch ? 180 : 0) + (fromPipe ? 220 : 0) + Mathf.RoundToInt(airDuration * 140f);
            if (spinDeg >= 360 && hasFlip) pts += 450; // Off-axis Cork/Rodeo bonus!
            LivePoints = pts;

            int hash = 30000 + spinDeg * 31 + flipCount * 7 + (hasGrab ? (int)bestGrab * 3 : 0) + (shifty ? 1 : 0) + (takeoffSwitch ? 512 : 0) + (signedFlip < 0 ? 1024 : 0);
            if (hash == lastLiveHash) return;
            lastLiveHash = hash;

            LiveTitle = FormatAirName(spinDeg, flipCount, hasFlip, shifty, hasGrab);
        }

        string FormatAirName(int spinDeg, int flipCount, bool hasFlip, bool shifty, bool hasGrab)
        {
            string prefix = takeoffSwitch ? "SWITCH " : "";
            string core;
            if (hasFlip && spinDeg >= 360)
            {
                string offAxis = signedFlip >= 0f
                    ? (peakAbsRoll > 22f ? "MISTY" : "CORK")
                    : (peakAbsRoll > 22f ? "RODEO" : "CORK");
                core = flipCount >= 2 ? $"DOUBLE {offAxis} {spinDeg}" : $"{offAxis} {spinDeg}";
            }
            else if (hasFlip)
            {
                string fName = signedFlip >= 0f ? "FRONTFLIP" : "BACKFLIP";
                core = flipCount >= 2 ? $"DOUBLE {fName}" : fName;
                if (spinDeg >= 180) core += $" {spinDeg}";
            }
            else if (spinDeg >= 180)
            {
                core = fromPipe ? $"PIPE {spinDeg}" : $"{spinDeg}";
            }
            else if (shifty)
            {
                core = "SHIFTY";
            }
            else
            {
                core = fromPipe ? "SUPERPIPE AIR" : "";
            }

            if (hasGrab && core.Length == 0) return prefix + GrabLabel(bestGrab);
            if (hasGrab)
                return $"{prefix}{core}  •  {GrabLabel(bestGrab)}";
            return $"{prefix}{core}";
        }

        public static string GrabLabel(GrabStyle style) => style switch
        {
            GrabStyle.Mute => "MUTE GRAB",
            GrabStyle.Indy => "INDY GRAB",
            GrabStyle.Nose => "NOSE GRAB",
            GrabStyle.Tail => "JAPAN TAIL GRAB",
            GrabStyle.SpreadEagle => "SPREAD EAGLE",
            GrabStyle.Safety => "SAFETY GRAB",
            _ => ""
        };

        void BankTrick(bool stomped, bool motorSwitch, bool landedOnRail)
        {
            if (trackingGrind) UpdateLiveGrindDisplay();
            else if (trackingButter) UpdateLiveButterDisplay();
            else if (trackingAir) UpdateLiveAirDisplay();

            string title = LiveTitle;
            int pts = LivePoints;
            if (string.IsNullOrEmpty(title))
            {
                ClearCurrent();
                return;
            }

            if (stomped)
            {
                ComboCount = comboWindow > 0f ? ComboCount + 1 : 1;
                comboWindow = 4.6f;
                int multPts = pts * ComboCount;
                ComboTotalPoints += multPts;
                SessionScore += multPts;
                BannerTitle = title;
                BannerPoints = multPts;
                BannerStomped = true;
                BannerBadge = landedOnRail
                    ? (ComboCount > 1 ? $"TO RAIL  ×{ComboCount}" : "TO RAIL")
                    : (ComboCount > 1 ? $"STOMPED  ×{ComboCount}" : (motorSwitch && trackingAir ? "SWITCH STOMP" : "STOMPED"));
            }
            else
            {
                ComboCount = 0;
                ComboTotalPoints = 0;
                comboWindow = 0f;
                BannerTitle = title;
                BannerPoints = 0;
                BannerStomped = false;
                BannerBadge = "BAILED";
            }
            BannerTimer = 2.6f;
            ClearCurrent();
        }
    }
}
