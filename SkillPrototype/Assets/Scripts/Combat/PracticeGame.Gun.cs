using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem.Controls;
using UnityEngine.Rendering;

namespace BladeLab
{
    public sealed partial class PracticeGame
    {
        private const int NoGunContact = -2;
        private const int DummyGunContact = -1;
        private const int PreviewNodes = 33;
        private readonly GunCycleState[] gunCycles = new GunCycleState[3];
        private readonly GunHandlingState[] gunHandling = new GunHandlingState[3];
        private readonly List<GunProjectile> gunProjectiles = new List<GunProjectile>(24);
        private readonly Stack<GunShotArt> pistolViews = new Stack<GunShotArt>();
        private readonly Stack<GunShotArt> machineViews = new Stack<GunShotArt>();
        private readonly Vector3[] gunPreviewPoints = new Vector3[PreviewNodes];
        private int gunShotCount;
        private bool gunPointerCapture;
        private bool gunAimCapture;
        private bool gunAimHeld;
        private bool gunTriggerHeld;
        private Vector3 gunAimPoint;
        private bool gunHasAimPoint;
        private LineRenderer gunPreview;
        private Material gunPreviewMaterial;
        private Vector3 gunActiveAcceleration;
        private LineRenderer gunShotMarker;

        public GunKind SelectedGun { get; private set; }
        public GunSettings SelectedGunSettings => GunSettingsFor(SelectedGun);
        public int GunAmmo => CurrentGunCycle.Ammo;
        public int GunShotCount => gunShotCount;
        public int GunProjectileCount
        {
            get
            {
                int count = 0;
                foreach (GunProjectile shot in gunProjectiles)
                    if (shot.Flying) count++;
                return count;
            }
        }
        public GunCycleState CurrentGunCycle => gunCycles[(int)SelectedGun];
        public GunHandlingState CurrentGunHandling => gunHandling[(int)SelectedGun];
        public bool IsReloading => CurrentGunCycle.IsReloading;
        public float ReloadRemaining => CurrentGunCycle.ReloadRemaining;
        public float ReloadTotal => CurrentGunCycle.ReloadTotal;
        public float ReloadProgress01 => CurrentGunCycle.ReloadProgress01;
        public float GunFireCooldown => CurrentGunCycle.FireCooldown;
        public bool IsGunAiming => gunAimHeld && SelectedGun != GunKind.None;
        public float GunAimHeat => CurrentGunHandling.Heat;
        public Vector3 GunPushVelocity => CurrentGunHandling.PushVelocity;
        public float GunRecoilTravel { get; private set; }
        public bool HasLastGunShotAim { get; private set; }
        public GunAimSample LastGunShotAim { get; private set; }
        public GunAimSample CurrentGunAim => SelectedGun == GunKind.None || fighter == null ? default
            : HasLastGunShotAim && CurrentGunHandling.Time == LastGunShotAim.Time ? LastGunShotAim
            : SampleLiveGunAim();

        private GunAimSample SampleLiveGunAim()
        {
            GunSettings tuning = SelectedGunSettings;
            Vector3 target = ResolveGunAim();
            GunAimSample aim = SampleGunAim(SelectedGun, tuning, CurrentGunHandling, fighter.position, target,
                GunLocalVelocity(motorVelocity), GunLocalVelocity(gunActiveAcceleration), GaitPhase);
            AirFlipPose flip = CurrentAirFlip;
            if (!flip.Active) return aim;

            // Carry the grip around with the body. The weapon remains aimed along its firing axis.
            Quaternion barrel = Quaternion.LookRotation(aim.Axis, Mathf.Abs(aim.Axis.y) > .99f ? Vector3.right : Vector3.up);
            Vector3 offset = barrel * fighterArt.GunGripToMuzzle(SelectedGun);
            Vector3 wrist = fighter.InverseTransformPoint(aim.MuzzlePosition - offset);
            Vector3 muzzle = fighter.TransformPoint(flip.Point(wrist)) + offset;
            Vector3 toCursor = Ground(target - muzzle);
            float error = toCursor.sqrMagnitude > AimDeadZone * AimDeadZone
                ? Vector3.SignedAngle(toCursor, aim.GroundDirection, Vector3.up) : 0f;
            return new GunAimSample(aim.Time, error, aim.Heat, new GunTrajectory(muzzle, aim.GroundDirection, tuning.Range, tuning.ArcHeight));
        }

