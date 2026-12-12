using System;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BladeLab
{
    internal static class MotorVerification
    {
        private static readonly float[] DisplaySpans = { .016670f, .016700f, .016600f };

        internal static void Run(PracticeGame game, Action<bool, string> check)
        {
            game.SetMonstersEnabled(false);
            game.Paused = true;
            MoveTuningVerification.UseDefaults(game);
            game.MotionSettings = MovementSettings.Default;
            Transform hero = Object.FindObjectOfType<FighterArt>().transform;
            VerifyWalkCadence(game, hero, check);
            CompareFrameRates(game, hero, check);
            VerifyPlanarMotor(game, hero, check);
            VerifyEightWayLocomotion(game, hero, check);
            VerifyArtCadence(game, hero, check);
            CompareActionFrameRates(game, hero, check);
            VerifyAttackMotion(game, hero, check);
            VerifyChargeAndJump(game, hero, check);
            VerifyJumpInput(game, check);
            VerifyDoubleJumpFlip(game, hero, check);
            VerifyWaveTailAndRewind(game, hero, check);
            VerifyBuffers(game, check);
            VerifyPersistence(game, check);
            MoveTuningVerification.UseDefaults(game);
            game.MotionSettings = MovementSettings.Default;
            game.ResetTrial();
        }

        private static void VerifyWalkCadence(PracticeGame game, Transform hero, Action<bool, string> check)
        {
            StartCadenceWalk(game, hero);
            game.SimulateAimed(.45f, Vector3.forward, Vector3.forward);
            var cadence = new WalkCadence(game, hero);
            for (int i = 0; i < 90; i++)
            {
                float dt = DisplaySpans[i % DisplaySpans.Length];
                game.SimulateAimed(dt, Vector3.forward, Vector3.forward);
                cadence.Observe(dt);
            }

            cadence.Report("alternating 16.67/16.70/16.60 ms");
            check(cadence.RootError < .035f && cadence.PublishedSpeedError < .045f &&
                cadence.TiltStep < 3.0f && cadence.PhaseRateSpread < .15f,
                "Constant-input walk stays continuous across fractional display frame remainders");
            game.ResetTrial();
        }

        internal static IEnumerator RecordWalkCadence(PracticeGame game, Action<int> capture)
        {
            game.ResetTrial();
            Transform hero = Object.FindObjectOfType<FighterArt>().transform;
            var hud = Object.FindObjectOfType<PracticeHud>();
            bool showSector = game.ShowSector;
            bool showHud = hud.enabled;
            Vector3 direction = new Vector3(1f, 0f, -.54f).normalized;
            hero.position = new Vector3(-3.75f, hero.position.y, 2.50f);
            game.ShowSector = false;
            hud.enabled = false;
            try
            {
                game.SimulateAimed(.45f, direction, Vector3.forward);
                for (int frame = 0; frame < 90; frame++)
                {
                    game.SimulateAimed(DisplaySpans[frame % DisplaySpans.Length], direction, Vector3.forward);
                    yield return new WaitForEndOfFrame();
                    capture(frame);
                }
            }
            finally
            {
                hud.enabled = showHud;
                game.ShowSector = showSector;
                game.ResetTrial();
            }
        }

        internal static IEnumerator MeasureFrameCadence(PracticeGame game, Action<bool, string> check)
        {
            const float sampleSeconds = 2f;
            const float warmupSeconds = .50f;
            Transform hero = Object.FindObjectOfType<FighterArt>().transform;
            var frameMs = new List<float>(256);
            int over25 = 0, over33 = 0, over50 = 0;
            float wallTime = 0f;
            StartCadenceWalk(game, hero);

            // Feed one held direction without taking screenshots or writing files during the measured frames.
            while (wallTime < warmupSeconds)
            {
                yield return null;
                float dt = Time.unscaledDeltaTime;
                game.SimulateAimed(dt, Vector3.forward, Vector3.forward);
                wallTime += dt;
            }

            var cadence = new WalkCadence(game, hero);
            wallTime = 0f;
            while (wallTime < sampleSeconds)
            {
                yield return null;
                float dt = Time.unscaledDeltaTime;
                if (dt <= 0f)
                    continue;

                game.SimulateAimed(dt, Vector3.forward, Vector3.forward);
                if (dt <= .08f)
                    cadence.Observe(dt);
                else
                    cadence.Rebase();
                wallTime += dt;
                float ms = dt * 1000f;
                frameMs.Add(ms);
                if (ms > 25f) over25++;
                if (ms > 1000f / 30f) over33++;
                if (ms > 50f) over50++;
            }

            check(frameMs.Count >= 8, "Collected successive real player frame intervals during held-input walk");
            frameMs.Sort();
            Debug.Log($"REAL WALK FRAME PACING: frames={frameMs.Count}, seconds={wallTime:F3}, " +
                $"p50={Percentile(frameMs, .50f):F3} ms, p95={Percentile(frameMs, .95f):F3} ms, " +
                $"p99={Percentile(frameMs, .99f):F3} ms, max={frameMs[frameMs.Count - 1]:F3} ms, " +
                $">25ms={over25}, >33.33ms={over33}, >50ms={over50}, targetFPS={Application.targetFrameRate}, vsync={QualitySettings.vSyncCount}");
            cadence.Report("real player intervals up to 80 ms");
            game.ResetTrial();
        }

        private static void StartCadenceWalk(PracticeGame game, Transform hero)
        {
            game.ResetTrial();
            Vector3 start = hero.position;
            hero.position = new Vector3(-1.4f, start.y, -PracticeGame.ArenaHalfDepth + 1.15f);
        }

        private static float Percentile(List<float> ordered, float fraction)
            => ordered[Mathf.CeilToInt(fraction * ordered.Count) - 1];

        private sealed class WalkCadence
        {
            private readonly PracticeGame game;
            private readonly Transform hero;
            private readonly Transform body;
            private float previousZ, previousLean, previousGait;
            private float lowestPhaseRate = float.PositiveInfinity;
            private float highestPhaseRate = float.NegativeInfinity;
            private int samples;
            public float RootError { get; private set; }
            public float PublishedSpeedError { get; private set; }
            public float TiltStep { get; private set; }
            public float PhaseRateSpread => samples > 0 ? highestPhaseRate - lowestPhaseRate : float.PositiveInfinity;

            public WalkCadence(PracticeGame game, Transform hero)
            {
                this.game = game;
                this.hero = hero;
                body = hero.Find("Body");
                Rebase();
            }

            private float Lean => Mathf.Asin(Mathf.Clamp(Vector3.Dot(body.up, hero.forward), -1f, 1f)) * Mathf.Rad2Deg;

            public void Rebase()
            {
                previousZ = hero.position.z;
                previousLean = Lean;
                previousGait = game.GaitPhase;
            }

            public void Observe(float dt)
            {
                float rootSpeed = (hero.position.z - previousZ) / dt;
                float phaseRate = Mathf.DeltaAngle(previousGait * 360f, game.GaitPhase * 360f) / (360f * dt);
                RootError = Mathf.Max(RootError, Mathf.Abs(rootSpeed - game.MotionSettings.WalkSpeed));
                PublishedSpeedError = Mathf.Max(PublishedSpeedError, Mathf.Abs(game.WorldVelocity.z - rootSpeed));
                TiltStep = Mathf.Max(TiltStep, Mathf.Abs(Lean - previousLean));
                lowestPhaseRate = Mathf.Min(lowestPhaseRate, phaseRate);
                highestPhaseRate = Mathf.Max(highestPhaseRate, phaseRate);
                samples++;
                Rebase();
            }

            public void Report(string label)
            {
                Debug.Log($"WALK MOTION CADENCE ({label}): frames={samples}, root max error={RootError:F4} m/s, " +
                    $"published velocity max error={PublishedSpeedError:F4} m/s, torso max frame step={TiltStep:F3}°, " +
                    $"gait rate={lowestPhaseRate:F3}..{highestPhaseRate:F3} cycles/s, spread={PhaseRateSpread:F4} cycles/s");
            }
        }

        private static void CompareFrameRates(PracticeGame game, Transform hero, Action<bool, string> check)
        {
            var baseline = SampleFrameRate(game, hero, 120);
            foreach (int rate in new[] { 30, 60 })
            {
                var trial = SampleFrameRate(game, hero, rate);
                check(Vector3.Distance(trial.position, baseline.position) < .07f &&
                    Vector3.Distance(trial.velocity, baseline.velocity) < .13f &&
                    Mathf.Abs(trial.stamina - baseline.stamina) < .15f,
                    $"Movement displacement, speed and stamina match at {rate} and 120 FPS");
            }
        }

        private static (Vector3 position, Vector3 velocity, float stamina) SampleFrameRate(PracticeGame game, Transform hero, int fps)
        {
            game.ResetTrial();
            for (int i = 0; i < fps; i++)
            {
                Vector3 direction = i < fps / 5 ? Vector3.left
                    : i < fps / 2 ? Vector3.back
                    : i < fps * 3 / 5 ? Vector3.zero
                    : Vector3.right;
                game.SimulateAimed(1f / fps, direction, Vector3.forward, i < fps / 2);
            }
            return (hero.position, game.WorldVelocity, game.Stamina);
        }

        private static void VerifyPlanarMotor(PracticeGame game, Transform hero, Action<bool, string> check)
        {
            game.ResetTrial();
            game.SimulateAimed(.045f, Vector3.right, Vector3.forward);
            float first = game.LocalVelocity.x;
            game.SimulateAimed(.30f, Vector3.right, Vector3.forward);
            float stride = game.LocalVelocity.x;
            check(first > .20f && first < stride * .60f && stride > 3.6f,
                "Movement builds from acceleration instead of snapping directly to walk speed");
            check(Vector3.Dot(hero.forward, Vector3.forward) > .999f && Mathf.Abs(game.LocalVelocity.z) < .03f &&
                Vector3.Dot(game.DesiredWorldDirection, Vector3.right) > .999f, "Right strafe follows input without rotating the aimed torso");

            game.SimulateAimed(.023f, Vector3.zero, Vector3.forward);
            float braking = game.WorldVelocity.x;
            check(braking > .20f && braking < stride, "Released direction brakes over time");
            game.SimulateAimed(.35f, Vector3.right, Vector3.forward);
            game.SimulateAimed(.025f, Vector3.left, Vector3.forward);
            check(game.WorldVelocity.x > .10f && game.DesiredWorldDirection.x < -.99f,
                "Reversal exposes the new intent before actual velocity crosses zero");
            game.SimulateAimed(.30f, Vector3.left, Vector3.forward);
            check(game.WorldVelocity.x < -3.6f, "Motor completes a controlled reversal");
            game.SimulateAimed(.28f, Vector3.zero, Vector3.forward);
            check(game.WorldVelocity.sqrMagnitude < .001f && game.MotorState == LocomotionState.Idle,
                "Friction and braking finish at rest without foot drift");

            game.ResetTrial();
            game.SimulateAimed(.32f, Vector3.back, Vector3.forward);
            MovementSettings motion = game.MotionSettings;
            check(game.LocalVelocity.z < 0f && Mathf.Abs(game.LocalVelocity.z + motion.WalkSpeed * motion.BackSpeed) < .055f,
                "Aimed backwards speed uses the configurable rearward ratio");
            game.ResetTrial();
            game.SimulateAimed(.35f, Vector3.right, Vector3.forward, true);
            check(game.MotorState == LocomotionState.Sprint &&
                Mathf.Abs(game.LocalVelocity.x - motion.SprintSpeed * motion.SideSpeed) < .065f,
                "Aimed sideways sprint keeps facing while using the configured lateral ratio");
        }

        private static void VerifyEightWayLocomotion(PracticeGame game, Transform hero, Action<bool, string> check)
        {
            MovementSettings motion = game.MotionSettings;
            for (int i = 0; i < 8; i++)
            {
                Vector3 heading = Quaternion.Euler(0f, 45f * i, 0f) * Vector3.forward;
                Vector3 input = new Vector3(Mathf.Round(heading.x), 0f, Mathf.Round(heading.z));
                game.ResetTrial();
                game.SimulateAimed(.01f, Vector3.zero, Vector3.forward);
                game.PositionDummy(5f, 0f);
                game.SimulateAimed(.35f, input, Vector3.forward);
                float forwardRatio = heading.z < 0f ? motion.BackSpeed : 1f;
                float expected = motion.WalkSpeed * (heading.x * heading.x * motion.SideSpeed + heading.z * heading.z * forwardRatio);
                bool correctWalk = Vector3.Dot(game.WorldVelocity.normalized, heading) > .997f &&
                    Mathf.Abs(game.WorldVelocity.magnitude - expected) < .09f &&
                    Vector3.Dot(hero.forward, Vector3.forward) > .999f && game.MotorState == LocomotionState.Walk;
                game.SimulateAimed(.025f, Vector3.zero, heading);
                check(correctWalk && Vector3.Dot(hero.forward, heading) > .999f,
                    $"Heading {i * 45}°: normalized movement speed, independent aim and walking gait");
            }

            game.ResetTrial();
            var art = hero.GetComponent<FighterArt>();
            Transform torso = hero.Find("Body");
            Transform foot = hero.Find("Left foot");
            art.SetLocomotion(Vector2.up * motion.WalkSpeed, Vector2.zero, .16f);
            art.Pose(0f, .2f, .3f, false, 1f, 0f);
            float lead = foot.localPosition.z;
            float lean = Vector3.Dot(torso.up, hero.forward);
            art.SetLocomotion(Vector2.down * motion.WalkSpeed, Vector2.zero, .16f);
            art.Pose(0f, .2f, .3f, false, 1f, 0f);
            check(lead > .05f && foot.localPosition.z < -.05f && lean > .045f &&
                Vector3.Dot(torso.up, hero.forward) < -.045f,
                "Matched gait phase reverses the leading foot placement and torso lean on backward travel");
            game.ResetTrial();
        }

        private static void VerifyArtCadence(PracticeGame game, Transform hero, Action<bool, string> check)
        {
            Transform left = hero.Find("Left foot");
            Transform right = hero.Find("Right foot");
            Transform sword = hero.Find("Sword hand/Sword");
            MovementSettings original = game.MotionSettings;
            MovementSettings matched = original;
            // Identical target velocities isolate the request edge from physical deceleration.
            matched.WalkSpeed = matched.SprintSpeed;
            game.MotionSettings = matched;
            try
            {
                game.ResetTrial();
                game.SimulateAimed(.43f, Vector3.right, Vector3.forward, true);
                float before = game.WorldVelocity.magnitude;
                game.SimulateAimed(1f / 60f, Vector3.right, Vector3.forward, true);
                Vector3 heldLeft = left.localPosition;
                Vector3 heldRight = right.localPosition;
                Quaternion heldLeftRotation = left.localRotation;
                Quaternion heldRightRotation = right.localRotation;
                Quaternion heldSword = sword.rotation;
                bool heldSprint = game.IsSprinting;

                game.ResetTrial();
                game.SimulateAimed(.43f, Vector3.right, Vector3.forward, true);
                game.SimulateAimed(1f / 60f, Vector3.right, Vector3.forward, false);
                float speedDelta = Mathf.Abs(game.WorldVelocity.magnitude - before);
                float footDelta = Mathf.Max(Vector3.Distance(heldLeft, left.localPosition), Vector3.Distance(heldRight, right.localPosition));
                float footAngle = Mathf.Max(Quaternion.Angle(heldLeftRotation, left.localRotation), Quaternion.Angle(heldRightRotation, right.localRotation));
                float swordAngle = Quaternion.Angle(heldSword, sword.rotation);
                Debug.Log($"SHIFT RELEASE ART: speed delta={speedDelta:F3} m/s, foot delta={footDelta:F3} m, " +
                    $"foot tilt={footAngle:F2}°, sword angle={swordAngle:F2}°");
                check(heldSprint && !game.IsSprinting && speedDelta < .08f && footDelta < .07f && footAngle < 8f && swordAngle < 7f,
                    "Releasing Shift preserves both feet and sword pose when actual side speed is unchanged");
            }
            finally
            {
                game.MotionSettings = original;
                game.ResetTrial();
            }

            var art = hero.GetComponent<FighterArt>();
            float side = original.WalkSpeed * original.SideSpeed;
            art.SetLocomotion(new Vector2(side, -.002f), Vector2.zero, .75f, runBlend: 0f);
            art.Pose(0f, .2f, .3f, false, 1f, 0f);
            float negativeLift = left.localPosition.y;
            Quaternion negativeToe = left.localRotation;
            art.SetLocomotion(new Vector2(side, .002f), Vector2.zero, .75f, runBlend: 0f);
            art.Pose(0f, .2f, .3f, false, 1f, 0f);
            float toeDelta = Quaternion.Angle(negativeToe, left.localRotation);
            Debug.Log($"SIDE WALK ART: toe rotation delta across zero longitudinal input={toeDelta:F3}°");
            check(negativeLift > .05f && left.localPosition.y > .05f && toeDelta < 3f,
                "Swinging foot toe pitch remains continuous across near-zero longitudinal side-walk velocity");
            game.ResetTrial();
        }

        private static void CompareActionFrameRates(PracticeGame game, Transform hero, Action<bool, string> check)
        {
            foreach (SwordMove move in new[] { SwordMove.Horizontal, SwordMove.Vertical, SwordMove.Thrust })
            {
                game.SelectMove(move);
                SlashSettings sample = game.Settings;
                sample.Windup = .30f;
                sample.PoseOffset = 0f;
                sample.Radius = 2.0f;
                sample.AllowMoveCancel = false;
                game.Settings = sample;
                var baseline = ContactAtRate(game, hero, 120);
                check(baseline.hit && baseline.travel > .20f, $"{move} hits exactly once on its contact tick after moving");
                foreach (int fps in new[] { 30, 60 })
                {
                    var measured = ContactAtRate(game, hero, fps);
                    check(measured.hit && Vector3.Distance(measured.origin, baseline.origin) < .035f &&
                        Vector3.Distance(measured.blade, baseline.blade) < .06f,
                        $"{move} keeps moving hit origin and blade position at {fps}/120 FPS");
                }
                game.RestoreDefaults();
            }

            game.SelectMove(SwordMove.Wave);
            SlashSettings wave = game.Settings;
            wave.ChargeSeconds = .40f;
            wave.Windup = .30f;
            wave.WaveSpeed = 6f;
            game.Settings = wave;
            var high = ChargedJumpAtRate(game, 120);
            foreach (int fps in new[] { 120, 30, 60 })
            {
                var measured = fps == 120 ? high : ChargedJumpAtRate(game, fps);
                float window = 1f / fps + .003f;
                MovementSettings motion = game.MotionSettings;
                check(Mathf.Abs(measured.peak - motion.JumpApex) < .018f &&
                    Mathf.Abs(measured.peak - high.peak) < .018f &&
                    Mathf.Abs(measured.landingAt - motion.JumpDuration) <= window && measured.landed,
                    $"Jump apex and floor contact follow the tuned arc at {fps} FPS");
                check(Mathf.Abs(measured.fullAt - wave.ChargeSeconds) <= window && measured.releasedFull &&
                    Mathf.Abs(measured.launchAt - (wave.Windup + .10f)) <= window,
                    $"Full charge threshold and airborne release retain their timing at {fps} FPS");
            }
            game.RestoreDefaults();
            game.SelectMove(SwordMove.Horizontal);
            game.ResetTrial();
        }

        private static (bool hit, float travel, Vector3 origin, Vector3 blade) ContactAtRate(PracticeGame game, Transform hero, int fps)
        {
            game.ResetTrial();
            game.SimulateAimed(.01f, Vector3.zero, Vector3.forward);
            game.PositionDummy(2.18f, 0f);
            float start = hero.position.z;
            game.TryCast(Vector3.forward);
            int ticks = Mathf.RoundToInt(game.ActiveSettings.Windup * fps);
            for (int i = 1; i < ticks; i++)
                game.SimulateAimed(1f / fps, Vector3.forward, Vector3.forward);
            bool hadFullHealth = game.Health == 100;
            game.SimulateAimed(1f / fps, Vector3.forward, Vector3.forward);
            return (hadFullHealth && game.Health == 100 - game.ActiveDamage, hero.position.z - start,
                hero.position, hero.GetComponent<FighterArt>().BladeTipPosition);
        }

        private static (float fullAt, bool releasedFull, float launchAt, float peak, float landingAt, bool landed)
            ChargedJumpAtRate(PracticeGame game, int fps)
        {
            game.ResetTrial();
            game.SimulateAimed(.01f, Vector3.zero, Vector3.forward);
            game.PositionDummy(5f, 0f);
            float dt = 1f / fps;
            game.BeginCharge();
            float fullAt = float.PositiveInfinity;
            for (int i = 1; i <= fps; i++)
            {
                game.Simulate(dt, Vector3.zero);
                if (game.ActionState == FighterAction.FullyCharged)
                {
                    fullAt = i * dt;
                    break;
                }
            }
            bool jumped = game.TryJump(Vector3.zero);
            int releaseAt = Mathf.RoundToInt(.10f * fps);
            float launchAt = float.PositiveInfinity;
            float landingAt = float.PositiveInfinity;
            float peak = 0f;
            bool releasedFull = false;
            bool landed = false;
            for (int i = 1; i <= fps; i++)
            {
                game.Simulate(dt, Vector3.zero);
                peak = Mathf.Max(peak, game.JumpHeight);
                if (i == releaseAt)
                    releasedFull = game.IsAirborne && game.ReleaseCharge(Vector3.forward) &&
                        Mathf.Approximately(game.ActiveCharge01, 1f) &&
                        game.ActiveDamage == Mathf.RoundToInt(game.ActiveSettings.Damage * game.ActiveSettings.FullChargeMultiplier);
                if (float.IsPositiveInfinity(launchAt) && game.ActiveWaveCount == 1)
                    launchAt = i * dt;
                if (!landed && jumped && !game.IsAirborne && game.JumpHeight <= .001f && game.Landing01 > 0f)
                {
                    landingAt = i * dt;
                    landed = true;
                }
            }
            return (fullAt, releasedFull, launchAt, peak, landingAt, landed);
        }

        private static void VerifyAttackMotion(PracticeGame game, Transform hero, Action<bool, string> check)
        {
            game.ResetTrial();
            SlashSettings move = game.Settings;
            move.Windup = .25f;
            move.Recovery = .45f;
            move.WindupMobility = .50f;
            move.StrikeMobility = 0f;
            move.RecoveryMobility = .35f;
            move.AllowMoveCancel = false;
            game.Settings = move;
            Vector3 start = hero.position;
            game.TryCast(Vector3.forward);
            game.SimulateAimed(.17f, Vector3.right, Vector3.forward);
            float windupSpeed = game.LocalVelocity.x;
            check(hero.position.x - start.x > .14f && windupSpeed > .8f && windupSpeed < 2.2f &&
                game.ActionState == FighterAction.Windup, "Attack windup allows selected movement speed instead of root locking");
            game.SimulateAimed(.085f, Vector3.right, Vector3.forward);
            check(game.WorldVelocity.sqrMagnitude < .001f && game.ActionState == FighterAction.Recovery,
                "Zero strike ratio holds the feet during contact");
            game.SimulateAimed(.11f, Vector3.right, Vector3.forward);
            check(game.LocalVelocity.x > .7f && game.LocalVelocity.x < windupSpeed,
                "Recovery uses its own movement multiplier");

            game.ResetTrial();
            move.Windup = .18f;
            move.AllowMoveCancel = true;
            move.CancelDelay = .02f;
            move.CancelEnd = .32f;
            game.Settings = move;
            game.SimulateAimed(.10f, Vector3.right, Vector3.forward);
            game.TryCast(Vector3.forward);
            game.SimulateAimed(.27f, Vector3.right, Vector3.forward);
            check(game.IsCasting, "Holding a direction through attack does not consume the cancel window");
            game.SimulateAimed(.015f, Vector3.left, Vector3.forward);
            check(!game.IsCasting && game.CastCount == 1, "Fresh reverse direction cancels recovery inside the window");
            game.ResetTrial();
            game.TryCast(Vector3.forward);
            game.SimulateAimed(.24f, Vector3.zero, Vector3.forward);
            game.SimulateAimed(.015f, Vector3.right, Vector3.forward);
            check(!game.IsCasting, "Fresh movement from rest also cancels inside the window");

            VerifyMovingContact(game, check);
            game.SelectMove(SwordMove.Thrust);
            game.ResetTrial();
            move = game.Settings;
            move.LightStepDistance = .55f;
            game.Settings = move;
            start = hero.position;
            game.TryCast(Vector3.forward);
            game.SimulateAimed(move.Windup + .006f, Vector3.zero, Vector3.forward);
            check(Mathf.Abs(hero.position.z - start.z - move.LightStepDistance) < .03f && Mathf.Abs(hero.position.x - start.x) < .01f,
                "Thrust commits one map-space step along the aimed direction");
        }

        private static void VerifyMovingContact(PracticeGame game, Action<bool, string> check)
        {
            SlashSettings move = game.Settings;
            move.Windup = .25f;
            move.Radius = 1.7f;
            move.Angle = 24f;
            move.WindupMobility = move.StrikeMobility = 1f;
            move.AllowMoveCancel = false;
            game.Settings = move;
            for (int i = 0; i < 2; i++)
            {
                game.ResetTrial();
                game.SimulateAimed(.02f, Vector3.zero, Vector3.forward);
                game.PositionDummy(1.55f, 24f);
                game.TryCast(Vector3.forward);
                game.SimulateAimed(move.Windup + .005f, i == 0 ? Vector3.zero : Vector3.right, Vector3.forward);
                check(game.Health == (i == 0 ? PracticeGame.MaxHealth : PracticeGame.MaxHealth - game.ActiveDamage),
                    i == 0 ? "Stationary comparison misses outside the narrow arc"
                    : "Live melee origin follows the moving hero at contact and connects");
            }
        }

        private static void VerifyChargeAndJump(PracticeGame game, Transform hero, Action<bool, string> check)
        {
            game.SelectMove(SwordMove.Wave);
            game.ResetTrial();
            SlashSettings charge = game.Settings;
            charge.ChargeSeconds = .40f;
            charge.WaveSpeed = 4f;
            game.Settings = charge;
            check(game.BeginCharge(), "Wave can enter charge on the ground");
            game.SimulateAimed(.18f, Vector3.right, Vector3.forward, true);
            check(game.Charge01 > .40f && game.Charge01 < .50f && !game.CanRunWithCharge && !game.IsSprinting &&
                !game.RequestJump(Vector3.right), "Partial charge can walk but neither sprints nor starts a buffered jump");
            game.SimulateAimed(.26f, Vector3.right, Vector3.forward, true);
            check(game.ActionState == FighterAction.FullyCharged && game.CanRunWithCharge && game.IsSprinting &&
                !game.IsAirborne, "Full Wave charge unlocks running and does not replay the rejected early jump");
            check(game.TryJump(Vector3.left) && game.JumpDirection.x < -.95f && game.IsCharging,
                "Full Wave charge survives a directed jump");

            game.ResetTrial();
            game.SimulateAimed(.02f, Vector3.zero, Vector3.forward);
            game.PositionDummy(3.25f, 0f);
            game.BeginCharge();
            game.Simulate(.45f, Vector3.zero);
            check(game.TryJump(Vector3.zero), "Full charge can jump vertically with no directional input");
            Vector3 home = hero.position;
            game.Simulate(.08f, Vector3.zero);
            check(Mathf.Abs(hero.position.x - home.x) < .005f && Mathf.Abs(hero.position.z - home.z) < .005f &&
                game.JumpHeight > .20f && game.VerticalVelocity > 0f, "Stationary jump has zero ground drift with positive launch velocity");
            check(game.ReleaseCharge(Vector3.forward), "A fully charged Wave releases while the hero is airborne");
            game.Simulate(game.ActiveSettings.Windup + .02f, Vector3.zero);
            check(game.IsAirborne && game.ActiveWaveCount == 1 && game.Health == 100,
                "Airborne Wave launches from the swing beat and needs travel time");
            game.Simulate(.125f, Vector3.zero);
            WaveArt wave = Object.FindObjectOfType<WaveArt>();
            check(wave != null && Mathf.Abs(wave.transform.position.y) < .035f,
                "After its launch transition the airborne wave remains anchored to the floor");
            game.Simulate(.825f, Vector3.zero);
            check(game.Health == 100 - game.ActiveDamage && !game.IsAirborne && game.JumpHeight == 0f,
                "Airborne release still strikes a grounded target exactly once and returns to the floor");
        }

        private static void VerifyWaveTailAndRewind(PracticeGame game, Transform hero, Action<bool, string> check)
        {
            game.SelectMove(SwordMove.Wave);
            game.ResetTrial();
            game.SimulateAimed(.02f, Vector3.zero, Vector3.forward);
            game.PositionDummy(3f, 75f);
            SlashSettings move = game.Settings;
            move.Recovery = 1.20f;
            move.WaveRange = 5f;
            move.WaveSpeed = 10f;
            game.Settings = move;

            game.BeginPosePreview(move.Windup);
            WaveArt preview = Object.FindObjectOfType<WaveArt>();
            check(preview != null, "Wave preview starts at the projectile launch marker");
            float start = Vector3.Dot(preview.transform.position - hero.position, hero.forward);
            float travel = (move.WaveRange - start) / move.WaveSpeed;
            float middle = move.Windup + travel * .70f;
            float gone = move.Windup + travel + WaveArt.TailDuration + .035f;
            game.BeginPosePreview(middle);
            Vector3 movingHead = preview.transform.position;
            check(HasFloorTail(preview), "Flying preview leaves a spatially extended trail close to the floor");

            game.BeginPosePreview(move.Windup + travel + .055f);
            check(HasFloorTail(preview) && Vector3.Dot(preview.transform.position - movingHead, hero.forward) > .15f,
                "Preview shows a grounded tail at range end after the moving crest");
            game.BeginPosePreview(gone);
            check(!preview.gameObject.activeInHierarchy, "Preview tail expires at a later timestamp");
            game.BeginPosePreview(middle);
            check(preview.gameObject.activeInHierarchy && HasFloorTail(preview) &&
                Vector3.Distance(preview.transform.position, movingHead) < .012f, "Scrubbing backward reconstructs the earlier wave and floor trail");
            game.BeginPosePreview(move.Windup - .02f);
            check(!preview.gameObject.activeInHierarchy && game.Health == 100 && game.ActiveWaveCount == 0,
                "Rewinding before launch hides all preview geometry without a gameplay hit");
            game.EndPosePreview();

            game.CastForward();
            game.Simulate(move.Windup + travel + .07f, Vector3.zero);
            WaveArt tail = Object.FindObjectOfType<WaveArt>();
            check(game.ActiveWaveCount == 0 && HasFloorTail(tail), "Live wave leaves its floor trail when the projectile reaches max range");
            game.Simulate(WaveArt.TailDuration + .09f, Vector3.zero);
            check(Object.FindObjectOfType<WaveArt>() == null && game.Health == 100,
                "Live floor trail expires without another damage window");
            game.RestoreDefaults();
            game.ResetTrial();
        }

        private static bool HasFloorTail(WaveArt wave)
        {
            if (wave == null || !wave.gameObject.activeInHierarchy)
                return false;

            foreach (MeshFilter filter in wave.GetComponentsInChildren<MeshFilter>())
            {
                if (filter.sharedMesh == null)
                    continue;
                foreach (Vector3 item in filter.sharedMesh.vertices)
                {
                    Vector3 world = filter.transform.TransformPoint(item);
                    if (world.y >= -.04f && world.y <= .16f &&
                        Vector3.Dot(world - wave.transform.position, wave.transform.forward) < -.42f)
                        return true;
                }
            }
            return false;
        }

        private static void VerifyBuffers(PracticeGame game, Action<bool, string> check)
        {
            game.SelectMove(SwordMove.Horizontal);
            game.ResetTrial();
            game.CastForward();
            game.Simulate(game.ActiveSettings.Duration - .035f, Vector3.zero);
            check(!game.RequestAttack(Vector3.forward) && game.CastCount == 1, "Late attack is queued without interrupting current recovery");
            game.Simulate(.057f, Vector3.zero);
            check(game.CastCount == 2 && game.IsCasting && game.Elapsed < .035f, "Buffered attack starts after recovery within its 100 ms lifetime");
            game.ResetTrial();
            game.CastForward();
            game.RequestAttack(Vector3.forward);
            game.Simulate(game.ActiveSettings.Duration + .06f, Vector3.zero);
            check(game.CastCount == 1 && !game.IsCasting, "Early repeated attack expires without replay");

            game.ResetTrial();
            game.TryJump(Vector3.right);
            game.Simulate(game.MotionSettings.JumpDuration - .035f, Vector3.right);
            float beforePress = game.AirTime;
            game.PressJump(Vector3.right);
            game.ReleaseJump(Vector3.right);
            check(!game.CanDoubleJump && Mathf.Approximately(game.AirTime, beforePress),
                "Space pressed after the double-jump window queues a ground jump without restarting the air arc");
            game.Simulate(.06f, Vector3.right);
            check(game.IsAirborne && game.AirTime < .040f && game.VerticalVelocity > 0f,
                "The buffered ground jump executes on landing and opens a new rise");
        }

        private static void VerifyJumpInput(PracticeGame game, Action<bool, string> check)
        {
            game.SelectMove(SwordMove.Horizontal);
            MovementSettings previous = game.MotionSettings;
            MovementSettings motion = MovementSettings.Default;
            motion.DoubleJumpApex = .94f;
            motion.DoubleJumpWindow = .46f;
            motion.JumpChargeSeconds = .62f;
            motion.ChargedJumpApex = 2.35f;
            game.MotionSettings = motion;
            game.ResetTrial();

            float tap = MovementSettings.JumpChargeTapSeconds;
            game.BeginChargedJump(Vector3.zero);
            game.Simulate(tap, Vector3.zero);
            bool stayedGrounded = game.JumpHoldActive && !game.IsAirborne;
            game.ReleaseChargedJump(Vector3.zero);
            check(stayedGrounded && game.IsAirborne && !game.JumpHoldActive && game.CanDoubleJump
                && NearJump(ApexFromRise(game, motion), motion.JumpApex),
                "Releasing at the short-press boundary starts one normal hop from the ground");

            game.ResetTrial();
            game.BeginChargedJump(Vector3.zero);
            game.Simulate((tap + motion.JumpChargeSeconds) * .50f, Vector3.zero);
            bool sampledHalf = game.JumpHoldActive && !game.IsAirborne && NearJump(game.JumpCharge01, .50f);
            game.ReleaseChargedJump(Vector3.zero);
            float halfApex = Mathf.Lerp(motion.JumpApex, motion.ChargedJumpApex, .50f);
            game.Simulate(Mathf.Sqrt(2f * halfApex / motion.RiseGravity), Vector3.zero);
            check(sampledHalf && game.IsAirborne && NearJump(game.JumpHeight, halfApex) && NearJump(game.VerticalVelocity, 0f),
                "Half charge interpolates from the tap boundary to the tuned maximum jump apex");

            game.ResetTrial();
            game.BeginChargedJump(Vector3.zero);
            game.Simulate(motion.JumpChargeSeconds - .008f, Vector3.zero);
            bool justBelowFull = game.JumpCharge01 < 1f;
            game.Simulate(.11f, Vector3.zero);
            bool cappedOnGround = game.JumpHoldActive && game.JumpCharge01 == 1f && !game.IsAirborne;
            game.ReleaseChargedJump(Vector3.zero);
            check(justBelowFull && cappedOnGround && NearJump(ApexFromRise(game, motion), motion.ChargedJumpApex),
                "Jump charge honors its tuned duration, holds at capacity, and launches to the tuned apex on release");

            game.Simulate(.20f, Vector3.zero);
            float risingHeight = game.JumpHeight;
            bool availableOnRise = game.CanDoubleJump && game.VerticalVelocity > 0f;
            game.PressJump(Vector3.right);
            check(availableOnRise && game.IsAirborne && !game.CanDoubleJump && !game.JumpHoldActive
                && NearJump(game.JumpHeight, risingHeight)
                && NearJump(ApexFromRise(game, motion), risingHeight + motion.DoubleJumpApex),
                "Pressing in a charged jump adds the tuned second apex above the current rising height immediately");
            game.ReleaseJump(Vector3.right);

            game.ResetTrial();
            game.TryJump(Vector3.zero);
            game.Simulate(motion.DoubleJumpWindow - .03f, Vector3.zero);
            float fallingHeight = game.JumpHeight;
            bool availableOnFall = game.CanDoubleJump && game.VerticalVelocity < 0f;
            bool second = game.TryJump(Vector3.zero);
            check(availableOnFall && second && NearJump(game.JumpHeight, fallingHeight)
                && game.VerticalVelocity > 0f && !game.CanDoubleJump
                && NearJump(ApexFromRise(game, motion), fallingHeight + motion.DoubleJumpApex),
                "Double-jump input inside the tuned window also reverses descent without a height snap");
            float secondLaunchSpeed = game.VerticalVelocity;
            game.PressJump(Vector3.zero);
            game.ReleaseJump(Vector3.zero);
            check(!game.TryJump(Vector3.zero) && !game.JumpHoldActive && !game.CanDoubleJump
                && NearJump(game.VerticalVelocity, secondLaunchSpeed) && NearJump(game.JumpHeight, fallingHeight),
                "A third press cannot restart the flight or open a ground charge while airborne");
            game.Simulate(Mathf.Sqrt(2f * motion.DoubleJumpApex / motion.RiseGravity), Vector3.zero);
            check(NearJump(game.JumpHeight, fallingHeight + motion.DoubleJumpApex) && NearJump(game.VerticalVelocity, 0f),
                "The second air arc reaches the configured extra height measured from its own launch position");
            game.Simulate(1.5f, Vector3.zero);
            check(!game.IsAirborne && game.JumpHeight == 0f && game.TryJump(Vector3.zero) && game.CanDoubleJump,
                "Landing after two jumps restores a new flight's second press");

            game.ResetTrial();
            game.TryJump(Vector3.zero);
            game.Simulate(motion.DoubleJumpWindow + .010f, Vector3.zero);
            check(game.IsAirborne && !game.CanDoubleJump && !game.TryJump(Vector3.zero),
                "The tuned second-jump window closes while the first hop is still airborne");
            game.PressJump(Vector3.zero);
            game.ReleaseJump(Vector3.zero);
            game.Simulate(motion.JumpDuration - motion.DoubleJumpWindow + .03f, Vector3.zero);
            check(!game.IsAirborne && !game.JumpHoldActive,
                "An input outside the double-jump window expires if it is also too early for the landing buffer");

            VerifyJumpChargeCleanup(game, check);
            VerifyJumpInputFrameRates(game, check);
            game.MotionSettings = previous;
            game.ResetTrial();
        }

        private static void VerifyJumpChargeCleanup(PracticeGame game, Action<bool, string> check)
        {
            game.ResetTrial();
            game.BeginChargedJump(Vector3.zero);
            game.Simulate(.28f, Vector3.zero);
            game.Interrupt();
            game.ReleaseChargedJump(Vector3.zero);
            game.Simulate(.55f, Vector3.zero);
            check(!game.IsAirborne && !game.JumpHoldActive && game.JumpCharge01 == 0f,
                "Interruption discards the held ground jump and a stale release cannot fire it");

            game.BeginChargedJump(Vector3.zero);
            game.Simulate(.32f, Vector3.zero);
            game.ResetTrial();
            game.ReleaseChargedJump(Vector3.zero);
            check(!game.IsAirborne && !game.JumpHoldActive && !game.CanDoubleJump && game.JumpCharge01 == 0f,
                "Reset clears jump charge and airborne eligibility before processing any old release");
        }

        private static void VerifyDoubleJumpFlip(PracticeGame game, Transform hero, Action<bool, string> check)
        {
            Transform body = hero.Find("Body");
            Transform soles = hero.Find("Left foot");
            var trail = hero.Find("Double jump air trail").GetComponent<LineRenderer>();
            game.ResetTrial();
            game.SimulateAimed(.02f, Vector3.zero, Vector3.forward);
            game.TryJump(Vector3.zero);
            game.SimulateAimed(.24f, Vector3.zero, Vector3.forward);
            check(body.up.y > .98f && !trail.enabled, "The first leap stays upright without a double-jump trail");
            float height = game.JumpHeight;
            Vector3 launchPose = body.localPosition;
            game.PressJump(Vector3.zero);
            check(Mathf.Abs(height - game.JumpHeight) < .001f && Vector3.Distance(launchPose, body.localPosition) < .002f
                && body.up.y > .98f, "Double jump begins at the existing height and pose");

            float angle = 0f;
            Vector3 lastUp = body.up;
            bool inverted = false, trailVisible = false;
            for (int frame = 0; frame < 30; frame++)
            {
                game.SimulateAimed(1f / 60f, Vector3.zero, Vector3.forward);
                angle += Vector3.SignedAngle(lastUp, body.up, Vector3.right);
                lastUp = body.up;
                inverted |= body.up.y < -.95f && soles.position.y > body.position.y;
                trailVisible |= trail.enabled;
            }
            check(inverted && angle > 353f && angle < 367f && body.up.y > .98f && game.IsAirborne && trailVisible && !trail.enabled,
                $"The rig tucks through one complete air flip ({angle:F1} degrees), then returns upright before contact");
            game.SimulateAimed(game.TimeToLand, Vector3.zero, Vector3.forward);
            check(!game.IsAirborne && game.JumpHeight == 0f && game.Landing01 > .95f
                && body.up.y > .96f && !trail.enabled, "The air flip blends into grounded foot contact and knee compression");

            game.ResetTrial();
            game.TryJump(Vector3.zero);
            game.Simulate(.075f, Vector3.zero);
            game.TryJump(Vector3.right);
            game.SimulateAimed(.12f, Vector3.zero, Vector3.left);
            check(Vector3.Dot(body.up, Vector3.right) > .65f, "Changing aim does not change the flip's world travel direction");
            game.SimulateAimed(.08f, Vector3.zero, Vector3.left);
            game.BeginPosePreview(0f);
            check(body.up.y > .98f && !trail.enabled, "Sword preview clears the live air flip and its trail");
            game.EndPosePreview();
            check(body.up.y < -.80f && trail.enabled && hero.up.y > .999f,
                "Exiting preview restores the air pose without tilting the combat root");
            game.ResetTrial();
            check(body.up.y > .98f && !trail.enabled, "Reset in the middle of the flip does not leave a rotated rig or trail");

            MovementSettings saved = game.MotionSettings;
            MovementSettings shortArc = saved;
            shortArc.DoubleJumpApex = MovementSettings.MinDoubleJumpApex;
            shortArc.RiseGravity = shortArc.FallGravity = 38f;
            game.MotionSettings = shortArc;
            game.TryJump(Vector3.zero);
            game.Simulate(.007f, Vector3.zero);
            game.TryJump(Vector3.zero);
            game.Simulate(game.TimeToLand * .84f, Vector3.zero);
            check(game.IsAirborne && body.up.y > .98f && !trail.enabled,
                "A minimum-height double jump unfurls before ground contact even at maximum gravity");
            game.MotionSettings = saved;

            game.SelectGun(GunKind.MachineGun);
            game.SetGunSettings(GunKind.MachineGun, GunSettings.Default(GunKind.MachineGun));
            game.ResetTrial();
            game.TryJump(Vector3.zero);
            game.Simulate(.22f, Vector3.zero);
            game.TryJump(Vector3.zero);
            Vector3 target = hero.position + hero.forward * 6f;
            game.SimulateGunInput(.20f, target, false, false, Vector3.zero, false, true);
            var art = hero.GetComponent<FighterArt>();
            GunAimSample beforeShot = game.CurrentGunAim;
            bool fired = game.TryFireGun(target);
            check(fired && Vector3.Distance(beforeShot.MuzzlePosition, art.GunMuzzlePosition) < .004f
                && Vector3.Angle(beforeShot.Axis, art.GunBarrelAxis) < .2f,
                "Shooting during inversion keeps the actual gun muzzle, barrel axis, and shot aligned");
            game.SelectMove(SwordMove.Horizontal);
            game.ResetTrial();
        }

        private static void VerifyJumpInputFrameRates(PracticeGame game, Action<bool, string> check)
        {
            var coarse = RunJumpSequence(game, 1);
            var fine = RunJumpSequence(game, 90);
            check(coarse.second && fine.second && coarse.landed && fine.landed
                && NearJump(coarse.charge, fine.charge) && NearJump(coarse.firstHeight, fine.firstHeight)
                && NearJump(coarse.secondHeight, fine.secondHeight) && NearJump(coarse.secondVelocity, fine.secondVelocity),
                "Large and small simulation steps agree at held charge, both airborne arcs, and final floor contact");
        }

        private static (float charge, float firstHeight, bool second, float secondHeight, float secondVelocity, bool landed)
            RunJumpSequence(PracticeGame game, int slices)
        {
            game.ResetTrial();
            game.BeginChargedJump(Vector3.zero);
            JumpSlices(game, .49f, slices);
            float charge = game.JumpCharge01;
            game.ReleaseChargedJump(Vector3.zero);
            JumpSlices(game, .29f, slices);
            float height = game.JumpHeight;
            game.PressJump(Vector3.zero);
            bool second = game.IsAirborne && !game.CanDoubleJump;
            game.ReleaseJump(Vector3.zero);
            JumpSlices(game, .47f, slices);
            float secondHeight = game.JumpHeight;
            float secondVelocity = game.VerticalVelocity;
            JumpSlices(game, 1.25f, slices);
            return (charge, height, second, secondHeight, secondVelocity, !game.IsAirborne && game.JumpHeight == 0f);
        }

        private static void JumpSlices(PracticeGame game, float seconds, int slices)
        {
            for (int i = 0; i < slices; i++) game.Simulate(seconds / slices, Vector3.zero);
        }

        private static float ApexFromRise(PracticeGame game, MovementSettings motion)
            => game.JumpHeight + game.VerticalVelocity * game.VerticalVelocity / (2f * motion.RiseGravity);

        private static bool NearJump(float actual, float expected) => Mathf.Abs(actual - expected) < .004f;

        private static void VerifyPersistence(PracticeGame game, Action<bool, string> check)
        {
            game.SelectMove(SwordMove.Thrust);
            SlashSettings skill = game.Settings;
            skill.Windup = .325f;
            skill.Damage = 39;
            skill.WindupMobility = 0f;
            skill.LightStepDistance = -.80f;
            skill.UseDefaultFullChargeStep = false;
            skill.FullChargeStepDistance = 0f;
            game.Settings = skill;
            MovementSettings motion = game.MotionSettings;
            motion.WalkBraking = 74f;
            motion.JumpApex = .72f;
            motion.DoubleJumpApex = .99f;
            motion.DoubleJumpWindow = .47f;
            motion.JumpChargeSeconds = .67f;
            motion.ChargedJumpApex = 2.40f;
            game.MotionSettings = motion;
            var spin = game.SettingsFor(SwordMove.Spin);
            spin.Radius = 3.25f;
            game.SetMoveSettings(SwordMove.Spin, spin);
            var pistol = GunSettings.Default(GunKind.Pistol);
            pistol.BulletSpeed = 43f;
            pistol.MagazineSize = 12;
            pistol.ArcHeight = 0f;
            pistol.SpreadDegrees = 23f;
            pistol.AimHalfLife = .072f;
            pistol.HeatPerShot = 0f;
            pistol.RecoilDistance = .22f;
            game.SetGunSettings(GunKind.Pistol, pistol);
            var machine = GunSettings.Default(GunKind.MachineGun);
            machine.RecoilDistance = 0f;
            machine.HipBurstStability = .23f;
            machine.AimBurstStability = .93f;
            game.SetGunSettings(GunKind.MachineGun, machine);
            string export = game.ExportSettingsJson();
            var current = PracticeGame.DecodeSettings(export, null, SlashSettings.Default);
            var saved = current.Get(SwordMove.Thrust);
            check(Mathf.Approximately(saved.WindupMobility, 0f) && Mathf.Approximately(saved.LightStepDistance, -.80f) &&
                !saved.UseDefaultFullChargeStep && saved.FullChargeStepDistance == 0f &&
                Mathf.Approximately(current.Motion.WalkBraking, 74f), "Current saves preserve an explicit zero mobility, thrust step and edited braking");
            check(NearJump(current.Motion.DoubleJumpApex, .99f) && NearJump(current.Motion.DoubleJumpWindow, .47f)
                && NearJump(current.Motion.JumpChargeSeconds, .67f) && NearJump(current.Motion.ChargedJumpApex, 2.40f),
                "Current save roundtrip preserves independently tuned double-jump and hold-jump values");

            var oldMotionSave = JsonUtility.FromJson<PracticeSettingsData>(export);
            oldMotionSave.Version = 8;
            string oldMotionJson = JsonUtility.ToJson(oldMotionSave);
            foreach (string field in new[] { "DoubleJumpApex", "DoubleJumpWindow", "JumpChargeSeconds", "ChargedJumpApex" })
                oldMotionJson = Regex.Replace(oldMotionJson, ",\"" + field + "\":[^,}]+", string.Empty);
            MovementSettings migratedMotion = PracticeGame.DecodeSettings(oldMotionJson, null, SlashSettings.Default).Motion;
            MovementSettings motionDefaults = MovementSettings.Default;
            check(NearJump(migratedMotion.JumpApex, .72f) && NearJump(migratedMotion.WalkBraking, 74f)
                && NearJump(migratedMotion.DoubleJumpApex, motionDefaults.DoubleJumpApex)
                && NearJump(migratedMotion.DoubleJumpWindow, motionDefaults.DoubleJumpWindow)
                && NearJump(migratedMotion.JumpChargeSeconds, motionDefaults.JumpChargeSeconds)
                && NearJump(migratedMotion.ChargedJumpApex, motionDefaults.ChargedJumpApex),
                "V8 JSON missing only the new jump fields preserves existing motion and fills the four jump defaults");
            var savedPistol = current.GetGun(GunKind.Pistol);
            check(savedPistol.MagazineSize == 12 && Mathf.Approximately(savedPistol.BulletSpeed, 43f) &&
                Mathf.Approximately(savedPistol.ArcHeight, 0f) && Mathf.Approximately(savedPistol.SpreadDegrees, 23f) &&
                Mathf.Approximately(savedPistol.AimHalfLife, .072f) && savedPistol.HeatPerShot == 0f &&
                Mathf.Approximately(savedPistol.RecoilDistance, .22f) && current.MachineGun.RecoilDistance == 0f &&
                Mathf.Approximately(current.MachineGun.HipBurstStability, .23f) && Mathf.Approximately(current.MachineGun.AimBurstStability, .93f) &&
                current.GetGun(GunKind.MachineGun).MagazineSize == GunSettings.Default(GunKind.MachineGun).MagazineSize,
                "Current saves keep independent weapon settings including explicit zero heat and push");

            var handlingSave = JsonUtility.FromJson<PracticeSettingsData>(export);
            handlingSave.Version = 6;
            handlingSave.MachineGun.AimRecoilYaw = 5f;
            handlingSave.MachineGun.HipRecoilYaw = 14f;
            handlingSave.Pistol.AimRecoilYaw = 0f;
            handlingSave.Pistol.HeatHalfLife = .15f;
            var upgradedHandling = PracticeGame.DecodeSettings(JsonUtility.ToJson(handlingSave), null, SlashSettings.Default);
            check(upgradedHandling.MachineGun.AimRecoilYaw == GunSettings.Default(GunKind.MachineGun).AimRecoilYaw &&
                upgradedHandling.MachineGun.HipRecoilYaw == 14f && upgradedHandling.Pistol.AimRecoilYaw == 0f &&
                upgradedHandling.Pistol.HeatHalfLife == GunSettings.Default(GunKind.Pistol).HeatHalfLife,
                "V6 upgrades former recoil presets and retains custom angles including zero");

            var legacy = JsonUtility.FromJson<PracticeSettingsData>(export);
            legacy.Version = 7;
            legacy.Thrust.StepDistance = .45f;
            legacy.Pistol.MaxPushSpeed = 0f;
            legacy.MachineGun.MaxPushSpeed = .75f;
            legacy.MachineGun.PushThreshold = .60f;
            var migrated = PracticeGame.DecodeSettings(JsonUtility.ToJson(legacy), null, SlashSettings.Default);
            check(migrated.Thrust.LightStepDistance == 0f && migrated.Thrust.UseDefaultFullChargeStep &&
                migrated.Vertical.UseDefaultFullChargeStep && migrated.Pistol.RecoilDistance == 0f &&
                migrated.MachineGun.RecoilDistance < 0f && migrated.MachineGun.PushThreshold == 0f &&
                migrated.MachineGun.HipBurstStability == 0f && migrated.MachineGun.AimBurstStability == 0f,
                "V7 factory travel becomes range-linked and disabled or default gun recoil migrates independently");
            legacy.Thrust.StepDistance = .90f;
            legacy.MachineGun.PushThreshold = .82f;
            migrated = PracticeGame.DecodeSettings(JsonUtility.ToJson(legacy), null, SlashSettings.Default);
            check(Mathf.Approximately(migrated.Thrust.LightStepDistance, .90f) &&
                Mathf.Approximately(migrated.MachineGun.PushThreshold, .82f),
                "V7 preserves a customized thrust step and a customized machine gun heat gate");

            var oldGuns = DecodeAtVersion(export, 5);
            var migratedPistol = oldGuns.GetGun(GunKind.Pistol);
            var migratedMachine = oldGuns.GetGun(GunKind.MachineGun);
            check(oldGuns.Version == PracticeSettingsData.FormatVersion && migratedPistol.MagazineSize == 12 &&
                Mathf.Approximately(migratedPistol.BulletSpeed, 43f) && Mathf.Approximately(migratedPistol.SpreadDegrees, 23f) &&
                Mathf.Approximately(migratedPistol.AimHalfLife, .032f) && Mathf.Approximately(migratedMachine.AimHalfLife, .055f) &&
                Mathf.Approximately(migratedPistol.HeatPerShot, .26f) && Mathf.Approximately(migratedMachine.HeatPerShot, .15f) &&
                Mathf.Approximately(oldGuns.Get(SwordMove.Spin).Radius, 3.25f) &&
                Mathf.Approximately(oldGuns.Motion.WalkBraking, 74f),
                "V5 migration keeps guns, sword techniques and movement while supplying per-weapon handling defaults");

            var v4 = DecodeAtVersion(export, 4);
            check(Mathf.Approximately(v4.Get(SwordMove.Spin).Radius, 3.25f) &&
                v4.GetGun(GunKind.Pistol).MagazineSize == GunSettings.Default(GunKind.Pistol).MagazineSize &&
                v4.GetGun(GunKind.MachineGun).MagazineSize == GunSettings.Default(GunKind.MachineGun).MagazineSize,
                "V4 preserves the fifth sword profile and supplies default settings for both guns");

            var v2 = DecodeAtVersion(export, 2);
            var upgraded = v2.Get(SwordMove.Thrust);
            check(Mathf.Approximately(upgraded.Windup, .325f) && upgraded.Damage == 39 &&
                Mathf.Approximately(upgraded.WindupMobility, .75f) && upgraded.LightStepDistance == 0f && upgraded.UseDefaultFullChargeStep &&
                Mathf.Approximately(v2.Motion.WalkBraking, MovementSettings.Default.WalkBraking),
                "V2 keeps independent timing and damage while receiving default movement and thrust settings");
            game.RestoreGunDefaults(GunKind.Pistol);
            game.RestoreGunDefaults(GunKind.MachineGun);
        }

        private static PracticeSettingsData DecodeAtVersion(string json, int version)
        {
            var saved = JsonUtility.FromJson<PracticeSettingsData>(json);
            saved.Version = version;
            return PracticeGame.DecodeSettings(JsonUtility.ToJson(saved), null, SlashSettings.Default);
        }

        internal static IEnumerator Record(PracticeGame game, Transform hero, Transform target, Action<int> capture)
        {
            const float dt = 1f / 24f;
            game.SelectMove(SwordMove.Horizontal);
            game.SetMonstersEnabled(false);
            game.ResetTrial();
            game.ShowSector = false;
            bool slash = false;
            bool charge = false;
            bool fullSprint = false;
            bool jump = false;
            bool wave = false;
            bool waveHit = false;
            int healthBeforeWave = 0;
            for (int f = 0; f < 135; f++)
            {
                Vector3 inward = target.position - hero.position;
                inward.y = 0f;
                Vector3 aim = inward.normalized;
                Vector3 tangent = Vector3.Cross(Vector3.up, aim);
                bool orbiting = f < 105;
                bool sprint = (f >= 24 && f < 50) || (f >= 52 && f < 105);
                float correctRadius = Mathf.Clamp((inward.magnitude - 1.70f) * 1.25f, -.65f, .65f);
                Vector3 input = orbiting ? (tangent + aim * correctRadius).normalized : Vector3.zero;
                if (f == 31)
                    slash = game.TryCast(aim);
                if (f == 52)
                {
                    game.SelectMove(SwordMove.Wave);
                    charge = game.BeginCharge();
                }
                if (f == 85)
                    jump = game.TryJump(input);
                if (f == 88)
                {
                    healthBeforeWave = game.Health;
                    wave = game.IsAirborne && game.ReleaseCharge(aim);
                }

                game.SimulateAimed(dt, input, aim, sprint);
                fullSprint |= game.ActionState == FighterAction.FullyCharged && game.IsSprinting;
                waveHit |= wave && game.Health < healthBeforeWave;
                yield return new WaitForEndOfFrame();
                capture(f);
            }

            if (!slash || !charge || !fullSprint || !jump || !wave || !waveHit)
                throw new InvalidOperationException($"Motor footage missed a beat: slash={slash}, charge={charge}, charged run={fullSprint}, jump={jump}, release={wave}, hit={waveHit}");
        }
    }
}
