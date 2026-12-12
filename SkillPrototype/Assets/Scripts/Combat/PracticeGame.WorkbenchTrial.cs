using System;
using System.Collections.Generic;
using UnityEngine;

namespace BladeLab
{
    internal enum WorkbenchScenario { Selected, Slimes, StrafeBurst, ChargedThrust, RollBoundary, Movement }
    internal enum WorkbenchRollBoundary { BeforeStart, AtStart, BeforeEnd, AtEnd }
    internal enum WorkbenchSlimeGroup { Both, Hopper, Spitter }
    internal enum WorkbenchResult { Received, Blocked, Hit, Miss, Avoided }

    [Serializable]
    internal sealed class WorkbenchTrialRequest
    {
        public string Action;
        [HideInInspector] public string SettingsJson, PresentationJson;
        public WorkbenchScenario Scenario;
        public int CourseEntry;
        public bool AuthoredLevel;
        public string SentryBaselineSpawn;
        public bool SentryCollisionTake;
        public WorkbenchRollBoundary Boundary;
        public WorkbenchSlimeGroup Slimes;
        public int Seed;
        public int FollowupFrame = -1;
        public int[] ExtraFrames;
        [NonSerialized] public TrialControlTake Replay;
        public string StatusGuid;
        public int SeedTarget=-1,SeedStacks;
        public SpellActorKind SpellActor;
        public float SpellMana=100, SpellMaxMana, SpellHold=-1;
        public bool InfiniteMana;
        public float Distance, Direction, Charge, InitialStamina = PracticeGame.MaxStamina, ObstacleDistance;
        public GunPreviewGait Gait;
        public GunPreviewMode GunMode;
        public int GunSide, GunAmmo;
        public bool GunAim;
    }

    [Serializable]
    internal struct WorkbenchTrialRecord
    {
        public string Action, Detail, GraphGuid, NodeId, TargetId, DraftRevision;
        public WorkbenchResult Result;
        public int Sequence,Cast,ActorHealth,TargetHealth;
        public float Stamina;
        public bool HasActor;
        public bool SettledHit;
        public Vector2 TargetLocal;
        public string ActorState,TargetState,Statuses;
        public float TrialSeconds, TimelineSeconds;
        public bool HasGunOptions, HasMeleeGeometry;
        public Vector3 AttackOrigin, AttackForward, TargetPosition, RenderedTip;
        public float AttackReach, AttackAngle, AttackHalfWidth;
        public GunPreviewOptions GunOptions;
        public float Charge;
    }

    public sealed partial class PracticeGame
    {
        private readonly List<WorkbenchTrialRecord> workbenchRecords = new List<WorkbenchTrialRecord>();
        private WorkbenchTrialRequest workbenchTrial;
        private string workbenchAction;
        private float workbenchClock, workbenchSliceStart, workbenchCarry, workbenchNextCue;
        private float workbenchRollStart, workbenchImpactTime;
        private Vector3 workbenchDirection, workbenchMovement;
        private bool workbenchFollowupSent;
        private int extraFrameIndex;
        private bool workbenchAutomatic, workbenchRunning, workbenchRushStarted, workbenchRollStarted;
        private bool workbenchHasGunOptions;
        private GunPreviewOptions workbenchGunOptions;
        private Transform workbenchObstacle;
        private ArenaArtParts workbenchObstacleArt;

        internal float WorkbenchTime => workbenchClock;
        internal Vector3 WorkbenchPlayerPosition => fighter.position;
        internal bool WorkbenchAutomatic => workbenchAutomatic;
        internal IReadOnlyList<WorkbenchTrialRecord> WorkbenchRecords => workbenchRecords;

