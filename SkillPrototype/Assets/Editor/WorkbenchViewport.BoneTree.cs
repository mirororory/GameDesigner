using System;
using System.Collections.Generic;
using UnityEngine;

namespace BladeLab.Editor
{
    internal sealed partial class WorkbenchViewport
    {
        internal string HighlightBone;
        internal IReadOnlyList<FighterArt.PoseBone> PoseBones => fighter ? fighter.PoseBones : Array.Empty<FighterArt.PoseBone>();

        private void DrawHighlightedBone(Rect view)
        {
            if (string.IsNullOrEmpty(HighlightBone)) return;
            foreach (var bone in PoseBones)
            {
                if (bone.Key != HighlightBone || !bone.Joint) continue;
                Vector2 handle = Project(view, bone.Joint.position);
                if (view.Contains(handle)) DrawHandle(handle, Color.magenta, true, bone.Name);
                break;
            }
        }
    }
}
