using UnityEngine;
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
using System;
using System.Collections.Generic;
using System.Reflection;
#endif
namespace Nych.Tissue.Unity
{
    // Main uses the legacy input manager. Blank Unity 6 projects may be new-input-only;
    // optional desktop device reads avoid adding an Input System or XR dependency to this package.
    internal static class BenchInput
    {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
        static readonly Type keyboard=Type.GetType("UnityEngine.InputSystem.Keyboard, Unity.InputSystem"),mouse=Type.GetType("UnityEngine.InputSystem.Mouse, Unity.InputSystem");
        static readonly Dictionary<string,PropertyInfo> fields=new Dictionary<string,PropertyInfo>();
        static object Field(object o,string k){if(o==null)return null;var t=o.GetType();string key=t.FullName+"/"+k;PropertyInfo p;if(!fields.TryGetValue(key,out p))fields[key]=p=t.GetProperty(k);return p?.GetValue(o,null);}
        static object Current(Type t){return t?.GetProperty("current",BindingFlags.Static|BindingFlags.Public)?.GetValue(null,null);}
        static string Key(KeyCode k){switch(k){case KeyCode.Alpha1:return "digit1Key";case KeyCode.Alpha2:return "digit2Key";case KeyCode.Alpha3:return "digit3Key";case KeyCode.LeftArrow:return "leftArrowKey";case KeyCode.RightArrow:return "rightArrowKey";case KeyCode.UpArrow:return "upArrowKey";case KeyCode.DownArrow:return "downArrowKey";case KeyCode.LeftShift:return "leftShiftKey";case KeyCode.LeftBracket:return "leftBracketKey";case KeyCode.RightBracket:return "rightBracketKey";default:return k.ToString().ToLowerInvariant()+"Key";}}
        static bool Button(object c,bool down){return Field(c,down?"wasPressedThisFrame":"isPressed") is bool b&&b;}
        public static bool Down(KeyCode k){return Button(Field(Current(keyboard),Key(k)),true);}public static bool Held(KeyCode k){return Button(Field(Current(keyboard),Key(k)),false);}
        public static bool Mouse(int i,bool down){return Button(Field(Current(mouse),i==0?"leftButton":"rightButton"),down);}
        static Vector2 V2(string k){var c=Field(Current(mouse),k);var x=c?.GetType().GetMethod("ReadValue",Type.EmptyTypes)?.Invoke(c,null);return x is Vector2 v?v:Vector2.zero;}
        public static Vector3 Pointer {get{return V2("position");}}public static float Wheel {get{float v=V2("scroll").y;return v==0?0:Mathf.Sign(v);}}
#else
        public static bool Down(KeyCode k){return Input.GetKeyDown(k);}public static bool Held(KeyCode k){return Input.GetKey(k);}
        public static bool Mouse(int i,bool down){return down?Input.GetMouseButtonDown(i):Input.GetMouseButton(i);}public static Vector3 Pointer {get{return Input.mousePosition;}}public static float Wheel {get{return Input.mouseScrollDelta.y;}}
#endif
    }
}
