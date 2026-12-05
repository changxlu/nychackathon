using UnityEditor;
using UnityEditor.SceneManagement;
namespace Nych.Tissue.Editor
{
    public static class PracticeMenu
    {
        [MenuItem("Tools/Dextra/Open synthetic practice")]
        public static void Open(){if(EditorApplication.isPlayingOrWillChangePlaymode)return;if(!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())return;EditorSceneManager.OpenScene("Assets/Dextra/Scenes/Practice.unity");}
    }
}
