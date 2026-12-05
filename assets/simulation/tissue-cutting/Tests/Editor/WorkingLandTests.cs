using System.Numerics;
using Nych.Tissue.Working;
using NUnit.Framework;
namespace Nych.Tissue.Tests
{
    public sealed class WorkingLandTests
    {
        [Test] public void MarkerIsOnceReflectedAndTheEdgesAreNotCoincident(){Assert.That(Lands.LeftMarker.X,Is.EqualTo(-.000120f).Within(1e-9));Assert.That(Lands.LeftMarker.Y,Is.EqualTo(-.00064545356f).Within(1e-9));Assert.That(Lands.RightMarker.X,Is.EqualTo(.000120f).Within(1e-9));Assert.That(Lands.RightMarker.Y,Is.EqualTo(-.00014702112f).Within(1e-9));Assert.That(Lands.LeftA.Z,Is.LessThan(Lands.RightA.Z));Assert.That(Lands.LeftB.Z,Is.LessThan(Lands.RightB.Z));}
        [Test] public void BothFacesMustContainTheSameTissueParticle(){var f=LocatorExercise.At(0,Vector3.Zero,0,true);Vector3 a,b;
            Assert.IsTrue(WorkingInteraction.FacePair(f,f.L.At(new Vector3(0,0,.0224f)),out a,out b));Assert.IsFalse(WorkingInteraction.FacePair(f,f.L.At(new Vector3(0,0,.0134f)),out a,out b),"central window is empty");Assert.IsFalse(WorkingInteraction.FacePair(f,f.L.At(new Vector3(0,.00015f,.0224f)),out a,out b),"beside closed faces");
            f.R.P+=Vector3.UnitX*.004f;Assert.IsFalse(WorkingInteraction.FacePair(f,f.L.At(new Vector3(0,0,.0224f)),out a,out b),"only one face");}
        static int Stroke(Vector3 aim,bool opening,bool freezeRight,bool stockFake=false){var s=TissueSurface.CreateSheet();var w=new WorkingInteraction(s);var first=LocatorExercise.At(2,aim,1,false);for(int j=0;j<=40;j++){float o=opening?j/40f:1-j/40f;var f=LocatorExercise.At(2,aim,o,!opening);if(freezeRight)f.R=first.R;if(stockFake){f.L=first.L;f.R=first.R;}w.Sample(2,f);}return s.CutSiteCount;}
        [Test] public void OnlyPairedFiniteMovingEdgesCut(){Assert.That(Stroke(Vector3.Zero,false,false),Is.GreaterThan(0));Assert.Zero(Stroke(Vector3.Zero,true,false));Assert.Zero(Stroke(new Vector3(.00045f,0,0),false,false));Assert.Zero(Stroke(new Vector3(0,.04f,0),false,false));Assert.Zero(Stroke(Vector3.Zero,false,true));Assert.Zero(Stroke(Vector3.Zero,false,false,true));}
        [Test] public void BothHandsFollowDifferentBanksThenRelease(){var s=TissueSurface.CreateSheet();var w=new WorkingInteraction(s);int[] old=new int[3*s.TriangleCount];for(int i=0;i<old.Length;i++)old[i]=s.Index(i);Vector3 left=default(Vector3),right=left,scissors=left;float[] o={1,1,1};bool[] c=new bool[3];const float h=1f/120;
            for(int k=0;k<LocatorExercise.TotalTicks;k++){LocatorExercise.Cue(k,ref left,ref right,ref scissors,c);for(int i=0;i<3;i++){o[i]=LocatorExercise.Towards(o[i],c[i],h);w.Sample(i,LocatorExercise.At(i,i==0?left:i==1?right:scissors,o[i],c[i]));}s.Step(h);}
            Assert.AreEqual(9,s.CutSiteCount);Assert.AreEqual(126,s.VertexCount);Assert.AreEqual(192,s.TriangleCount);int differences=0;for(int i=0;i<old.Length;i++)if(old[i]!=s.Index(i))differences++;Assert.Greater(differences,0);Assert.Greater(Vector3.Distance(s.Position(s.BankVertex(4,false)),s.Position(s.BankVertex(4,true))),.001f);Assert.GreaterOrEqual(w.GripVertex(0),0);Assert.GreaterOrEqual(w.GripVertex(1),0);Assert.AreNotEqual(w.GripVertex(0),w.GripVertex(1));w.Sample(1,LocatorExercise.At(1,right,0,false));Assert.AreEqual(1,s.GripCount);w.Drop(0);Assert.Zero(s.GripCount);}
        [Test] public void FirstClosedPoseIsNotAnAction(){var s=TissueSurface.CreateSheet();var w=new WorkingInteraction(s);w.Sample(0,LocatorExercise.At(0,LocatorExercise.Home(0),0,true));w.Sample(2,LocatorExercise.At(2,Vector3.Zero,0,true));Assert.Zero(s.CutSiteCount);Assert.Zero(s.GripCount);}
    }
}
