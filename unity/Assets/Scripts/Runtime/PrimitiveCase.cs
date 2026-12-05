using UnityEngine;

namespace SurgSim
{
    /// <summary>
    /// STAND-IN ONLY. Builds a crude primitive version of case_001 (liver, gallbladder, three tubes)
    /// so the chole_cvs scene and the instruments can be tried before the glTF loader lands.
    /// Replace with the real GLBs from assets/case_001 once they load. Not anatomy, not for clinical use.
    ///
    /// Numbers used (meters, shared case origin, glTF space, no flip; source: A's GLBs, case_001).
    /// Placed at the bounding-box centre so the extents match; mesh centroid in brackets.
    ///   liver             size 0.2094 x 0.1277 x 0.1882  min(-0.1356,-0.0622,-0.0594) max(0.0738,0.0655,0.1288)  [centroid -0.0017, 0.0239, 0.0232]
    ///   gallbladder       size 0.0404 x 0.0375 x 0.0530  min(-0.0203,-0.0186,-0.0269) max(0.0201,0.0189,0.0261)  [centroid 0.0023, -0.0005, -0.0011]
    ///   cystic_duct       size 0.0272 x 0.0155 x 0.0114  min(-0.0390,0.0061,0.0163) max(-0.0118,0.0217,0.0276)   [centroid -0.0243, 0.0135, 0.0232]
    ///   cystic_artery     size 0.0132 x 0.0163 x 0.0053  min(-0.0176,0.0089,0.0173) max(-0.0044,0.0252,0.0226)   [centroid -0.0098, 0.0176, 0.0205]
    ///   common_bile_duct  size 0.0546 x 0.0346 x 0.0245  min(-0.0682,0.0006,0.0043) max(-0.0136,0.0352,0.0289)  [centroid -0.0409, 0.0179, 0.0166]
    /// Tubes are capsules along the longest bounding-box axis (the real tubes are diagonal and curved);
    /// capsule length = that bbox side, radius chosen by hand: duct 0.005, artery 0.0025, bile duct 0.005.
    /// Ids and Critical are copied from assets/case_001/manifest.json. Colliders are static (no Rigidbody).
    /// </summary>
    public static class PrimitiveCase
    {
        public static readonly string[] Ids = { "liver", "gallbladder", "cystic_duct", "cystic_artery", "common_bile_duct" };

        public static Transform Build(Transform parent)
        {
            var root = new GameObject("PrimitiveCase_case_001").transform;
            if (parent != null) root.SetParent(parent, false);

            Ellipsoid(root, "liver", false, new Color(0.45f, 0.18f, 0.14f),
                new Vector3(-0.0309f, 0.0017f, 0.0347f), new Vector3(0.2094f, 0.1277f, 0.1882f));
            Ellipsoid(root, "gallbladder", false, new Color(0.30f, 0.50f, 0.28f),
                new Vector3(0.0f, 0.0f, -0.0004f), new Vector3(0.0404f, 0.0375f, 0.0530f));
            Tube(root, "cystic_duct", true, new Color(0.62f, 0.68f, 0.30f),
                new Vector3(-0.0254f, 0.0139f, 0.0220f), Vector3.right, 0.0272f, 0.005f);
            Tube(root, "cystic_artery", true, new Color(0.70f, 0.15f, 0.15f),
                new Vector3(-0.0110f, 0.0171f, 0.0200f), Vector3.up, 0.0163f, 0.0025f);
            Tube(root, "common_bile_duct", true, new Color(0.80f, 0.70f, 0.25f),
                new Vector3(-0.0409f, 0.0179f, 0.0166f), Vector3.right, 0.0546f, 0.005f);
            return root;
        }

        static void Ellipsoid(Transform root, string id, bool critical, Color color, Vector3 center, Vector3 size)
        {
            GameObject go = PegTransferSceneBuilder.MakePrimitive(PrimitiveType.Sphere, id, root, color, true);
            go.transform.localPosition = center;
            go.transform.localScale = size; // unit sphere has diameter 1
            // Known stand-in limitation: SphereCollider ignores non-uniform scale and uses the largest axis,
            // so the collider is larger than the visible ellipsoid. StructureTag.Nearest reports distance 0
            // inside any collider, so tubes inside the liver sphere can tie with or lose to `liver`.
            Tag(go, id, critical);
        }

        static void Tube(Transform root, string id, bool critical, Color color, Vector3 center, Vector3 axis, float length, float radius)
        {
            GameObject go = PegTransferSceneBuilder.MakePrimitive(PrimitiveType.Capsule, id, root, color, true);
            go.transform.localPosition = center;
            go.transform.localRotation = Quaternion.FromToRotation(Vector3.up, axis);
            go.transform.localScale = new Vector3(radius * 2f, length * 0.5f, radius * 2f); // capsule is 2 tall, 1 wide
            Tag(go, id, critical);
        }

        static void Tag(GameObject go, string id, bool critical)
        {
            var tag = go.AddComponent<StructureTag>();
            tag.Id = id;
            tag.Critical = critical;
        }
    }
}
