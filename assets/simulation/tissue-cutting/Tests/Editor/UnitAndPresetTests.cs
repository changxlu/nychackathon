using Nych.Tissue.Unity;
using NUnit.Framework;
using UnityEngine;
namespace Nych.Tissue.Tests
{
    public sealed class UnitAndPresetTests
    {
        [Test]public void NestedMirrorDoesNotCancelIntoAnAcceptableRoot(){var root=new GameObject("root");var j=new GameObject("jaw");try{j.transform.SetParent(root.transform,false);Assert.IsTrue(RackApi.IsRigid(j.transform));root.transform.localScale=new Vector3(-1,1,1);j.transform.localScale=new Vector3(-1,1,1);Assert.IsFalse(RackApi.IsRigid(j.transform));root.transform.localScale=Vector3.one;j.transform.localScale=Vector3.one*.001f;Assert.IsFalse(RackApi.IsRigid(j.transform));}finally{Object.DestroyImmediate(root);}}
        [Test]public void ArbitraryRigidTissueFrameTransformsWithoutAnotherReflection(){var t=new GameObject("sheet");var j=new GameObject("jaw");try{t.transform.rotation=Quaternion.Euler(30,41,23);t.transform.position=new Vector3(.2f,.1f,-.05f);j.transform.SetParent(t.transform,false);j.transform.localRotation=Quaternion.Euler(-25,4,17);j.transform.localPosition=new Vector3(.008f,.009f,.012f);var p=new Vector3(-.00012f,-.00064545356f,.0125f);var expected=t.transform.InverseTransformPoint(j.transform.TransformPoint(p));var actual=RackApi.U(RackApi.Pose(t.transform,j.transform).At(RackApi.N(p)));Assert.Less(Vector3.Distance(actual,expected),2e-7f);}finally{Object.DestroyImmediate(t);}}
        [Test]public void ShippedFeelMatchesActualCoreBalancedDefaults(){var asset=Resources.Load<TissueFeel>("WilliamBalanced");Assert.NotNull(asset,"check YAML's MonoScript GUID");var actual=asset.Settings();var expected=TissueSettings.FromPreset(TissuePreset.Balanced);Assert.AreEqual(expected.StretchCompliance,actual.StretchCompliance);Assert.AreEqual(expected.BendCompliance,actual.BendCompliance);Assert.AreEqual(expected.GripCompliance,actual.GripCompliance);Assert.AreEqual(expected.DampingPerSecond,actual.DampingPerSecond);Assert.AreEqual(expected.Iterations,actual.Iterations);}
    }
}
