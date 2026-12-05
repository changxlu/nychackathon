using UnityEngine;

namespace SurgSim.Visual
{
    /// <summary>
    /// Image-effect hook that ScopeView adds to the render camera. Built-in pipeline only:
    /// OnRenderImage runs after the camera renders and before OnGUI and screen-space UI, so the
    /// vignette never darkens the "Not for clinical use" label. Always writes dst.
    /// </summary>
    public sealed class ScopeViewBlit : MonoBehaviour
    {
        static readonly int InnerId = Shader.PropertyToID("_Inner");
        static readonly int OuterId = Shader.PropertyToID("_Outer");
        static readonly int MaxDarkId = Shader.PropertyToID("_MaxDark");
        static readonly int AspectId = Shader.PropertyToID("_Aspect");

        /// <summary>The ScopeView that owns this hook. Set by ScopeView.</summary>
        public ScopeView Owner;

        /// <summary>The vignette material. Created and destroyed by ScopeView.</summary>
        public Material Material;

        /// <summary>True once ScopeView has let go of this hook and queued it for destruction.</summary>
        public bool Retired;

        void OnRenderImage(RenderTexture src, RenderTexture dst)
        {
            if (Retired || Owner == null || !Owner.IsOn || Material == null || src == null || src.height <= 0)
            {
                Graphics.Blit(src, dst);
                return;
            }
            Material.SetFloat(InnerId, Owner.InnerRadius);
            Material.SetFloat(OuterId, Owner.OuterRadius);
            Material.SetFloat(MaxDarkId, Mathf.Clamp01(Owner.MaxDarkness));
            Material.SetFloat(AspectId, (float)src.width / src.height);
            Graphics.Blit(src, dst, Material);
        }
    }
}