        internal bool BeginWorkbenchTrial(WorkbenchTrialRequest request)
        {
            if (request == null || request.AuthoredLevel != (practiceLevel != null) ||
                !ImportSettingsJson(request.SettingsJson)) return false;
            ResetTake(request.Replay ?? CreateSentryBaselineTake(request));
            ResetCollisionTrace();
            workbenchTrial = null;
            ResetEnemyDecisions();
            if (request.AuthoredLevel) return BeginWorkbenchLevel(request);
            workbenchTrial = null;
            persistSettings = false;
            workbenchHasGunOptions = false;
            SetWorkbenchObstacle(0f);
            SetControlsOpen(false);
            EndPosePreview();
            workbenchAction = request.Scenario switch
            {
                WorkbenchScenario.StrafeBurst => request.Action == "Pistol" ? "Pistol" : "MachineGun",
                WorkbenchScenario.ChargedThrust => "Thrust",
                WorkbenchScenario.RollBoundary => "Roll",
                WorkbenchScenario.Movement when !IsMovementAction(request.Action) => "Run",
                _ => request.Action
            };
            SelectGun(GunKind.None);
            SelectMove(Enum.TryParse(workbenchAction, out SwordMove sword) ? sword : SwordMove.Horizontal);
            if (Enum.TryParse(workbenchAction, out GunKind gun)) SelectGun(gun);
            SetMonstersEnabled(request.SpellActor==SpellActorKind.敌人 || request.Scenario is WorkbenchScenario.Slimes or WorkbenchScenario.RollBoundary);
            bool soloCaster=request.SpellActor==SpellActorKind.敌人 && request.Scenario!=WorkbenchScenario.Slimes;
            Encounter?.SetWorkbenchSlimes(soloCaster?WorkbenchSlimeGroup.Hopper:
                request.Scenario == WorkbenchScenario.Slimes ? request.Slimes : WorkbenchSlimeGroup.Both);
            ResetTrial();
            if(soloCaster && Encounter!=null)
            {
                Vector3 direction=Quaternion.AngleAxis(request.Direction,Vector3.up)*fighter.forward;
                Encounter[0].PlaceWorkbenchCaster(fighter.position+direction*request.Distance,fighter.position);
                Face(direction);
            }
            if (!MonstersEnabled) PositionDummy(request.Distance, request.Direction);
            else if (request.Scenario == WorkbenchScenario.Slimes) Face(WorkbenchSlimePosition - fighter.position);
            if (request.Scenario == WorkbenchScenario.ChargedThrust) SetWorkbenchObstacle(request.ObstacleDistance);
            workbenchDirection = fighter.forward;
            Vector3 travel = request.Gait == GunPreviewGait.Backward ? -fighter.forward :
                request.Gait == GunPreviewGait.Standing ? Vector3.zero : fighter.right * (request.GunSide < 0 ? -1f : 1f);
            workbenchMovement = IsMovementAction(workbenchAction) ? travel : Vector3.zero;
            if (workbenchMovement == Vector3.zero && (workbenchAction is "Walk" or "Run")) workbenchMovement = fighter.forward;
            workbenchRunning = workbenchAction == "Run";
            workbenchClock = workbenchSliceStart = workbenchCarry = 0f;
            workbenchNextCue = float.PositiveInfinity;
            workbenchRecords.Clear();
            trialSequence=0;
            workbenchFollowupSent = false; extraFrameIndex=0;
            workbenchAutomatic = true;
            Paused = false;

            if (SelectedGun != GunKind.None && request.Scenario != WorkbenchScenario.Slimes) PrepareWorkbenchGun(request);
            Stamina = Mathf.Clamp(request.InitialStamina, 0f, MaxStamina);
            workbenchTrial = request;
            if(TrialSeedStatus && request.SeedStacks>0) SeedSkillStatus(TrialSeedStatus,request.SeedTarget,request.SeedStacks,EquippedSkill(SelectedMove)?.Id);
            if (MagicActive)
            {
                if(request.SpellActor!=SpellActorKind.玩家)
                    return PreviewSource(request.SpellActor,spellSkill,dummy.position,request.SpellHold,request.SpellMana,
                        request.SpellMaxMana,request.Seed,request.InfiniteMana);
                EquipSpell(spellSkill,request.SpellMana,request.Seed,request.InfiniteMana,request.SpellMaxMana);
                if(request.SpellHold<0) TakeWorkbenchControl();
                else if(BeginSpell(MonstersEnabled?WorkbenchSlimePosition:dummy.position))
                    workbenchNextCue=SpellCast.Stats.Raise+request.SpellHold;
                return true;
            }
            if (liveGunSequence != null) liveGunSequence.PlayTo(this, liveGunTarget, ref liveGunCursor, 0f);
            else if (request.Scenario == WorkbenchScenario.RollBoundary) PrepareWorkbenchRoll();
            else if (request.Scenario == WorkbenchScenario.Slimes) workbenchNextCue = 1.4f;
            else StartWorkbenchAction();
            return true;
        }

        internal void RerunWorkbenchTrial() => BeginWorkbenchTrial(workbenchTrial);

