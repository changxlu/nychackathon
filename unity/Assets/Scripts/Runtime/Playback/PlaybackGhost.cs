using SurgSim.Core;
using UnityEngine;

namespace SurgSim
{
    /// <summary>
    /// Display-only instrument used during replay, built from primitives. It is NOT an ITelemetryTool,
    /// is never registered with TelemetryHub, has no collider and no Rigidbody, so it cannot grab,
    /// push or record anything. The live tools are hidden and unregistered while these are shown.
    ///
    /// Same convention as Grasper: the root origin is the tip, local +Z points from the port to the tip,
    /// jaw 0 = closed, 1 = fully open. One ghost per tool ID in the recording: graspers, scissors and
    /// clip_applier get a two-blade jaw, hook gets an L-shaped tip. (A recording with a tool ID
    /// outside AGENTS.md 2.3 is refused before any ghost is built.)
    ///
    /// A ghost is hidden while the recording has no pose for its tool (ToolTrack.PresentAt): a
    /// session where a hand swaps grasper for hook shows one of the two at a time, as it was.
    /// </summary>
    public sealed class PlaybackGhost
    {
        const float ShaftLength = 0.30f;
        const float JawLength = 0.010f;
        const float JawOpenAngle = 28f; // matches Grasper

        public readonly string ToolId;
        public readonly ToolTrack Track;
        public readonly GameObject Root;

        /// <summary>False while the recording has no pose for this tool at the applied time; the ghost is hidden then.</summary>
        public bool Present { get; private set; }
        /// <summary>Jaw of the pose applied last, 0 = closed, 1 = fully open (interpolated like the position).</summary>
        public float Jaw { get; private set; }
        /// <summary>Recorded "contact" of the sample at or before the time applied last, or null. Never interpolated.</summary>
        public string Contact { get; private set; }

        readonly Transform _jawUpper, _jawLower, _disc;

        public PlaybackGhost(ToolTrack track, Transform parent)
        {
            Track = track;
            ToolId = track.ToolId;
            Color color = ColorFor(ToolId);

            Root = new GameObject("replay_" + ToolId);
            Root.transform.SetParent(parent, false);

            GameObject shaft = PegTransferSceneBuilder.MakePrimitive(PrimitiveType.Cylinder, "Shaft", Root.transform, new Color(0.75f, 0.76f, 0.78f), false);
            shaft.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            shaft.transform.localScale = new Vector3(0.004f, ShaftLength * 0.5f, 0.004f);
            shaft.transform.localPosition = new Vector3(0f, 0f, -JawLength - ShaftLength * 0.5f);

            if (ToolId == Ids.Hook)
            {
                GameObject stem = PegTransferSceneBuilder.MakePrimitive(PrimitiveType.Cube, "HookStem", Root.transform, color, false);
                stem.transform.localScale = new Vector3(0.0012f, 0.0012f, JawLength);
                stem.transform.localPosition = new Vector3(0f, 0f, -JawLength * 0.5f);
                GameObject bend = PegTransferSceneBuilder.MakePrimitive(PrimitiveType.Cube, "HookBend", Root.transform, color, false);
                bend.transform.localScale = new Vector3(0.0012f, 0.004f, 0.0012f);
                bend.transform.localPosition = new Vector3(0f, -0.002f, 0f);
            }
            else
            {
                _jawUpper = MakeJaw("JawUpper", color);
                _jawLower = MakeJaw("JawLower", color);
            }

            // Flat disc under the tip, the same depth cue the live graspers have. Placed by SetDisc.
            GameObject disc = PegTransferSceneBuilder.MakePrimitive(PrimitiveType.Cylinder, "replay_" + ToolId + "_shadow", parent, new Color(0.05f, 0.05f, 0.05f), false);
            disc.transform.localScale = new Vector3(0.006f, 0.0001f, 0.006f);
            _disc = disc.transform;
            _disc.gameObject.SetActive(false);

            Present = true;
            Jaw = 1f;
        }

        Transform MakeJaw(string jawName, Color color)
        {
            var hinge = new GameObject(jawName);
            hinge.transform.SetParent(Root.transform, false);
            hinge.transform.localPosition = new Vector3(0f, 0f, -JawLength);
            GameObject blade = PegTransferSceneBuilder.MakePrimitive(PrimitiveType.Cube, "Blade", hinge.transform, color, false);
            blade.transform.localScale = new Vector3(0.003f, 0.0012f, JawLength);
            blade.transform.localPosition = new Vector3(0f, 0f, JawLength * 0.5f);
            return hinge.transform;
        }

