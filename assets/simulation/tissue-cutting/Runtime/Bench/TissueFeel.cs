using UnityEngine;
namespace Nych.Tissue.Unity
{
    [CreateAssetMenu(menuName="NYCH/Tissue feel",fileName="William_TissueFeel")]
    public sealed class TissueFeel : ScriptableObject
    {
        static readonly TissueSettings Balanced=TissueSettings.FromPreset(TissuePreset.Balanced);
        [Tooltip("Unified default for this asset; Reset defaults restores Balanced. The numerical controls feed the solver directly.")]
        public string label="William / Balanced";
        [Tooltip("Distance-constraint compliance in metres per newton. Higher = more stretch under pull.")][Range(0f,2f)] public float stretch=Balanced.StretchCompliance;
        [Tooltip("Bending-chord compliance in m/N (not a continuum elastic modulus). Higher = easier folding.")][Range(0f,5f)] public float bend=Balanced.BendCompliance;
        [Tooltip("Point-grip compliance in m/N. Higher lets a captured particle lag the jaw.")][Range(0f,2f)] public float grip=Balanced.GripCompliance;
        [Tooltip("Velocity damping, inverse seconds. Larger values settle oscillation sooner.")][Range(0,60)] public float damping=Balanced.DampingPerSecond;
        [Tooltip("Constraint sweeps per fixed solver substep, not FPS.")][Range(1,16)] public int iterations=Balanced.Iterations;
        public TissueSettings Settings(){var s=TissueSettings.FromPreset(TissuePreset.Balanced);s.StretchCompliance=Mathf.Clamp(stretch,0,2);s.BendCompliance=Mathf.Clamp(bend,0,5);s.GripCompliance=Mathf.Clamp(grip,0,2);s.DampingPerSecond=Mathf.Clamp(damping,0,60);s.Iterations=Mathf.Clamp(iterations,1,16);return s;}
        public void Use(TissuePreset p){var s=TissueSettings.FromPreset(p);label="William / "+p;stretch=s.StretchCompliance;bend=s.BendCompliance;grip=s.GripCompliance;damping=s.DampingPerSecond;iterations=s.Iterations;}
        void Reset(){Use(TissuePreset.Balanced);}
    }
}