        public void SelectGun(GunKind gun)
        {
            if (gun < GunKind.None || gun > GunKind.MachineGun || gun == SelectedGun)
                return;

            ForgetSwordInput();
            CancelGunTrial();
            if (fighter != null)
                EndPosePreview();
            CancelGunUse();
            gunHasAimPoint = false;
            gunActiveAcceleration = Vector3.zero;
            HasLastGunShotAim = false;
            SelectedGun = gun;

            if (gun != GunKind.None && IsCasting) EndCast("切换武器");
            if (gun != GunKind.None && IsCharging) CancelCharge();
            ClearBufferedInput();
            if (fighter != null)
            {
                gunHandling[(int)gun].BaseYaw = fighter.eulerAngles.y;
                fighterArt.ResetGunFootwork();
                Pose(lastMoveAmount, 0f);
            }
        }

        internal bool TestGunShot()
        {
            EndPosePreview();
            Paused = false;
            return TryFireGun(MonstersEnabled ? ResolveGunAim() : Ground(dummy.position));
        }

        public bool TryFireGun(Vector3 worldAimPoint)
        {
            SetGunAimInput(worldAimPoint, gunAimHeld);
            if (!CanUseGun() || IsReloading || GunFireCooldown > .000001f)
                return false;

            if (GunAmmo == 0)
            {
                TryReloadGun();
                return false;
            }

            GunSettings settings = SelectedGunSettings;
            GunAimSample launch = CurrentGunAim;
            int index = (int)SelectedGun;
            int count = gunCycles[index].TakeVolley(settings);
            if (count == 0) return false;

            LastGunShotAim = launch;
            HasLastGunShotAim = true;
            gunShotCount++;
            for (int pellet = 0; pellet < count; pellet++)
            {
                GunTrajectory path = launch.Pellet(pellet, count, settings);
                gunProjectiles.Add(new GunProjectile(AcquireGunView(SelectedGun), SelectedGun, path, settings, gunShotCount));
            }
            gunHandling[index].AddShot(settings, launch.GroundDirection, !IsAirborne);
            PlayCombatAudio(SelectedGun == GunKind.Pistol ? CombatCue.PistolShot : CombatCue.MachineShot,
                launch.MuzzlePosition);
            AddEvent($"{GunKinds.Label(SelectedGun)}开火 · 弹匣 {GunAmmo}/{settings.MagazineSize}");
            if (IsReloading) LogGunReload();
            Pose(lastMoveAmount, 0f);
            return true;
        }

        public bool TryReloadGun()
        {
            if (!CanUseGun() || !gunCycles[(int)SelectedGun].BeginReload(SelectedGunSettings))
                return false;

            LogGunReload();
            Pose(lastMoveAmount, 0f);
            return true;
        }

        public void SimulateGunInput(float dt, Vector3 worldAimPoint, bool triggerHeld, bool triggerPressed = false)
        {
            SimulateGunInput(dt, worldAimPoint, triggerHeld, triggerPressed, Vector3.zero, false, false);
        }

        public void SimulateGunInput(float dt, Vector3 worldAimPoint, bool triggerHeld, bool triggerPressed,
            Vector3 movement, bool sprint, bool aiming)
        {
            if (fighter == null || SelectedGun == GunKind.None || IsPosePreview)
                return;

            SetGunAimInput(worldAimPoint, aiming);
            SetGunInput(worldAimPoint, triggerHeld, triggerPressed);
            Advance(dt, movement, false, sprint);
            gunTriggerHeld = false;
        }

