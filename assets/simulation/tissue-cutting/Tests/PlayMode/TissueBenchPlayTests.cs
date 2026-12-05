using System;
using System.Collections;

using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Nych.Tissue.Unity;
namespace Nych.Tissue.Tests
{
    public sealed class TissueBenchPlayTests
    {
        GameObject made;
        [TearDown]public void Clean(){if(made!=null)UnityEngine.Object.DestroyImmediate(made);}
        TissueBench Make(BenchMode mode){if(RackApi.HostType("Bootstrap")!=null&&!RackApi.HasNoBootstrap)Assert.Ignore("Launch repo Editor with -noBootstrap — never run in a scored scene.");made=new GameObject("Opt-in bench test");made.transform.rotation=Quaternion.Euler(90,0,0);var b=made.AddComponent<TissueBench>();b.mode=mode;return b;}
        [UnityTest]public IEnumerator LocatorTapeUpdatesTheRenderedTopology(){var b=Make(BenchMode.SyntheticLocators);yield return null;Assert.IsTrue(b.IsReady);b.Replay();float deadline=Time.realtimeSinceStartup+30;while(b.IsReplaying&&Time.realtimeSinceStartup<deadline)yield return null;Assert.IsFalse(b.IsReplaying);Assert.AreEqual(9,b.Surface.CutSiteCount);var m=made.transform.Find("Dynamic training sheet").GetComponent<MeshFilter>().sharedMesh;Assert.AreEqual(b.Surface.VertexCount,m.vertexCount);int[] index=m.triangles;for(int i=0;i<index.Length;i++)Assert.AreEqual(b.Surface.Index(i),index[i]);Assert.AreEqual(2,b.Surface.GripCount);b.Profile(TissuePreset.Firm);Assert.Zero(b.Surface.CutSiteCount);Assert.Zero(b.Surface.GripCount);}
        [UnityTest]public IEnumerator MissingNamedHostCannotArmAStockProbe(){var b=Make(BenchMode.ObserveExplicitRack);b.leftHost=new GameObject("grasper_L").transform;b.leftHost.SetParent(made.transform,false);yield return null;yield return null;Assert.IsTrue(b.IsReady);Assert.IsFalse(b.ToolPresent(0));Assert.IsFalse(b.TryCommand(0,Vector3.zero,true));Assert.Zero(b.Surface.GripCount);Assert.Zero(b.Surface.CutSiteCount);}
        // Set -tissueHydratedTest to require the real payload; when requested, bad/missing payload FAILS, not SKIPS.
        [UnityTest]public IEnumerator HydratedHostFollowsHoldsCutsAndRefusesNearMiss(){if(Array.IndexOf(Environment.GetCommandLineArgs(),"-tissueHydratedTest")<0)Assert.Ignore("Explicit -tissueHydratedTest and verified -instrumentsDir required.");Assert.NotNull(RackApi.HostType("ToolModelLoader"));var b=Make(BenchMode.InitIsolatedStockHosts);float deadline=Time.realtimeSinceStartup+35;while((!b.ToolPresent(0)||!b.ToolPresent(1)||!b.ToolPresent(2))&&Time.realtimeSinceStartup<deadline)yield return null;Assert.IsTrue(b.ToolPresent(0)&&b.ToolPresent(1)&&b.ToolPresent(2),"the real three full models must be loaded");
            Vector3 miss=new Vector3(.0006f,0,0);Assert.IsTrue(b.TryCommand(2,miss,true));yield return new WaitForSecondsRealtime(.22f);Assert.Zero(b.Surface.CutSiteCount,"beside, not between");Assert.IsTrue(b.TryCommand(2,Vector3.zero,false));yield return new WaitForSecondsRealtime(.22f);Assert.Zero(b.Surface.CutSiteCount,"opening");
            for(int i=0;i<b.Surface.SeamSiteCount;i++){var p=RackApi.U(b.Surface.SeamPosition(i));Assert.IsTrue(b.TryCommand(2,p,false));yield return new WaitForSecondsRealtime(.20f);Assert.IsTrue(b.TryCommand(2,p,true));yield return new WaitForSecondsRealtime(.20f);}Assert.AreEqual(9,b.Surface.CutSiteCount);
            var l=new Vector3(-.009f,0,0);var r=new Vector3(.009f,0,0);Assert.IsTrue(b.TryCommand(0,l,true));Assert.IsTrue(b.TryCommand(1,r,true));yield return new WaitForSecondsRealtime(.25f);Assert.AreEqual(2,b.Surface.GripCount);for(int i=0;i<16;i++){r.x+=.0002f;b.TryCommand(1,r,true);yield return null;}yield return new WaitForSecondsRealtime(.25f);Assert.Greater(System.Numerics.Vector3.Distance(b.Surface.Position(b.Surface.BankVertex(4,true)),b.Surface.Position(b.Surface.BankVertex(4,false))),.001f);b.TryCommand(1,r,false);yield return null;yield return null;Assert.AreEqual(1,b.Surface.GripCount);b.TryCommand(0,l,false);yield return null;yield return null;Assert.Zero(b.Surface.GripCount);
        }
    }
}
