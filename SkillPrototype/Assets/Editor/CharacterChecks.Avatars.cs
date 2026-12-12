using System.IO;
using UnityEditor;
using UnityEngine;
using P=BladeLab.CharacterPosture;

namespace BladeLab.Editor
{
    internal static partial class CharacterChecks
    {
        // Opt-in batch test. The regular test suites do not require any private assets.
        public static void Avatars()
        {
            SessionState.SetBool(Pending+".Avatars",true);
            Course();
        }

        static void CheckAvatars(PracticeGame game,FighterArt art)
        {
            const string folder="Assets/PrivateAvatars";
            string saved=FighterArt.PrivateAvatarPath;
            var mesh=new Mesh();
            int count=0;
            try
            {
                if (!AssetDatabase.IsValidFolder(folder)) throw new DirectoryNotFoundException(folder);
                foreach(var guid in AssetDatabase.FindAssets("t:Model",new[]{folder}))
                {
                    string path=AssetDatabase.GUIDToAssetPath(guid);
                    if (!path.EndsWith(".fbx",System.StringComparison.OrdinalIgnoreCase)) continue;
                    var model=AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    var animator=model.GetComponentInChildren<Animator>(true);
                    if (!animator || !animator.avatar || !animator.avatar.isValid || !animator.isHuman) continue;
                    count++;
                    FighterArt.PrivateAvatarPath=path;
                    void Place(Vector3 p)
                    {
                        game.ResetTrial();
                        game.SetExploration(true);
                        art.transform.SetPositionAndRotation(p,Quaternion.identity);
                        game.Simulate(.12f,Vector3.zero);
                    }
                    float Minimum()
                    {
                        float low=float.PositiveInfinity;
                        foreach(var view in art.WorkbenchBodyRenderers)
                        {
                            if (!(view is SkinnedMeshRenderer skin) || !skin.enabled || !skin.sharedMesh) continue;
                            skin.BakeMesh(mesh);
                            var axis=Quaternion.Inverse(skin.transform.rotation)*Vector3.up;
                            float delta=skin.transform.position.y-art.transform.position.y;
                            foreach(var point in mesh.vertices) low=Mathf.Min(low,delta+Vector3.Dot(axis,point));
                        }
                        return low;
                    }
                    var start=PostureCourse.Spawn;
                    Place(start);
                    var rig=art.BodyProfile;
                    Expect(art.HasCharacter && rig.Valid && Mathf.Abs(rig.Height-CharacterBodyProfile.Default.Height)<.01f,
                        model.name+" fitting");
                    float idle=Minimum();
                    Expect(Mathf.Abs(idle)<.025f,model.name+" floor "+idle);
                    Place(start+new Vector3(0,0,1.9f));
                    bool sit=game.TryPosture(P.Sit);
                    game.Simulate(1.1f,Vector3.zero);
                    Expect(sit && game.Rest.Holding && game.Posture==P.Sit,model.name+" chair");
                    float kneel=0,step=0;
                    string gait="";
                    foreach(var p in new[]{P.Kneel,P.Crawl,P.Prone,P.Supine,P.LeftSide,P.RightSide})
                    {
                        Place(start);
                        bool accepted=game.TryPosture(p);
                        game.Simulate(1,Vector3.zero);
                        Expect(accepted && game.Posture==p && game.Rest.Holding,model.name+" "+p);
                        if (p==P.Kneel)
                        {
                            kneel=Minimum();
                            Expect(Mathf.Abs(kneel)<.045f,model.name+" knee contact "+kneel);
                        }
                        if (p.Mobile())
                        {
                            var prior=art.HumanJoint(12).position;
                            for(int frame=0;frame<60;frame++)
                            {
                                game.Simulate(1f/60,Vector3.forward*.65f);
                                var now=art.HumanJoint(12).position;
                                float travel=Vector3.Distance(prior,now);
                                if (travel>step) {step=travel;gait=p.ToString();}
                                prior=now;
                            }
                        }
                        float shin=Vector3.Distance(art.HumanJoint(12).position,art.HumanJoint(4).position);
                        Expect(Mathf.Abs(shin-rig.LeftShin)<.0005f,model.name+" "+p+" shin length");
                        if (p.Mobile()) Expect(art.transform.position.z>start.z+.1f,model.name+" "+p+" movement");
                    }
                    Expect(step<.09f,model.name+" "+gait+" knee discontinuity "+step);
                    Place(CharacterCourse.Spawn);
                    game.PressJump(Vector3.zero);
                    Expect(game.IsAirborne,model.name+" jump");
                    game.Simulate(1.6f,Vector3.zero);
                    Expect(!game.IsAirborne && Mathf.Abs(Minimum())<.025f,model.name+" landing");
                    Place(CharacterCourse.Spawn+new Vector3(0,1.68f,19.24f));
                    game.PressJump(Vector3.forward);
                    bool vault=game.Vaulting;
                    float palm=0;
                    int supported=0;
                    if (vault)
                    {
                        float kneeLead=float.PositiveInfinity;
                        for(int i=0;i<44;i++)
                        {
                            game.Simulate(1f/60,Vector3.forward);
                            if (game.Vaulting && art.Goal(Limb.LeftFoot).Weight>.99f)
                            {
                                var hip=art.HumanJoint(11).position;
                                var ankle=art.HumanJoint(4).position;
                                var bend=Vector3.ProjectOnPlane(art.HumanJoint(12).position-hip,ankle-hip);
                                kneeLead=Mathf.Min(kneeLead,Vector3.Dot(bend,art.transform.forward));
                            }
                            for(int j=2;j<4;j++)
                                if (art.Goal((Limb)j).Weight>.999f)
                                {
                                    supported++;
                                    palm=Mathf.Max(palm,art.ContactError((Limb)j));
                                }
                        }
                        Expect(kneeLead>-.002f && !float.IsInfinity(kneeLead),model.name+" vault knee "+kneeLead);
                        Expect(supported>8 && palm<.012f,model.name+" vault contact "+palm);
                        Expect(!game.Vaulting && !game.IsAirborne,model.name+" vault landing");
                    }
                    Debug.Log($"AVATAR FIT {model.name} standing {idle:F4} kneel {kneel:F4} vault {vault} palm {palm:F5} maxStep {step:F4} {gait}");
                }
                Expect(count>0,"no private Humanoid FBX found");
            }
            finally
            {
                FighterArt.PrivateAvatarPath=saved;
                Object.DestroyImmediate(mesh);
            }
        }
    }
}