        public bool TryGetGunProjectilePosition(out Vector3 position)
        {
            foreach (GunProjectile projectile in gunProjectiles)
            {
                if (!projectile.Flying) continue;
                position = projectile.Position;
                return true;
            }
            position = Vector3.zero;
            return false;
        }

        private bool CanUseGun()
        {
            return fighter != null && SelectedGun != GunKind.None && PlayerHealth > 0 && !IsPosePreview
                && ActionState == FighterAction.Free && !IsStunned;
        }

        private void LogGunReload()
        {
            AddEvent($"{GunKinds.Label(SelectedGun)}换弹 · {Milliseconds(ReloadTotal)} ms");
        }

        private void ReadGunPointers(ButtonControl fire, ButtonControl aimButton, bool allowed, bool hasAim, Vector3 aim)
        {
            if (!Held(fire))
                gunPointerCapture = false;
            if (Pressed(fire))
                gunPointerCapture = allowed && !Paused;
            if (!Held(aimButton))
                gunAimCapture = false;
            if (Pressed(aimButton))
                gunAimCapture = allowed && !Paused;
            gunAimHeld = gunAimCapture && Held(aimButton);

            if (hasAim)
            {
                gunAimPoint = Ground(fighter.position) + aim;
                gunHasAimPoint = true;
            }
            if (Paused || !allowed || !gunPointerCapture || !Held(fire))
                gunTriggerHeld = false;
        }

        private void ReadGunInput(ButtonControl fire, bool allowed, bool reload)
        {
            if (reload) TryReloadGun();
            gunTriggerHeld = allowed && gunPointerCapture && Held(fire);
            if (allowed && gunPointerCapture && Pressed(fire)) TryFireGun(ResolveGunAim());
            else TryFireHeldGun();
        }

        private void SetGunInput(Vector3 aim, bool held, bool pressed)
        {
            gunAimPoint = aim;
            gunHasAimPoint = true;
            gunTriggerHeld = held;
            if (pressed) TryFireGun(aim);
            else TryFireHeldGun();
        }

        private void TryFireHeldGun()
        {
            if (gunTriggerHeld && SelectedGun == GunKind.MachineGun)
                TryFireGun(ResolveGunAim());
        }

        private void TickGunClocks(float dt)
        {
            for (int index = (int)GunKind.Pistol; index <= (int)GunKind.MachineGun; index++)
            {
                GunKind kind = (GunKind)index;
                bool reloading = gunCycles[index].IsReloading;
                float before = gunCycles[index].ReloadProgress01;
                bool finished = gunCycles[index].Advance(dt, GunSettingsFor(kind).MagazineSize);
                if (kind != SelectedGun || !reloading) continue;
                PlayReloadFoley(kind, before, finished ? 1f : gunCycles[index].ReloadProgress01);
                if (finished) AddEvent($"{GunKinds.Label(kind)}换弹完成 · 弹匣 {GunAmmo}");
            }
        }

        private void CancelGunUse()
        {
            if (IsReloading)
                AddEvent($"{GunKinds.Label(SelectedGun)}换弹取消");
            gunCycles[(int)SelectedGun].CancelReload();
            ClearGunInput();
        }

        private void ResetGunCombat()
        {
            CancelGunUse();
            gunHasAimPoint = false;
            gunActiveAcceleration = Vector3.zero;
            GunRecoilTravel = 0f;
            HasLastGunShotAim = false;
            LastGunShotAim = default;
            gunShotCount = 0;
            foreach (GunProjectile shot in gunProjectiles)
                RecycleGunView(shot);
            gunProjectiles.Clear();
            for (int index = (int)GunKind.Pistol; index <= (int)GunKind.MachineGun; index++)
            {
                gunCycles[index].Reset(GunSettingsFor((GunKind)index).MagazineSize);
                gunHandling[index].Reset(fighter.eulerAngles.y, (GunKind)index);
            }
            fighterArt.ResetGunFootwork();
        }

