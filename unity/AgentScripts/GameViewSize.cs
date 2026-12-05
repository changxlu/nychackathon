using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

var asm = typeof(EditorWindow).Assembly;
var gvType = asm.GetType("UnityEditor.GameView");
var gv = EditorWindow.GetWindow(gvType, false, "Game", false);
var sizesType = asm.GetType("UnityEditor.GameViewSizes");
var single = typeof(ScriptableSingleton<>).MakeGenericType(sizesType);
var inst = single.GetProperty("instance").GetValue(null);
var group = sizesType.GetMethod("GetGroup").Invoke(inst, new object[] { (int)sizesType.GetProperty("currentGroupType").GetValue(inst) });
var sizeType = asm.GetType("UnityEditor.GameViewSize");
var sizeTypeEnum = asm.GetType("UnityEditor.GameViewSizeType");
int count = (int)group.GetType().GetMethod("GetTotalCount").Invoke(group, null);
int idx = -1;
for (int i = 0; i < count; i++) {
  var s = group.GetType().GetMethod("GetGameViewSize").Invoke(group, new object[] { i });
  if ((int)sizeType.GetProperty("width").GetValue(s) == 1600 && (int)sizeType.GetProperty("height").GetValue(s) == 900) idx = i;
}
if (idx < 0) {
  var ctor = sizeType.GetConstructor(new[] { sizeTypeEnum, typeof(int), typeof(int), typeof(string) });
  var ns = ctor.Invoke(new object[] { Enum.Parse(sizeTypeEnum, "FixedResolution"), 1600, 900, "agent1600" });
  group.GetType().GetMethod("AddCustomSize").Invoke(group, new object[] { ns });
  idx = count;
}
var prop = gvType.GetProperty("selectedSizeIndex", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
prop.SetValue(gv, idx);
gv.position = new Rect(0, 0, 1700, 1000);
gv.Repaint();
return "idx=" + idx + " screen=" + Screen.width + "x" + Screen.height;
