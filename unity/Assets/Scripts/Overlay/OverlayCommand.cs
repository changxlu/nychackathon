using System;

namespace SurgSim.Overlay
{
    /// <summary>
    /// Contract 4, C to B. Parsed with JsonUtility, so field names match the JSON keys exactly.
    /// Missing keys keep their defaults (null / 0 / false).
    /// </summary>
    [Serializable]
    public class OverlayCommand
    {
        public string cmd;
        public string id;
        public string kind;
        public string text;
        public string[] options;
        public string anchor;
        public string[] highlight;
        public float ttl_s;
        public bool pause;
    }
}
