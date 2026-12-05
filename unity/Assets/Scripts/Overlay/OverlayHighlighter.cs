using System.Collections.Generic;
using UnityEngine;

namespace SurgSim.Overlay
{
    /// <summary>
    /// Marks structures while an overlay is alive (Contract 4 "highlight") and restores them after.
    /// Two layers; neither edits or instances a material and neither adds objects to the hierarchy:
    ///  1. Outline: MeshRenderer meshes are redrawn each frame with an inverted-hull shader
    ///     (Shaders/Resources/OverlayOutline.shader) through Graphics.DrawMesh. Stopping the draw
    ///     removes it. Skipped when the shader is missing or unsupported.
    ///  2. Colour pulse: a per-material MaterialPropertyBlock on every Mesh / SkinnedMesh renderer
    ///     under the structure. Always available; the saved block is put back on Remove.
    /// Reference counted per structure Transform, so two cards may highlight the same structure.
    /// Plain class, main thread only, driven by OverlayRenderer.
    /// </summary>
    public class OverlayHighlighter
    {
        public Color highlightColor = new Color(1f, 0.85f, 0.2f, 1f);
        public float pulseHz = 1.5f;
        public float outlinePixels = 4f;
        /// <summary>When true the highlight stops pulsing and holds at its middle brightness (pulse 0.5). Set by OverlayRenderer every frame.</summary>
        public bool reducedMotion;

        const string OutlineShaderResource = "OverlayOutline";
        const string OutlineShaderName = "Hidden/SurgSim/OverlayOutline";

        // Base colour property by shader family, most specific first: URP / HDRP Lit, glTFast,
        // UnityGLTF, then the built-in Standard shader.
        static readonly string[] ColorProperties = { "_BaseColor", "baseColorFactor", "_BaseColorFactor", "_Color" };

        class Slot
        {
            public Renderer renderer;
            public int materialIndex;
            public int colorId;
            public Color original;
            public MaterialPropertyBlock saved; // the per-material block as it was before the highlight
        }

        class Hull
        {
            public Renderer renderer;
            public Transform transform;
            public Mesh mesh;
            public int subMeshCount;
            public int layer;
        }

        class Target
        {
            public Transform root;
            public int refs;
            public readonly List<Slot> slots = new List<Slot>();
            public readonly List<Hull> hulls = new List<Hull>();
        }

        readonly List<Target> targets = new List<Target>();
        readonly Dictionary<string, List<Transform>> byOwner = new Dictionary<string, List<Transform>>();

        // Unity objects are created on first use, never in a constructor or field initialiser:
        // OverlayRenderer builds this class from a MonoBehaviour field initialiser.
        bool ready;
        int[] colorIds;
        int outlineColorId, outlineWidthId;
        MaterialPropertyBlock scratch;
        Material outlineMaterial;
        bool outlineTried;

        /// <summary>Highlights every renderer under root on behalf of ownerId (the card id). A null root is skipped.</summary>
        public void Add(string ownerId, Transform root)
        {
            if (root == null || string.IsNullOrEmpty(ownerId)) return;
            Init();

            List<Transform> list;
            if (!byOwner.TryGetValue(ownerId, out list))
            {
                list = new List<Transform>();
                byOwner[ownerId] = list;
            }
            for (int i = 0; i < list.Count; i++)
                if (ReferenceEquals(list[i], root)) return; // same structure listed twice by one card
            list.Add(root);

            Target target = Find(root);
            if (target == null)
            {
                target = new Target();
                target.root = root;
                targets.Add(target);
                try { Build(target); }
                catch (System.Exception e) { Debug.LogWarning("[Overlay] Highlight setup failed: " + e.Message); }
            }
            target.refs++;
        }

        /// <summary>Drops everything ownerId highlighted and restores what no other owner still holds.</summary>
        public void Remove(string ownerId)
        {
            if (string.IsNullOrEmpty(ownerId)) return;
            List<Transform> list;
            if (!byOwner.TryGetValue(ownerId, out list)) return;
            byOwner.Remove(ownerId);
            for (int i = 0; i < list.Count; i++) Release(list[i]);
        }

