using System;
using UnityEngine;

namespace BladeLab
{
    [Serializable]
    public struct CharacterTuning
    {
        public bool Configured, StartExploring;
        public float WalkAcceleration, RunAcceleration, Stop, Air, WalkDrag, RunDrag, CombatWalkDrag, CombatRunDrag;
        public float ExploreGrace, CombatGrace, ExploreBuffer, CombatBuffer, ShortJump;
        public float Step, Slope, VaultRatio, Lean, CombatLean, CameraDistance, DeadZone, TurnRate;

        public static CharacterTuning Default => new CharacterTuning
        {
            Configured = true, WalkAcceleration = 25, RunAcceleration = 32, Stop = 38, Air = .65f,
            WalkDrag = 32, RunDrag = 20, CombatWalkDrag = 48, CombatRunDrag = 40,
            ExploreGrace = .15f, CombatGrace = .12f, ExploreBuffer = .15f, CombatBuffer = .1f,
            ShortJump = .35f, Step = .3f, Slope = 45, VaultRatio = .65f,
            Lean = 15, CombatLean = 8, CameraDistance = 4.5f, DeadZone = .65f, TurnRate = 720
        };

        public CharacterTuning Validated()
        {
            if (!Configured) return Default;
            var d = Default;
            float F(float x, float fallback, float lo = 1, float hi = 150) => SlashSettings.ClampFinite(x,lo,hi,fallback);
            WalkAcceleration = F(WalkAcceleration,d.WalkAcceleration);
            RunAcceleration = F(RunAcceleration,d.RunAcceleration);
            Stop = F(Stop,d.Stop);
            Air = F(Air,d.Air,0,1);
            WalkDrag = F(WalkDrag,d.WalkDrag);
            RunDrag = F(RunDrag,d.RunDrag);
            CombatWalkDrag = F(CombatWalkDrag,d.CombatWalkDrag);
            CombatRunDrag = F(CombatRunDrag,d.CombatRunDrag);
            ExploreGrace = F(ExploreGrace,d.ExploreGrace,0,.4f);
            CombatGrace = F(CombatGrace,d.CombatGrace,0,.4f);
            ExploreBuffer = F(ExploreBuffer,d.ExploreBuffer,0,.4f);
            CombatBuffer = F(CombatBuffer,d.CombatBuffer,0,.4f);
            ShortJump = F(ShortJump,d.ShortJump,.05f,1.6f);
            Step = F(Step,d.Step,.02f,.6f);
            Slope = F(Slope,d.Slope,5,65);
            VaultRatio = F(VaultRatio,d.VaultRatio,.2f,.85f);
            Lean = F(Lean,d.Lean,0,30);
            CombatLean = F(CombatLean,d.CombatLean,0,30);
            CameraDistance = F(CameraDistance,d.CameraDistance,1,12);
            DeadZone = F(DeadZone,d.DeadZone,0,2);
            TurnRate = F(TurnRate,d.TurnRate,60,1600);
            return this;
        }
    }

    public static class CharacterMotor
    {
        // Integrate the ramp and the constant part separately, including a reversal inside a slice.
        static float Approach(ref float v, float goal, float rate, float dt)
        {
            if (rate <= 0) return v * dt;
            float ramp = Mathf.Min(dt, Mathf.Abs(goal-v)/rate);
            float old = v;
            v = Mathf.MoveTowards(v, goal, rate * dt);
            return (old + v) * (.5f * ramp) + v * (dt-ramp);
        }

        public static Vector3 Brake(ref Vector3 velocity, float dt, float braking, float friction)
        {
            Vector3 direction = velocity.normalized;
            float speed = velocity.magnitude;
            if (friction < .001f)
            {
                float distance=Approach(ref speed,0,braking,dt);
                velocity=direction*speed;
                return direction*distance;
            }

            double untilStop = Math.Log(1d + friction * speed / braking) / friction;
            double elapsed = Math.Min(dt, untilStop);
            double frictionOffset = (double)braking / friction;
            double after = Math.Max(0d, (speed + frictionOffset) * Math.Exp(-friction * elapsed) - frictionOffset);
            velocity = direction * (float)after;
            return direction * (float)Math.Max(0d, (speed - after - braking * elapsed) / friction);
        }

        public static Vector3 Steer(ref Vector3 velocity, Vector3 target, float acceleration, float brake, float drag, float dt)
        {
            if (dt <= 0) return Vector3.zero;
            if (target.sqrMagnitude < 1e-8f)
            {
                var dir = velocity.normalized;
                float speed = velocity.magnitude;
                float travel = Approach(ref speed, 0, brake, dt);
                velocity = speed * dir;
                return travel * dir;
            }
            Vector3 axis = target.normalized;
            float forward = Vector3.Dot(velocity, axis);
            Vector3 side = velocity - axis * forward;
            float slip = side.magnitude;
            Vector3 across = side.normalized;
            float distance = 0, time = dt;
            if (forward < 0 && brake > 0)
            {
                float stop = Mathf.Min(dt, -forward / (brake * 60f/52f));
                distance = Approach(ref forward,0,brake * 60f/52f,stop);
                time -= stop;
            }
            float desired = target.magnitude;
            distance += Approach(ref forward,desired,forward > desired ? brake : acceleration,time);
            float drift = Approach(ref slip,0,drag,dt);
            velocity = axis * forward + across * slip;
            return axis * distance + across * drift;
        }

        public static float Grade(Vector3 input, Vector3 normal)
        {
            float slope = Vector3.Dot(input.normalized, normal);
            return Mathf.Clamp(1 + slope * .34f, .72f, 1.23f);
        }
    }
}
