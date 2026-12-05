using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Nych.Tissue.Unity;
using Nych.Tissue.Working;
using NV=System.Numerics.Vector3;
namespace Nych.Tissue.PlayModeTests
{
    // Standard synchronous NUnit tests are valid in Unity's PlayMode runner. This one deliberately
    // uses the real native mesh / UnityEngine objects; it is NOT the recording-Mesh headless test.
    public sealed class LiveMeshTests
    {
        [Test] public void FullSheetReplayUploadsLiveVerticesAndRemappedIndicesToNativeMesh()
        {
            Assert.IsTrue(Application.isPlaying,"Use the PlayMode tab in a blank project or isolated -noBootstrap host.");
            var parent=new GameObject("native render integration (no stock instruments, no telemetry)");
            var s=TissueSurface.CreateSheet();var k=new WorkingInteraction(s);var cls=typeof(TissueBench).Assembly.GetType("Nych.Tissue.Unity.BenchView",true);object view=null;
            try {
                view=Activator.CreateInstance(cls,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,null,new object[]{parent.transform,s},null);
                var part=parent.GetComponentsInChildren<MeshFilter>().Single(m=>m.sharedMesh!=null&&m.sharedMesh.name=="Unscored tissue (instance)");var m=part.sharedMesh;int start=m.vertexCount;int[] old=m.triangles;var opens=new[]{1f,1f,1f};var closed=new bool[3];var aims=new NV[3];const float h=1f/120f;
                for(int tick=0;tick<LocatorExercise.TotalTicks;tick++){
                    LocatorExercise.Cue(tick,ref aims[0],ref aims[1],ref aims[2],closed);
                    for(int i=0;i<3;i++){opens[i]=LocatorExercise.Towards(opens[i],closed[i],h);k.Sample(i,LocatorExercise.At(i,aims[i],opens[i],closed[i]));}s.Step(h);
                }
                cls.GetMethod("Render").Invoke(view,new object[]{s});Assert.AreEqual(9,s.CutSiteCount);Assert.AreEqual(start+9,m.vertexCount);Assert.AreEqual(2,s.GripCount);Assert.AreEqual(old.Length,m.triangles.Length);Assert.IsFalse(m.triangles.SequenceEqual(old));CollectionAssert.AreEqual(Enumerable.Range(0,s.TriangleCount*3).Select(s.Index).ToArray(),m.triangles);
                var actual=m.vertices;for(int i=0;i<s.VertexCount;i++){var p=s.Position(i);Assert.Less(Vector3.Distance(new Vector3(p.X,p.Y,p.Z),actual[i]),1e-7f);}
                Assert.Greater(NV.Distance(s.Position(s.BankVertex(4,true)),s.Position(s.BankVertex(4,false))),.001f);Assert.AreEqual(m.vertexCount,m.normals.Length);Assert.Greater(m.bounds.size.x,.03f);
            } finally {if(view!=null)cls.GetMethod("Dispose").Invoke(view,null);UnityEngine.Object.Destroy(parent);}
        }
    }
}