        internal void ResetPracticeFromInput()
        {
            if (Course != null) GoToZone(lastZone, lastLane);
            else if (workbenchTrial != null && !workbenchTrial.AuthoredLevel) RerunWorkbenchTrial();
            else ResetTrial();
        }

        internal void TakeWorkbenchControl()
        {
            if (!workbenchAutomatic) return;
            workbenchAutomatic = false;
            workbenchCarry = 0f;
            workbenchNextCue = float.PositiveInfinity;
            CancelGunTrial();
            ClearHeldControls();
            workbenchHasGunOptions = false;
        }

        private static bool IsMovementAction(string action) => action is "Walk" or "Run" or "Jump" or "DoubleJump" or "ChargeJump" or "Dash";
        internal static float WorkbenchSecondJumpTime(MovementSettings motion) => Mathf.Min(motion.RiseSeconds, motion.DoubleJumpWindow);
        private Vector3 WorkbenchSlimePosition => Encounter[Encounter[0].InWorkbenchGroup ? 0 : 1].Position;

        private void SetWorkbenchObstacle(float distance)
        {
            if (workbenchObstacle != null) workbenchObstacle.gameObject.SetActive(distance > 0f);
            if (distance <= 0f) return;
            if (workbenchObstacle == null)
            {
                workbenchObstacleArt = new ArenaArtParts();
                var material = workbenchObstacleArt.Surface("Training barrier", new Color(.40f, .46f, .49f));
                workbenchObstacle = ArenaArtParts.Pivot(transform, "Workbench thrust barrier", Vector3.zero);
                workbenchObstacleArt.Cylinder(workbenchObstacle, "Barrier", Vector3.up * .71f, new Vector3(.76f, 1.42f, .76f), material);
            }
            workbenchObstacle.position = KeepInsideArena(Ground(fighter.position) + fighter.forward * distance);
        }

        private void PrepareWorkbenchGun(WorkbenchTrialRequest request)
        {
            bool strafe = request.Scenario == WorkbenchScenario.StrafeBurst;
            var options = new GunPreviewOptions
            {
                Aim = request.GunAim, Side = request.GunSide, StartAmmo = request.GunAmmo,
                Mode = strafe ? GunPreviewMode.Burst : request.GunMode,
                Gait = strafe && request.Gait == GunPreviewGait.Standing ? GunPreviewGait.SideWalk : request.Gait
            };
            GunHandlingState handling = CurrentGunHandling;
            float gait = GaitPhase;
            if (strafe)
            {
                var random = new System.Random(request.Seed);
                handling.Time = (float)random.NextDouble() * 2f;
                gait = (float)random.NextDouble();
            }
            liveGunTarget = Ground(dummy.position);
            var sequence = new GunSequence(options, SelectedGunSettings, SelectedGun);
            sequence.Prepare(this, fighter.position, fighter.rotation, liveGunTarget,
                new GunSequenceSeed(handling, gait, liveGunTarget, liveGunTarget), true);
            liveGunSequence = sequence;
            workbenchHasGunOptions = true;
            workbenchGunOptions = sequence.Options;
            liveGunCursor = -1f;
            liveGunElapsed = 0f;
        }

        private void PrepareWorkbenchRoll()
        {
            RollSettings roll = MotionSettings.Roll;
            workbenchRollStart = .04f;
            workbenchImpactTime = workbenchRollStart + (workbenchTrial.Boundary switch
            {
                WorkbenchRollBoundary.BeforeStart => roll.InvulnerableFrom - .001f,
                WorkbenchRollBoundary.AtStart => roll.InvulnerableFrom,
                WorkbenchRollBoundary.BeforeEnd => roll.InvulnerableUntil - .001f,
                _ => roll.InvulnerableUntil
            });
            workbenchRushStarted = false;
            workbenchRollStarted = false;
            workbenchNextCue = Mathf.Min(workbenchRollStart, workbenchImpactTime);
        }

