using UnityEditor;
using UnityEngine;

namespace UISystem.Editor
{
    /// <summary>Element 공통 인스펙터. 타입별 에디터는 ApplyDefaults 만 확장한다.</summary>
    [CustomEditor(typeof(UIElement), true)]
    [CanEditMultipleObjects]
    public class UIElementEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            EditorGUILayout.Space();
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
            {
                if (GUILayout.Button("기본 설정 적용"))
                {
                    serializedObject.ApplyModifiedProperties();
                    Undo.IncrementCurrentGroup();
                    var group = Undo.GetCurrentGroup();
                    Undo.SetCurrentGroupName("UI Element 기본 설정");
                    try
                    {
                        foreach (var selected in targets)
                            ApplyDefaults((UIElement)selected);
                    }
                    finally
                    {
                        Undo.CollapseUndoOperations(group);
                        serializedObject.Update();
                    }
                }
            }
        }

        protected virtual void ApplyDefaults(UIElement element)
        {
            if (!element.TryGetComponent<RectTransform>(out _))
                Undo.AddComponent<RectTransform>(element.gameObject);
        }
    }
}