        public void Clear()
        {
            for (int i = targets.Count - 1; i >= 0; i--) Restore(targets[i]);
            targets.Clear();
            byOwner.Clear();
        }

        /// <summary>Clear, then free the outline material. Call from OnDestroy.</summary>
        public void Dispose()
        {
            Clear();
            if (outlineMaterial != null) Object.Destroy(outlineMaterial);
            outlineMaterial = null;
            outlineTried = false;
        }

        /// <summary>Call once per frame. Uses unscaled time so it still pulses while paused.</summary>
        public void Tick()
        {
            if (targets.Count == 0) return;

            float pulse = reducedMotion ? 0.5f : 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * pulseHz * 2f * Mathf.PI);
            float k = 0.20f + 0.40f * pulse;
            if (outlineMaterial != null)
            {
                Color rim = Color.Lerp(highlightColor * 0.75f, highlightColor, pulse);
                rim.a = 1f;
                outlineMaterial.SetColor(outlineColorId, rim);
                outlineMaterial.SetFloat(outlineWidthId, outlinePixels);
            }

            for (int t = 0; t < targets.Count; t++)
            {
                Target target = targets[t];

                for (int s = 0; s < target.slots.Count; s++)
                {
                    Slot slot = target.slots[s];
                    if (slot.renderer == null) continue; // destroyed while highlighted
                    Color c = Color.Lerp(slot.original, highlightColor, k);
                    c.a = slot.original.a;
                    slot.renderer.GetPropertyBlock(scratch, slot.materialIndex);
                    scratch.SetColor(slot.colorId, c);
                    slot.renderer.SetPropertyBlock(scratch, slot.materialIndex);
                }

                if (outlineMaterial == null) continue;
                for (int h = 0; h < target.hulls.Count; h++)
                {
                    Hull hull = target.hulls[h];
                    if (hull.renderer == null || hull.mesh == null || hull.transform == null) continue;
                    if (!hull.renderer.enabled || !hull.renderer.gameObject.activeInHierarchy) continue;
                    Matrix4x4 matrix = hull.transform.localToWorldMatrix;
                    for (int sub = 0; sub < hull.subMeshCount; sub++)
                        Graphics.DrawMesh(hull.mesh, matrix, outlineMaterial, hull.layer, null, sub);
                }
            }
        }

        void Init()
        {
            if (ready) return;
            colorIds = new int[ColorProperties.Length];
            for (int i = 0; i < ColorProperties.Length; i++) colorIds[i] = Shader.PropertyToID(ColorProperties[i]);
            outlineColorId = Shader.PropertyToID("_OutlineColor");
            outlineWidthId = Shader.PropertyToID("_OutlineWidth");
            scratch = new MaterialPropertyBlock();
            ready = true;
        }

        Target Find(Transform root)
        {
            for (int i = 0; i < targets.Count; i++)
                if (ReferenceEquals(targets[i].root, root)) return targets[i];
            return null;
        }

        // The root may already be destroyed: match by reference, not by Unity's == null.
        void Release(Transform root)
        {
            for (int i = 0; i < targets.Count; i++)
            {
                Target target = targets[i];
                if (!ReferenceEquals(target.root, root)) continue;
                target.refs--;
                if (target.refs <= 0)
                {
                    targets.RemoveAt(i);
                    Restore(target);
                }
                return;
            }
        }

        void Build(Target target)
        {
            EnsureOutlineMaterial();
            Renderer[] renderers = target.root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null) continue;
                bool isMesh = r is MeshRenderer;
                if (!isMesh && !(r is SkinnedMeshRenderer)) continue; // lines, trails, particles: leave alone

