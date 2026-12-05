# Unity and package API the scripts under Assets/Scripts call

Generated (by a script not committed here) from a compiled `Library/ScriptAssemblies/Assembly-CSharp.dll` (monodis member and type reference tables). This is the exact surface the stand-in in this folder has to provide. Member lines are `name :: IL signature`; `!!0` is a generic method parameter; `<type in X>` is a type from assembly X that monodis could not load.

Snapshot: B's main checkout build of 2026-12-04 23:29 (origin/main plus that checkout's uncommitted work).

## assembly UnityEngine.CoreModule
### UnityEngine.Application  (4 members)
- get_dataPath :: string()
- get_isFocused :: bool()
- get_persistentDataPath :: string()
- set_runInBackground :: void(bool)
### UnityEngine.Behaviour  (3 members)
- get_enabled :: instance bool()
- get_isActiveAndEnabled :: instance bool()
- set_enabled :: instance void(bool)
### UnityEngine.Bounds  (4 members)
- .ctor :: instance void(<type in UnityEngine.CoreModule>, <type in UnityEngine.CoreModule>)
- Encapsulate :: instance void(<type in UnityEngine.CoreModule>)
- get_center :: instance <type in UnityEngine.CoreModule>()
- get_extents :: instance <type in UnityEngine.CoreModule>()
### UnityEngine.Camera  (10 members)
- WorldToScreenPoint :: instance <type in UnityEngine.CoreModule>(<type in UnityEngine.CoreModule>)
- get_allCameras :: <type in UnityEngine.CoreModule>()
- get_allCamerasCount :: int32()
- get_fieldOfView :: instance float32()
- get_main :: <type in UnityEngine.CoreModule>()
- set_backgroundColor :: instance void(<type in UnityEngine.CoreModule>)
- set_clearFlags :: instance void(<type in UnityEngine.CoreModule>)
- set_farClipPlane :: instance void(float32)
- set_fieldOfView :: instance void(float32)
- set_nearClipPlane :: instance void(float32)
### UnityEngine.Color  (13 members)
- .ctor :: instance void(float32, float32, float32)
- .ctor :: instance void(float32, float32, float32, float32)
- Lerp :: <type in UnityEngine.CoreModule>(<type in UnityEngine.CoreModule>, <type in UnityEngine.CoreModule>, float32)
- a :: float32
- b :: float32
- g :: float32
- get_clear :: <type in UnityEngine.CoreModule>()
- get_gray :: <type in UnityEngine.CoreModule>()
- get_red :: <type in UnityEngine.CoreModule>()
- get_white :: <type in UnityEngine.CoreModule>()
- get_yellow :: <type in UnityEngine.CoreModule>()
- op_Multiply :: <type in UnityEngine.CoreModule>(<type in UnityEngine.CoreModule>, float32)
- r :: float32
### UnityEngine.Component  (5 members)
- GetComponent :: instance !!0()
- GetComponentInParent :: instance !!0()
- GetComponentsInChildren :: instance !!0[](bool)
- get_gameObject :: instance <type in UnityEngine.CoreModule>()
- get_transform :: instance <type in UnityEngine.CoreModule>()
### UnityEngine.Debug  (4 members)
- Log :: void(object)
- LogError :: void(object)
- LogException :: void(class [mscorlib]System.Exception)
- LogWarning :: void(object)
### UnityEngine.DefaultExecutionOrder  (1 members)
- .ctor :: instance void(int32)
### UnityEngine.Events.UnityAction  (1 members)
- .ctor :: instance void(object, native int)
### UnityEngine.Events.UnityEvent  (1 members)
- AddListener :: instance void(<type in UnityEngine.CoreModule>)
### UnityEngine.GameObject  (14 members)
- .ctor :: instance void(string)
- .ctor :: instance void(string, class [mscorlib]System.Type[])
- AddComponent :: instance !!0()
- CreatePrimitive :: <type in UnityEngine.CoreModule>(<type in UnityEngine.CoreModule>)
- Find :: <type in UnityEngine.CoreModule>(string)
- GetComponent :: instance !!0()
- GetComponentsInChildren :: instance !!0[](bool)
- SetActive :: instance void(bool)
- get_activeInHierarchy :: instance bool()
- get_activeSelf :: instance bool()
- get_layer :: instance int32()
- get_transform :: instance <type in UnityEngine.CoreModule>()
- set_layer :: instance void(int32)
- set_tag :: instance void(string)
### UnityEngine.Graphics  (1 members)
- DrawMesh :: void(<type in UnityEngine.CoreModule>, <type in UnityEngine.CoreModule>, <type in UnityEngine.CoreModule>, int32, <type in UnityEngine.CoreModule>, int32)
### UnityEngine.Light  (4 members)
- get_type :: instance <type in UnityEngine.CoreModule>()
- set_intensity :: instance void(float32)
- set_shadows :: instance void(<type in UnityEngine.CoreModule>)
- set_type :: instance void(<type in UnityEngine.CoreModule>)
### UnityEngine.Material  (9 members)
- .ctor :: instance void(<type in UnityEngine.CoreModule>)
- .ctor :: instance void(<type in UnityEngine.CoreModule>)
- GetColor :: instance <type in UnityEngine.CoreModule>(int32)
- HasProperty :: instance bool(int32)
- HasProperty :: instance bool(string)
- SetColor :: instance void(int32, <type in UnityEngine.CoreModule>)
- SetFloat :: instance void(int32, float32)
- SetFloat :: instance void(string, float32)
- set_color :: instance void(<type in UnityEngine.CoreModule>)
### UnityEngine.MaterialPropertyBlock  (4 members)
- .ctor :: instance void()
- GetColor :: instance <type in UnityEngine.CoreModule>(int32)
- SetColor :: instance void(int32, <type in UnityEngine.CoreModule>)
- get_isEmpty :: instance bool()
### UnityEngine.Mathf  (13 members)
- Abs :: float32(float32)
- Atan2 :: float32(float32, float32)
- Clamp :: float32(float32, float32, float32)
- Clamp01 :: float32(float32)
- Lerp :: float32(float32, float32, float32)
- Max :: float32(float32, float32)
- Max :: int32(int32, int32)
- Min :: float32(float32, float32)
- Min :: int32(int32, int32)
- MoveTowards :: float32(float32, float32, float32)
- PingPong :: float32(float32, float32)
- Sin :: float32(float32)
- Sqrt :: float32(float32)
### UnityEngine.Mesh  (2 members)
- GetIndexCount :: instance unsigned int32(int32)
- get_subMeshCount :: instance int32()
### UnityEngine.MeshFilter  (1 members)
- get_sharedMesh :: instance <type in UnityEngine.CoreModule>()
### UnityEngine.MonoBehaviour  (1 members)
- .ctor :: instance void()
### UnityEngine.Object  (7 members)
- Destroy :: void(<type in UnityEngine.CoreModule>)
- FindAnyObjectByType :: !!0()
- FindObjectsByType :: !!0[](<type in UnityEngine.CoreModule>, <type in UnityEngine.CoreModule>)
- FindObjectsByType :: !!0[](<type in UnityEngine.CoreModule>)
- op_Equality :: bool(<type in UnityEngine.CoreModule>, <type in UnityEngine.CoreModule>)
- op_Inequality :: bool(<type in UnityEngine.CoreModule>, <type in UnityEngine.CoreModule>)
- set_name :: instance void(string)
### UnityEngine.Quaternion  (10 members)
- .ctor :: instance void(float32, float32, float32, float32)
- Euler :: <type in UnityEngine.CoreModule>(float32, float32, float32)
- LookRotation :: <type in UnityEngine.CoreModule>(<type in UnityEngine.CoreModule>, <type in UnityEngine.CoreModule>)
- Slerp :: <type in UnityEngine.CoreModule>(<type in UnityEngine.CoreModule>, <type in UnityEngine.CoreModule>, float32)
- get_identity :: <type in UnityEngine.CoreModule>()
- op_Multiply :: <type in UnityEngine.CoreModule>(<type in UnityEngine.CoreModule>, <type in UnityEngine.CoreModule>)
- w :: float32
- x :: float32
- y :: float32
- z :: float32
### UnityEngine.Rect  (15 members)
- .ctor :: instance void(float32, float32, float32, float32)
- MinMaxRect :: <type in UnityEngine.CoreModule>(float32, float32, float32, float32)
- Overlaps :: instance bool(<type in UnityEngine.CoreModule>)
- get_center :: instance <type in UnityEngine.CoreModule>()
- get_height :: instance float32()
- get_size :: instance <type in UnityEngine.CoreModule>()
- get_width :: instance float32()
- get_x :: instance float32()
- get_xMax :: instance float32()
- get_xMin :: instance float32()
- get_y :: instance float32()
- get_yMax :: instance float32()
- get_yMin :: instance float32()
- set_x :: instance void(float32)
- set_y :: instance void(float32)
### UnityEngine.RectOffset  (1 members)
- .ctor :: instance void(int32, int32, int32, int32)
### UnityEngine.RectTransform  (9 members)
- get_anchoredPosition :: instance <type in UnityEngine.CoreModule>()
- get_rect :: instance <type in UnityEngine.CoreModule>()
- set_anchorMax :: instance void(<type in UnityEngine.CoreModule>)
- set_anchorMin :: instance void(<type in UnityEngine.CoreModule>)
- set_anchoredPosition :: instance void(<type in UnityEngine.CoreModule>)
- set_offsetMax :: instance void(<type in UnityEngine.CoreModule>)
- set_offsetMin :: instance void(<type in UnityEngine.CoreModule>)
- set_pivot :: instance void(<type in UnityEngine.CoreModule>)
- set_sizeDelta :: instance void(<type in UnityEngine.CoreModule>)
### UnityEngine.RenderSettings  (2 members)
- set_ambientLight :: void(<type in UnityEngine.CoreModule>)
- set_ambientMode :: void(<type in UnityEngine.CoreModule>)
### UnityEngine.Renderer  (9 members)
- GetPropertyBlock :: instance void(<type in UnityEngine.CoreModule>)
- GetPropertyBlock :: instance void(<type in UnityEngine.CoreModule>, int32)
- SetPropertyBlock :: instance void(<type in UnityEngine.CoreModule>, int32)
- get_bounds :: instance <type in UnityEngine.CoreModule>()
- get_enabled :: instance bool()
- get_material :: instance <type in UnityEngine.CoreModule>()
- get_sharedMaterial :: instance <type in UnityEngine.CoreModule>()
- get_sharedMaterials :: instance <type in UnityEngine.CoreModule>()
- set_sharedMaterials :: instance void(<type in UnityEngine.CoreModule>)
### UnityEngine.Resources  (2 members)
- GetBuiltinResource :: !!0(string)
- Load :: !!0(string)
### UnityEngine.RuntimeInitializeOnLoadMethodAttribute  (1 members)
- .ctor :: instance void(<type in UnityEngine.CoreModule>)
### UnityEngine.Screen  (2 members)
- get_height :: int32()
- get_width :: int32()
### UnityEngine.Shader  (3 members)
- Find :: <type in UnityEngine.CoreModule>(string)
- PropertyToID :: int32(string)
- get_isSupported :: instance bool()
### UnityEngine.Texture2D  (1 members)
- get_whiteTexture :: <type in UnityEngine.CoreModule>()
### UnityEngine.Time  (7 members)
- get_deltaTime :: float32()
- get_timeScale :: float32()
- get_unscaledDeltaTime :: float32()
- get_unscaledTime :: float32()
- get_unscaledTimeAsDouble :: float64()
- set_fixedDeltaTime :: void(float32)
- set_timeScale :: void(float32)
### UnityEngine.TooltipAttribute  (1 members)
- .ctor :: instance void(string)
### UnityEngine.Transform  (13 members)
- LookAt :: instance void(<type in UnityEngine.CoreModule>)
- SetAsFirstSibling :: instance void()
- SetParent :: instance void(<type in UnityEngine.CoreModule>, bool)
- SetPositionAndRotation :: instance void(<type in UnityEngine.CoreModule>, <type in UnityEngine.CoreModule>)
- TransformPoint :: instance <type in UnityEngine.CoreModule>(<type in UnityEngine.CoreModule>)
- get_localToWorldMatrix :: instance <type in UnityEngine.CoreModule>()
- get_position :: instance <type in UnityEngine.CoreModule>()
- get_rotation :: instance <type in UnityEngine.CoreModule>()
- set_localPosition :: instance void(<type in UnityEngine.CoreModule>)
- set_localRotation :: instance void(<type in UnityEngine.CoreModule>)
- set_localScale :: instance void(<type in UnityEngine.CoreModule>)
- set_position :: instance void(<type in UnityEngine.CoreModule>)
- set_rotation :: instance void(<type in UnityEngine.CoreModule>)
### UnityEngine.Vector2  (10 members)
- .ctor :: instance void(float32, float32)
- get_magnitude :: instance float32()
- get_one :: <type in UnityEngine.CoreModule>()
- get_zero :: <type in UnityEngine.CoreModule>()
- op_Addition :: <type in UnityEngine.CoreModule>(<type in UnityEngine.CoreModule>, <type in UnityEngine.CoreModule>)
- op_Division :: <type in UnityEngine.CoreModule>(<type in UnityEngine.CoreModule>, float32)
- op_Multiply :: <type in UnityEngine.CoreModule>(<type in UnityEngine.CoreModule>, float32)
- op_Subtraction :: <type in UnityEngine.CoreModule>(<type in UnityEngine.CoreModule>, <type in UnityEngine.CoreModule>)
- x :: float32
- y :: float32
### UnityEngine.Vector3  (16 members)
- .ctor :: instance void(float32, float32, float32)
- LerpUnclamped :: <type in UnityEngine.CoreModule>(<type in UnityEngine.CoreModule>, <type in UnityEngine.CoreModule>, float32)
- get_magnitude :: instance float32()
- get_normalized :: instance <type in UnityEngine.CoreModule>()
- get_one :: <type in UnityEngine.CoreModule>()
- get_sqrMagnitude :: instance float32()
- get_up :: <type in UnityEngine.CoreModule>()
- get_zero :: <type in UnityEngine.CoreModule>()
- op_Addition :: <type in UnityEngine.CoreModule>(<type in UnityEngine.CoreModule>, <type in UnityEngine.CoreModule>)
- op_Equality :: bool(<type in UnityEngine.CoreModule>, <type in UnityEngine.CoreModule>)
- op_Inequality :: bool(<type in UnityEngine.CoreModule>, <type in UnityEngine.CoreModule>)
- op_Multiply :: <type in UnityEngine.CoreModule>(<type in UnityEngine.CoreModule>, float32)
- op_Subtraction :: <type in UnityEngine.CoreModule>(<type in UnityEngine.CoreModule>, <type in UnityEngine.CoreModule>)
- x :: float32
- y :: float32
- z :: float32
## assembly UnityEngine.IMGUIModule
### UnityEngine.GUI  (5 members)
- DrawTexture :: void(<type in UnityEngine.CoreModule>, <type in UnityEngine.CoreModule>)
- Label :: void(<type in UnityEngine.CoreModule>, string, <type in UnityEngine.IMGUIModule>)
- get_color :: <type in UnityEngine.CoreModule>()
- get_skin :: <type in UnityEngine.IMGUIModule>()
- set_color :: void(<type in UnityEngine.CoreModule>)
### UnityEngine.GUILayout  (6 members)
- BeginArea :: void(<type in UnityEngine.CoreModule>)
- EndArea :: void()
- HorizontalSlider :: float32(float32, float32, float32, <type in UnityEngine.IMGUIModule>)
- Label :: void(string, <type in UnityEngine.IMGUIModule>, <type in UnityEngine.IMGUIModule>)
- Space :: void(float32)
- Width :: <type in UnityEngine.IMGUIModule>(float32)
### UnityEngine.GUISkin  (1 members)
- get_label :: instance <type in UnityEngine.IMGUIModule>()
### UnityEngine.GUIStyle  (5 members)
- .ctor :: instance void(<type in UnityEngine.IMGUIModule>)
- get_normal :: instance <type in UnityEngine.IMGUIModule>()
- set_fontSize :: instance void(int32)
- set_fontStyle :: instance void(<type in UnityEngine.TextRenderingModule>)
- set_wordWrap :: instance void(bool)
### UnityEngine.GUIStyleState  (1 members)
- set_textColor :: instance void(<type in UnityEngine.CoreModule>)
## assembly UnityEngine.InputLegacyModule
### UnityEngine.Input  (6 members)
- GetKey :: bool(<type in UnityEngine.CoreModule>)
- GetKeyDown :: bool(<type in UnityEngine.CoreModule>)
- GetMouseButton :: bool(int32)
- GetMouseButtonDown :: bool(int32)
- get_mousePosition :: <type in UnityEngine.CoreModule>()
- get_mouseScrollDelta :: <type in UnityEngine.CoreModule>()
## assembly UnityEngine.JSONSerializeModule
### UnityEngine.JsonUtility  (1 members)
- FromJson :: !!0(string)
## assembly UnityEngine.PhysicsModule
### UnityEngine.BoxCollider  (1 members)
- set_size :: instance void(<type in UnityEngine.CoreModule>)
### UnityEngine.Collider  (2 members)
- set_enabled :: instance void(bool)
- set_isTrigger :: instance void(bool)
### UnityEngine.MeshCollider  (1 members)
- set_sharedMesh :: instance void(<type in UnityEngine.CoreModule>)
### UnityEngine.Physics  (7 members)
- OverlapSphere :: <type in UnityEngine.PhysicsModule>(<type in UnityEngine.PhysicsModule>, <type in UnityEngine.CoreModule>, float32, int32)
- OverlapSphereNonAlloc :: int32(<type in UnityEngine.CoreModule>, float32, <type in UnityEngine.PhysicsModule>, <type in UnityEngine.PhysicsModule>, int32)
- SyncTransforms :: void()
- set_defaultContactOffset :: void(float32)
- set_defaultSolverIterations :: void(int32)
- set_defaultSolverVelocityIterations :: void(int32)
- set_sleepThreshold :: void(float32)
### UnityEngine.Rigidbody  (14 members)
- IsSleeping :: instance bool()
- WakeUp :: instance void()
- get_angularVelocity :: instance <type in UnityEngine.CoreModule>()
- get_isKinematic :: instance bool()
- get_linearVelocity :: instance <type in UnityEngine.CoreModule>()
- set_angularDamping :: instance void(float32)
- set_angularVelocity :: instance void(<type in UnityEngine.CoreModule>)
- set_collisionDetectionMode :: instance void(<type in UnityEngine.PhysicsModule>)
- set_isKinematic :: instance void(bool)
- set_linearDamping :: instance void(float32)
- set_linearVelocity :: instance void(<type in UnityEngine.CoreModule>)
- set_mass :: instance void(float32)
- set_maxDepenetrationVelocity :: instance void(float32)
- set_useGravity :: instance void(bool)
### UnityEngine.SphereCollider  (1 members)
- set_radius :: instance void(float32)
## assembly UnityEngine.TextRenderingModule
### UnityEngine.Font  (1 members)
- CreateDynamicFontFromOSFont :: <type in UnityEngine.TextRenderingModule>(string, int32)
## assembly UnityEngine.UI
### UnityEngine.EventSystems.EventSystem  (2 members)
- IsPointerOverGameObject :: instance bool()
- get_current :: <type in UnityEngine.CoreModule>()
### UnityEngine.EventSystems.EventTrigger  (1 members)
- get_triggers :: instance class [mscorlib]System.Collections.Generic.List`1<class [UnityEngine.UI]UnityEngine.EventSystems.EventTrigger/Entry>()
### UnityEngine.EventSystems.EventTrigger/Entry  (3 members)
- .ctor :: instance void()
- callback :: <type in UnityEngine.CoreModule>
- eventID :: valuetype [UnityEngine.UI]UnityEngine.EventSystems.EventTriggerType
### UnityEngine.UI.Button  (1 members)
- get_onClick :: instance <type in UnityEngine.CoreModule>()
### UnityEngine.UI.CanvasScaler  (5 members)
- set_dynamicPixelsPerUnit :: instance void(float32)
- set_matchWidthOrHeight :: instance void(float32)
- set_referenceResolution :: instance void(<type in UnityEngine.CoreModule>)
- set_screenMatchMode :: instance void(valuetype [UnityEngine.UI]UnityEngine.UI.CanvasScaler/ScreenMatchMode)
- set_uiScaleMode :: instance void(valuetype [UnityEngine.UI]UnityEngine.UI.CanvasScaler/ScaleMode)
### UnityEngine.UI.ColorBlock  (7 members)
- set_colorMultiplier :: instance void(float32)
- set_disabledColor :: instance void(<type in UnityEngine.CoreModule>)
- set_fadeDuration :: instance void(float32)
- set_highlightedColor :: instance void(<type in UnityEngine.CoreModule>)
- set_normalColor :: instance void(<type in UnityEngine.CoreModule>)
- set_pressedColor :: instance void(<type in UnityEngine.CoreModule>)
- set_selectedColor :: instance void(<type in UnityEngine.CoreModule>)
### UnityEngine.UI.ContentSizeFitter  (2 members)
- set_horizontalFit :: instance void(valuetype [UnityEngine.UI]UnityEngine.UI.ContentSizeFitter/FitMode)
- set_verticalFit :: instance void(valuetype [UnityEngine.UI]UnityEngine.UI.ContentSizeFitter/FitMode)
### UnityEngine.UI.Graphic  (3 members)
- get_rectTransform :: instance <type in UnityEngine.CoreModule>()
- set_color :: instance void(<type in UnityEngine.CoreModule>)
- set_raycastTarget :: instance void(bool)
### UnityEngine.UI.HorizontalOrVerticalLayoutGroup  (5 members)
- set_childControlHeight :: instance void(bool)
- set_childControlWidth :: instance void(bool)
- set_childForceExpandHeight :: instance void(bool)
- set_childForceExpandWidth :: instance void(bool)
- set_spacing :: instance void(float32)
### UnityEngine.UI.LayoutElement  (3 members)
- set_ignoreLayout :: instance void(bool)
- set_minHeight :: instance void(float32)
- set_preferredHeight :: instance void(float32)
### UnityEngine.UI.LayoutGroup  (2 members)
- set_childAlignment :: instance void(<type in UnityEngine.TextRenderingModule>)
- set_padding :: instance void(<type in UnityEngine.CoreModule>)
### UnityEngine.UI.LayoutRebuilder  (1 members)
- ForceRebuildLayoutImmediate :: void(<type in UnityEngine.CoreModule>)
### UnityEngine.UI.Navigation  (1 members)
- set_mode :: instance void(valuetype [UnityEngine.UI]UnityEngine.UI.Navigation/Mode)
### UnityEngine.UI.Selectable  (6 members)
- get_colors :: instance valuetype [UnityEngine.UI]UnityEngine.UI.ColorBlock()
- get_navigation :: instance valuetype [UnityEngine.UI]UnityEngine.UI.Navigation()
- set_colors :: instance void(valuetype [UnityEngine.UI]UnityEngine.UI.ColorBlock)
- set_interactable :: instance void(bool)
- set_navigation :: instance void(valuetype [UnityEngine.UI]UnityEngine.UI.Navigation)
- set_targetGraphic :: instance void(class [UnityEngine.UI]UnityEngine.UI.Graphic)
### UnityEngine.UI.Shadow  (2 members)
- set_effectColor :: instance void(<type in UnityEngine.CoreModule>)
- set_effectDistance :: instance void(<type in UnityEngine.CoreModule>)
### UnityEngine.UI.Text  (11 members)
- set_alignment :: instance void(<type in UnityEngine.TextRenderingModule>)
- set_font :: instance void(<type in UnityEngine.TextRenderingModule>)
- set_fontSize :: instance void(int32)
- set_fontStyle :: instance void(<type in UnityEngine.TextRenderingModule>)
- set_horizontalOverflow :: instance void(<type in UnityEngine.TextRenderingModule>)
- set_resizeTextForBestFit :: instance void(bool)
- set_resizeTextMaxSize :: instance void(int32)
- set_resizeTextMinSize :: instance void(int32)
- set_supportRichText :: instance void(bool)
- set_text :: instance void(string)
- set_verticalOverflow :: instance void(<type in UnityEngine.TextRenderingModule>)
## assembly UnityEngine.UIModule
### UnityEngine.Canvas  (5 members)
- get_renderMode :: instance <type in UnityEngine.UIModule>()
- get_scaleFactor :: instance float32()
- set_renderMode :: instance void(<type in UnityEngine.UIModule>)
- set_sortingOrder :: instance void(int32)
- set_worldCamera :: instance void(<type in UnityEngine.CoreModule>)
### UnityEngine.CanvasGroup  (4 members)
- get_alpha :: instance float32()
- set_alpha :: instance void(float32)
- set_blocksRaycasts :: instance void(bool)
- set_interactable :: instance void(bool)
### UnityEngine.RectTransformUtility  (1 members)
- ScreenPointToLocalPointInRectangle :: bool(<type in UnityEngine.CoreModule>, <type in UnityEngine.CoreModule>, <type in UnityEngine.CoreModule>, [out] <type in UnityEngine.CoreModule>&)
## assembly glTFast
### GLTFast.GltfImport  (1 members)
- .ctor :: instance void(class [glTFast]GLTFast.Loading.IDownloadProvider, class [glTFast]GLTFast.IDeferAgent, class [glTFast]GLTFast.Materials.IMaterialGenerator, class [glTFast]GLTFast.Logging.ICodeLogger)
### GLTFast.GltfImportBase  (3 members)
- Dispose :: instance void()
- InstantiateMainSceneAsync :: instance class [mscorlib]System.Threading.Tasks.Task`1<bool>(<type in UnityEngine.CoreModule>, valuetype [mscorlib]System.Threading.CancellationToken)
- LoadFile :: instance class [mscorlib]System.Threading.Tasks.Task`1<bool>(string, class [System]System.Uri, class [glTFast]GLTFast.ImportSettings, valuetype [mscorlib]System.Threading.CancellationToken)

## All non-BCL type references (includes types used only as field/param types)
- [UnityEngine.AudioModule]UnityEngine.AudioListener
- [UnityEngine.CoreModule]UnityEngine.Application
- [UnityEngine.CoreModule]UnityEngine.Behaviour
- [UnityEngine.CoreModule]UnityEngine.Bounds
- [UnityEngine.CoreModule]UnityEngine.Camera
- [UnityEngine.CoreModule]UnityEngine.CameraClearFlags
- [UnityEngine.CoreModule]UnityEngine.Color
- [UnityEngine.CoreModule]UnityEngine.Component
- [UnityEngine.CoreModule]UnityEngine.Debug
- [UnityEngine.CoreModule]UnityEngine.DefaultExecutionOrder
- [UnityEngine.CoreModule]UnityEngine.Events.UnityAction
- [UnityEngine.CoreModule]UnityEngine.Events.UnityAction`1
- [UnityEngine.CoreModule]UnityEngine.Events.UnityEvent
- [UnityEngine.CoreModule]UnityEngine.Events.UnityEvent`1
- [UnityEngine.CoreModule]UnityEngine.FindObjectsInactive
- [UnityEngine.CoreModule]UnityEngine.FindObjectsSortMode
- [UnityEngine.CoreModule]UnityEngine.GameObject
- [UnityEngine.CoreModule]UnityEngine.Graphics
- [UnityEngine.CoreModule]UnityEngine.KeyCode
- [UnityEngine.CoreModule]UnityEngine.Light
- [UnityEngine.CoreModule]UnityEngine.LightShadows
- [UnityEngine.CoreModule]UnityEngine.LightType
- [UnityEngine.CoreModule]UnityEngine.Material
- [UnityEngine.CoreModule]UnityEngine.MaterialPropertyBlock
- [UnityEngine.CoreModule]UnityEngine.Mathf
- [UnityEngine.CoreModule]UnityEngine.Matrix4x4
- [UnityEngine.CoreModule]UnityEngine.Mesh
- [UnityEngine.CoreModule]UnityEngine.MeshFilter
- [UnityEngine.CoreModule]UnityEngine.MeshRenderer
- [UnityEngine.CoreModule]UnityEngine.MonoBehaviour
- [UnityEngine.CoreModule]UnityEngine.Object
- [UnityEngine.CoreModule]UnityEngine.PrimitiveType
- [UnityEngine.CoreModule]UnityEngine.Quaternion
- [UnityEngine.CoreModule]UnityEngine.Rect
- [UnityEngine.CoreModule]UnityEngine.RectOffset
- [UnityEngine.CoreModule]UnityEngine.RectTransform
- [UnityEngine.CoreModule]UnityEngine.RenderSettings
- [UnityEngine.CoreModule]UnityEngine.Renderer
- [UnityEngine.CoreModule]UnityEngine.Rendering.AmbientMode
- [UnityEngine.CoreModule]UnityEngine.Resources
- [UnityEngine.CoreModule]UnityEngine.RuntimeInitializeLoadType
- [UnityEngine.CoreModule]UnityEngine.RuntimeInitializeOnLoadMethodAttribute
- [UnityEngine.CoreModule]UnityEngine.Screen
- [UnityEngine.CoreModule]UnityEngine.Shader
- [UnityEngine.CoreModule]UnityEngine.SkinnedMeshRenderer
- [UnityEngine.CoreModule]UnityEngine.Texture
- [UnityEngine.CoreModule]UnityEngine.Texture2D
- [UnityEngine.CoreModule]UnityEngine.Time
- [UnityEngine.CoreModule]UnityEngine.TooltipAttribute
- [UnityEngine.CoreModule]UnityEngine.Transform
- [UnityEngine.CoreModule]UnityEngine.Vector2
- [UnityEngine.CoreModule]UnityEngine.Vector3
- [UnityEngine.IMGUIModule]UnityEngine.GUI
- [UnityEngine.IMGUIModule]UnityEngine.GUILayout
- [UnityEngine.IMGUIModule]UnityEngine.GUILayoutOption
- [UnityEngine.IMGUIModule]UnityEngine.GUISkin
- [UnityEngine.IMGUIModule]UnityEngine.GUIStyle
- [UnityEngine.IMGUIModule]UnityEngine.GUIStyleState
- [UnityEngine.InputLegacyModule]UnityEngine.Input
- [UnityEngine.JSONSerializeModule]UnityEngine.JsonUtility
- [UnityEngine.PhysicsModule]UnityEngine.BoxCollider
- [UnityEngine.PhysicsModule]UnityEngine.Collider
- [UnityEngine.PhysicsModule]UnityEngine.Collision
- [UnityEngine.PhysicsModule]UnityEngine.CollisionDetectionMode
- [UnityEngine.PhysicsModule]UnityEngine.MeshCollider
- [UnityEngine.PhysicsModule]UnityEngine.Physics
- [UnityEngine.PhysicsModule]UnityEngine.QueryTriggerInteraction
- [UnityEngine.PhysicsModule]UnityEngine.Rigidbody
- [UnityEngine.PhysicsModule]UnityEngine.SphereCollider
- [UnityEngine.TextRenderingModule]UnityEngine.Font
- [UnityEngine.TextRenderingModule]UnityEngine.FontStyle
- [UnityEngine.TextRenderingModule]UnityEngine.HorizontalWrapMode
- [UnityEngine.TextRenderingModule]UnityEngine.TextAnchor
- [UnityEngine.TextRenderingModule]UnityEngine.VerticalWrapMode
- [UnityEngine.UI]UnityEngine.EventSystems.BaseEventData
- [UnityEngine.UI]UnityEngine.EventSystems.EventSystem
- [UnityEngine.UI]UnityEngine.EventSystems.EventTrigger
- [UnityEngine.UI]UnityEngine.EventSystems.EventTrigger/Entry
- [UnityEngine.UI]UnityEngine.EventSystems.EventTrigger/TriggerEvent
- [UnityEngine.UI]UnityEngine.EventSystems.EventTriggerType
- [UnityEngine.UI]UnityEngine.EventSystems.StandaloneInputModule
- [UnityEngine.UI]UnityEngine.UI.Button
- [UnityEngine.UI]UnityEngine.UI.Button/ButtonClickedEvent
- [UnityEngine.UI]UnityEngine.UI.CanvasScaler
- [UnityEngine.UI]UnityEngine.UI.CanvasScaler/ScaleMode
- [UnityEngine.UI]UnityEngine.UI.CanvasScaler/ScreenMatchMode
- [UnityEngine.UI]UnityEngine.UI.ColorBlock
- [UnityEngine.UI]UnityEngine.UI.ContentSizeFitter
- [UnityEngine.UI]UnityEngine.UI.ContentSizeFitter/FitMode
- [UnityEngine.UI]UnityEngine.UI.Graphic
- [UnityEngine.UI]UnityEngine.UI.GraphicRaycaster
- [UnityEngine.UI]UnityEngine.UI.HorizontalOrVerticalLayoutGroup
- [UnityEngine.UI]UnityEngine.UI.Image
- [UnityEngine.UI]UnityEngine.UI.LayoutElement
- [UnityEngine.UI]UnityEngine.UI.LayoutGroup
- [UnityEngine.UI]UnityEngine.UI.LayoutRebuilder
- [UnityEngine.UI]UnityEngine.UI.Navigation
- [UnityEngine.UI]UnityEngine.UI.Navigation/Mode
- [UnityEngine.UI]UnityEngine.UI.Outline
- [UnityEngine.UI]UnityEngine.UI.Selectable
- [UnityEngine.UI]UnityEngine.UI.Shadow
- [UnityEngine.UI]UnityEngine.UI.Text
- [UnityEngine.UI]UnityEngine.UI.VerticalLayoutGroup
- [UnityEngine.UIModule]UnityEngine.Canvas
- [UnityEngine.UIModule]UnityEngine.CanvasGroup
- [UnityEngine.UIModule]UnityEngine.RectTransformUtility
- [UnityEngine.UIModule]UnityEngine.RenderMode
- [glTFast]GLTFast.GltfImport
- [glTFast]GLTFast.GltfImportBase
- [glTFast]GLTFast.IDeferAgent
- [glTFast]GLTFast.ImportSettings
- [glTFast]GLTFast.Loading.IDownloadProvider
- [glTFast]GLTFast.Logging.ICodeLogger
- [glTFast]GLTFast.Materials.IMaterialGenerator