        private void StartWorkbenchAction()
        {
            if (SelectedGun != GunKind.None)
            {
                ReportWorkbenchGunInput(TryFireGun(WorkbenchSlimePosition), false);
                return;
            }
            if (Enum.TryParse(workbenchAction, out SwordMove move))
            {
                float charge = workbenchTrial.Scenario == WorkbenchScenario.ChargedThrust ? 1f : workbenchTrial.Charge;
                if (move == SwordMove.Spin || charge <= 0f)
                    ReportWorkbenchInput(workbenchAction, TryStartMove(workbenchDirection, move), "攻击");
                else
                {
                    bool charging = BeginCharge(move);
                    ReportWorkbenchInput(workbenchAction, charging, "开始蓄力");
                    if (charging) workbenchNextCue = workbenchClock + SkillSettingsFor(EquippedSkill(move),move).ChargeSeconds * charge;
                }
                return;
            }
            switch (workbenchAction)
            {
                case "Roll":
                    Vector3 rollDirection = workbenchTrial.Gait switch
                    {
                        GunPreviewGait.Backward => -fighter.forward,
                        GunPreviewGait.Standing => Vector3.zero,
                        _ => fighter.right * (workbenchTrial.GunSide < 0 ? -1f : 1f)
                    };
                    ReportWorkbenchInput("Roll", TryRoll(rollDirection), "翻滚");
                    break;
                case "Jump":
                case "DoubleJump":
                    bool jumped = TryJump(workbenchMovement);
                    ReportWorkbenchInput(workbenchAction, jumped, "起跳");
                    if (jumped && workbenchAction == "DoubleJump") workbenchNextCue = workbenchClock + WorkbenchSecondJumpTime(MotionSettings);
                    break;
                case "ChargeJump":
                    BeginChargedJump(workbenchMovement);
                    ReportWorkbenchInput(workbenchAction, JumpHoldActive, "开始蓄力跳");
                    if (JumpHoldActive) workbenchNextCue = workbenchClock + MotionSettings.JumpChargeSeconds;
                    break;
                case "Dash":
                    Vector3 direction = workbenchMovement == Vector3.zero ? fighter.forward : workbenchMovement;
                    ReportWorkbenchInput("Dash", TryDashTo(Ground(fighter.position) + direction * DashRange), "瞬移");
                    workbenchMovement = Vector3.zero;
                    break;
                default: ReportWorkbenchInput(workbenchAction, true, workbenchRunning ? "开始奔跑" : "开始走路"); break;
            }
        }

        private void RunWorkbenchCue()
        {
            workbenchNextCue = float.PositiveInfinity;
            if (workbenchTrial.Scenario == WorkbenchScenario.RollBoundary)
            {
                if (workbenchClock + .00001f >= workbenchRollStart && !workbenchRollStarted)
                {
                    ReportWorkbenchInput("Roll", TryRoll(Vector3.zero), "翻滚");
                    workbenchRollStarted = true;
                    if (!workbenchRushStarted) workbenchNextCue = workbenchImpactTime;
                }
                else if (!workbenchRushStarted)
                {
                    // Snap a subdivided float interval to the authored boundary before taking contact.
                    if (IsRolling && workbenchTrial.Boundary == WorkbenchRollBoundary.AtStart) rollElapsed = activeRoll.InvulnerableFrom;
                    if (IsRolling && workbenchTrial.Boundary == WorkbenchRollBoundary.AtEnd) rollElapsed = activeRoll.InvulnerableUntil;
                    Encounter[0].BeginWorkbenchRush(Ground(fighter.position), fighter.forward);
                    workbenchRushStarted = true;
                    if (workbenchImpactTime < workbenchRollStart) workbenchNextCue = workbenchRollStart;
                }
            }
            else if (workbenchTrial.Scenario == WorkbenchScenario.Slimes)
            {
                workbenchDirection = Ground(WorkbenchSlimePosition - fighter.position).normalized;
                if (IsCharging) ReportWorkbenchInput(workbenchAction, ReleaseCharge(workbenchDirection), "释放蓄力");
                else StartWorkbenchAction();
                workbenchNextCue = workbenchClock + 1.4f;
            }
            else if (workbenchAction == "DoubleJump")
                ReportWorkbenchInput(workbenchAction, TryJump(workbenchMovement), "二段跳", "超出二段跳窗口或当前状态无法起跳",
                    WorkbenchSecondJumpTime(MotionSettings));
            else if (workbenchAction == "ChargeJump")
            {
                ReleaseChargedJump(workbenchMovement);
                ReportWorkbenchInput(workbenchAction, IsAirborne, "释放蓄力跳", timeline: MotionSettings.JumpChargeSeconds);
            }
            else ReportWorkbenchInput(workbenchAction, ReleaseCharge(workbenchDirection), "释放蓄力");
        }

