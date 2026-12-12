using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        [SerializeField] CharacterPosture restPose=CharacterPosture.Sit;
        [SerializeField] float seatHeight=.42f,seatDepth=.74f,seatWidth=1.1f,backHeight=.61f,armHeight,backTilt=8,footRest;
        [SerializeField] int restBuild;
        [SerializeField] bool supportGuides=true;
        bool lifeAction => Id=="Life";

        void DrawLifeInspector()
        {
            Section("生活动作");
            DrawPrivateAvatarMenu();
            var selected=(CharacterPosture)EditorGUILayout.Popup("姿态",(int)restPose,Postures.Names);
            if (selected!=restPose && selected!=CharacterPosture.Stand)
            {
                StopPlayback(); contactId=null; restPose=selected; seconds=1.25f;
                if (selected==CharacterPosture.Straddle) { seatDepth=.32f;seatHeight=.82f;backHeight=armHeight=0; }
                if (selected.Lean()) seatHeight=.86f;
                FitTimeline();
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("进入",WorkbenchChrome.Small)) {StopPlayback();seconds=.28f;}
                if (GUILayout.Button("保持",WorkbenchChrome.Small)) {StopPlayback();seconds=1.35f;}
                if (GUILayout.Button("退出",WorkbenchChrome.Small)) {StopPlayback();seconds=3.45f;}
            }
            EditorGUILayout.LabelField("0–3 秒进入与保持，3–4 秒起身。移动姿态循环显示步态。",EditorStyles.wordWrappedMiniLabel);
            restBuild=EditorGUILayout.Popup("试验体型",restBuild,new[]{"当前标定","三头身短腿","三头身长腿"});
            supportGuides=EditorGUILayout.Toggle("支撑与身体范围",supportGuides);
            if (restPose.Seat() || restPose.Lean())
            {
                seatHeight=EditorGUILayout.Slider("支撑高度",seatHeight,.16f,1.5f);
                seatDepth=EditorGUILayout.Slider("座深 / 墙厚",seatDepth,.12f,1.4f);
                seatWidth=EditorGUILayout.Slider("宽度",seatWidth,.28f,3);
                backHeight=EditorGUILayout.Slider("靠背高度",backHeight,0,1);
                backTilt=EditorGUILayout.Slider("靠背后倾",backTilt,0,18);
                armHeight=EditorGUILayout.Slider("扶手高度",armHeight,0,.5f);
                footRest=EditorGUILayout.Slider("脚踏离地",footRest,0,seatHeight);
                if (seatDepth<.21f || restPose==CharacterPosture.Straddle && seatDepth>.45f)
                    EditorGUILayout.HelpBox("支撑面宽度不适合该坐姿，实战会检查并拒绝。",MessageType.Warning);
            }
            if (GUILayout.Button("综合测试场 · H 区开测",WorkbenchChrome.Standard)) StartCourseTrial(8);
        }

        void ConfigureLifeView()
        {
            viewport.RestPose=lifeAction ? restPose:CharacterPosture.Stand;
            viewport.ShowSupports=supportGuides;
            viewport.RestBuild=restBuild;
            viewport.Seat=new PostureTarget {
                Height=seatHeight,Depth=seatDepth,Width=seatWidth, Normal=Vector3.forward,
                Surface=new InteractionSurface{BackHeight=backHeight,BackAngle=backTilt,ArmHeight=armHeight,FootRest=footRest}
            };
        }
    }

    internal sealed partial class WorkbenchViewport
    {
        internal CharacterPosture RestPose;
        internal PostureTarget Seat;
        internal bool ShowSupports;
        internal int RestBuild;
        ArenaArtParts seatArt;
        Transform[] seatPieces;

        void PreviewRest(float seconds)
        {
            if (RestPose==CharacterPosture.Stand) RestPose=CharacterPosture.Sit;
            var s=game.Rest;
            s.Target=Seat;
            s.Pose=RestPose;
            var rig=CharacterBodyProfile.Default;
            float length=RestBuild==1?.235f:.35f;
            rig.LeftThigh=rig.LeftShin=rig.RightThigh=rig.RightShin=length;
            rig.HipHeight=2*length;
            fighter.PreviewRig=RestBuild>0 ? rig:default;
            s.Target.Climb=RestPose.Seat() && Seat.Height>fighter.BodyProfile.HipHeight*1.14f;
            s.Duration=Postures.Duration(RestPose,s.Target.Climb);
            s.Time=seconds;
            s.Phase=seconds<s.Duration ? PostureTransition.Enter:PostureTransition.Hold;
            if (seconds>=3)
            {
                s.Phase=PostureTransition.Exit;
                s.Time=seconds-3; s.Duration=1;
            }
            if (RestPose.Mobile()) {s.Speed=1;s.Cycle=seconds*1.3f;}
            if (RestPose.Seat())
            {
                bool exit=s.Phase==PostureTransition.Exit;
                s.Target.Normal=RestPose==CharacterPosture.Straddle ? Vector3.right:Vector3.forward;
                s.Target.Set(null,Vector3.up*Seat.Height,Quaternion.identity);
                s.ExitLocal=s.Target.Normal*.56f;
                s.OnSurface=true;
                s.Start=exit ? s.Target.Position:s.ExitLocal;
                s.StartYaw=Quaternion.LookRotation(-s.Target.Normal);
                fighter.transform.SetPositionAndRotation(s.TransferPosition(),exit ? Quaternion.identity:s.TransferRotation());
            }
            game.ShowPostureSample();
        }

        void DrawSupportModel(bool active)
        {
            if (seatPieces!=null && seatPieces[0])
                foreach(var piece in seatPieces) piece.gameObject.SetActive(false);
            if (!active || !RestPose.Seat() && !RestPose.Lean()) return;
            if (seatPieces==null || !seatPieces[0])
            {
                seatArt=new ArenaArtParts();
                var mat=seatArt.Surface("支撑面",new Color32(54,133,136,255));
                seatPieces=new Transform[6];
                for(int i=0;i<seatPieces.Length;i++)
                    seatPieces[i]=seatArt.Block(game.transform,"支撑 "+i,Vector3.zero,Vector3.one,mat).transform;
            }
            void Piece(int index,Vector3 p,Vector3 size,float slope=0)
            {
                var part=seatPieces[index];
                part.gameObject.SetActive(size.y>.001f);
                part.localPosition=p;
                part.localScale=size;
                part.localRotation=Quaternion.Euler(slope,0,0);
            }
            float h=Seat.Height,w=Seat.Width,d=Seat.Depth;
            var info=Seat.Surface;
            if (RestPose.Lean())
            {
                bool wall=RestPose<=CharacterPosture.LeanHand;
                var normal=RestPose==CharacterPosture.LeanBack?Vector3.back:RestPose==CharacterPosture.LeanShoulder?Vector3.right:Vector3.forward;
                float gap=RestPose==CharacterPosture.LeanHand?.55f:.31f;
                if (wall) h=2;
                Piece(0,normal*(gap+d/2)+Vector3.up*(h/2),normal.x!=0 ? new Vector3(d,h,w):new Vector3(w,h,d));
                return;
            }
            if (RestPose==CharacterPosture.Straddle)
            { Piece(0,Vector3.up*(h*.5f),new Vector3(d,h,w));return; }
            float z=.16f-d*.5f;
            Piece(0,new Vector3(0,h-.06f,z),new Vector3(w,.12f,d));
            Piece(1,new Vector3(0,h+info.BackHeight*.5f,z-d*.5f),new Vector3(w,info.BackHeight,.08f),-info.BackAngle);
            for(int i=0;i<2;i++)
                Piece(i+2,new Vector3((i-.5f)*w,h+info.ArmHeight*.5f,z),new Vector3(.08f,info.ArmHeight,d));
            Piece(4,new Vector3(0,info.FootRest-.025f,.29f),new Vector3(w,info.FootRest>0?.05f:0,.15f));
            Piece(5,new Vector3(0,(h-.12f)/2,z),new Vector3(.16f,h-.12f,.16f));
        }

        internal static void VerifyRestInput()
        {
            var window=ScriptableObject.CreateInstance<SkeletonInputCheck>();
            var profile=ScriptableObject.CreateInstance<CombatPresentation>();
            try
            {
                window.RestPreview=true; window.JointsActive=false;
                window.ShowUtility();
                window.position=new Rect(50,50,800,640);
                var preview=window.Preview;
                preview.SetPresentation(profile);
                preview.ContactOwner=profile;
                preview.Seat=new PostureTarget{Depth=.68f,Height=.42f,Width=1};
                preview.ShowSupports=true;
                void Paint()
                {
                    window.SendEvent(new Event{type=EventType.Layout});
                    window.SendEvent(new Event{type=EventType.Repaint});
                }
                for(int i=1;i<Postures.Names.Length;i++)
                {
                    preview.RestPose=(CharacterPosture)i;
                    preview.VisualKey=Postures.Keys[i];
                    Paint();
                    Verify(preview.game.Rest.Holding && preview.game.Posture==preview.RestPose,
                        "Life preview "+preview.RestPose);
                }
                var track=new LimbContactTrack{Limb=Limb.Pelvis,Point=Vector3.up*.41f,End=180};
                var sequence=new ActionVisuals{Key=preview.VisualKey};
                sequence.Contacts.Add(track);
                profile.VisualActions.Add(sequence);
                preview.Contact=track;
                GUIUtility.hotControl=0;
                Paint();
                var initial=track.Point;
                Vector2 start=preview.Project(preview.localViewForInputCheck,preview.fighter.transform.TransformPoint(initial));
                var end=start+Vector2.right*25;
                window.SendEvent(new Event{type=EventType.MouseDown,button=0,mousePosition=start});
                window.SendEvent(new Event{type=EventType.MouseDrag,button=0,mousePosition=end,delta=end-start});
                window.SendEvent(new Event{type=EventType.MouseUp,button=0,mousePosition=end});
                Verify((track.Point-initial).magnitude>.01f,"Pelvis drag moves authored contact");
                Paint();
                Verify(preview.fighter.ContactError(Limb.Pelvis)<.002f,"Applied pelvis target");
                Undo.FlushUndoRecordObjects();
                Undo.PerformUndo();
                Verify(profile.FindVisuals(preview.VisualKey).Contacts[0].Point==initial,"Undo restores pelvis target");
                Debug.Log("POSTURE VIEWPORT VERIFIED · 22 poses, pelvis drag, solve and undo");
            }
            finally
            {
                window.Close();
                Object.DestroyImmediate(profile);
            }
        }

        void DrawRestGuides(Rect rect)
        {
            if (!ShowSupports || Event.current.type!=EventType.Repaint || !fighter || !game.Rest.Active) return;
            Handles.BeginGUI();
            Color old=Handles.color;
            for (int i=0;i<12;i++)
            {
                Vector3 p=fighter.Endpoint((Limb)i);
                Handles.color=fighter.ContactError((Limb)i)>.02f ? Color.yellow:new Color(.32f,.95f,.82f,.88f);
                Handles.DrawSolidDisc(Project(rect,p),Vector3.forward,3);
            }
            Handles.color=new Color(.6f,.87f,1,.58f);
            var bounds=game.PlayerCollisionBody.Hurtboxes[0];
            var axis=Quaternion.Euler(bounds.Euler)*Vector3.up*(bounds.Height*.5f-bounds.Radius);
            var start=Project(rect,fighter.transform.TransformPoint(bounds.Center-axis));
            var end=Project(rect,fighter.transform.TransformPoint(bounds.Center+axis));
            float radius=Vector2.Distance(start,Project(rect,fighter.transform.TransformPoint(bounds.Center-axis)+renderer.camera.transform.right*bounds.Radius));
            Handles.DrawWireDisc(start,Vector3.forward,radius);
            Handles.DrawWireDisc(end,Vector3.forward,radius);
            var line=(Vector2)(end-start);
            var offset=Vector2.Perpendicular(line).normalized*radius;
            Handles.DrawLine((Vector2)start+offset,(Vector2)end+offset);
            Handles.DrawLine((Vector2)start-offset,(Vector2)end-offset);
            Handles.color=old;
            Handles.EndGUI();
        }
    }
}
