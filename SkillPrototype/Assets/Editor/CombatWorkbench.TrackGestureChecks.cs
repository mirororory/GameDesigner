using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        private sealed class TrackGestureProbe : EditorWindow
        {
            internal static readonly Rect EffectRow = new Rect(120f, 80f, 600f, 25f);
            internal const float ViewLength = 2f;
            internal CombatWorkbench Host;
            internal string EffectId;

            private void OnGUI()
            {
                if (!Host) return;
                Host.DrawGameplayLane(ViewLength, 120f);
                var effect = Host.Visuals?.Objects.Find(item => item.Id == EffectId);
                if (effect != null) Host.DrawObjectTrack(effect, EffectRow, ViewLength);
            }
        }

        public static void VerifyTimelineTrackGestures()
        {
            var workbench = CreateInstance<CombatWorkbench>();
            var probe = CreateInstance<TrackGestureProbe>();
            try
            {
                workbench.EnsureDraft();
                workbench.VisualResetForCheck();
                workbench.action = 0;
                workbench.viewStart = 0f;
                workbench.baseline = false;
                workbench.timelineSnap = true;
                var gameplay = new ActionGameplayEvent { EventId = "区间", Time = 15f * TrackFrame, Duration = 12f * TrackFrame };
                var neighbor = new ActionGameplayEvent { EventId = "后续事件", Time = 45f * TrackFrame };
                workbench.EditableScore().GameplayEvents = new[] { gameplay, neighbor };
                var effect = MakeBuiltinEffect(0, 11, 20, false);
                var nextEffect = MakeBuiltinEffect(1, 44, 55, false);
                workbench.EnsureVisuals().Objects.Add(effect);
                workbench.EnsureVisuals().Objects.Add(nextEffect);

                probe.Host = workbench;
                probe.EffectId = effect.Id;
                probe.ShowUtility();
                probe.position = new Rect(45f, 45f, 760f, 230f);
                Paint();
                Rect gameplayRow = workbench.gameplayTrackForCheck;
                Rect effectRow = TrackGestureProbe.EffectRow;
                Check(gameplayRow.width > 120f, "The gameplay test track has visible controls");

                ActionGameplayEvent Gameplay() => workbench.draft.Data.Get(SwordMove.Horizontal).Score.GameplayEvents[0];
                FrameSpan Effect() => workbench.Visuals.Objects.Find(item => item.Id == probe.EffectId).Windows[0];
                void CheckGameplay(int start, int end, string label)
                {
                    var item = Gameplay();
                    Check(Mathf.Abs(item.Time - start * TrackFrame) < .0001f &&
                        Mathf.Abs(item.Time + item.Duration - end * TrackFrame) < .0001f, label);
                }
                void CheckEffect(int start, int end, string label)
                {
                    var span = Effect();
                    Check(span.First == start && span.End == end, label);
                }

                Gesture(gameplayRow, 21f, 17f, intermediate: true);
                CheckGameplay(33, 45, "Moving the gameplay window snaps its end and preserves its duration");
                Gesture(gameplayRow, 39f, 0f);
                Undo.PerformUndo();
                Paint();
                CheckGameplay(15, 27, "One Undo restores the gameplay window after a multi-step drag and another click");
                Gesture(gameplayRow, 15.25f, 4f, shift: true);
                CheckGameplay(19, 27, "Dragging the gameplay start preserves the end");
                Gesture(gameplayRow, 26.75f, 4f, shift: true, cancel: true);
                CheckGameplay(19, 27, "Escape restores the gameplay end after dragging");
                Gesture(gameplayRow, 26.75f, -20f, shift: true);
                CheckGameplay(19, 20, "A gameplay window retains at least one frame");

                Gesture(effectRow, 15.5f, 23f, shift: true);
                CheckEffect(34, 43, "Shift skips the effect boundary magnet while keeping the original length");
                Gesture(effectRow, 38f, 0f);
                Undo.PerformUndo();
                Paint();
                CheckEffect(11, 20, "One Undo restores the original effect range after another click");
                Gesture(effectRow, 15.5f, 23f);
                CheckEffect(35, 44, "Moving the effect range can snap by its end");
                Gesture(effectRow, 35.25f, 3f, shift: true, cancel: true);
                CheckEffect(35, 44, "Escape restores the effect start");
                Gesture(effectRow, 43.75f, 5f, shift: true);
                CheckEffect(35, 49, "Dragging the effect end preserves the start");
                Debug.Log("WORKBENCH TIMELINE TRACK GESTURES VERIFIED · gameplay and effects, real mouse input, edge, move, snap, Shift, Undo and Escape");
            }
            finally
            {
                if (workbench.draft) Undo.ClearUndo(workbench.draft);
                if (workbench.presentation) Undo.ClearUndo(workbench.presentation);
                probe.Close();
                workbench.recovery = new RecoveryData();
                DestroyImmediate(workbench);
            }

            void Paint()
            {
                probe.SendEvent(new Event { type = EventType.Layout });
                probe.SendEvent(new Event { type = EventType.Repaint });
            }

            void Gesture(Rect row, float frame, float frames, bool shift = false, bool cancel = false, bool intermediate = false)
            {
                float pixelsPerFrame = row.width * TrackFrame / TrackGestureProbe.ViewLength;
                var start = new Vector2(row.x + frame * pixelsPerFrame, row.center.y);
                var end = start + Vector2.right * (frames * pixelsPerFrame);
                var modifiers = shift ? EventModifiers.Shift : EventModifiers.None;
                probe.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = start, modifiers = modifiers });
                if (intermediate)
                    probe.SendEvent(new Event { type = EventType.MouseDrag, button = 0, mousePosition = (start + end) * .5f, modifiers = modifiers });
                if (frames != 0f)
                    probe.SendEvent(new Event { type = EventType.MouseDrag, button = 0, mousePosition = end, modifiers = modifiers });
                if (cancel) probe.SendEvent(new Event { type = EventType.KeyDown, keyCode = KeyCode.Escape });
                probe.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = end, modifiers = modifiers });
                Paint();
            }
        }
    }
}
