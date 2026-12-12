using System;
using UnityEngine;

namespace BladeLab
{
    public sealed partial class PracticeGame
    {
        private const float SentryBaselineDistance = 5.5f;
        private PracticeLevel practiceLevel;
        private float levelSpawnYaw;
        public PracticeLevel Level => practiceLevel;

        private static TrialControlTake CreateSentryBaselineTake(WorkbenchTrialRequest request)
        {
            if (!request.AuthoredLevel || string.IsNullOrEmpty(request.SentryBaselineSpawn)) return null;
            var take = new TrialControlTake
            {
                MonitoredSpawn = request.SentryBaselineSpawn,
                MonitoredGeneration = 1,
                MonitorStep = 1
            };
            int count = request.SentryCollisionTake ? 180 : 96;
            var move = request.SentryCollisionTake && Enum.TryParse(request.Action, out SwordMove selected)
                ? selected : SwordMove.Horizontal;
            for (int i = 0; i < count; i++)
                take.Frames.Add(new TrialControlFrame
                {
                    Delta = 1f / 120f, Monsters = true, Move = move,
                    Inputs = request.SentryCollisionTake && i == 0 ? TakeInput.Attack : TakeInput.None
                });
            return take;
        }

        private bool BeginWorkbenchLevel(WorkbenchTrialRequest request)
        {
            persistSettings = false;
            workbenchTrial = null;
            SetControlsOpen(false);
            TakeWorkbenchControl();
            SelectGun(GunKind.None);
            SelectMove(Enum.TryParse(request.Action, out SwordMove sword) ? sword : SwordMove.Horizontal);
            if (Enum.TryParse(request.Action, out GunKind gun)) SelectGun(gun);
            practiceLevel.ResetTrialCheckpoint();
            LevelElement marker = practiceLevel.Spawn;
            if (Course != null && request.CourseEntry >= 1 && request.CourseEntry <= 8)
            {
                lastZone = request.CourseEntry - 1;
                lastLane = 0;
                marker.Position = lastZone==7 ? PostureCourse.Spawn : lastZone==6 ? CharacterCourse.Spawn : Course.Start(lastZone);
                marker.Rotation = Vector3.zero;
            }
            LevelElement sentry = default;
            if (!string.IsNullOrEmpty(request.SentryBaselineSpawn))
            {
                foreach (var enemy in practiceLevel.Enemies)
                    if (enemy.Id == request.SentryBaselineSpawn) { sentry = enemy; break; }
                if (string.IsNullOrEmpty(sentry.Id)) return false;
                Vector3 direction = Ground(marker.Position - sentry.Position).normalized;
                if (direction == Vector3.zero) direction = Vector3.back;
                marker.Position = sentry.Position + direction * (request.SentryCollisionTake ? 1.7f : SentryBaselineDistance);
                marker.Rotation = new Vector3(0f, Quaternion.LookRotation(-direction).eulerAngles.y, 0f);
            }
            workbenchAction = request.Action;
            workbenchRecords.Clear();
            workbenchClock = workbenchSliceStart = 0f;
            workbenchTrial = request;
            trialSequence = 0;
            SetLevelCheckpoint(marker);
            ResetTrial();
            if (request.CourseEntry>=7) SetExploration(true);
            if (!string.IsNullOrEmpty(sentry.Id)) practiceLevel.Activate(sentry.EncounterId, this);
            if(TrialSeedStatus && request.SeedStacks>0) SeedSkillStatus(TrialSeedStatus,request.SeedTarget,request.SeedStacks,EquippedSkill(SelectedMove)?.Id);
            Paused = false;
            NotifyLevel(string.IsNullOrEmpty(sentry.Id) ? "关卡试招 · 已载入工作台草稿"
                : request.SentryCollisionTake ? "哨兵碰撞试招 · 1.7 米 · 单次攻击" : "哨兵试招 · 距离 5.5 米 · 固定输入");
            return true;
        }

        internal void BindWorkbenchEnemyArchetypes(Func<EnemyArchetype, EnemyArchetype> resolve)
        {
            if (!practiceLevel || Encounter == null) return;
            var spawns = new LevelElement[practiceLevel.Enemies.Count];
            for (int i = 0; i < spawns.Length; i++)
            {
                var spawn = practiceLevel.Enemies[i];
                if (spawn.Enemy) spawn.Enemy = resolve(spawn.Enemy);
                spawns[i] = spawn;
            }
            Encounter.Dispose();
            Encounter = new SlimeEncounter(transform, () => Presentation, spawns);
            Encounter.Sound = PlayCombatAudio;
            Encounter.SetEnvironment(environment, true);
            ConfigureEnemyMovementTrace();
            practiceLevel.ResetProgress(Encounter);
        }

        internal void SetLevelCheckpoint(LevelElement marker)
        {
            fighterStart = marker.Position;
            if (environment && environment.GroundAt(fighterStart, out RaycastHit ground))
                fighterStart.y = ground.point.y;
            levelSpawnYaw = marker.Rotation.y;
        }

        internal void NotifyLevel(string message) => AddEvent(message);
    }
}
