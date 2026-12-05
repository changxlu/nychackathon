using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SurgSim.EditorTools
{
    /// <summary>
    /// Demo launcher support (demo-shell-spec section 8, unity/tools/demo.sh): when the editor is started with
    /// "-autoPlay" (or "-demoAutoPlay") it opens Assets/Scenes/PegTransfer.unity and enters Play mode by itself,
    /// once per editor session (SessionState), so the domain reload on entering Play mode does not loop.
    /// Without the switch it does nothing. Skipped in batch mode (playtest.sh drives Play mode itself).
    /// </summary>
    [InitializeOnLoad]
    static class DemoAutoPlay
    {
        const string ScenePath = "Assets/Scenes/PegTransfer.unity";
        const string DoneKey = "SurgSim.DemoAutoPlay.done";
        static readonly string[] Switches = { "-autoPlay", "-demoAutoPlay" };

        static DemoAutoPlay()
        {
            if (Application.isBatchMode || !Requested() || SessionState.GetBool(DoneKey, false)) return;
            EditorApplication.delayCall += Go;
        }

        static bool Requested()
        {
            foreach (string a in Environment.GetCommandLineArgs())
                foreach (string s in Switches)
                    if (string.Equals(a, s, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static void Go()
        {
            if (SessionState.GetBool(DoneKey, false) || EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) { EditorApplication.delayCall += Go; return; }
            SessionState.SetBool(DoneKey, true);

            var active = EditorSceneManager.GetActiveScene();
            if (active.path != ScenePath)
            {
                if (active.isDirty)
                    Debug.LogWarning("[DemoAutoPlay] the open scene has unsaved changes; playing it instead of " + ScenePath + ".");
                else if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null)
                    Debug.LogWarning("[DemoAutoPlay] " + ScenePath + " not found; playing the open scene.");
                else
                    EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }
            Debug.Log("[DemoAutoPlay] entering Play mode (-autoPlay).");
            EditorApplication.isPlaying = true;
        }
    }
}
