using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        [SerializeField] private bool collisionExpanded;
        [SerializeField] private bool collisionMovement, collisionHurt, collisionAttack = true, collisionProjectile = true;
        [SerializeField] private string collisionWindow, collisionShape, collisionWeaponKey;
        [SerializeField] private WeaponActionSet collisionContextWeapon;
        private const string AttackShapeDrag = "BladeLab.Workbench.AttackShape";
        private Vector2? attackShapeDragStart;
        private WeaponActionSet CollisionWeaponSource => collisionContextWeapon && collisionWeaponKey == SequenceWorkspaceKey
            ? collisionContextWeapon : ShownPresentation.SwordEquipment;
        private WeaponActionSet CollisionWeapon
        {
            get
            {
                var source = CollisionWeaponSource;
                return baseline ? source : WorkbenchDocumentStore.ExistingDraft(source) ?? source;
            }
        }
        private bool ArrowAction => Sword && CollisionWeapon && CollisionWeapon.FiresArrow((SwordMove)action);
        private bool MeleeShapeAction => Sword && action < 3 && !ArrowAction;
        private bool CollisionToolbarVisible => Sword && (jointInspection || collisionExpanded);

        internal static void OpenCollisionAction(SlashDefinition definition, WeaponActionSet equipment = null)
        {
            if (!definition) return;
            var window = GetWorkbench();
            window.EnsureDraft();
            if (!window.ResolvePoseDraft()) return;
            window.SelectResourceAction(definition);
            window.collisionContextWeapon = equipment;
            window.collisionWeaponKey = window.SequenceWorkspaceKey;
            window.baseline = false;
            window.jointInspection = true;
            window.collisionExpanded = true;
            window.collisionAttack = window.collisionProjectile = true;
            window.compactPage = window.ShowActionSidebars ? 0 : 4;
            window.Focus();
            window.Repaint();
        }

        private void DrawCollisionToolbar()
        {
            if (!CollisionToolbarVisible) return;
            using (new EditorGUILayout.HorizontalScope(WorkbenchChrome.Bar))
            {
                collisionMovement = GUILayout.Toggle(collisionMovement, "移动胶囊", WorkbenchChrome.Button);
                collisionHurt = GUILayout.Toggle(collisionHurt, "受击形状", WorkbenchChrome.Button);
                collisionAttack = GUILayout.Toggle(collisionAttack, "攻击形状", WorkbenchChrome.Button);
                collisionProjectile = GUILayout.Toggle(collisionProjectile, "弹体形状", WorkbenchChrome.Button);
            }
        }

        private bool DrawCollisionInspector()
        {
            if (!Sword) return false;
            collisionExpanded = EditorGUILayout.Foldout(collisionExpanded, "攻击碰撞体与结算窗口", true, WorkbenchChrome.Foldout);
            if (!collisionExpanded) return false;
            if (!ShowActionSidebars && GUILayout.Button("返回动作预览", WorkbenchChrome.Small)) compactPage = 0;
            if (collisionContextWeapon && collisionWeaponKey == SequenceWorkspaceKey &&
                GUILayout.Button($"预览采用原型武器 · {collisionContextWeapon.name} · 恢复当前装备", WorkbenchChrome.Small))
            {
                collisionContextWeapon = null;
                collisionWeaponKey = null;
                Repaint();
            }
            using (new EditorGUI.DisabledScope(baseline || !ArrowAction && lockedRows.Contains(2)))
            {
                if (ArrowAction)
                {
                    if (GUILayout.Button("定位发射帧", WorkbenchChrome.Small))
                    {
                        StopPlayback();
                        seconds = Shown.Get((SwordMove)action).Windup;
                    }
                    DrawProjectileShape(CollisionWeaponSource, saveButton: true);
                }
                else if (MeleeShapeAction)
                    DrawMeleeShapeInspector();
            }
            using (new EditorGUI.DisabledScope(baseline)) DrawHurtboxInspector();
            if (baseline) EditorGUILayout.LabelField("项目版本 · 切换到草稿以编辑", EditorStyles.miniLabel);
            return true;
        }

        private void DrawMeleeShapeInspector()
        {
            var settings = Shown.Get((SwordMove)action);
            var score = settings.Score;
            bool enabled = score?.UseAttackShapes == true;
            bool next = EditorGUILayout.Toggle("使用攻击形状", enabled);
            if (next != enabled)
            {
                Undo.RecordObject(draft, "切换攻击形状");
                score = EditableScore();
                score.UseAttackShapes = next;
                if (next && (score.Hits == null || score.Hits.Length == 0))
                {
                    var window = new ActionHitWindow { Start = 0f, End = Mathf.Max(1f / 60f, settings.ActiveSeconds) };
                    window.AttackShapes = new[] { NewMeleeShape() };
                    score.Hits = new[] { window };
                }
                else if (next && !score.Hits.Any(hit => hit.Enabled &&
                    (hit.AttackShapes ?? Array.Empty<CombatShape>()).Any(shape => !shape.Disabled)))
                {
                    var window = score.Hits.FirstOrDefault(hit => hit.Enabled) ?? score.Hits[0];
                    window.Enabled = true;
                    var shape = NewMeleeShape();
                    window.AttackShapes = (window.AttackShapes ?? Array.Empty<CombatShape>()).Append(shape).ToArray();
                    collisionWindow = window.Id;
                    collisionShape = shape.Id;
                    if (window.Until(settings) <= window.From(settings))
                        window.End = window.Start + 1f / 60f;
                }
                StopPlayback();
            }
            if (!next) return;
            if (!ActionScore.Enabled(score, 2)) EditorGUILayout.HelpBox("启用命中轨后，攻击形状才能结算。", MessageType.Info);
            var windows = score.Hits ?? Array.Empty<ActionHitWindow>();
            if (GUILayout.Button("在当前帧添加窗口", WorkbenchChrome.Small))
            {
                Undo.RecordObject(draft, "添加攻击窗口");
                int first = ActionVisuals.Frame(seconds);
                var added = new ActionHitWindow { Start = first / 60f, End = (first + 6) / 60f,
                    FollowContact = false, Group = $"第{windows.Length + 1}刀", AttackShapes = new[] { NewMeleeShape() } };
                score.Hits = windows.Append(added).ToArray();
                collisionWindow = added.Id;
                collisionShape = added.AttackShapes[0].Id;
                StopPlayback();
                return;
            }
            if (windows.Length == 0) return;
            var hit = SelectedCollisionWindow(windows) ?? windows[0];
            int index = Array.IndexOf(windows, hit);
            int chosen = WorkbenchChrome.Popup("攻击窗口", index, windows.Select(w => w.Group).ToArray());
            if (chosen != index)
            {
                hit = windows[chosen];
                collisionWindow = hit.Id;
                selectedItems.Clear();
                hasSelected = false;
                StopPlayback();
                seconds = TimelineSeek(hit.From(settings));
            }
            collisionWindow = hit.Id;
            int start = ActionVisuals.Frame(hit.From(settings)), end = ActionVisuals.Frame(hit.Until(settings));
            EditorGUI.BeginChangeCheck();
            bool active = EditorGUILayout.Toggle("启用窗口", hit.Enabled);
            string group = EditorGUILayout.DelayedTextField("伤害组", hit.Group ?? "", WorkbenchChrome.Field);
            bool follow = EditorGUILayout.Toggle("跟随起手结束", hit.FollowContact);
            start = Mathf.Clamp(EditorGUILayout.DelayedIntField("起始帧（含）", start, WorkbenchChrome.Number), 0, 35999);
            end = Mathf.Clamp(EditorGUILayout.DelayedIntField("结束帧（不含）", end, WorkbenchChrome.Number), start + 1, 36000);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(draft, "编辑攻击窗口");
                hit.Enabled = active;
                hit.Group = group.Trim();
                hit.FollowContact = follow;
                float offset = follow ? settings.Windup : 0f;
                hit.Start = start / 60f - offset;
                hit.End = end / 60f - offset;
                StopPlayback();
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("定位起始帧", WorkbenchChrome.Small))
                {
                    StopPlayback();
                    seconds = TimelineSeek(hit.From(settings));
                }
                if (GUILayout.Button("删除窗口", WorkbenchChrome.Small))
                {
                    Undo.RecordObject(draft, "删除攻击窗口");
                    score.Hits = windows.Where(w => w != hit).ToArray();
                    collisionWindow = collisionShape = null;
                    return;
                }
            }
            var shapes = hit.AttackShapes;
            var anchors = new[] { "", "Weapon", "Root", "RightHand", "LeftHand", "Body", "Head" };
            if (viewport != null) anchors = anchors.Concat(viewport.PoseBones.Select(b => b.Key)).Distinct().ToArray();
            if (CombatShapeAuthoring.DrawShapeList(ref shapes, ref collisionShape, "攻击形状", NewMeleeShape, anchors))
            {
                Undo.RecordObject(draft, "编辑攻击形状");
                hit.AttackShapes = shapes;
                StopPlayback();
            }
            if (!baseline && !lockedRows.Contains(2))
            {
                var selected = (hit.AttackShapes ?? Array.Empty<CombatShape>()).FirstOrDefault(shape => shape.Id == collisionShape);
                if (!string.IsNullOrEmpty(selected.Id)) DrawAttackShapeDragSource(selected);
            }
        }

        private void DrawAttackShapeDragSource(CombatShape shape)
        {
            Rect rect = GUILayoutUtility.GetRect(new GUIContent("拖到命中轨以复制形状"), WorkbenchChrome.Small);
            GUI.Box(rect, "拖到命中轨以复制形状", WorkbenchChrome.Small);
            EditorGUIUtility.AddCursorRect(rect, MouseCursor.Pan);
            var evt = Event.current;
            if (evt.type == EventType.MouseDown && evt.button == 0 && rect.Contains(evt.mousePosition))
            {
                attackShapeDragStart = evt.mousePosition;
                evt.Use();
            }
            if (evt.rawType == EventType.MouseUp) attackShapeDragStart = null;
            if (evt.type != EventType.MouseDrag || !attackShapeDragStart.HasValue ||
                Vector2.Distance(attackShapeDragStart.Value, evt.mousePosition) < 4f) return;
            attackShapeDragStart = null;
            DragAndDrop.PrepareStartDrag();
            DragAndDrop.SetGenericData(AttackShapeDrag, shape);
            DragAndDrop.StartDrag(shape.DisplayName);
            evt.Use();
        }

        private void DropAttackShape(Rect track, float length)
        {
            var evt = Event.current;
            if (evt.type != EventType.DragUpdated && evt.type != EventType.DragPerform ||
                DragAndDrop.GetGenericData(AttackShapeDrag) is not CombatShape shape ||
                !track.Contains(evt.mousePosition) || baseline || lockedRows.Contains(2) || !MeleeShapeAction) return;
            var settings = draft.Data.Get((SwordMove)action);
            var score = settings.Score;
            if (score?.UseAttackShapes != true) return;
            DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
            if (evt.type == EventType.DragPerform)
            {
                DragAndDrop.AcceptDrag();
                CreateAttackShapeDrop(shape, viewStart + (evt.mousePosition.x - track.x) / track.width * length);
            }
            evt.Use();
        }

        private void CreateAttackShapeDrop(CombatShape shape, float dropTime)
        {
            var settings = draft.Data.Get((SwordMove)action);
            var score = settings.Score;
            Undo.RecordObject(draft, "从时间轴添加攻击形状");
            int frame = Mathf.Max(0, Mathf.RoundToInt(dropTime * 60f));
            float time = frame / 60f;
            var windows = score.Hits ?? Array.Empty<ActionHitWindow>();
            var hit = windows.FirstOrDefault(window => window.Enabled &&
                time >= window.From(settings) && time < window.Until(settings));
            if (hit == null)
            {
                hit = new ActionHitWindow { Group = $"第{windows.Length + 1}刀", FollowContact = false,
                    Start = time, End = (frame + 6) / 60f };
                score.Hits = windows.Append(hit).ToArray();
            }
            shape = CombatShapeAuthoring.Duplicate(shape);
            hit.AttackShapes = (hit.AttackShapes ?? Array.Empty<CombatShape>()).Append(shape).ToArray();
            collisionWindow = hit.Id;
            collisionShape = shape.Id;
            selectedItems.Clear();
            hasSelected = false;
            StopPlayback();
            seconds = TimelineSeek(time);
            Repaint();
        }

        private static CombatShape NewMeleeShape()
        {
            var shape = CombatShape.Create(CombatShapeKind.Capsule, "武器攻击体");
            shape.Center = new Vector3(0f, 0f, .55f);
            shape.Euler = Vector3.right * 90f;
            shape.Radius = .14f;
            shape.Height = 1.1f;
            return shape;
        }

        private ActionHitWindow SelectedCollisionWindow(ActionHitWindow[] windows)
        {
            if (windows == null) return null;
            if (hasSelected)
            {
                var marked = windows.FirstOrDefault(w => selectedMark.Id == w.Id + ".start" || selectedMark.Id == w.Id + ".end");
                if (marked != null) return marked;
            }
            return windows.FirstOrDefault(w => w.Id == collisionWindow);
        }

        private void DrawProjectileShape(WeaponActionSet source, bool saveButton)
        {
            if (!source) return;
            var working = baseline ? source : WorkbenchDocumentStore.ExistingDraft(source) ?? source;
            var shape = working.ProjectileCollision;
            EditorGUILayout.LabelField("来源", source.name + " · 武器动作集");
            if (CombatShapeAuthoring.DrawProjectile(ref shape, working.ArrowHalfWidth, "箭矢"))
            {
                var edited = WorkbenchDocumentStore.Edit(source);
                Undo.RecordObject(edited, "编辑弹体形状");
                edited.ProjectileCollision = shape;
                WorkbenchDocumentStore.Notify();
                StopPlayback();
            }
            if (string.IsNullOrEmpty(shape.Id))
                EditorGUILayout.LabelField("默认碰撞半宽", $"{working.ArrowHalfWidth:0.00} m");
            if (!saveButton) return;
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode || !WorkbenchDocumentStore.IsDirty(source)))
                if (GUILayout.Button("保存武器动作集", WorkbenchChrome.Small))
                {
                    if (!WorkbenchDocumentStore.SaveDocument(source, out string error)) status = error;
                    else status = "武器动作集已保存。";
                }
        }

        private void ConfigureCollisionViewport()
        {
            viewport.ShowMovementShape = jointInspection && collisionMovement;
            viewport.ShowHurtShapes = jointInspection && collisionHurt;
            viewport.ConfiguredFighterBody = viewport.ShowHurtShapes || viewport.ShowMovementShape ? PlayerCollisionPreview : default;
            viewport.ShowAttackShapes = (jointInspection || collisionExpanded) && collisionAttack;
            viewport.ShowProjectileShape = (jointInspection || collisionExpanded) && collisionProjectile;
            viewport.SelectedAttackWindow = null;
            viewport.SelectedCollisionShape = collisionExpanded ? collisionShape : null;
            viewport.BeginCollisionEdit = null;
            viewport.ChangeCollisionShape = null;
            if (MeleeShapeAction)
            {
                var hit = SelectedCollisionWindow(Shown.Get((SwordMove)action).Score?.Hits);
                viewport.SelectedAttackWindow = collisionExpanded ? hit?.Id : null;
                if (hit == null || baseline || !collisionExpanded || lockedRows.Contains(2)) return;
                viewport.BeginCollisionEdit = () =>
                {
                    StopPlayback();
                    Undo.RegisterCompleteObjectUndo(draft, "移动攻击形状");
                };
                viewport.ChangeCollisionShape = shape =>
                {
                    int i = Array.FindIndex(hit.AttackShapes, item => item.Id == shape.Id);
                    if (i < 0) return;
                    hit.AttackShapes[i] = shape;
                    Repaint();
                };
            }
            else if (ArrowAction)
            {
                var source = CollisionWeaponSource;
                viewport.SelectedCollisionShape = collisionExpanded ? CollisionWeapon.ProjectileCollision.Id : null;
                if (!source || baseline || !collisionExpanded) return;
                viewport.BeginCollisionEdit = () =>
                {
                    StopPlayback();
                    Undo.RegisterCompleteObjectUndo(WorkbenchDocumentStore.Edit(source), "移动弹体形状");
                };
                viewport.ChangeCollisionShape = shape =>
                {
                    WorkbenchDocumentStore.Edit(source).ProjectileCollision = shape;
                    WorkbenchDocumentStore.Notify();
                    Repaint();
                };
            }
        }
    }
}
