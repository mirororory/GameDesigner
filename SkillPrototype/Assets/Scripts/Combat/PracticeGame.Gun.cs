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
                GunLocalVelocity(motorVelocity), GunLocalVelocity(gunActiveAcceleration), GaitPhase,environment?target.y+.10f:.10f);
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
            return new GunAimSample(aim.Time, error, aim.Heat, new GunTrajectory(muzzle, aim.GroundDirection, tuning.Range, tuning.ArcHeight,aim.Trajectory.EndHeight));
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

            if (gun != GunKind.None && IsCasting) EndCast("切换武器", interrupted: true);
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
                var projectile = new GunProjectile(AcquireGunView(SelectedGun), SelectedGun, path, settings, gunShotCount,
                    Presentation.Effects, Presentation.FindVisuals(SelectedGun.ToString()));
                gunProjectiles.Add(projectile);
                ObserveWorkbenchProjectile(projectile, pellet);
            }
            gunHandling[index].AddShot(settings, launch.GroundDirection, !IsAirborne);
            PlayCombatAudio(SelectedGun == GunKind.Pistol ? CombatCue.PistolShot : CombatCue.MachineShot,
                launch.MuzzlePosition);
            AddEvent($"{GunKinds.Label(SelectedGun)}开火 · 弹匣 {GunAmmo}/{settings.MagazineSize}");
            if (IsReloading) LogGunReload();
            Pose(lastMoveAmount, 0f);
            return true;
        }

        partial void ObserveWorkbenchProjectile(GunProjectile projectile, int pellet);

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

        private void ReadGunPointers(ButtonControl fire, ButtonControl aimButton, bool fireAllowed, bool aimAllowed,
            bool hasAim, Vector3 aim)
        {
            if (!Held(fire))
                gunPointerCapture = false;
            if (Pressed(fire))
                gunPointerCapture = fireAllowed && !Paused;
            if (!Held(aimButton))
                gunAimCapture = false;
            if (Pressed(aimButton))
                gunAimCapture = aimAllowed && !Paused;
            gunAimHeld = gunAimCapture && Held(aimButton);

            if (hasAim)
            {
                gunAimPoint = Ground(fighter.position) + aim;
                if(environment && !PrefersGamepad) gunAimPoint=environmentAimPoint;
                else if(environment) gunAimPoint.y=fighter.position.y;
                gunHasAimPoint = true;
            }
            if (Paused || !fireAllowed || !gunPointerCapture || !Held(fire))
                gunTriggerHeld = false;
        }

        private void ReadGunInput(ButtonControl fire, bool allowed, bool reload)
        {
            CaptureButton(TakeInput.GunFrame);
            if (reload) {CaptureButton(TakeInput.Reload); ReportWorkbenchGunInput(TryReloadGun(), true);}
            gunTriggerHeld = allowed && gunPointerCapture && Held(fire);
            if (allowed && gunPointerCapture && Pressed(fire)) {CaptureButton(TakeInput.Fire); ReportWorkbenchGunInput(TryFireGun(ResolveGunAim()), false);}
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
            var line = ArenaArtParts.Child(transform, name).AddComponent<LineRenderer>();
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
                var view = ArenaArtParts.Child(transform, "Gun projectile").AddComponent<GunShotArt>();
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
            else ArenaArtParts.DestroyOwned(art.gameObject);
        }

        private void DisposeGunKit()
        {
            ArenaArtParts.DestroyOwned(gunPreviewMaterial);
            gunPreviewMaterial = null;
            if (gunPreview != null) ArenaArtParts.DestroyOwned(gunPreview.gameObject);
            if (gunShotMarker != null) ArenaArtParts.DestroyOwned(gunShotMarker.gameObject);
            foreach (GunProjectile shot in gunProjectiles)
                if (shot.Art != null) ArenaArtParts.DestroyOwned(shot.Art.gameObject);
            foreach (GunShotArt view in pistolViews)
                if (view != null) ArenaArtParts.DestroyOwned(view.gameObject);
            foreach (GunShotArt view in machineViews)
                if (view != null) ArenaArtParts.DestroyOwned(view.gameObject);
            gunProjectiles.Clear();
            pistolViews.Clear();
            machineViews.Clear();
        }

        private void AdvanceGunProjectiles(float remaining)
        {
            if (gunProjectiles.Count == 0) return;
            float start = workbenchClock - remaining;
            while (true)
            {
                GunProjectile first = null;
                int firstTarget = NoGunContact;
                ShapeImpact firstContact = default;
                float impactDistance = 0f;
                float span = remaining;
                foreach (GunProjectile shot in gunProjectiles)
                {
                    if (!shot.Flying) continue;
                    float end = Mathf.Min(shot.Path.Range, shot.Distance + shot.Speed * remaining);
                    int target = ClosestGunTarget(shot.Path, shot.Distance, end, shot.Collision, out float distance, out var contact,
                        CombatSliceFraction(remaining), CombatSliceFraction(remaining - (end - shot.Distance) / shot.Speed));
                    if (target == NoGunContact && end < shot.Path.Range) continue;
                    float crossing = Mathf.Max(0f, distance - shot.Distance) / shot.Speed;
                    if (crossing > span + .000001f || first != null && crossing >= span) continue;
                    first = shot;
                    firstTarget = target;
                    firstContact = contact;
                    impactDistance = distance;
                    span = Mathf.Min(crossing, remaining);
                }
                foreach (GunProjectile shot in gunProjectiles)
                    shot.Advance(span);
                if (first == null) break;

                first.Impact(impactDistance, firstTarget != NoGunContact);
                float actual = start + span;
                float timeline = workbenchHasGunOptions ? actual : impactDistance / first.Speed;
                string action = first.Kind.ToString();
                float effectTime = fighterArt.ExternalVisualClock ? combatAudioClock - effectTakeStart - remaining + span
                    : workbenchAutomatic ? actual : impactDistance / first.Speed;
                if (firstTarget == BlockedCombatContact && firstContact.Attack != null)
                {
                    TraceImpact(action, firstTarget, firstContact, timeline, first.ShotId, CombatContactOutcome.Occluded);
                    RecordWorkbench(WorkbenchResult.Miss, action, timeline, "弹丸被障碍物拦截", actual);
                }
                else if (firstTarget != NoGunContact && firstContact.Attack != null)
                    SettleShapeImpact(firstTarget, first.Damage, first.ShotId,
                        firstTarget == DummyGunContact ? first.Path.Direction * .30f : Vector3.zero,
                        action, timeline, firstContact, null, actual, true, effectTime, first.Path.Direction);
                else if (firstTarget == DummyGunContact)
                    ApplyHit(first.ShotId, first.Damage, "枪弹命中", first.Path.Direction * .30f, gun: true,
                        workbenchActionName: action, workbenchTime: timeline, workbenchActual: actual,
                        effectPoint: first.Position, effectTime: effectTime);
                else if (firstTarget >= 0)
                    DamageSlime(firstTarget, first.Damage, first.ShotId, workbenchActionName: action,
                        workbenchTime: timeline, workbenchActual: actual, effectPoint: first.Position, effectTime: effectTime,
                        effectDirection: first.Path.Direction, gun: true);
                else if (workbenchTrial != null)
                    RecordWorkbench(WorkbenchResult.Miss, action, timeline, $"第 {first.ShotId} 次开火 · 弹丸到达射程上限", actual);
                if (firstTarget == NoGunContact && (!string.IsNullOrEmpty(first.Collision.Id) || HasAuthoredTargets || HasCustomBlockerChannels))
                    TraceImpact(action, BlockedCombatContact, new ShapeImpact(first.Collision.Id ?? "bullet", null, null,
                        new CombatShapeContact(1f, first.Position)), timeline, first.ShotId, CombatContactOutcome.Miss);
                remaining -= span;
                start += span;
            }

            for (int index = gunProjectiles.Count - 1; index >= 0; index--)
            {
                if (!gunProjectiles[index].Expired) continue;
                RecycleGunView(gunProjectiles[index]);
                gunProjectiles.RemoveAt(index);
            }
        }

        private int ClosestGunTarget(GunTrajectory path, float from, float end, out float distance) =>
            ClosestGunTarget(path, from, end, SelectedGunSettings.ProjectileCollision, out distance, out _);

        private int ClosestGunTarget(GunTrajectory path, float from, float end, CombatShape shape,
            out float distance, out ShapeImpact impact, float targetStart = 1f, float targetEnd = 1f)
        {
            distance = end;
            impact = default;
            if (!string.IsNullOrEmpty(shape.Id) || HasAuthoredTargets || HasCustomBlockerChannels)
            {
                if (string.IsNullOrEmpty(shape.Id))
                    shape = new CombatShape { Id = "bullet", Kind = CombatShapeKind.Sphere, Radius = .055f };
                if (shape.Disabled || !shape.Validate(out _)) return NoGunContact;
                int segments = Mathf.Max(1, Mathf.CeilToInt((end - from) / .2f));
                for (int index = 0; index < segments; index++)
                {
                    float first = Mathf.Lerp(from, end, (float)index / segments);
                    float last = Mathf.Lerp(from, end, (float)(index + 1) / segments);
                    int contact = ClosestFlightShape(shape, path.Position(first), path.Position(last),
                        Quaternion.LookRotation(path.Tangent(first)), Quaternion.LookRotation(path.Tangent(last)), out impact,
                        Mathf.Lerp(targetStart, targetEnd, (float)index / segments),
                        Mathf.Lerp(targetStart, targetEnd, (float)(index + 1) / segments));
                    if (contact == NoGunContact) continue;
                    distance = Mathf.Lerp(first, last, impact.Contact.Fraction);
                    impact = new ShapeImpact(impact.Attack, impact.Hurtbox, impact.Blocker,
                        new CombatShapeContact(Mathf.InverseLerp(from, end, distance), impact.Contact.Point));
                    return contact;
                }
                return NoGunContact;
            }
            int target = NoGunContact;
            if(environment && environment.ProjectileContact(path,from,end,out float obstacle))
            {distance=obstacle;target=-3;}
            if (!MonstersEnabled)
            {
                if (path.Contact(dummy.position, .52f, 1.72f, from, distance, out float contact))
                {
                    distance = contact;
                    return DummyGunContact;
                }
                return target;
            }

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