        private void ClampGunAmmo(GunKind kind, int capacity)
        {
            gunCycles[(int)kind].Ammo = Mathf.Min(gunCycles[(int)kind].Ammo, capacity);
        }

        private void SyncGunPose()
        {
            bool equipped = SelectedGun != GunKind.None && !IsPosePreview;
            GunHandlingState handling = CurrentGunHandling;
            GunAimSample aim = equipped ? CurrentGunAim : default;
            fighterArt.SetGun(equipped, new GunPoseSample(SelectedGun, handling.Flash, ReloadProgress01, IsReloading,
                handling.AimWeight, handling.Heat, handling.VisualKick, aim.MuzzlePosition, aim.Axis, equipped));
        }

        private Vector3 ResolveGunAim()
        {
            if (gunHasAimPoint) return gunAimPoint;
            Vector3 muzzleOffset = SampleLocalMuzzle(SelectedGun, CurrentGunHandling);
            return Ground(fighter.position + fighter.rotation * muzzleOffset) + fighter.forward * SelectedGunSettings.Range;
        }

        private void UpdateGunPreview()
        {
            bool visible = IsGunAiming && !IsReloading && !IsPosePreview && PlayerHealth > 0 && !IsStunned && !IsRolling;
            if (!visible)
            {
                if (gunPreview != null) gunPreview.enabled = false;
                if (gunShotMarker != null) gunShotMarker.enabled = false;
                return;
            }

            if (gunPreview == null)
            {
                gunPreviewMaterial = new Material(Resources.Load<Shader>("PracticeSector"));
                gunPreviewMaterial.color = new Color(.55f, .89f, 1f, .58f);
                gunPreview = NewGunLine("Gun trajectory preview", PreviewNodes);
            }

            GunTrajectory path = CurrentGunAim.Trajectory;
            ClosestGunTarget(path, 0f, path.Range, out float visibleRange);
            gunPreviewPoints[0] = path.Position(0f);
            gunPreviewPoints[1] = path.Position(Mathf.Min(.002f, visibleRange * .01f));
            for (int i = 2; i < PreviewNodes; i++)
                gunPreviewPoints[i] = path.Position(visibleRange * (i - 1) / (PreviewNodes - 2));
            gunPreview.SetPositions(gunPreviewPoints);
            gunPreview.enabled = true;

            if (Paused && HasLastGunShotAim)
            {
                if (gunShotMarker == null)
                {
                    gunShotMarker = NewGunLine("Last gun shot sample", 3);
                    var tint = new MaterialPropertyBlock();
                    tint.SetColor("_Color", new Color(1f, .64f, .24f, .85f));
                    gunShotMarker.SetPropertyBlock(tint);
                }
                GunTrajectory last = LastGunShotAim.Trajectory;
                gunShotMarker.SetPosition(0, last.Position(0f));
                gunShotMarker.SetPosition(1, last.Position(.14f));
                gunShotMarker.SetPosition(2, last.Position(.65f));
                gunShotMarker.enabled = true;
            }
            else if (gunShotMarker != null)
                gunShotMarker.enabled = false;
        }

        private LineRenderer NewGunLine(string name, int points)
        {
            var line = new GameObject(name).AddComponent<LineRenderer>();
            line.transform.SetParent(transform, false);
            line.sharedMaterial = gunPreviewMaterial;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.useWorldSpace = true;
            line.widthMultiplier = .035f;
            line.positionCount = points;
            return line;
        }

        private GunShotArt AcquireGunView(GunKind kind)
        {
            Stack<GunShotArt> pool = kind == GunKind.Pistol ? pistolViews : machineViews;
            if (pool.Count == 0)
            {
                var view = new GameObject("Gun projectile").AddComponent<GunShotArt>();
                view.transform.SetParent(transform, false);
                view.Build(kind);
                return view;
            }

            GunShotArt shot = pool.Pop();
            shot.gameObject.SetActive(true);
            shot.ResetForShot();
            return shot;
        }

