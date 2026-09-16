using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace UISystem.Editor
{
    [CustomEditor(typeof(RecyclableScrollView))]
    [CanEditMultipleObjects]
    public sealed class RecyclableScrollViewEditor : UIElementEditor
    {
        public override void OnInspectorGUI()
        {
            EditorGUILayout.HelpBox(
                "영역을 RectTransform으로 지정한 뒤 기본 설정을 적용하세요. Viewport·Content와 입력·Canvas 구성을 만들고 기존 연결은 재사용합니다. 셀 프리팹은 직접 지정하세요.",
                MessageType.Info);

            if (serializedObject.FindProperty("_loop").boolValue)
                DrawLoopHints();

            base.OnInspectorGUI();
        }

        /// <summary>순환에서 쓰이지 않거나 맞지 않는 설정을 인스펙터에서 바로 알린다.</summary>
        private void DrawLoopHints()
        {
            EditorGUILayout.HelpBox(
                "순환: 목록을 끝없이 반복합니다. 이동 제한과 위치 스크롤바는 실행 중에만 해제되고 저장된 값은 그대로입니다. 보이는 구간은 VisibleRange 대신 VisibleDisplayRange로 읽습니다.",
                MessageType.Info);

            if (serializedObject.FindProperty("_fixedCount").intValue != 1)
                EditorGUILayout.HelpBox("순환은 한 줄 리스트만 지원합니다. Fixed Count를 1로 두세요.", MessageType.Error);

            var vertical = (RectTransform.Axis)serializedObject.FindProperty("_axis").intValue == RectTransform.Axis.Vertical;
            var padding = serializedObject.FindProperty("_padding");
            var start = padding.FindPropertyRelative(vertical ? "m_Top" : "m_Left").intValue;
            var end = padding.FindPropertyRelative(vertical ? "m_Bottom" : "m_Right").intValue;
            if (start != 0 || end != 0)
                EditorGUILayout.HelpBox("순환에서는 스크롤 방향 패딩을 쓰지 않습니다. 반복 경계에는 셀 간격이 들어갑니다.", MessageType.Warning);
        }
    }

    /// <summary>기존 루트 영역과 콘텐츠를 보존하는 명시적 편집 도구. 런타임에는 계층을 생성하지 않는다.</summary>
    public static class RecyclableScrollViewSetup
    {
        public static void Apply(RecyclableScrollView view)
        {
            if (view == null || EditorApplication.isPlayingOrWillChangePlaymode)
                return;

            var root = (RectTransform)view.transform;
            var scroll = Ensure<ScrollRect>(root.gameObject);
            // 외부에 연결된 계층을 임의로 고치거나 재부모화하지 않는다.
            if ((scroll.viewport != null && (scroll.viewport == root || !scroll.viewport.IsChildOf(root)))
                || (scroll.content != null && (scroll.content == root
                    || scroll.content == scroll.viewport
                    || !scroll.content.IsChildOf(scroll.viewport != null ? scroll.viewport : root))))
            {
                Debug.LogError("[UISystem] Viewport와 Content는 이 스크롤의 자식이어야 한다. 연결을 확인한 뒤 기본 설정을 적용한다.", view);
                return;
            }

            var viewport = scroll.viewport;
            if (viewport == null && scroll.content != null)
                viewport = scroll.content.parent as RectTransform;
            if (viewport == null || viewport == root)
                viewport = FindOrCreate(root, "Viewport", true);
            var content = scroll.content != null ? scroll.content : FindOrCreate(viewport, "Content", false);
            if (!content.IsChildOf(viewport))
                Undo.SetTransformParent(content, viewport, "스크롤 Content 연결");

            var canvas = Ensure<Canvas>(root.gameObject);
            Undo.RecordObject(canvas, "스크롤 Canvas 설정");
            canvas.overrideSorting = false;
            Record(canvas);
            var raycaster = Ensure<GraphicRaycaster>(root.gameObject);

            // 기존 배경은 유지한다. 없을 때만 투명 Graphic을 만들어 빈 영역에서도 드래그를 받는다.
            var graphic = root.GetComponent<Graphic>();
            if (graphic == null)
            {
                var image = Undo.AddComponent<Image>(root.gameObject);
                Undo.RecordObject(image, "스크롤 입력 영역 설정");
                image.color = Color.clear;
                graphic = image;
            }
            Undo.RecordObject(graphic, "스크롤 입력 설정");
            graphic.raycastTarget = true;
            Record(graphic);

            if (viewport.GetComponent<Mask>() == null && viewport.GetComponent<RectMask2D>() == null)
                Undo.AddComponent<RectMask2D>(viewport.gameObject);

            var settings = new SerializedObject(view);
            var axis = (RectTransform.Axis)settings.FindProperty("_axis").intValue;
            Undo.RecordObject(scroll, "스크롤 연결 설정");
            scroll.viewport = viewport;
            scroll.content = content;
            scroll.horizontal = axis == RectTransform.Axis.Horizontal;
            scroll.vertical = axis == RectTransform.Axis.Vertical;
            Record(scroll);

            // 컴포넌트를 숨기지 않고 접어 둔다. 세부 입력·관성 설정은 필요할 때 펼쳐 편집한다.
            UnityEditorInternal.InternalEditorUtility.SetIsInspectorExpanded(scroll, false);
            UnityEditorInternal.InternalEditorUtility.SetIsInspectorExpanded(canvas, false);
            UnityEditorInternal.InternalEditorUtility.SetIsInspectorExpanded(raycaster, false);
            UnityEditorInternal.InternalEditorUtility.SetIsInspectorExpanded(graphic, false);

            if (content.GetComponent<LayoutGroup>() != null || content.GetComponent<ContentSizeFitter>() != null)
                Debug.LogWarning("[UISystem] Content의 LayoutGroup·ContentSizeFitter는 재사용 스크롤과 함께 쓸 수 없다. 기존 컴포넌트를 확인해 제거한다.", content);
        }

        private static T Ensure<T>(GameObject go) where T : Component
            => go.TryGetComponent<T>(out var component) ? component : Undo.AddComponent<T>(go);

        private static RectTransform FindOrCreate(RectTransform parent, string name, bool stretch)
        {
            var existing = parent.Find(name) as RectTransform;
            if (existing != null)
                return existing;

            var go = new GameObject(name, typeof(RectTransform));
            Undo.RegisterCreatedObjectUndo(go, "스크롤 계층 생성");
            Undo.SetTransformParent(go.transform, parent, "스크롤 계층 연결");
            var rect = (RectTransform)go.transform;
            Undo.RecordObject(rect, "스크롤 영역 설정");
            rect.localScale = Vector3.one;
            rect.localRotation = Quaternion.identity;
            rect.pivot = new Vector2(0f, 1f);
            rect.anchorMin = stretch ? Vector2.zero : rect.pivot;
            rect.anchorMax = stretch ? Vector2.one : rect.pivot;
            rect.sizeDelta = Vector2.zero;
            rect.anchoredPosition3D = Vector3.zero;
            return rect;
        }

        private static void Record(Object target)
        {
            EditorUtility.SetDirty(target);
            PrefabUtility.RecordPrefabInstancePropertyModifications(target);
        }
    }
}
