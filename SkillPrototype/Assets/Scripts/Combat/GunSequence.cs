using System.Collections.Generic;
using UnityEngine;

namespace BladeLab
{
    public enum GunPreviewGait { Standing, SideWalk, SideRun, Backward }
    public enum GunPreviewMode { Single, Burst, Reload }

    [System.Serializable]
    public struct GunPreviewOptions
    {
        public GunPreviewGait Gait;
        public GunPreviewMode Mode;
        public int Side, StartAmmo;
        public bool Aim;
    }

    public readonly struct GunSequenceMark
    {
        public readonly float Time;
        public readonly string Label;

        public GunSequenceMark(float time, string label)
        {
            Time = time;
            Label = label;
        }
    }

    // The two players of this score are the isolated timeline character and the live training character.
    // Times specify trigger edges. Flight, recoil, ammo and reload completion still belong to PracticeGame.
    public sealed class GunSequence
    {
        private const float Tick = 1f / 120f;
        private readonly List<float> shots = new List<float>(6);
        private readonly List<GunSequenceMark> marks = new List<GunSequenceMark>();
        private readonly GunKind gun;
        private Vector3 movement;
        private readonly bool reloadAtStart;

        public GunPreviewOptions Options { get; }
        public float Duration { get; }
        public IReadOnlyList<float> ShotTimes => shots;
        public IReadOnlyList<GunSequenceMark> Marks => marks;

        public GunSequence(GunPreviewOptions options, GunSettings settings, GunKind gun)
        {
            this.gun = gun;
            bool reloadOnly = options.Mode == GunPreviewMode.Reload;
            options.StartAmmo = Mathf.Clamp(options.StartAmmo, 0, settings.MagazineSize - (reloadOnly ? 1 : 0));
            options.Side = options.Side < 0 ? -1 : 1;
            Options = options;
            float t = 0f;
            int ammo = options.StartAmmo;
            reloadAtStart = reloadOnly || ammo == 0;
            if (reloadAtStart)
            {
                t = AddReload(0f, settings.ReloadSeconds);
                ammo = settings.MagazineSize;
            }
            if (!reloadOnly)
            {
                int count = options.Mode == GunPreviewMode.Single ? 1 : 6;
                for (int i = 0; i < count; i++)
                {
                    shots.Add(t);
                    marks.Add(new GunSequenceMark(t, $"第 {i + 1} 发"));
                    ammo -= Mathf.Min(ammo, settings.BulletsPerShot);
                    float ready = t + settings.FireInterval;
                    if (ammo == 0)
                    {
                        t = AddReload(t, settings.ReloadSeconds);
                        ready = Mathf.Max(ready, t);
                        ammo = settings.MagazineSize;
                    }
                    if (i + 1 < count) t = ready;
                }
                float last = shots[shots.Count - 1];
                float recovery = FighterArt.GunKickReturnSeconds(gun);
                marks.Add(new GunSequenceMark(last + FighterArt.GunKickPeakSeconds(gun), "后坐峰值"));
                marks.Add(new GunSequenceMark(last + recovery, "收枪回稳"));
                t = Mathf.Max(t, last + recovery * 2f);
            }
            marks.Sort((a, b) => a.Time.CompareTo(b.Time));
            Duration = t;
        }

        private float AddReload(float start, float seconds)
        {
            marks.Add(new GunSequenceMark(start, "开始换弹"));
            marks.Add(new GunSequenceMark(start + .20f * seconds, "旧匣脱离"));
            marks.Add(new GunSequenceMark(start + .77f * seconds, "新匣入位"));
            marks.Add(new GunSequenceMark(start + .93f * seconds, "重新握稳"));
            marks.Add(new GunSequenceMark(start + seconds, "装填完成"));
            return start + seconds;
        }

        internal void Prepare(PracticeGame game, Vector3 start, Quaternion facing, Vector3 target, GunSequenceSeed seed,
            bool liveTrial = false)
        {
            movement = Options.Gait == GunPreviewGait.Backward ? facing * Vector3.back
                : Options.Gait == GunPreviewGait.Standing ? Vector3.zero : facing * (Vector3.right * Options.Side);
            game.PrepareGunSequence(gun, start, facing, target, movement, Options, seed, liveTrial);
        }

        internal void PlayTo(PracticeGame game, Vector3 target, ref float cursor, float end)
        {
            end = Mathf.Clamp(end, 0f, Duration);
            if (end < cursor) return; // Seeking backwards starts from Prepare and a fresh cursor.
            int index = 0;
            while (index < shots.Count && shots[index] <= cursor + .0000002f) index++;
            if (cursor < 0f)
            {
                cursor = 0f;
                if (reloadAtStart) game.ReportWorkbenchGunInput(game.TryReloadGun(), true);
            }
            while (true)
            {
                if (index < shots.Count && shots[index] <= cursor + .0000002f && shots[index] <= end + .0000002f)
                {
                    game.ReportWorkbenchGunInput(game.TryFireGun(target), false);
                    index++;
                    continue;
                }
                if (cursor >= end) break;
                float next = Mathf.Min(Duration, (Mathf.Floor(cursor / Tick + .0001f) + 1f) * Tick);
                if (index < shots.Count) next = Mathf.Min(next, shots[index]);
                foreach (var mark in marks)
                    if (mark.Time > cursor + .0000002f) { next = Mathf.Min(next, mark.Time); break; }
                // Partial render frames must not alter later foot plants, heat or projectile origins.
                if (next > end + .0000002f || next <= cursor) break;
                SampleMotion(game, target, next - cursor);
                cursor = next;
            }
        }

        internal void SampleMotion(PracticeGame game, Vector3 target, float dt)
        {
            game.SimulateGunInput(dt, target, false, false, movement, Options.Gait == GunPreviewGait.SideRun, Options.Aim);
        }
    }
}
