using UnityEngine;

namespace SurgSim.Overlay
{
    /// <summary>
    /// Hand-test harness: F1-F4 inject sample Contract 4 commands. The strings here are test
    /// fixtures only; real content comes from C over the WebSocket. Remove or disable for the demo.
    /// F1 anchored quiz with highlight, F2 caption, F3 hint + anchored label, F4 clear all
    /// (Shift+F4 sends bad input to check it is ignored).
    /// </summary>
    public class OverlayDebugKeys : MonoBehaviour
    {
        public OverlayRenderer overlay;

        void Start()
        {
            if (overlay == null) overlay = GetComponent<OverlayRenderer>();
            if (overlay == null)
            {
                Debug.LogWarning("[OverlayDebugKeys] No OverlayRenderer assigned.");
                enabled = false;
                return;
            }
            overlay.Answered += (id, choice) => Debug.Log("[OverlayDebugKeys] Answered " + id + " choice " + choice);
            overlay.TalkChanged += on => Debug.Log("[OverlayDebugKeys] Talk " + (on ? "start" : "end"));
            if (overlay.ResolveStructure == null)
            {
                // Fallback for an unwired scene: look the structure up by GameObject name.
                overlay.ResolveStructure = id =>
                {
                    var go = GameObject.Find(id);
                    return go != null ? go.transform : null;
                };
            }
        }

#if ENABLE_LEGACY_INPUT_MANAGER
        void Update()
        {
            if (Input.GetKeyDown(KeyCode.F1))
                Send("{'cmd':'overlay_show','id':'q_014','kind':'quiz','text':'Which structure is this?'," +
                     "'options':['cystic duct','common bile duct','cystic artery']," +
                     "'anchor':'cystic_duct','highlight':['cystic_duct'],'ttl_s':20}");
            if (Input.GetKeyDown(KeyCode.F2))
                Send("{'cmd':'overlay_show','id':'c_015','kind':'caption','text':'Retract the fundus up and to the right.','ttl_s':6}");
            if (Input.GetKeyDown(KeyCode.F3))
            {
                Send("{'cmd':'overlay_show','id':'h_001','kind':'hint','text':'Sample hint card in the corner.','anchor':null,'ttl_s':10}");
                Send("{'cmd':'overlay_show','id':'l_001','kind':'label','text':'gallbladder','anchor':'gallbladder','ttl_s':10}");
            }
            if (Input.GetKeyDown(KeyCode.F4))
            {
                if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift))
                {
                    Send("{'cmd':'overlay_dance','id':'x'}");
                    Send("{'cmd':'overlay_show','id':'x','kind':'banner','text':'x'}");
                    overlay.HandleCommand("{not json");
                }
                else
                {
                    Send("{'cmd':'overlay_clear','id':'q_014'}");
                    Send("{'cmd':'overlay_clear','id':'c_015'}");
                    Send("{'cmd':'overlay_clear','id':'h_001'}");
                    Send("{'cmd':'overlay_clear','id':'l_001'}");
                }
            }
        }
#endif

        void Send(string singleQuotedJson)
        {
            overlay.HandleCommand(singleQuotedJson.Replace('\'', '"'));
        }
    }
}
