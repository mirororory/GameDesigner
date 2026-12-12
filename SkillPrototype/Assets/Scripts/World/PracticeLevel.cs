using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace BladeLab
{
    public sealed class PracticeLevel : MonoBehaviour
    {
        [SerializeField] private LevelLayout source;
        [SerializeField] private TrainingCourse course;
        [SerializeField] private VisibilitySettings visibility;
        internal VisibilitySettings Visibility => visibility.Effective;
        public TrainingCourse Course => course?.Enabled == true ? course : null;
        [SerializeField] private LevelElement[] enemies = Array.Empty<LevelElement>();
        [SerializeField] private LevelElement[] volumes = Array.Empty<LevelElement>();
        [SerializeField] private LevelElement spawn;
        [SerializeField] private AudioClip musicClip, ambientClip;
        [SerializeField] private float musicVolume = -1f, ambientVolume = -1f;

        private readonly HashSet<string> activated = new HashSet<string>();
        private readonly HashSet<string> cleared = new HashSet<string>();
        private readonly HashSet<string> entered = new HashSet<string>();
        private readonly HashSet<string> checkpointActivated = new HashSet<string>();
        private readonly HashSet<string> checkpointCleared = new HashSet<string>();
        private LevelElement checkpoint;

        public LevelLayout Source => source;
        public IReadOnlyList<LevelElement> Enemies => enemies;
        public LevelElement Spawn => spawn;
        public bool Completed { get; private set; }
        public string ActiveCheckpoint => checkpoint.Id;
        internal AudioClip MusicClip => musicVolume >= 0f || !source ? musicClip : source.MusicClip;
        internal AudioClip AmbientClip => ambientVolume >= 0f || !source ? ambientClip : source.AmbientClip;
        internal float MusicVolume => musicVolume >= 0f ? musicVolume : source ? source.MusicVolume : LevelSoundscape.DefaultMusicVolume;
        internal float AmbientVolume => ambientVolume >= 0f ? ambientVolume :
            (source?.Data?.Atmosphere ?? LevelAtmosphere.Default).AmbientVolume;

        public void Configure(LevelLayout layout, LevelLayoutData snapshot = null, LevelLayout soundLayout = null)
        {
            source = layout;
            soundLayout = soundLayout ? soundLayout : layout;
            LevelLayoutData data = snapshot ?? layout.Data;
            var elements = data.Elements;
            course = data.Course;
            visibility = data.Atmosphere.Visibility;
            var actors = elements.Where(element => element.Kind == LevelElementKind.EnemySpawn).ToList();
            if (Course != null)
                for (int i = 0; i < course.Targets.Length; i++)
                    actors.Add(new LevelElement
                    {
                        Kind = LevelElementKind.EnemySpawn, Id = $"range-{i+1:00}", Label = $"F{i+1:00}",
                        Position = course.TargetPosition(i), Target = course.Targets[i], OverrideCollision = true,
                        ActorCollision = CombatBody.Create(.38f, 1.72f)
                    });
            enemies = actors.ToArray();
            volumes = elements.Where(element => element.IsVolume).ToArray();
            spawn = elements.First(element => element.Kind == LevelElementKind.PlayerSpawn);
            musicClip = soundLayout.MusicClip;
            ambientClip = soundLayout.AmbientClip;
            musicVolume = soundLayout.MusicVolume;
            ambientVolume = data.Atmosphere.AmbientVolume;
        }

        internal void ResetProgress(SlimeEncounter encounter)
        {
            activated.Clear();
            activated.UnionWith(checkpointActivated);
            cleared.Clear();
            cleared.UnionWith(checkpointCleared);
            entered.Clear();
            if (!string.IsNullOrEmpty(checkpoint.Id)) entered.Add(checkpoint.Id);
            Completed = false;
            RefreshEnemies(encounter);
        }

        internal void ResetTrialCheckpoint()
        {
            checkpoint = default;
            checkpointActivated.Clear();
            checkpointCleared.Clear();
        }

        internal void UpdateProgress(PracticeGame game, Vector3 feet)
        {
            SlimeEncounter encounter = game.Encounter;
            foreach (string id in activated)
            {
                if (cleared.Contains(id)) continue;
                bool alive = false;
                for (int i = 0; i < enemies.Length && !alive; i++)
                    alive = enemies[i].EncounterId == id && encounter[i].Alive;
                if (!alive)
                {
                    cleared.Add(id);
                    game.NotifyLevel("遭遇完成 · " + DisplayName(id));
                }
            }

            // Sample a little above the feet so a volume on the floor also catches its boundary.
            Vector3 body = feet + Vector3.up * .14f;
            foreach (LevelElement volume in volumes)
            {
                if (!volume.Contains(body))
                {
                    if (volume.Kind == LevelElementKind.Exit || volume.Kind == LevelElementKind.Checkpoint)
                        entered.Remove(volume.Id);
                    continue;
                }
                if (volume.Kind == LevelElementKind.Exit && !Completed && ExitOpen(volume, encounter))
                {
                    Completed = true;
                    game.NotifyLevel("关卡完成 · " + volume.DisplayName);
                }
                if (entered.Contains(volume.Id)) continue;
                entered.Add(volume.Id);
                switch (volume.Kind)
                {
                    case LevelElementKind.Encounter:
                        Activate(volume.Id, game);
                        break;
                    case LevelElementKind.Trigger:
                        if(volume.MagicSkill)game.TriggerSpell(volume.MagicSkill,volume.Position,volume.MagicHold);
                        game.NotifyLevel("触发 · " + volume.DisplayName);
                        Activate(volume.EncounterId, game);
                        break;
                    case LevelElementKind.Checkpoint:
                        checkpoint = volume;
                        checkpointActivated.Clear();
                        checkpointActivated.UnionWith(activated);
                        checkpointCleared.Clear();
                        checkpointCleared.UnionWith(cleared);
                        game.SetLevelCheckpoint(volume);
                        game.NotifyLevel("检查点 · " + volume.DisplayName);
                        break;
                    case LevelElementKind.Exit:
                        if (!Completed) game.NotifyLevel("出口未开启 · 请完成遭遇");
                        break;
                }
            }
        }

        private bool ExitOpen(LevelElement volume, SlimeEncounter encounter)
        {
            if (!string.IsNullOrEmpty(volume.EncounterId)) return cleared.Contains(volume.EncounterId);
            if (volumes.Any(element => element.Kind == LevelElementKind.Encounter && !cleared.Contains(element.Id))) return false;
            for (int i = 0; i < enemies.Length; i++)
                if (string.IsNullOrEmpty(enemies[i].EncounterId) && encounter[i].Alive) return false;
            return true;
        }

        internal void Activate(string id, PracticeGame game)
        {
            if (string.IsNullOrEmpty(id) || !activated.Add(id)) return;
            RefreshEnemies(game.Encounter);
            game.NotifyLevel("遭遇开始 · " + DisplayName(id));
        }

        private string DisplayName(string id) => Array.Find(volumes, marker => marker.Id == id).DisplayName ?? id;

        private void RefreshEnemies(SlimeEncounter encounter)
        {
            for (int i = 0; i < enemies.Length; i++)
            {
                string group = enemies[i].EncounterId;
                encounter[i].SetWorkbenchIncluded(string.IsNullOrEmpty(group) || activated.Contains(group) && !cleared.Contains(group));
            }
        }
    }
}
