using System;
using System.Reflection;
using UnityEngine;
using Nych.Tissue.Working;
namespace Nych.Tissue.Unity
{
    // Created ONLY by an explicitly installed isolated-stock bench. Nothing here runs on package import/load.
    internal sealed class IsolatedStockTools
    {
        readonly Component[] hosts=new Component[3];readonly FieldInfo[] targets=new FieldInfo[3],pivots=new FieldInfo[3];readonly MethodInfo[] close=new MethodInfo[3];readonly bool[] commanded=new bool[3];readonly Transform tissue;
        public readonly LoadedRackPort[] Ports=new LoadedRackPort[3];
        public IsolatedStockTools(Transform tissue){this.tissue=tissue;var loader=RackApi.HostType("ToolModelLoader");if(loader==null||RackApi.HostType("Scissors")==null||RackApi.HostType("Grasper")==null)throw new InvalidOperationException("Stock SurgSim host absent. Open the explicit locator bench in a blank project.");
            if(loader.GetField("Instance").GetValue(null) is Component existing && existing!=null) throw new InvalidOperationException("Existing loader: use Mount in tool-only rack instead.");
            for(int i=0;i<3;i++){
                var t=RackApi.HostType(i==2?"Scissors":"Grasper");var go=new GameObject(RackApi.Names[i]);go.transform.SetParent(tissue,false);var c=hosts[i]=go.AddComponent(t);targets[i]=t.GetField("TargetPosition");pivots[i]=t.GetField("Pivot");close[i]=t.GetMethod("SetClosed");
                Vector3 tip=Tip(i,RackApi.U(LocatorExercise.Home(i))),pivot=tip-tissue.up*.15f;var color=i==0?new Color(.3f,.7f,1f):i==1?new Color(.95f,.5f,.65f):new Color(.9f,.75f,.3f);
                t.GetMethod("Init").Invoke(c,i==2?new object[]{pivot,tip,color}:new object[]{RackApi.Names[i],pivot,tip,color});
                // Stock ApplyPose chooses up=world Y; aiming exactly +Y would make roll singular. The
                // bench world transform is tilted so its local +Y is world +Z, local -Z is world +Y.
                var shadow=t.GetProperty("ShadowOnBoard");if(shadow!=null)shadow.SetValue(c,false,null);else t.GetField("ShadowOnBoard")?.SetValue(c,false);
                Ports[i]=new LoadedRackPort(i,go.transform);
            }
            var lg=new GameObject("Bench-only stock ToolModelLoader");lg.transform.SetParent(tissue,false);lg.AddComponent(loader); // default Start -> ScanAsync(InstrumentsDir)
        }
        Vector3 Tip(int i,Vector3 aim){var local=RackApi.U(LocatorExercise.WorkLocal(i))-new Vector3(0,0,.0232f);var q=Quaternion.LookRotation(tissue.up,-tissue.forward);return tissue.TransformPoint(aim)-q*local;}
        public void Drive(int i,Vector3 aim,bool closed){var c=hosts[i];if(c==null)return;var tip=Tip(i,aim);targets[i].SetValue(c,tip);pivots[i].SetValue(c,tip-tissue.up*.15f);if(commanded[i]!=closed){close[i].Invoke(c,new object[]{closed});commanded[i]=closed;}}
    }
}