        private void RecycleGunView(GunProjectile projectile)
        {
            GunShotArt art = projectile.Art;
            if (art == null) return;
            art.gameObject.SetActive(false);
            Stack<GunShotArt> pool = projectile.Kind == GunKind.Pistol ? pistolViews : machineViews;
            if (pool.Count < 128) pool.Push(art);
            else Destroy(art.gameObject);
        }

        private void DisposeGunKit()
        {
            if (gunPreviewMaterial != null) Destroy(gunPreviewMaterial);
            if (gunPreview != null) Destroy(gunPreview.gameObject);
            if (gunShotMarker != null) Destroy(gunShotMarker.gameObject);
            foreach (GunProjectile shot in gunProjectiles)
                if (shot.Art != null) Destroy(shot.Art.gameObject);
            foreach (GunShotArt view in pistolViews)
                if (view != null) Destroy(view.gameObject);
            foreach (GunShotArt view in machineViews)
                if (view != null) Destroy(view.gameObject);
            gunProjectiles.Clear();
            pistolViews.Clear();
            machineViews.Clear();
        }

        private void AdvanceGunProjectiles(float remaining)
        {
            if (gunProjectiles.Count == 0) return;
            while (true)
            {
                GunProjectile first = null;
                int firstTarget = NoGunContact;
                float impactDistance = 0f;
                float span = remaining;
                foreach (GunProjectile shot in gunProjectiles)
                {
                    if (!shot.Flying) continue;
                    float end = Mathf.Min(shot.Path.Range, shot.Distance + shot.Speed * remaining);
                    int target = ClosestGunTarget(shot.Path, shot.Distance, end, out float distance);
                    if (target == NoGunContact && end < shot.Path.Range) continue;
                    float crossing = Mathf.Max(0f, distance - shot.Distance) / shot.Speed;
                    if (crossing > span + .000001f || first != null && crossing >= span) continue;
                    first = shot;
                    firstTarget = target;
                    impactDistance = distance;
                    span = Mathf.Min(crossing, remaining);
                }
                foreach (GunProjectile shot in gunProjectiles)
                    shot.Advance(span);
                if (first == null) break;

                first.Impact(impactDistance, firstTarget != NoGunContact);
                if (firstTarget == DummyGunContact)
                    ApplyHit(first.ShotId, first.Damage, "枪弹命中", first.Path.Direction * .30f, gun: true);
                else if (firstTarget >= 0)
                    DamageSlime(firstTarget, first.Damage, first.ShotId);
                remaining -= span;
            }

            for (int index = gunProjectiles.Count - 1; index >= 0; index--)
            {
                if (!gunProjectiles[index].Expired) continue;
                RecycleGunView(gunProjectiles[index]);
                gunProjectiles.RemoveAt(index);
            }
        }

        private int ClosestGunTarget(GunTrajectory path, float from, float end, out float distance)
        {
            distance = end;
            if (!MonstersEnabled)
            {
                if (path.Contact(dummy.position, .52f, 1.72f, from, end, out float contact))
                {
                    distance = contact;
                    return DummyGunContact;
                }
                return NoGunContact;
            }

            int target = NoGunContact;
            for (int index = 0; index < Encounter.Count; index++)
            {
                SlimeAgent slime = Encounter[index];
                if (!slime.Alive) continue;
                float height = slime.Kind == SlimeKind.Hopper ? 1.42f : 1.59f;
                Vector3 feet = slime.Position + Vector3.up * slime.HopHeight;
                if (path.Contact(feet, slime.BodyRadius, height, from, distance, out float contact)
                    && (target == NoGunContact || contact < distance))
                {
                    target = index;
                    distance = contact;
                }
            }
            return target;
        }
    }
}