                Material[] materials = r.sharedMaterials;
                for (int m = 0; materials != null && m < materials.Length; m++)
                {
                    Material material = materials[m];
                    if (material == null) continue;
                    int colorId;
                    if (!TryFindColorProperty(material, out colorId)) continue;

                    Slot slot = new Slot();
                    slot.renderer = r;
                    slot.materialIndex = m;
                    slot.colorId = colorId;

                    // A structure nested under another highlighted structure is already tinted:
                    // share the first capture so either release puts the true original back.
                    Slot shared = FindSlot(r, m);
                    if (shared != null)
                    {
                        slot.original = shared.original;
                        slot.saved = shared.saved;
                    }
                    else
                    {
                        slot.original = material.GetColor(colorId);
                        slot.saved = new MaterialPropertyBlock();
                        r.GetPropertyBlock(slot.saved, m);
                        if (slot.saved.isEmpty)
                        {
                            // A per-material block replaces the renderer-wide block for that material:
                            // start from the renderer-wide one so its other overrides stay visible.
                            r.GetPropertyBlock(scratch);
                            if (!scratch.isEmpty)
                            {
                                UseOverride(slot, scratch);
                                r.SetPropertyBlock(scratch, m);
                            }
                        }
                        else
                        {
                            UseOverride(slot, slot.saved);
                        }
                    }
                    target.slots.Add(slot);
                }

                if (!isMesh || outlineMaterial == null) continue;
                MeshFilter filter = r.GetComponent<MeshFilter>();
                Mesh mesh = filter != null ? filter.sharedMesh : null;
                if (mesh == null) continue;
                Hull hull = new Hull();
                hull.renderer = r;
                hull.transform = r.transform;
                hull.mesh = mesh;
                hull.subMeshCount = Mathf.Max(1, mesh.subMeshCount);
                hull.layer = r.gameObject.layer;
                target.hulls.Add(hull);
            }
        }

        // If a property block already overrides the colour, pulse from that colour, not the material's.
        static void UseOverride(Slot slot, MaterialPropertyBlock block)
        {
            Color c = block.GetColor(slot.colorId); // (0,0,0,0) when the block does not set it
            if (c.r > 0f || c.g > 0f || c.b > 0f || c.a > 0f) slot.original = c;
        }

        Slot FindSlot(Renderer r, int materialIndex)
        {
            for (int t = 0; t < targets.Count; t++)
            {
                List<Slot> slots = targets[t].slots;
                for (int s = 0; s < slots.Count; s++)
                    if (slots[s].materialIndex == materialIndex && ReferenceEquals(slots[s].renderer, r)) return slots[s];
            }
            return null;
        }

        void Restore(Target target)
        {
            for (int s = 0; s < target.slots.Count; s++)
            {
                Slot slot = target.slots[s];
                if (slot.renderer == null) continue;
                try
                {
                    if (slot.saved == null || slot.saved.isEmpty) slot.renderer.SetPropertyBlock(null, slot.materialIndex);
                    else slot.renderer.SetPropertyBlock(slot.saved, slot.materialIndex);
                }
                catch (System.Exception e)
                {
                    Debug.LogWarning("[Overlay] Highlight restore failed: " + e.Message);
                }
            }
            target.slots.Clear();
            target.hulls.Clear();
        }

        bool TryFindColorProperty(Material material, out int colorId)
        {
            for (int i = 0; i < colorIds.Length; i++)
            {
                if (material.HasProperty(colorIds[i]))
                {
                    colorId = colorIds[i];
                    return true;
                }
            }
            colorId = 0;
            return false;
        }

        void EnsureOutlineMaterial()
        {
            if (outlineTried) return;
            outlineTried = true;

            Shader shader = null;
            try { shader = Resources.Load<Shader>(OutlineShaderResource); }
            catch (System.Exception) { shader = null; }
            if (shader == null) shader = Shader.Find(OutlineShaderName);
            if (shader == null || !shader.isSupported)
            {
                Debug.Log("[Overlay] Outline shader not available; highlights use the colour pulse only.");
                return;
            }
            outlineMaterial = new Material(shader);
            outlineMaterial.name = "OverlayOutline (runtime)";
        }
    }
}
