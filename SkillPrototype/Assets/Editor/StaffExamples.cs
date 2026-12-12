using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public static class StaffExamples
    {
        public const string Folder="Assets/Settings/Staff";

        internal static StaffLoadout[] Create()
        {
            MagicExamples.Create();
            return AssetDatabase.FindAssets("t:StaffLoadout",new[]{Folder})
                .Select(g=>AssetDatabase.LoadAssetAtPath<StaffLoadout>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(s=>s && s.Staff).OrderBy(s=>s.Staff.Kind).ToArray();
        }

        public static void Generate()
        {
            Create();
            Debug.Log("STAFF_EXAMPLES_OK");
        }
    }
}
