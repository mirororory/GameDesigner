using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        public static void VerifyVisualWorkbench()
        {
            VerifyUiScale();
            VerifyEditor();
            VerifyWorkspaceLayout();
            WorkbenchViewport.VerifyBatch();
            VerifyAssetEditing();
        }

        public static void VerifyUiScale()
        {
            var standard = new Rect(0, 0, 1920, 1080);
            var dense = new Rect(1920, -360, 2560, 1440);
            var small = new Rect(-1536, 83, 1536, 864);
            Rect DisplayAt(Vector2 point) => dense.Contains(point) ? dense : small.Contains(point) ? small : standard;

            var window = new Rect(1425, 100, 1000, 600);
            Check(FindWorkspaceDisplay(window, standard, DisplayAt) == standard, "Straddling displays does not toggle around the midpoint");
            window.x += 65f;
            Check(FindWorkspaceDisplay(window, standard, DisplayAt) == dense, "The display covering most of the moved window wins");
            window.x -= 150f;
            Check(FindWorkspaceDisplay(window, dense, DisplayAt) == standard, "Moving the window back selects the original display");
            window.x = -1000f;
            Check(FindWorkspaceDisplay(window, standard, DisplayAt) == small, "A display left of the origin is detected");

            var wide = new Vector2(2200, 1200);
            const float manual = 1.6f;
            Check(Mathf.Approximately(ResolveUiScale(true, manual, standard.height, wide), 1f), "Auto fits the standard display");
            Check(Mathf.Approximately(ResolveUiScale(true, manual, small.height, wide), .8f), "Auto reduces scale on a smaller display");
            float denseScale = ResolveUiScale(true, manual, dense.height, wide);
            Check(Mathf.Approximately(denseScale, 1.35f), "Auto increases scale at higher logical resolution");
            Check(ResolveUiScale(true, manual, dense.height, new Vector2(640, 440)) < 1f, "Auto reduces scale for a narrow window");
            Check(Mathf.Approximately(ResolveUiScale(true, manual, dense.height, wide), denseScale), "Auto restores scale when the window grows again");
            Check(Mathf.Approximately(ResolveUiScale(false, manual, standard.height, new Vector2(640, 440)), manual) &&
                Mathf.Approximately(ResolveUiScale(false, manual, dense.height, wide), manual), "Manual stays at the saved scale across displays and window sizes");
            Debug.Log("WORKBENCH AUTO SCALE VERIFIED · monitor overlap, boundary stability, logical resolution, narrow window and manual scale");
        }

        private static void VerifyDiskImport()
        {
            string source = Path.GetFullPath(Path.Combine(Application.dataPath, "../Temp/asset-import-" + Guid.NewGuid().ToString("N") + ".obj"));
            bool hadImportFolder = AssetDatabase.IsValidFolder("Assets/WorkbenchImports");
            string folder = "Assets/WorkbenchImports/" + Guid.NewGuid().ToString("N");
            string guid = null;
            try
            {
                File.WriteAllText(source, "o Preview\nv 0 0 0\nv 1 0 0\nv 0 1 0\nf 1 2 3\n");
                var item = WorkbenchExternalAssets.LooseFile(source);
                var first = WorkbenchExternalAssets.Import(item, folder, false, out _);
                guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(first));
                Check(first is GameObject && WorkbenchExternalAssets.Import(item, folder, false, out _) == first, "Manual disk import and repeated source reuse");
            }
            finally
            {
                if (File.Exists(source)) File.Delete(source);
                if (!string.IsNullOrEmpty(guid))
                {
                    WorkbenchLocalAssetStore.instance.imports.RemoveAll(item => item.guid == guid);
                    WorkbenchLocalAssetStore.instance.Persist();
                }
                if (AssetDatabase.IsValidFolder(folder)) AssetDatabase.DeleteAsset(folder);
                if (!hadImportFolder && Directory.Exists("Assets/WorkbenchImports") && !Directory.EnumerateFileSystemEntries("Assets/WorkbenchImports").Any()) AssetDatabase.DeleteAsset("Assets/WorkbenchImports");
            }
        }
        private void VisualResetForCheck()
        {
            selectedObjectId = null; hiddenObject = null; focusWorkspace = false; baseline = false;
            presentation.VisualActions.Clear(); presentation.Character = null; resourceAction = null; poseDirty = false;
            libraryTab = 1;
        }
        private static bool captureWindow;
        public static void CaptureWorkbench()
        {
            captureWindow = true;
            try { VerifyAssetEditing(); }
            finally { captureWindow = false; }
        }
        private void CaptureWindow(string name)
        {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            var host = typeof(EditorWindow).GetField("m_Parent",flags).GetValue(this);
            typeof(EditorWindow).GetMethod("RepaintImmediately",flags).Invoke(this,null);
            float density = EditorGUIUtility.pixelsPerPoint;
            var rect = new Rect(0,0,Mathf.Round(position.width * density),Mathf.Round(position.height * density));
            Debug.Log($"WORKBENCH CAPTURE {name} {rect.size} pixels, density {density}");
            int w = Mathf.RoundToInt(rect.width), h = Mathf.RoundToInt(rect.height);
            var render = RenderTexture.GetTemporary(w,h,0,RenderTextureFormat.ARGB32);
            var previous = RenderTexture.active;
            var texture = new Texture2D(w,h,TextureFormat.RGB24,false);
            try
            {
                var grab = typeof(EditorWindow).Assembly.GetType("UnityEditor.GUIView").GetMethod("GrabPixels",flags);
                grab.Invoke(host,new object[] { render, rect });
                RenderTexture.active = render; texture.ReadPixels(rect,0,0);
                if (SystemInfo.graphicsUVStartsAtTop)
                {
                    var pixels = texture.GetPixels32();
                    for (int y = 0; y < h/2; y++) for (int x = 0; x < w; x++)
                    { int a = y*w+x, b=(h-1-y)*w+x; (pixels[a], pixels[b])=(pixels[b],pixels[a]); }
                    texture.SetPixels32(pixels);
                }
                texture.Apply();
                var dir = Path.GetFullPath(Path.Combine(Application.dataPath,"../Logs/WorkbenchCapture"));
                Directory.CreateDirectory(dir); File.WriteAllBytes(Path.Combine(dir,name+".png"),texture.EncodeToPNG());
            }
            finally { RenderTexture.active = previous; RenderTexture.ReleaseTemporary(render); DestroyImmediate(texture); }
        }
        public static void VerifyAssetEditing()
        {
            var w = CreateInstance<CombatWorkbench>();
            var folder = "Assets/WorkbenchAssetTest_" + Guid.NewGuid().ToString("N");
            var source = new GameObject("测试剑");
            AssetDatabase.CreateFolder("Assets", folder.Substring(7));
            try
            {
                var tip = GameObject.CreatePrimitive(PrimitiveType.Cube);
                tip.transform.SetParent(source.transform);
                tip.transform.localPosition = Vector3.forward;
                tip.transform.localScale = new Vector3(.1f,.1f,1f);
                var prefab = PrefabUtility.SaveAsPrefabAsset(source, folder + "/Sword.prefab");
                w.position = new Rect(40,40,1180,780); w.ShowUtility();
                w.EnsureDraft(); w.Reload(); w.recoveryChecked = true; w.autoUiScale = false; w.uiScale = 1;
                w.floatLayout = new FloatLayout();
                w.page = w.action = 0; w.VisualResetForCheck(); w.PaintForCheck(); w.PaintForCheck();
                var handPoint = w.viewport.HandScreenPoint - w.guiOrigin;
                DragAndDrop.PrepareStartDrag();
                DragAndDrop.objectReferences = new UnityEngine.Object[] { prefab };
                w.SendEvent(new Event { type = EventType.DragUpdated, mousePosition = handPoint });
                w.SendEvent(new Event { type = EventType.DragPerform, mousePosition = handPoint });
                DragAndDrop.PrepareStartDrag();
                var obj = w.SelectedObject;
                Check(obj != null && obj.Model == prefab, "Asset add keeps the model and socket");
                int beforeExternalDrop = w.Visuals.Objects.Count;
                DragAndDrop.PrepareStartDrag();
                DragAndDrop.paths = new[] { Path.GetFullPath("Temp/ExternalAssetNotImported.obj") };
                w.SendEvent(new Event { type = EventType.DragPerform, mousePosition = handPoint });
                Check(w.Visuals.Objects.Count == beforeExternalDrop && w.status.Contains("手动入库"), "Raw disk drag requests manual import without changing the action");
                DragAndDrop.PrepareStartDrag();
                obj.Windows.Add(new FrameSpan { First = 12, End = 30 });
                var output = Instantiate(w.presentation);
                AssetDatabase.CreateAsset(output, folder + "/Visuals.asset");
                AssetDatabase.ImportAsset(folder + "/Visuals.asset", ImportAssetOptions.ForceUpdate);
                var saved = AssetDatabase.LoadAssetAtPath<CombatPresentation>(folder + "/Visuals.asset").FindVisuals(w.Id).Objects.Single(o => o.Id == obj.Id);
                Check(saved.Model == prefab && saved.Socket == VisualSocket.RightHand, "Asset identity and socket survive reimport");
                foreach (int frame in new[] { 30, 12, 11, 29 })
                {
                    w.seconds = frame / 60f; w.PaintForCheck(); w.PaintForCheck();
                    var instance = w.viewport.InspectAttachment(obj.Id);
                    Check(instance && instance.gameObject.activeSelf == (frame >= 12 && frame < 30), "Viewport visibility at frame " + frame);
                }
                w.seconds = .2f; w.PaintForCheck();
                var model = w.viewport.InspectAttachment(obj.Id);
                obj.Pivot = Vector3.forward * .2f; w.PaintForCheck();
                var start = model.TransformPoint(obj.Pivot);
                var end = model.TransformPoint(Vector3.forward);
                obj.Euler = Vector3.up * 90; w.PaintForCheck();
                Check(Vector3.Distance(start,model.TransformPoint(obj.Pivot)) < .001f && Vector3.Distance(end,model.TransformPoint(Vector3.forward)) > .5f, "Weapon swings around fixed grip");
                if (captureWindow)
                {
                    float density = EditorGUIUtility.pixelsPerPoint;
                    w.minSize = new Vector2(3840,2160)/density;
                    w.position = new Rect(Vector2.zero,w.minSize); w.uiScale = 1.6f;
                    w.PaintForCheck(); w.PaintForCheck(); w.CaptureWindow("workbench-4k");
                    w.minSize = new Vector2(770,555); w.position = new Rect(0,0,1280,800); w.uiScale = 1f;
                    w.VisualResetForCheck();
                    w.SelectAsset(prefab); w.assetQuery = prefab.name; w.seconds = 0;
                    w.PaintForCheck(); w.PaintForCheck(); handPoint = w.viewport.HandScreenPoint - w.guiOrigin;
                    for (int frame = 0; frame < 84; frame++)
                    {
                        if (frame == 8)
                        {
                            DragAndDrop.PrepareStartDrag(); DragAndDrop.objectReferences = new UnityEngine.Object[] { prefab };
                            w.SendEvent(new Event { type = EventType.DragUpdated, mousePosition = handPoint });
                        }
                        if (frame == 16)
                        {
                            w.SendEvent(new Event { type = EventType.DragPerform, mousePosition = handPoint });
                            DragAndDrop.PrepareStartDrag();
                            obj = w.SelectedObject;
                            Check(obj != null, "Recorded drop attached the model");
                        }
                        if (frame >= 21 && frame <= 36) obj.Euler = Vector3.up * ((frame-21) * 6);
                        if (frame == 39) obj.Windows.Add(new FrameSpan { First = 12, End = 30 });
                        if (frame >= 40) w.seconds = (frame-40) / 60f;
                        w.PaintForCheck(); w.PaintForCheck(); w.CaptureWindow("frame-" + frame.ToString("D2"));
                    }
                    w.seconds = .2f;
                }
                w.selectedObjectId = null;
                w.ChangePoseDraft(SetControl(default, 2, true, new Vector3(0,60,0))); w.RecordPose();
                Check(Vector3.Distance(w.SampleCurrentPose().RightWristEuler, new Vector3(0,60,0)) < .01f && w.SampleCurrentPose().GripEuler == Vector3.zero, "Independent wrist and grip channels");
                for (int i = 4; i < Actions.Length; i++)
                {
                    w.action = i; w.seconds = .1f; w.ChangePoseDraft(SetControl(default, 1, true, Vector3.up * 30)); w.RecordPose();
                    Check(w.SampleCurrentPose().HeadEuler.y == 30, "Head key for " + Actions[i]); w.PaintForCheck();
                }
                w.action = 0;
                var character = WorkbenchHumanoidCheck.Create(folder);
                w.SetCharacter(character);
                Check(w.presentation.Character == character, "Valid Avatar assigned");
                var motion = new AnimationClip { name = "FixtureMotion" };
                var muscle = HumanTrait.MuscleName.First(n => n.StartsWith("Neck",StringComparison.Ordinal));
                AnimationUtility.SetEditorCurve(motion,EditorCurveBinding.FloatCurve("",typeof(Animator),muscle),AnimationCurve.Linear(0,0,.6f,.6f));
                AssetDatabase.CreateAsset(motion, folder + "/HumanMotion.anim");
                w.AddAsset(motion, VisualSocket.Body,0,true);
                Check(w.Visuals.Clips.Any(c => c.Animation == motion), "Imported humanoid clip enters action");
                w.seconds = .35f; w.PaintForCheck(); w.PaintForCheck();
                var hand = w.viewport.InspectAttachment(obj.Id).parent;
                Check(hand.name == HumanBodyBones.RightHand.ToString(), "Attached weapon rebinds to humanoid right hand");
                var neck = hand.GetComponentInParent<Animator>().GetBoneTransform(HumanBodyBones.Neck);
                Quaternion sampled = neck.rotation;
                w.seconds = 0; w.PaintForCheck();
                Check(Quaternion.Angle(sampled,neck.rotation) > .2f, "Human muscle clip evaluated at different frames");
                w.seconds = .35f; w.PaintForCheck();
                Check(Quaternion.Angle(sampled,neck.rotation) < .1f, "Reverse seek reproduces the same human pose");
                w.SetCharacter(null);
                VerifyDiskImport();
                w.libraryTab = 1; w.uiScale = 1.5f; w.PaintForCheck(); w.PaintForCheck();
                w.seconds = 0; w.viewStart = 0; w.viewLength = w.Duration(); w.PaintForCheck(); w.PaintForCheck();
                w.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = w.rulerProbe });
                w.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = w.rulerProbe });
                Check(Mathf.Abs(w.seconds - w.Duration() * .4f) < .025f,
                    $"Scaled ruler hit testing uses the rendered point: at {w.rulerProbe}, time {w.seconds:F3} of {w.Duration():F3}, tool {w.HitFloatingTool(w.rulerProbe / w.layoutScale)}");
                Check(Mathf.Abs(w.layoutScale-1.5f) < .001f && w.viewport.ViewForCheck.width > 60, "Scaled window retains preview");
                Debug.Log("VISUAL WORKBENCH VERIFIED · 30/12/11/29, persistence, 1mm grip, independent wrist, 14 action families and UI scale");
            }
            finally
            {
                w.Reload(); w.Close(); DestroyImmediate(source); AssetDatabase.DeleteAsset(folder);
            }
        }
    }
}
