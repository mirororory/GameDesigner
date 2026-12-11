using System;
using UnityEngine;

namespace BladeLab
{
    [CreateAssetMenu(menuName = "Blade Lab/遭遇模板", fileName = "Encounter Template")]
    public sealed class LevelEncounterTemplate : ScriptableObject
    {
        public LevelElement[] Elements = Array.Empty<LevelElement>();
        public string SourceLayoutGuid;
    }
}
