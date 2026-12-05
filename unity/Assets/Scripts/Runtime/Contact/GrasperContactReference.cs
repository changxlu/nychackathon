// STUB (T1 step 0): public surface only, bodies are filled in next.
using System;
using System.Collections.Generic;

namespace SurgSim.Contact
{
    public enum JawSide { Left = 0, Right = 1 }

    public sealed class ContactBody
    {
        public string Id;
        public string Carrier;
        public bool IsCapsule;
        public bool IsJaw;
        public JawSide Side;
        public int GltfMeshIndex;
        public int GltfPrimitiveIndex;
        public int TriangleCount;
        public string[] GoldPatchIds;
        public double[][] VerticesUnity;
        public double[] CenterUnity;
        public double[] SizeM;
        public double[] CapsuleCenterUnity;
        public double CapsuleRadiusM;
        public double CapsuleHeightM;
        public int CapsuleDirection;
    }

    public sealed class GoldPatch
    {
        public string Id;
        public string BodyId;
        public string Carrier;
        public JawSide Side;
        public double PlaneY;
        public double[] NormalUnity;
        public double[] LoopX;
        public double[] LoopZ;
        public double[] CentroidUnity;
        public double AreaM2;
    }

    public sealed class ContactStation
    {
        public string Id;
        public double[] PointUnity;
        public double HingeDistanceM;
        public string LeftPatchId;
        public string RightPatchId;
    }

    public sealed class GrasperContactReference
    {
        public const int SupportedSchemaVersion = 2;

        public int SchemaVersion;
        public string[] ToolInstanceIds;
        public double[] HingeInRootUnity;
        public ContactBody[] Bodies;
        public GoldPatch[] GoldPatches;
        public ContactStation[] Stations;
        public string ProxyGlbSha256;
        public string VisualGlbSha256;
        public string ProxySpecSha256;

        public static GrasperContactReference Parse(string jsonText) { throw new NotImplementedException(); }
        public ContactBody Body(string id) { throw new NotImplementedException(); }
        public GoldPatch Patch(string id) { throw new NotImplementedException(); }
        public GoldPatch PatchForBody(string bodyId) { throw new NotImplementedException(); }
        public ContactBody[] JawBodies(JawSide side) { throw new NotImplementedException(); }
        public GoldPatch[] JawPatches(JawSide side) { throw new NotImplementedException(); }
        public ContactBody Capsule { get { throw new NotImplementedException(); } }
        public ContactStation Station(string id) { throw new NotImplementedException(); }
    }
}