        private bool UpdateWorkbenchTrial(float dt, bool takingControl, bool step)
        {
            if (!workbenchAutomatic) return false;
            if (takingControl || IsPosePreview)
            {
                TakeWorkbenchControl();
                return false;
            }
            if (step) Step();
            else if (!Paused)
            {
                workbenchCarry += Mathf.Clamp(dt, 0f, .25f);
                const float tick = 1f / 120f;
                while (workbenchCarry >= tick && !Paused)
                {
                    AdvanceWorkbenchTrial(tick);
                    workbenchCarry -= tick;
                }
            }
            return true;
        }

        private void AdvanceWorkbenchTrial(float span)
        {
            if(workbenchTrial.SpellActor!=SpellActorKind.玩家){Advance(span,Vector3.zero,false,false);return;}
            if(MagicActive)
            {
                if(SpellCast.Aiming && workbenchNextCue<=workbenchClock+span+.000001f)
                {
                    float before=Mathf.Clamp(workbenchNextCue-workbenchClock,0,span);
                    Advance(before,Vector3.zero,false,false);
                    ReleaseSpell();span-=before;
                }
                Advance(span,Vector3.zero,false,false);return;
            }
            if (IsGunTrialActive) { AdvanceGunTrial(span); return; }
            float end = workbenchClock + span;
            float follow = workbenchTrial.Scenario == WorkbenchScenario.Selected && workbenchTrial.FollowupFrame >= 0 && !workbenchFollowupSent
                ? workbenchTrial.FollowupFrame / 60f : float.PositiveInfinity;
            float NextExtra() => workbenchTrial.ExtraFrames!=null && extraFrameIndex<workbenchTrial.ExtraFrames.Length
                ? workbenchTrial.ExtraFrames[extraFrameIndex]/60f : float.PositiveInfinity;
            while (Mathf.Min(Mathf.Min(workbenchNextCue, follow),NextExtra()) < end)
            {
                if(NextExtra()<=Mathf.Min(follow,workbenchNextCue))
                {
                    AdvanceWorkbenchMotion(Mathf.Max(0f,NextExtra()-workbenchClock));extraFrameIndex++;
                    if(Enum.TryParse(workbenchAction,out SwordMove next)) ReportWorkbenchInput(workbenchAction,TryStartMove(workbenchDirection,next),"用例输入",timeline:Elapsed);
                }
                else if (follow < workbenchNextCue)
                {
                    AdvanceWorkbenchMotion(Mathf.Max(0f,follow-workbenchClock));
                    workbenchFollowupSent=true; follow=float.PositiveInfinity;
                    if (Enum.TryParse(workbenchAction,out SwordMove move))
                        ReportWorkbenchInput(workbenchAction,TryStartMove(workbenchDirection,move),"脚本追加攻击",timeline:Elapsed);
                }
                else
                {
                    AdvanceWorkbenchMotion(Mathf.Max(0f, workbenchNextCue - workbenchClock));
                    RunWorkbenchCue();
                }
            }
            AdvanceWorkbenchMotion(Mathf.Max(0f, end - workbenchClock));
        }

        private void AdvanceWorkbenchMotion(float span)
        {
            bool moving = workbenchAction is "Walk" or "Run" ? workbenchClock < 1f : IsAirborne;
            Advance(span, moving ? workbenchMovement : Vector3.zero, false, workbenchRunning);
        }

        private void BeginWorkbenchSlice(float dt)
        {
            if (workbenchTrial == null) return;
            workbenchSliceStart = workbenchClock;
            workbenchClock += dt;
        }

        internal readonly Dictionary<WorkbenchGraph, string> TrialGraphIds = new Dictionary<WorkbenchGraph, string>();
        internal string TrialDraftRevision;
        internal void RecordGraphStep(WorkbenchGraph graph, string nodeId, string target, string detail, float timelineSeconds)
        {
            if (workbenchTrial == null || !graph || !TrialGraphIds.TryGetValue(graph, out string guid)) return;
            RecordWorkbench(WorkbenchResult.Received, ActiveMove.ToString(), timelineSeconds, detail);
            int i = workbenchRecords.Count - 1;
            var record = workbenchRecords[i];
            record.GraphGuid = guid;
            record.NodeId = nodeId;
            record.TargetId = target;
            SnapshotTarget(ref record);
            record.DraftRevision = TrialDraftRevision;
            workbenchRecords[i] = record;
        }

