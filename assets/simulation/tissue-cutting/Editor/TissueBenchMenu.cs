using Nych.Tissue.Unity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
namespace Nych.Tissue.Editor
{
    public static class TissueBenchMenu
    {
        const string Menu="Tools/NYCH Tissue/";
        [MenuItem(Menu+"Open tuning bench (locators)",false,1)] public static void OpenLocators(){Open(BenchMode.SyntheticLocators);}
        [MenuItem(Menu+"Open hydrated stock bench",false,2)] public static void OpenStock(){Open(BenchMode.InitIsolatedStockHosts);}
        static void Open(BenchMode mode){
            if(EditorApplication.isPlayingOrWillChangePlaymode){EditorUtility.DisplayDialog("Tissue bench","Stop Play Mode first. No scene was changed.","OK");return;}
            if(RackApi.HostType("Bootstrap")!=null&&!RackApi.HasNoBootstrap){EditorUtility.DisplayDialog("Use an isolated training editor","This repo starts the assessed-capable native scene after ANY scene load. Quit this Editor and restart it with -noBootstrap; then choose this menu again. Alternatively import into a blank Unity 6000.3 built-in 3D project for the locator bench.","OK");return;}
            if(mode==BenchMode.InitIsolatedStockHosts&&RackApi.HostType("Grasper")==null){EditorUtility.DisplayDialog("No stock host","This project has no SurgSim.Grasper. Use the locator menu, or open the repo project with -noBootstrap.","OK");return;}
            if(!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())return;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);var root=new GameObject(mode==BenchMode.SyntheticLocators?"Tissue bench — synthetic locators":"Tissue bench — verified loaded tools");
            root.transform.rotation=Quaternion.Euler(90,0,0);var bench=root.AddComponent<TissueBench>();bench.mode=mode;bench.initialFeel=Resources.Load<TissueFeel>("WilliamBalanced");
            var cam=new GameObject("Training inspection camera");cam.tag="MainCamera";cam.transform.SetParent(root.transform,false);cam.transform.localPosition=new Vector3(.005f,.008f,-.058f);cam.transform.localRotation=Quaternion.LookRotation(-cam.transform.localPosition,Vector3.up);var lens=cam.AddComponent<Camera>();lens.orthographic=true;lens.orthographicSize=.021f;lens.nearClipPlane=.0005f;lens.farClipPlane=1f;lens.clearFlags=CameraClearFlags.SolidColor;lens.backgroundColor=new Color(.055f,.075f,.10f);
            var light=new GameObject("Bench key light");light.transform.SetParent(root.transform,false);light.transform.localRotation=Quaternion.Euler(28,-22,0);var key=light.AddComponent<Light>();key.type=LightType.Directional;key.intensity=1.05f;
            RenderSettings.ambientMode=UnityEngine.Rendering.AmbientMode.Flat;RenderSettings.ambientLight=new Color(.56f,.58f,.61f);Selection.activeGameObject=root;Debug.Log("[TissueBench] Press Play, then focus Game. Unscored synthetic sheet; no scene was saved.");
        }
        [MenuItem(Menu+"Observe selected tool-only rack (Play)",false,21)] public static void ObserveRack(){
            if(!Application.isPlaying||Selection.transforms.Length!=3){Debug.LogWarning("In Play Mode, select exactly the three initialized host roots (grasper_L, grasper_R, scissors) in an isolated, task-free rack.");return;}
            string why;if(!RackApi.SafeRack(out why)){Debug.LogWarning(why);return;}
            var roots=new Transform[3];foreach(Transform t in Selection.transforms){int i=System.Array.IndexOf(RackApi.Names,t.name);if(i<0||roots[i]!=null){Debug.LogWarning("Select one of each exact host root.");return;}roots[i]=t;}
            if(Object.FindAnyObjectByType<TissueBench>()!=null){Debug.LogWarning("A tissue bench already exists.");return;}
            // Place sheet in the initial closed right grasper nose plane; no native object moves.
            var g=new GameObject("Explicit task-free rack observer");g.transform.rotation=roots[1].rotation*Quaternion.Euler(90,0,0);g.transform.position=roots[1].TransformPoint(new Vector3(0,0,-.0008f))-g.transform.right*.009f;
            var b=g.AddComponent<TissueBench>();b.mode=BenchMode.ObserveExplicitRack;b.leftHost=roots[0];b.rightHost=roots[1];b.scissorsHost=roots[2];Selection.activeGameObject=g;
        }
        [MenuItem(Menu+"Select live feel (Play)",false,30)] public static void SelectFeel(){var b=Object.FindAnyObjectByType<TissueBench>();if(b!=null&&b.LiveFeel!=null)Selection.activeObject=b.LiveFeel;}
    }
}
