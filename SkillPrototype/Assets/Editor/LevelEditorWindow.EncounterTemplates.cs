using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class LevelEditorWindow
    {
        [SerializeField] private LevelEncounterTemplate encounterTemplate;
        [SerializeField] private string templateAnchorId;
        [SerializeField] private Vector3 templatePosition, templateRotation;
        private readonly Dictionary<string, string> templateLinks = new Dictionary<string, string>(StringComparer.Ordinal);

        private void DrawEncounterTemplateTools()
        {
            LevelElement[] selection = Elements.Where(e => checkedElements.Contains(e.Id) && CanEditElement(e)).ToArray();
            if (selection.Length > 0)
            {
                int index = Mathf.Max(0, Array.FindIndex(selection, e => e.Id == templateAnchorId));
                index = WorkbenchChrome.Popup("模板锚点", index, selection.Select(e => e.DisplayName).ToArray());
                templateAnchorId = selection[index].Id;
                if (GUILayout.Button($"将勾选的 {selection.Length} 项存为遭遇模板", WorkbenchChrome.Standard))
                    Run(() => SaveEncounterTemplate(selection, selection[index]));
            }
            var chosen = (LevelEncounterTemplate)EditorGUILayout.ObjectField("遭遇模板", encounterTemplate,
                typeof(LevelEncounterTemplate), false);
            if (chosen != encounterTemplate)
            {
                encounterTemplate = chosen;
                templateLinks.Clear();
            }
            if (!encounterTemplate) return;
            templatePosition = EditorGUILayout.Vector3Field("落地位置", templatePosition);
            templateRotation = EditorGUILayout.Vector3Field("落地旋转", templateRotation);
            if (SelectedIndex >= 0 && CanEditElement(Elements[SelectedIndex]) &&
                GUILayout.Button("沿用当前元素位置与朝向", WorkbenchChrome.Small))
            {
                templatePosition = Elements[SelectedIndex].Position;
                templateRotation = Elements[SelectedIndex].Rotation;
            }
            LevelElement[] templateElements = encounterTemplate.Elements ?? Array.Empty<LevelElement>();
            var internalIds = new HashSet<string>(templateElements.Select(e => e.Id), StringComparer.Ordinal);
            LevelElement[] choices = Elements.Where(e => e.Kind == LevelElementKind.Encounter).ToArray();
            bool allResolved = true;
            foreach (LevelElement part in templateElements)
            {
                if (string.IsNullOrEmpty(part.EncounterId) || internalIds.Contains(part.EncounterId)) continue;
                var links = new List<string> { null, "" };
                var labels = new List<string> { "选择外部关系", "断开关联" };
                if (encounterTemplate.SourceLayoutGuid == LayoutGuid && choices.Any(e => e.Id == part.EncounterId))
                {
                    labels.Add("保留原遭遇");
                    links.Add(part.EncounterId);
                }
                foreach (LevelElement target in choices.Where(e => !links.Contains(e.Id)))
                {
                    labels.Add("改绑 · " + target.DisplayName);
                    links.Add(target.Id);
                }
                templateLinks.TryGetValue(part.Id, out string link);
                int value = WorkbenchChrome.Popup(part.DisplayName, Mathf.Max(0, links.IndexOf(link)), labels.ToArray());
                templateLinks[part.Id] = links[value];
                allResolved &= value > 0;
            }
            using (new EditorGUI.DisabledScope(!allResolved || templateElements.Length == 0))
                if (GUILayout.Button("放置遭遇模板", WorkbenchChrome.Standard)) Run(PlaceEncounterTemplate);
        }

        private void SaveEncounterTemplate(LevelElement[] selection, LevelElement anchor)
        {
            string path = EditorUtility.SaveFilePanelInProject("保存遭遇模板", anchor.DisplayName + "模板", "asset", "选择模板路径");
            if (string.IsNullOrEmpty(path)) return;
            if (EnemyVariantTransaction.PathIsOccupied(path))
                throw new InvalidOperationException("该路径已有资产，请选择新名称。");
            var asset = CreateInstance<LevelEncounterTemplate>();
            asset.Elements = CaptureEncounterTemplate(selection, anchor);
            asset.SourceLayoutGuid = LayoutGuid;
            AssetDatabase.CreateAsset(asset, path);
            AssetDatabase.SaveAssetIfDirty(asset);
            encounterTemplate = asset;
            templateLinks.Clear();
            templatePosition = anchor.Position;
            templateRotation = anchor.Rotation;
        }

        internal static LevelElement[] CaptureEncounterTemplate(IEnumerable<LevelElement> selection, LevelElement anchor)
        {
            Quaternion inverse = Quaternion.Inverse(anchor.Orientation);
            return selection.Select(source =>
            {
                // Templates store box centres and actor feet in anchor-local space.
                source.Position = inverse * (source.Centre - anchor.Position);
                source.Rotation = (inverse * source.Orientation).eulerAngles;
                source.TemplateSource = null;
                source.TemplateInstanceId = null;
                source.TemplateElementId = null;
                return source;
            }).ToArray();
        }

        internal static LevelElement[] ExpandEncounterTemplate(LevelEncounterTemplate template, Vector3 position,
            Quaternion rotation, IReadOnlyDictionary<string, string> externalLinks)
        {
            string instanceId = Guid.NewGuid().ToString("N");
            var ids = template.Elements.ToDictionary(e => e.Id, e => Guid.NewGuid().ToString("N"), StringComparer.Ordinal);
            return template.Elements.Select(source =>
            {
                string oldId = source.Id;
                string link = source.EncounterId;
                if (!string.IsNullOrEmpty(link) && !ids.TryGetValue(link, out source.EncounterId) &&
                    (!externalLinks.TryGetValue(oldId, out source.EncounterId) || source.EncounterId == null))
                    throw new InvalidOperationException("请选择 " + source.DisplayName + " 的外部遭遇关联。");
                source.TemplateSource = template;
                source.TemplateInstanceId = instanceId;
                source.TemplateElementId = oldId;
                source.Id = ids[oldId];
                source.Position = position + rotation * source.Position;
                if (source.IsSolid || source.IsVolume) source.Position -= Vector3.up * source.Size.y * .5f;
                source.Rotation = (rotation * source.Orientation).eulerAngles;
                return source;
            }).ToArray();
        }

        private void PlaceEncounterTemplate()
        {
            LevelElement[] expanded = ExpandEncounterTemplate(encounterTemplate, templatePosition,
                Quaternion.Euler(templateRotation), templateLinks);
            if (expanded.Any(e => !CanEditElement(e)))
                throw new InvalidOperationException("请先显示并解锁模板使用的工作图层。");
            LevelDraftOperation[] operations = expanded.Select(e => new LevelDraftOperation
                { Kind = LevelDraftOperationKind.Upsert, Element = e }).ToArray();
            if (!LevelLayoutDraft.TryApply(layout.Data, operations, out LevelLayoutData next, out string error))
                throw new InvalidOperationException(error);
            WriteData(next, "放置遭遇模板");
            checkedElements.Clear();
            checkedElements.AddRange(expanded.Select(e => e.Id));
            selectedId = expanded.First().Id;
            SetStatus($"已放置 {expanded.Length} 个元素。");
        }
    }
}