        private void RecordWorkbench(WorkbenchResult result, string action, float timeline, string detail, float actual = -1f)
        {
            if (workbenchTrial == null) return;
            if (workbenchRecords.Count >= 256) workbenchRecords.RemoveAt(0);
            bool geometry = !MonstersEnabled && fighterArt && dummy && (result == WorkbenchResult.Hit || result == WorkbenchResult.Miss)
                && Enum.TryParse(action, out SwordMove melee) && melee == ActiveMove && (int)melee < (int)SwordMove.Wave;
            workbenchRecords.Add(new WorkbenchTrialRecord
            {
                Sequence=++trialSequence, Cast=CastCount, ActorHealth=PlayerHealth, Stamina=Stamina, ActorState=ActionState.ToString(),
                HasMeleeGeometry = geometry,
                AttackOrigin = geometry ? MeleeOrigin : default, AttackForward = geometry ? MeleeForward : default,
                TargetPosition = geometry ? dummy.position : default, RenderedTip = geometry ? fighterArt.BladeTipPosition : default,
                AttackReach = geometry ? ActiveFootprint.Reach : 0f, AttackAngle = geometry ? ActiveFootprint.Angle : 0f,
                AttackHalfWidth = geometry ? ActiveFootprint.HalfWidth : 0f,
                DraftRevision = TrialDraftRevision, Action = action, Result = result, TimelineSeconds = Mathf.Max(0f, timeline),
                TrialSeconds = actual < 0f ? workbenchClock : Mathf.Max(0f, actual), Detail = detail,
                HasGunOptions = workbenchHasGunOptions, GunOptions = workbenchGunOptions,
                Charge = workbenchAutomatic && Enum.TryParse(action, out SwordMove sword) && sword != SwordMove.Spin
                    ? workbenchTrial.Scenario == WorkbenchScenario.ChargedThrust ? 1f : workbenchTrial.Charge : -1f
            });
        }

        private void ReportWorkbenchContact(WorkbenchResult result, string detail, string action = null,
            float time = -1f, float actual = -1f, string settledTarget = null, int settledCast = 0)
        {
            if (workbenchTrial == null) return;
            float timeline = time < 0f ? Elapsed : time;
            if (action == null && ActiveMove == SwordMove.Spin) timeline += ActiveSettings.ChargeSeconds;
            RecordWorkbench(result, action ?? ActiveMove.ToString(), timeline, detail, actual);
            if (settledTarget == null) return;
            int index = workbenchRecords.Count - 1;
            var record = workbenchRecords[index];
            record.SettledHit = true;
            record.TargetId = settledTarget;
            record.Cast = settledCast;
            SnapshotTarget(ref record);
            workbenchRecords[index] = record;
        }

        private void ReportWorkbenchInput(string action, bool accepted, string detail, string blocked = null, float timeline = 0f)
        {
            if (workbenchTrial == null) return;
            if (!accepted)
            {
                float minimum = action switch { "Roll" => MotionSettings.Roll.StaminaCost, "Dash" => DashCost, "Spin" => .01f, _ => 0f };
                string reason = Stamina < minimum ? $"耐力不足（{Stamina:0.#}/{minimum:0.#}）" :
                    blocked ?? (IsRolling && rollElapsed < activeRoll.ChainTime
                        ? $"翻滚尚未开接招窗口（{rollElapsed:F3}/{activeRoll.ChainTime:F3} s）"
                        : IsCasting && !IsSpinActive && !ActiveSettings.CanChainAt(Elapsed)
                            ? $"当前动作接招窗口关闭（{Elapsed:F3} s）"
                            : $"当前状态 {ActionState}{(IsAirborne ? " · 空中" : "")}");
                detail += " · " + reason;
            }
            RecordWorkbench(accepted ? WorkbenchResult.Received : WorkbenchResult.Blocked, action, timeline, detail);
        }

        internal void ReportWorkbenchGunInput(bool accepted, bool reload)
        {
            if (workbenchTrial == null) return;
            string detail = reload ? "换弹" : "开火";
            if (!accepted)
                detail += IsReloading ? " · 换弹中" : GunAmmo == 0 ? " · 弹匣已空" :
                    reload && GunAmmo >= SelectedGunSettings.MagazineSize ? " · 弹匣已满" :
                    GunFireCooldown > .000001f ? " · 射击间隔尚未结束" : $" · 当前状态 {ActionState}";
            RecordWorkbench(accepted ? WorkbenchResult.Received : WorkbenchResult.Blocked,
                SelectedGun.ToString(), IsGunTrialActive ? liveGunCursor : 0f, detail);
        }
    }
}
