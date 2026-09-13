using System.Threading;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace UISystem
{
    /// <summary>
    /// 스택에 참여하는 모든 UI의 베이스. 자기 콘텐츠와 닫기 결과만 안다.
    /// 뷰마다 자기 루트 Canvas 를 갖고, CanvasScaler 와 시스템 입력용 CanvasGroup 을 프리팹에 함께 둔다.
    /// 스크립트를 붙이면 둘이 따라 붙고 공통 설정(UILayerSettings)의 배율이 들어가므로, 편집 화면이 실행 결과와 같다.
    /// UIManager 는 열 때 설정값만 맞추고 정렬 번호를 준다. 하위 Canvas 는 시스템이 건드리지 않는다.
    /// 스택 관리, 프리팹 로딩, 입력 라우팅은 UIManager 가 담당한다.
    /// </summary>
    // 레이어 그룹에는 Canvas 가 없으므로 이 Canvas 가 루트다. GraphicRaycaster 는 입력을 받는 역할 클래스가 요구한다.
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup))]
    public abstract class UIBase : MonoBehaviour
    {
        [SerializeField] private UIViewOptions _options;

        private AwaitableCompletionSource<UIResult> _closeSource;
        private UIManager _service;
        private bool _closed;
        private UIResult _result;

        public UIViewOptions Options => _options;
        public bool IsOpen { get; private set; }
        public bool IsCovered { get; private set; }

        public abstract UILayerId Layer { get; }
        /// <summary>뒤에 공유 Dim 을 깐다. 어두워지는 동시에 입력도 막히고, 눌러서 닫는 통로가 된다.</summary>
        public abstract bool UseDim { get; }
        public abstract bool HideBelow { get; }

        /// <summary>루트 Canvas 의 정렬 번호·표시·입력을 다루는 창구. 처음 열 때 만들고 풀링된 뒤에도 유지한다.</summary>
        internal UICanvasController Controller { get; set; }

        /// <summary>스택에 들어간 순서. 같은 레이어 안의 위아래를 정한다.</summary>
        internal long OpenSequence { get; set; }

        /// <summary>포인터 입력을 받는지. 입력을 통과시키는 Toast 는 false 다.</summary>
        internal virtual bool AcceptsPointerInput => true;

        /// <summary>씬에 배치되어 입양된 인스턴스. 닫아도 파괴하거나 풀에 넣지 않는다.</summary>
        internal bool IsSceneOwned { get; private set; }

        /// <summary>
        /// 이 UI 를 소유한 씬. 입양된 것은 자기가 놓여 있던 씬, 프리팹에서 태어난 것은 연 시점의 활성 씬이다.
        /// 그 씬이 언로드되면 UIManager 가 스택에서 정리한다.
        /// </summary>
        internal Scene OwnerScene { get; set; }

        internal void MarkSceneOwned() => IsSceneOwned = true;

        protected virtual UIViewOptions DefaultOptions => default;

        public Awaitable<UIResult> WaitForCloseAsync()
        {
            // 이미 닫힌 뒤에 기다리면 영원히 대기하게 되므로 완료된 것을 돌려준다.
            if (_closed)
            {
                var completed = new AwaitableCompletionSource<UIResult>();
                completed.SetResult(_result);
                return completed.Awaitable;
            }

            _closeSource ??= new AwaitableCompletionSource<UIResult>();
            return _closeSource.Awaitable;
        }

        public void Close(UICloseReason reason)
        {
            if (!IsOpen)
                return;

            _ = _service?.CloseAsync(this, reason);
        }

        // 아래 셋은 인스펙터의 UnityEvent 에 그대로 물리기 위한 것이다.
        // UnityEvent 는 선택 인자가 있는 메서드도, 열거형을 받는 메서드도 목록에 올리지 않는다.
        // 그래서 Close 에 기본값을 두는 대신 인자 없는 진입점을 이름으로 나눠 둔다.

        /// <summary>흘려 닫기. 닫기 버튼과 뒤로가기가 쓰는 기본 경로다.</summary>
        public void Close() => Close(UICloseReason.Dismissed);

        public void CloseConfirmed() => Close(UICloseReason.Confirmed);

        public void CloseCancelled() => Close(UICloseReason.Cancelled);

        protected virtual void OnOpened() { }

        protected virtual void OnClosing(UIResult result) { }

        /// <summary>위에 다른 UI가 덮이거나 걷혔을 때. 가려진 동안 갱신을 멈추는 용도.</summary>
        protected virtual void OnCoveredChanged(bool covered) { }

        /// <summary>열기 연출. null 을 반환하면 연출 없이 즉시 진행한다.</summary>
        protected internal virtual Awaitable PlayOpenAsync(CancellationToken cancellationToken) => null;

        protected internal virtual Awaitable PlayCloseAsync(CancellationToken cancellationToken) => null;

        /// <summary>파생 클래스에서 재정의하면 base.Reset() 을 호출해야 공통 배율이 들어간다.</summary>
        protected virtual void Reset()
        {
            _options = DefaultOptions;

#if UNITY_EDITOR
            // 새로 붙인 UI 가 편집 화면에서도 실행과 같은 배율로 보이게 공통 설정을 바로 넣는다.
            if (UIRenderProfile.TryFindEditorSource(out var settings))
                UIRenderProfile.From(settings).Apply(GetComponent<Canvas>(), warnIfAdded: false);
#endif
        }

        internal void NotifyOpened(UIManager service)
        {
            _service = service;
            _closed = false;
            _closeSource = null;
            IsOpen = true;
            OnOpened();
        }

        internal void NotifyClosing(UIResult result)
        {
            IsOpen = false;
            _closed = true;
            _result = result;

            OnClosing(result);

            _closeSource?.SetResult(result);
            _closeSource = null;
            _service = null;
        }

        internal void NotifyCovered(bool covered)
        {
            if (IsCovered == covered)
                return;

            IsCovered = covered;
            OnCoveredChanged(covered);
        }
    }
}
