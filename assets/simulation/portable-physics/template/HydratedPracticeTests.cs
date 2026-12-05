using System.Collections;
using System.Linq;
using UnityEngine.SceneManagement;
using Nych.Tissue.Unity;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
namespace Dextra.Practice.Tests
{
    public sealed class HydratedPracticeTests
    {
        const string PracticePath="Assets/Dextra/Scenes/Practice.unity";
        Scene added; PortablePractice subject;
        [UnityTearDown] public IEnumerator Cleanup(){if(subject!=null)subject.ManualClock=false;if(added.IsValid() && added.isLoaded)yield return SceneManager.UnloadSceneAsync(added);added=default;subject=null;}
        [UnityTest] public IEnumerator FullModelsHoldReleaseCutAndReset(){
            // Do not manufacture the component: a wrong scene GUID, inactive root or missing build-settings scene must fail.
            int buildIndex=SceneUtility.GetBuildIndexByScenePath(PracticePath);Assert.GreaterOrEqual(buildIndex,0,"Shipped practice scene not enabled in build settings");
            var scene=SceneManager.GetSceneByPath(PracticePath);if(!scene.isLoaded){yield return SceneManager.LoadSceneAsync(buildIndex,LoadSceneMode.Additive);added=scene=SceneManager.GetSceneByPath(PracticePath);}
            Assert.IsTrue(scene.isLoaded,"Packaged scene did not load");var roots=scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<PortablePractice>(true)).ToArray();Assert.AreEqual(1,roots.Length,"Shipped scene must contain exactly one serialized practice entry");
            var b=subject=roots[0];Assert.IsTrue(b.isActiveAndEnabled,"Shipped practice root/component is inactive");b.ManualClock=true;
            float timeout=Time.realtimeSinceStartup+90;while(!b.Ready&&b.Failure==null&&Time.realtimeSinceStartup<timeout)yield return null;Assert.IsTrue(b.Ready,b.Failure??"Timeout importing the full GLBs");
            b.ResetSheet(); b.Command(2,new Vector3(.0006f,0,0),true);for(int i=0;i<40;i++)b.Tick();Assert.Zero(b.Surface.CutSiteCount,"Scissors beside the seam cannot cut");
            b.BeginDemo(true);for(int i=0;i<180;i++)b.Tick();Assert.AreEqual(1,b.Surface.GripCount,"A real right grasper holds the intact sheet");Assert.Greater(b.Surface.SeamPosition(4).Length(),.0001f,"Tug changed the sheet");
            b.ReleaseAll();for(int i=0;i<24;i++)b.Tick();Assert.Zero(b.Surface.GripCount);Assert.Zero(b.Surface.CutSiteCount);
            b.BeginDemo(false);for(int i=0;i<540;i++)b.Tick();Assert.AreEqual(9,b.Surface.CutSiteCount);Assert.AreEqual(2,b.Surface.GripCount);Assert.Greater(b.GapMm,1f);
            // Exercise the interactive Update/render path too: this must be the remapped live mesh, not a painted seam.
            b.ManualClock=false;yield return null;yield return null;b.ManualClock=true;
            var mesh=b.transform.Find("Dynamic training sheet").GetComponent<MeshFilter>().sharedMesh;Assert.AreEqual(b.Surface.VertexCount,mesh.vertexCount);
            var triangles=mesh.triangles;Assert.AreEqual(b.Surface.TriangleCount*3,triangles.Length);for(int k=0;k<triangles.Length;k++)Assert.AreEqual(b.Surface.Index(k),triangles[k],"Live rendered indices");
            b.ReleaseAll();for(int i=0;i<120;i++)b.Tick();Assert.Zero(b.Surface.GripCount);Assert.AreEqual(9,b.Surface.CutSiteCount,"release must not weld");
            b.ResetSheet();Assert.Zero(b.Surface.CutSiteCount);Assert.Zero(b.Surface.GripCount);b.ManualClock=false;
        }
    }
}
