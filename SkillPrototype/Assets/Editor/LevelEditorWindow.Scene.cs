using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace BladeLab.Editor
{
    public sealed partial class LevelEditorWindow
    {
        private void DrawScene(SceneView view)
        {
            if ((owner && !owner.IsLevelPanelVisible) || !layout || EditorApplication.isPlayingOrWillChangePlaymode || !preview) return;
            PreviewCourse((staged ?? layout.Data).Course);
            if (solo && layout.Data.Course?.Enabled == true && staged == null) return;
            if (placing && staged == null) HandlePlacement();
            if (staged != null)
            {
                foreach (LevelElement element in staged.Elements)
                {
                    if (!IsLayerVisible(element.WorkLayer)) continue;
                    LevelElement before = Array.Find(Elements, old => old.Id == element.Id);
                    bool unchanged = before.Equals(element) ||
                        JsonUtility.ToJson(before) == JsonUtility.ToJson(element);
                    DrawElement(element, unchanged ? element.Color : new Color(.40f, 1f, .55f), false, false);
                }
                foreach (LevelElement before in Elements)
                    if (IsLayerVisible(before.WorkLayer) && !staged.Elements.Any(element => element.Id == before.Id))
                        DrawElement(before, new Color(1f, .35f, .32f), false, false);
                return;
            }

            foreach (LevelElement element in Elements)
                if (IsLayerVisible(element.WorkLayer))
                    DrawElement(element, element.Color, element.Id == selectedId, !placing && CanEditElement(element));

            int index = SelectedIndex;
            if (index < 0 || placing) return;
            LevelElement selected = Elements[index];
            if (!CanEditElement(selected)) return;
            if (selected.Kind == LevelElementKind.PlayerSpawn || selected.Kind == LevelElementKind.EnemySpawn)
            {
                CombatBody body = LevelActorBody(selected);
                var anchor = Matrix4x4.TRS(selected.Position, Quaternion.Euler(0f, selected.Rotation.y, 0f), Vector3.one);
                GameObject model = selected.Enemy
                    ? WorkbenchDocumentStore.Edit(selected.Enemy).ModelPrefab : null;
                if (CombatShapeAuthoring.DrawScene(ref body, anchor, selected.OverrideCollision, ref selectedActorShape, RestBone))
                {
                    selected.ActorCollision = body;
                    Run(() => Replace(selected));
                    RepaintPanel();
                    return;
                }

                Matrix4x4 RestBone(string key)
                {
                    if (!model || string.IsNullOrEmpty(key)) return Matrix4x4.identity;
                    var root = model.transform;
                    var bone = key == "Model" ? root : key.StartsWith("Model/", StringComparison.Ordinal) ? root.Find(key.Substring(6)) : null;
                    return bone ? root.localToWorldMatrix.inverse * bone.localToWorldMatrix : Matrix4x4.identity;
                }
            }
            EditorGUI.BeginChangeCheck();
            if (Tools.current == Tool.Rotate)
            {
                Quaternion rotation = Handles.RotationHandle(selected.Orientation, selected.Centre);
                selected.Rotation = rotation.eulerAngles;
            }
            else if (Tools.current == Tool.Scale && (selected.IsSolid || selected.IsVolume))
            {
                Vector3 size = Handles.ScaleHandle(selected.Size, selected.Centre, selected.Orientation,
                    HandleUtility.GetHandleSize(selected.Centre));
                selected.Size = new Vector3(Mathf.Max(.05f, size.x), Mathf.Max(.05f, size.y), Mathf.Max(.05f, size.z));
            }
            else
                selected.Position = Handles.PositionHandle(selected.Position, Quaternion.identity);
            if (!EditorGUI.EndChangeCheck()) return;
            if (snap && selected.Position != Elements[index].Position) selected = Snap(selected);
            Run(() => Replace(selected));
            RepaintPanel();
        }

        private void HandlePlacement()
        {
            Event input = Event.current;
            if (input.type == EventType.Layout) HandleUtility.AddDefaultControl(GUIUtility.GetControlID(FocusType.Passive));
            if (input.type == EventType.KeyDown && input.keyCode == KeyCode.Escape)
            {
                placing = false;
                input.Use();
                RepaintPanel();
                return;
            }
            if (input.alt || !LevelLayoutValidation.TryPick(layout.Data, HandleUtility.GUIPointToWorldRay(input.mousePosition),
                out Vector3 point)) return;
            using (new Handles.DrawingScope(new Color(.9f, .85f, .45f)))
            {
                Handles.DrawWireDisc(point, Vector3.up, .35f);
                Handles.Label(point + Vector3.up * .45f, "点击放置 · " + KindNames[(int)palette]);
            }
            if (input.type == EventType.MouseMove) SceneView.RepaintAll();
            if (input.type != EventType.MouseDown || input.button != 0) return;
            Run(() => Add(point));
            placing = false;
            input.Use();
            RepaintPanel();
        }

        private void DrawElement(LevelElement element, Color color, bool selected, bool selectable)
        {
            float size = HandleUtility.GetHandleSize(element.Centre);
            CompareFunction previous = Handles.zTest;
            Handles.zTest = CompareFunction.Always;
            try
            {
                using (new Handles.DrawingScope(selected ? new Color(1f, .86f, .50f) : color))
                {
                    if (element.IsSolid || element.IsVolume)
                    {
                        Matrix4x4 transform = Matrix4x4.TRS(element.Centre, element.Orientation, Vector3.one);
                        using (new Handles.DrawingScope(transform))
                            Handles.DrawWireCube(Vector3.zero, element.Size);
                    }
                    else
                    {
                        Vector3 start = element.Position + Vector3.up * .035f;
                        float radius = element.Kind == LevelElementKind.Light ? Mathf.Min(element.Size.x, 12f) : .34f;
                        Handles.DrawWireDisc(start, Vector3.up, radius);
                        if (element.Kind == LevelElementKind.PlayerSpawn || element.Kind == LevelElementKind.EnemySpawn)
                        {
                            Vector3 direction = element.Orientation * Vector3.forward;
                            Handles.ArrowHandleCap(0, start, Quaternion.LookRotation(direction), .75f, EventType.Repaint);
                        }
                    }
                    if (selectable && Handles.Button(element.Centre, Quaternion.identity, size * .035f, size * .06f, Handles.DotHandleCap))
                    {
                        SelectElement(element.Id, Event.current.shift);
                        RepaintPanel();
                    }
                    if (selected || !element.IsSolid)
                    {
                        string suffix = element.IsSolid ? BlockingLabel(element.EffectiveBlocking) : "";
                        Handles.Label(element.Centre + Vector3.up * size * .065f, element.DisplayName + suffix);
                    }
                }
            }
            finally { Handles.zTest = previous; }
        }

        private static string BlockingLabel(LevelCollisionChannel channels)
        {
            if (channels == LevelCollisionChannel.None) return " · 无阻挡";
            string label = " ·";
            if ((channels & LevelCollisionChannel.Movement) != 0) label += " 移动";
            if ((channels & LevelCollisionChannel.Melee) != 0) label += " 近战";
            if ((channels & LevelCollisionChannel.Projectile) != 0) label += " 投射物";
            return label;
        }

        private static CombatBody LevelActorBody(LevelElement element)
        {
            if (element.Kind == LevelElementKind.PlayerSpawn) return element.GetActorCollision(.28f, 1.7f);
            float radius = element.Enemy && element.Enemy.Tuning != null
                ? element.Enemy.Tuning.BodyRadius : SlimeTuning.Default(element.EnemyKind).BodyRadius;
            return element.GetActorCollision(radius, 1f);
        }

        private void Frame()
        {
            var scene = SceneView.lastActiveSceneView ? SceneView.lastActiveSceneView : GetWindow<SceneView>();
            LevelElement[] elements = (staged?.Elements ?? Elements).Where(e => IsLayerVisible(e.WorkLayer)).ToArray();
            if (elements.Length == 0) return;
            var bounds = new Bounds(elements[0].Centre, Vector3.zero);
            foreach (LevelElement element in elements)
            {
                if (element.IsSolid || element.IsVolume)
                {
                    Vector3 extent = Vector3.one * (element.Size.magnitude * .5f);
                    bounds.Encapsulate(element.Centre - extent);
                    bounds.Encapsulate(element.Centre + extent);
                }
                else bounds.Encapsulate(element.Position);
            }
            scene.LookAt(bounds.center, Quaternion.Euler(59f, 0f, 0f), Mathf.Max(3f, bounds.extents.magnitude * 1.15f), true, false);
            scene.Repaint();
        }
    }
}
