using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace BladeLab.Editor
{
    public enum LevelDraftOperationKind { Upsert, Remove, SetAtmosphere }

    [Serializable]
    public struct LevelDraftOperation
    {
        public LevelDraftOperationKind Kind;
        public string Id;
        public LevelElement Element;
        public LevelAtmosphere Atmosphere;
    }

    public static class LevelLayoutDraft
    {
        public const int MaxElements = 160;

        public static bool TryApply(LevelLayoutData source, LevelDraftOperation[] operations, out LevelLayoutData result, out string error)
        {
            result = null;
            if (source == null || operations == null || operations.Length == 0 || operations.Length > MaxElements)
            {
                error = "草稿必须包含 1 至 " + MaxElements + " 项操作。";
                return false;
            }
            var elements = new List<LevelElement>(source.Elements ?? Array.Empty<LevelElement>());
            LevelAtmosphere atmosphere = source.Atmosphere;
            foreach (LevelDraftOperation operation in operations)
            {
                switch (operation.Kind)
                {
                    case LevelDraftOperationKind.Upsert:
                        if (!ValidId(operation.Element.Id) ||
                            !string.IsNullOrEmpty(operation.Id) && operation.Id != operation.Element.Id)
                        {
                            error = "写入关卡元素需要一致的有效 ID。";
                            return false;
                        }
                        int index = elements.FindIndex(e => e.Id == operation.Element.Id);
                        if (index < 0) elements.Add(operation.Element);
                        else elements[index] = operation.Element;
                        break;
                    case LevelDraftOperationKind.Remove:
                        if (!ValidId(operation.Id) || elements.RemoveAll(e => e.Id == operation.Id) != 1)
                        {
                            error = "找不到唯一的待删除元素 " + operation.Id;
                            return false;
                        }
                        break;
                    case LevelDraftOperationKind.SetAtmosphere:
                        atmosphere = operation.Atmosphere;
                        break;
                    default:
                        error = "草稿包含未允许的关卡操作。";
                        return false;
                }
            }
            LevelLayoutData staged = source.Copy();
            staged.Elements = elements.ToArray();
            staged.Atmosphere = atmosphere;
            string[] issues = Validate(staged);
            if (issues.Length != 0)
            {
                error = string.Join("\n", issues);
                return false;
            }
            result = staged;
            error = null;
            return true;
        }

        public static string[] Validate(LevelLayoutData data) => Validate(data, true);

        internal static string[] Validate(LevelLayoutData data, bool validateEnemyArchetypes)
        {
            if (data?.Elements == null) return new[] { "关卡缺少元素数据。" };
            if (data.Elements.Length > MaxElements) return new[] { $"单关卡最多 {MaxElements} 个元素。" };
            var issues = new List<string>();
            if (data.Course?.Enabled == true && data.Course.Validate() is string problem) issues.Add(problem);
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var encounters = new HashSet<string>(data.Elements.Where(e => e.Kind == LevelElementKind.Encounter).Select(e => e.Id),
                StringComparer.Ordinal);
            int spawns = 0;
            foreach (LevelElement element in data.Elements)
            {
                string title = element.Id ?? "(无 ID)";
                if (data.Course?.Enabled == true && element.Id?.StartsWith("range-", StringComparison.Ordinal) == true)
                    issues.Add("综合测试场已保留 range- 前缀。");
                if (!ValidId(element.Id) || !ids.Add(element.Id)) issues.Add(title + " 的 ID 无效或重复。");
                if (element.Label?.Length > 80 || !Enum.IsDefined(typeof(LevelElementKind), element.Kind))
                    issues.Add(title + " 的名称或类型无效。");
                if (!Enum.IsDefined(typeof(LevelWorkLayer), element.WorkLayer))
                    issues.Add(title + " 的工作图层无效。");
                if (!Within(element.Position, -30f, 30f) || !Within(element.Rotation, -360f, 360f) ||
                    !Within(element.Size, .05f, 60f) || !ValidColor(element.Color))
                    issues.Add(title + " 的位置、旋转、尺寸或颜色超出范围。");
                var visibility = element.Visibility;
                if (element.IsSolid && (!Enum.IsDefined(typeof(SurfaceRole), visibility.Role) ||
                    !Enum.IsDefined(typeof(OcclusionMode), visibility.Mode) || visibility.Floor < 0 ||
                    !Within(visibility.BaseHeight,0,1)))
                    issues.Add(title + " 的遮挡类型、楼层或墙基高度无效。");
                if (element.Kind == LevelElementKind.PlayerSpawn) spawns++;
                if (element.IsSolid && element.OverrideBlocking && (element.Blocking & ~LevelCollisionChannel.All) != 0)
                    issues.Add(title + " 的环境阻挡类别无效。");
                if (element.OverrideCollision &&
                    (element.Kind == LevelElementKind.PlayerSpawn || element.Kind == LevelElementKind.EnemySpawn) &&
                    !element.ActorCollision.Validate(out string collisionError))
                    issues.Add(title + "：" + collisionError);
                if (element.Kind == LevelElementKind.EnemySpawn)
                {
                    var archetype = validateEnemyArchetypes ? WorkbenchDocumentStore.ExistingDraft(element.Enemy) ?? element.Enemy : null;
                    if (archetype && !archetype.Validate(out string enemyError)) issues.Add(title + "：" + enemyError);
                    if (element.OverrideRetreatRange && !EnemyArchetype.ValidRetreatRange(element.RetreatRange))
                        issues.Add(title + "：后跳距离必须为有限的非负米数。");
                    else if (!element.Enemy && !Enum.IsDefined(typeof(SlimeKind), element.EnemyKind))
                        issues.Add(title + " 的敌人类型无效。");
                }
                if (element.Kind == LevelElementKind.Light && !Within(element.LightIntensity, 0f, 8f))
                    issues.Add(title + " 的灯光强度须在 0 至 8 之间。");
                if (!string.IsNullOrEmpty(element.EncounterId) &&
                    (!(element.Kind == LevelElementKind.EnemySpawn || element.Kind == LevelElementKind.Trigger ||
                       element.Kind == LevelElementKind.Exit) || !encounters.Contains(element.EncounterId)))
                    issues.Add(title + " 引用了无效的遭遇区域。");
            }
            if (spawns > 1) issues.Add("每个关卡最多放置一个玩家出生点。");
            LevelAtmosphere a = data.Atmosphere;
            var v = a.Visibility;
            if (!v.Equals(default(VisibilitySettings)) && (!Within(v.Fade,.02f,.6f) ||
                !Within(v.Restore,.02f,1) || !Within(v.Delay,0,.5f) ||
                !Within(v.Margin,.05f,.8f) || !Within(v.CameraTime,.05f,1)))
                issues.Add("遮挡过渡与镜头参数超出范围。");
            if (!ValidColor(a.AmbientColor) || !ValidColor(a.BackgroundColor) || !ValidColor(a.FogColor) || !ValidColor(a.SunColor) ||
                !Within(a.SunRotation, -360f, 360f) || !Within(a.SunIntensity, 0f, 8f) ||
                !Within(a.FogDensity, 0f, .2f) || !Within(a.AmbientVolume, 0f, 1f))
                issues.Add("环境色、日光、雾或环境音量超出范围。");
            return issues.ToArray();
        }

        internal static bool ValidId(string id) => !string.IsNullOrEmpty(id) && id.Length <= 48 &&
            id.All(c => c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' || c == '_' || c == '-');

        private static bool ValidColor(Color value) => Within(value.r, 0f, 1f) && Within(value.g, 0f, 1f) &&
            Within(value.b, 0f, 1f) && Within(value.a, 0f, 1f);

        private static bool Within(Vector3 value, float min, float max) =>
            Within(value.x, min, max) && Within(value.y, min, max) && Within(value.z, min, max);

        private static bool Within(float value, float min, float max) => value >= min && value <= max;
    }
}
