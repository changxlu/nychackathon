using System.Threading.Tasks;
using SurgSim;
using SurgSim.Overlay;
using UnityEngine;

public static class States
{
    static T Find<T>() where T : Object { return Object.FindFirstObjectByType<T>(); }

    public static string Resize(int w, int h)
    {
        var asm = typeof(UnityEditor.EditorWindow).Assembly;
        var gvType = asm.GetType("UnityEditor.GameView");
        var gv = UnityEditor.EditorWindow.GetWindow(gvType, false, "Game", false);
        gv.position = new Rect(0, 0, w, h + 21);
        gv.Repaint();
        return Screen.width + "x" + Screen.height;
    }

    public static string MidTask()
    {
        var task = Find<PegTransferTask>();
        var ov = Find<OverlayRenderer>();
        if (task.Current == PegTransferTask.Phase.Idle) task.StartTask();
        ov.HandleCommand("{\"cmd\":\"overlay_show\",\"id\":\"q_001\",\"kind\":\"quiz\",\"text\":\"Which hand should receive the object for the transfer?\",\"options\":[\"Non-dominant hand\",\"Dominant hand\",\"Either hand\"],\"anchor\":null,\"highlight\":[],\"ttl_s\":60}");
        ov.HandleCommand("{\"cmd\":\"overlay_show\",\"id\":\"c_002\",\"kind\":\"caption\",\"text\":\"Lift the object straight up the peg before transferring.\",\"ttl_s\":60}");
        ov.HandleCommand("{\"cmd\":\"overlay_show\",\"id\":\"h_003\",\"kind\":\"hint\",\"text\":\"Keep both tips in view.\",\"anchor\":null,\"ttl_s\":60}");
        return "phase=" + task.Current;
    }

    public static async Task<string> Anatomy(string caseId)
    {
        var task = Find<PegTransferTask>();
        if (task.Current != PegTransferTask.Phase.Idle) task.Restart();
        Find<OverlayRenderer>().ClearAll();
        var view = Find<CaseView>();
        bool ok = await view.Show(caseId);
        return "shown=" + ok + " current=" + (view.Current != null);
    }

    public static string AnatomyCards()
    {
        var ov = Find<OverlayRenderer>();
        ov.HandleCommand("{\"cmd\":\"overlay_show\",\"id\":\"q_010\",\"kind\":\"quiz\",\"text\":\"Which structure is this?\",\"options\":[\"cystic duct\",\"common bile duct\",\"cystic artery\"],\"anchor\":\"cystic_duct\",\"highlight\":[\"cystic_duct\"],\"ttl_s\":60}");
        ov.HandleCommand("{\"cmd\":\"overlay_show\",\"id\":\"l_011\",\"kind\":\"label\",\"text\":\"Gallbladder\",\"anchor\":\"gallbladder\",\"ttl_s\":60}");
        return "ok";
    }

    public static string Playback(string path)
    {
        var view = Find<CaseView>();
        var pb = Find<SessionPlayback>();
        if (pb == null) return "no playback";
        bool ok = pb.Play(path);
        if (ok) pb.Seek(20.0);
        return "play=" + ok;
    }

    public static string StopPlayback()
    {
        var pb = Find<SessionPlayback>();
        if (pb != null && pb.IsReplaying) pb.Stop();
        return "ok";
    }
}
