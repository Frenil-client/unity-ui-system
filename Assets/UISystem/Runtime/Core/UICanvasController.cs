using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace UISystem
{
    /// <summary>
    /// 모든 루트 Canvas 가 따르는 공통 렌더 설정. 1차는 ScreenSpaceOverlay 만 지원한다.
    /// CanvasScaler 는 프리팹에 미리 붙여 두는 것이 계약이고, 여기서는 설정값만 맞춘다.
    /// </summary>
    internal readonly struct UIRenderProfile
    {
        private static readonly HashSet<string> WarnedMissing = new();

        public readonly Vector2 ReferenceResolution;
        public readonly float MatchWidthOrHeight;

        public UIRenderProfile(Vector2 referenceResolution, float matchWidthOrHeight)
        {
            ReferenceResolution = referenceResolution;
            MatchWidthOrHeight = matchWidthOrHeight;
        }

        public static UIRenderProfile From(UILayerSettings settings)
            => new(settings.ReferenceResolution, settings.MatchWidthOrHeight);

        /// <summary>
        /// 시스템이 소유한 루트 Canvas 에 적용한다. 다른 값만 쓴다. CanvasScaler 가 없으면 붙이고 알린다.
        /// </summary>
        /// <returns>무엇이든 바꿨으면 true.</returns>
        public bool Apply(Canvas canvas, bool warnIfAdded = true)
        {
            var changed = false;

            if (canvas.renderMode != RenderMode.ScreenSpaceOverlay)
            {
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                changed = true;
            }

            if (canvas.sortingLayerID != 0)
            {
                canvas.sortingLayerID = 0;
                changed = true;
            }

            changed |= EnsureComponent<CanvasScaler>(canvas.gameObject, warnIfAdded, out var scaler);
            changed |= ApplyScaler(scaler);
            return changed;
        }

        /// <summary>
        /// 씬이 저작한 Canvas 에 적용한다. 씬에서 본 모습이 실행 결과와 같아야 하므로 있는 설정은 덮어쓰지 않는다.
        /// Scaler 가 없을 때만 붙여 공통 값을 넣고, 공통 설정과 다르면 알린다.
        /// </summary>
        public bool ApplyMissing(Canvas canvas, bool warnIfAdded = true)
        {
            if (!canvas.TryGetComponent<CanvasScaler>(out var scaler))
                return Apply(canvas, warnIfAdded);

            if (canvas.renderMode != RenderMode.ScreenSpaceOverlay || !Matches(scaler))
            {
                Debug.LogWarning(
                    $"[UISystem] 씬의 '{canvas.name}' Canvas 설정이 공통 렌더 설정(ScreenSpaceOverlay, " +
                    $"{ReferenceResolution.x}x{ReferenceResolution.y}, match {MatchWidthOrHeight})과 다르다. 다른 UI 와 배율이 어긋날 수 있다.",
                    canvas);
            }

            return false;
        }

        /// <summary>없으면 붙인다. 실행 중에 붙였다면 프리팹에 저장하도록 한 번만 알린다.</summary>
        /// <returns>붙였으면 true.</returns>
        public static bool EnsureComponent<T>(GameObject go, bool warnIfAdded, out T component) where T : Component
        {
            if (go.TryGetComponent(out component))
                return false;

            component = go.AddComponent<T>();

            if (warnIfAdded && WarnedMissing.Add($"{go.name}:{typeof(T).Name}"))
            {
                Debug.LogWarning(
                    $"[UISystem] '{go.name}' 에 {typeof(T).Name} 가 없어 실행 중에 붙였다. " +
                    "메뉴 'UI System/Canvas 설정 동기화' 로 프리팹에 저장해 두면 편집 화면과 실행 결과가 같아진다.",
                    go);
            }

            return true;
        }

        private bool ApplyScaler(CanvasScaler scaler)
        {
            if (Matches(scaler))
                return false;

            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.referenceResolution = ReferenceResolution;
            scaler.matchWidthOrHeight = MatchWidthOrHeight;
            return true;
        }

        private bool Matches(CanvasScaler scaler)
            => scaler.uiScaleMode == CanvasScaler.ScaleMode.ScaleWithScreenSize
               && scaler.screenMatchMode == CanvasScaler.ScreenMatchMode.MatchWidthOrHeight
               && scaler.referenceResolution == ReferenceResolution
               && Mathf.Approximately(scaler.matchWidthOrHeight, MatchWidthOrHeight);

#if UNITY_EDITOR
        /// <summary>
        /// 에디터에서 공통 설정의 원본을 찾는다. 실행과 같은 Resources/UIBootstrap 을 먼저 보고,
        /// 없으면 프로젝트에 UILayerSettings 가 하나뿐일 때만 그것을 쓴다.
        /// </summary>
        public static bool TryFindEditorSource(out UILayerSettings settings)
        {
            var bootstrap = Resources.Load<UIBootstrapSettings>(UIBootstrap.SettingsResourcePath);
            settings = bootstrap != null ? bootstrap.Layers : null;
            if (settings != null)
                return true;

            var guids = UnityEditor.AssetDatabase.FindAssets("t:" + nameof(UILayerSettings));
            if (guids.Length != 1)
                return false;

            settings = UnityEditor.AssetDatabase.LoadAssetAtPath<UILayerSettings>(UnityEditor.AssetDatabase.GUIDToAssetPath(guids[0]));
            return settings != null;
        }
#endif
    }

    /// <summary>
    /// 뷰 루트 Canvas 하나를 시스템이 다루는 창구. 정렬 번호, 표시, 입력만 바꾸고 하위 Canvas 는 건드리지 않는다.
    /// 루트 Canvas 를 끄면 그 아래 중첩 Canvas 도 그려지지 않고 레이캐스트에서도 빠진다.
    /// </summary>
    internal sealed class UICanvasController
    {
        private readonly UIBase _view;
        private readonly Canvas _canvas;
        private readonly CanvasGroup _inputGroup;
        private bool? _visible;
        private bool? _inputAllowed;

        public UICanvasController(UIBase view, in UIRenderProfile profile)
        {
            _view = view;
            _canvas = view.GetComponent<Canvas>();
            ApplyProfile(profile);

            if (view.AcceptsPointerInput)
                UIRenderProfile.EnsureComponent<GraphicRaycaster>(view.gameObject, true, out _);

            // 시스템은 이 그룹의 blocksRaycasts 만 쓴다. alpha 와 interactable 은 소비자의 연출 몫으로 남긴다.
            UIRenderProfile.EnsureComponent(view.gameObject, true, out _inputGroup);

            WarnOverrideChildren();
        }

        public Canvas Canvas => _canvas;
        public int Order { get; private set; } = int.MinValue;

        /// <summary>열 때와 공통 설정이 바뀌었을 때 부른다. 같은 값이면 아무것도 쓰지 않는다.</summary>
        public void ApplyProfile(in UIRenderProfile profile)
        {
            if (_view is UIScreen)
                profile.ApplyMissing(_canvas);
            else
                profile.Apply(_canvas);
        }

        public void SetOrder(int order)
        {
            if (order == Order)
                return;

            Order = order;
            _canvas.sortingOrder = order;
        }

        public void SetVisible(bool visible)
        {
            if (_visible == visible)
                return;

            _visible = visible;
            _canvas.enabled = visible;
        }

        public void SetInputAllowed(bool allowed)
        {
            if (_inputAllowed == allowed)
                return;

            _inputAllowed = allowed;
            _inputGroup.blocksRaycasts = allowed;
        }

        private void WarnOverrideChildren()
        {
            foreach (var canvas in _view.GetComponentsInChildren<Canvas>(true))
            {
                if (canvas == _canvas || !canvas.overrideSorting)
                    continue;

                Debug.LogWarning(
                    $"[UISystem] '{_view.GetType().Name}' 의 하위 Canvas '{canvas.name}' 가 overrideSorting 을 쓴다. " +
                    "UI 사이 정렬과 상위 입력 차단 밖에 놓이므로 끄는 것을 권한다.",
                    canvas);
                return;
            }
        }
    }
}