        static Color ColorFor(string toolId)
        {
            if (toolId == Ids.GrasperL) return new Color(0.25f, 0.60f, 0.95f); // same tints as the live graspers
            if (toolId == Ids.GrasperR) return new Color(0.95f, 0.45f, 0.30f);
            if (toolId == Ids.Scissors) return new Color(0.85f, 0.80f, 0.25f);
            if (toolId == Ids.ClipApplier) return new Color(0.40f, 0.80f, 0.45f);
            if (toolId == Ids.Hook) return new Color(0.75f, 0.45f, 0.90f);
            return new Color(0.6f, 0.6f, 0.6f);
        }

        /// <summary>
        /// Shows the recorded pose at recording time t: interpolated between the two samples around
        /// t, held at the first or last sample outside them (never extrapolated), and hidden while
        /// the recording has no pose for this tool (it was swapped out).
        /// </summary>
        public void Apply(double t)
        {
            bool present = Track.PresentAt(t);
            Present = present;
            if (Root.activeSelf != present) Root.SetActive(present);
            if (!present)
            {
                Contact = null;
                return;
            }

            int i;
            double u;
            Track.FindSegment(t, out i, out u);
            int j = u > 0.0 && i + 1 < Track.Count ? i + 1 : i;
            float f = (float)u;

            Vector3 a = new Vector3((float)Track.Px[i], (float)Track.Py[i], (float)Track.Pz[i]);
            Vector3 b = new Vector3((float)Track.Px[j], (float)Track.Py[j], (float)Track.Pz[j]);
            // Unit length: SessionRecording normalises rot when it reads the file.
            Quaternion qa = new Quaternion((float)Track.Qx[i], (float)Track.Qy[i], (float)Track.Qz[i], (float)Track.Qw[i]);
            Quaternion qb = new Quaternion((float)Track.Qx[j], (float)Track.Qy[j], (float)Track.Qz[j], (float)Track.Qw[j]);
            // q and -q are the same rotation; blend along the short arc whichever sign was recorded.
            if (Quaternion.Dot(qa, qb) < 0f) qb = new Quaternion(-qb.x, -qb.y, -qb.z, -qb.w);

            Root.transform.SetPositionAndRotation(Vector3.LerpUnclamped(a, b, f), Quaternion.Slerp(qa, qb, f));

            Jaw = Mathf.Lerp((float)Track.Jaw[i], (float)Track.Jaw[j], f);
            Contact = Track.Contact[i];
            if (_jawUpper != null)
            {
                float angle = Jaw * JawOpenAngle;
                _jawUpper.localRotation = Quaternion.Euler(-angle, 0f, 0f);
                _jawLower.localRotation = Quaternion.Euler(angle, 0f, 0f);
            }
        }

        /// <summary>Shows the disc on the peg board surface under the tip, or hides it (no board in view, or the tool is absent).</summary>
        public void SetDisc(bool show)
        {
            if (_disc == null) return;
            show = show && Present;
            if (_disc.gameObject.activeSelf != show) _disc.gameObject.SetActive(show);
            if (!show) return;
            Vector3 p = Root.transform.position;
            bool overBoard = Mathf.Abs(p.x) <= PegTransferSceneBuilder.BoardWidth * 0.5f
                          && Mathf.Abs(p.z) <= PegTransferSceneBuilder.BoardDepth * 0.5f;
            float surfaceY = overBoard ? 0f : -PegTransferSceneBuilder.BoardThickness;
            _disc.position = new Vector3(p.x, surfaceY + 0.0004f, p.z);
        }

        /// <summary>Destroys the per-ghost material instances. The GameObjects go with the ghost root.</summary>
        public void Release()
        {
            ReleaseMaterials(Root);
            if (_disc != null) ReleaseMaterials(_disc.gameObject);
        }

        static void ReleaseMaterials(GameObject go)
        {
            if (go == null) return;
            Renderer[] renderers = go.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                // MakePrimitive tints through renderer.material, which makes a per-object instance that
                // Unity does not destroy with the GameObject. Only such instances are destroyed here,
                // never a shared or built-in material.
                Material m = renderers[i] != null ? renderers[i].sharedMaterial : null;
                if (m != null && m.name.EndsWith("(Instance)", System.StringComparison.Ordinal)) Object.Destroy(m);
            }
        }
    }
}
