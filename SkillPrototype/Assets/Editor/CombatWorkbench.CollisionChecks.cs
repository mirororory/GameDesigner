using System;
using System.Linq;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        public static void VerifyCollisionAuthoring()
        {
            var window = CreateInstance<CombatWorkbench>();
            try
            {
                window.position = new Rect(40, 40, 1160, 840);
                window.ShowUtility();
                window.EnsureDraft();
                window.Reload();
                window.recoveryChecked = true;
                window.page = window.action = 0;
                window.uiScale = 1f;
                window.VisualResetForCheck();
                window.jointInspection = true;

                var score = window.EditableScore();
                score.UseAttackShapes = true;
                score.Hits = Array.Empty<ActionHitWindow>();
                var attack = CombatShape.Create(CombatShapeKind.Box, "斧刃", "Weapon");
                attack.Center = new Vector3(.2f, .3f, .4f);
                attack.Euler = new Vector3(15f, 25f, 35f);
                var mirrored = CombatShapeAuthoring.Duplicate(attack, mirror: true);
                Check(mirrored.Id != attack.Id && mirrored.Anchor == attack.Anchor && mirrored.Size == attack.Size &&
                    mirrored.Center == new Vector3(-.2f, .3f, .4f) && mirrored.Euler == new Vector3(15f, -25f, -35f),
                    "Collision mirror keeps the binding and dimensions while mirroring local offset and rotation.");

                window.CreateAttackShapeDrop(attack, 12.2f / 60f);
                var hit = score.Hits.Single();
                Check(ActionVisuals.Frame(hit.Start) == 12 && ActionVisuals.Frame(hit.End) == 18 && !hit.FollowContact &&
                    hit.AttackShapes.Single().Id != attack.Id,
                    "Dropping an attack shape creates a six-frame window with a distinct shape ID.");
                window.CreateAttackShapeDrop(attack, 13f / 60f);
                Check(score.Hits.Length == 1 && hit.AttackShapes.Select(shape => shape.Id).Distinct().Count() == 2,
                    "Dropping into an existing active window appends a second independently editable shape.");
                window.CreateAttackShapeDrop(attack, 18f / 60f);
                Check(score.Hits.Length == 2 && ActionVisuals.Frame(score.Hits[1].Start) == 18,
                    "A drop at the exclusive end creates a separate attack window.");

                var body = CombatBody.Create(.34f, 1.8f);
                string hurtboxId = body.Hurtboxes[0].Id;
                window.AddHurtboxWindow(hurtboxId, 4.1f / 60f);
                var closed = score.HurtboxWindows.Single();
                Check(closed.Enabled && closed.HurtboxId == hurtboxId && ActionVisuals.Frame(closed.Start) == 4 &&
                    ActionVisuals.Frame(closed.End) == 10, "The hurtbox lane adds a disabled interval on the expected frames.");

                window.PaintForCheck();
                window.viewport.VerifyHurtboxVisibility(window.Shown, body, closed);
                Debug.Log("WORKBENCH_COLLISION_AUTHORING_OK");
            }
            finally
            {
                window.recoveryChecked = false;
                window.Close();
            }
        }
    }

    internal sealed partial class WorkbenchViewport
    {
        internal void VerifyHurtboxVisibility(PracticeSettingsData data, CombatBody body, ActionHurtboxWindow closed)
        {
            ShowHurtShapes = true;
            ConfiguredFighterBody = body;
            bool Visible(float time)
            {
                SampleCollisionGuides(true, SwordMove.Horizontal, data, time);
                return collisionGuides.Any(item => item.Shape.Id == closed.HurtboxId);
            }
            Verify(Visible(closed.Start - 1f / 60f), "The configured hurtbox is visible before its temporary disable window.");
            Verify(!Visible(closed.Start), "The hurtbox is hidden at the inclusive start.");
            Verify(!Visible(closed.End - 1f / 60f), "The hurtbox stays hidden for the final disabled frame.");
            Verify(Visible(closed.End), "The hurtbox is visible at the half-open end.");
            Verify(Visible(closed.Start - 1f / 60f), "Seeking backwards restores the hurtbox overlay.");
        }
    }
}
