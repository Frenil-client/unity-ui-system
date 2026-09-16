using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace UISystem
{
    /// <summary>
    /// 고정 크기 셀을 재사용하는 스크롤 뷰. 입력·드래그·관성·스크롤바는 같은 오브젝트의 ScrollRect 가 맡고,
    /// 이 컴포넌트는 Content 크기와 셀 배치, 보이는 범위의 셀만 만들어 돌려 쓰는 일을 맡는다.
    /// Loop 를 켜면 같은 셀·데이터 소스로 목록을 양방향으로 끝없이 반복한다.
    /// </summary>
    /// <remarks>
    /// 구성은 ScrollRect &gt; Viewport &gt; Content 이며, Content 의 크기와 셀 위치는 이 컴포넌트만 만진다.
    /// 셀 루트의 앵커·크기도 이 컴포넌트가 정하므로 다른 레이아웃 컴포넌트로 제어하지 않는다.
    /// 셀 프리팹에는 Canvas 를 두지 않는다. 셀마다 배칭 경계가 생긴다. 갱신이 잦은 영역을 떼어 내야 하면
    /// 스크롤 영역 단위로 overrideSorting 없는 Canvas 를 둔다.
    /// 소스 교체·Reload·Clear 는 이전 바인딩을 즉시 해제하고, 셀 배치와 바인딩은 LateUpdate 에서 한 번에 한다.
    /// 그래서 같은 프레임에 여러 번 불러도 마지막 상태로 한 번만 바인딩된다.
    /// 위치를 옮기는 요청은 드래그 중이면 손을 뗀 뒤에 적용한다. ScrollRect 가 드래그 시작 좌표로 덮어쓰기 때문이다.
    /// 셀 바인딩·해제 훅 안에서 이 뷰를 조작하면 InvalidOperationException 이 난다.
    /// 순환 모드에서는 셀을 원점 기준 상대 위치에 놓고, Content 좌표가 원점에서 멀어지면 셀 간격 단위로 원점을 옮겨
    /// 좌표를 작게 유지한다. 이 보정은 드래그 중이 아닐 때만 하며 화면 위치와 바인딩을 바꾸지 않는다.
    /// </remarks>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(ScrollRect))]
    [DefaultExecutionOrder(ExecutionOrder)]
    public sealed class RecyclableScrollView : UIElement, IBeginDragHandler, IEndDragHandler, IScrollCellBinder
    {
        // ScrollRect(기본 순서 0) 의 LateUpdate 가 관성 이동을 마친 뒤에 좌표를 읽는다.
        private const int ExecutionOrder = 100;

        // 순환 모드에서 Content 좌표가 원점에서 이만큼 멀어지면 원점을 옮긴다. float 좌표 오차가 드러나지 않는 거리다.
        private const double MinRecenterDistance = 4096;

        // 한 번에 만드는 셀 수 상한. 셀이 지나치게 작거나 여유 줄이 커서 인덱스가 int 를 넘는 설정을 막는다.
        internal const int MaxRealizedCells = 10_000;

        private const string PrefabMissing = "셀 프리팹이 연결되지 않았다.";
        private const string PrefabHasCanvas = "셀 프리팹에 Canvas 가 있다. 셀마다 배칭 경계가 생기므로 두지 않는다. 떼어 낼 필요가 있으면 스크롤 영역 단위로 둔다.";
        private const string ContentMissing = "ScrollRect 에 Content 가 연결되지 않았다.";
        private const string ContentHasLayout = "Content 에 LayoutGroup 이나 ContentSizeFitter 를 함께 쓸 수 없다. 셀 배치는 RecyclableScrollView 가 맡는다.";
        private const string InvalidCellSize = "셀 크기는 양수여야 한다.";
        private const string InvalidSpacing = "간격과 패딩은 음수일 수 없다.";
        private const string InvalidFixedCount = "한 줄의 셀 수는 1 이상이어야 한다.";
        private const string InvalidExtraLines = "여유 줄 수는 음수일 수 없다.";
        private const string LoopNeedsList = "순환은 한 줄 리스트만 지원한다. 한 줄의 셀 수를 1 로 두거나 Loop 를 끈다.";
        private const string TooManyCells = "뷰포트에 비해 셀이 너무 작거나 여유 줄 수가 너무 커서 한 번에 만들 셀이 상한을 넘는다.";

        private static readonly Vector2 TopLeft = new(0f, 1f);

        private enum MoveKind
        {
            None,
            ToStart,
            KeepInRange,
            ToIndex,
            ToAnchor,
        }

        [Tooltip("셀로 복제할 프리팹. ScrollItem<T> 를 상속한 구체 컴포넌트가 루트에 있어야 한다. 플레이 중 교체는 지원하지 않는다.")]
        [SerializeField] private ScrollItem _itemPrefab;

        [Tooltip("스크롤 방향. 한 축으로만 움직인다.")]
        [SerializeField] private RectTransform.Axis _axis = RectTransform.Axis.Vertical;

        [Tooltip("목록을 양방향으로 끝없이 반복한다. 한 줄 리스트만 지원하고 주축 패딩은 쓰지 않는다. " +
                 "켜 두는 동안 ScrollRect 의 이동 방식은 Unrestricted 로, 위치 스크롤바는 해제된 상태로 동작한다.")]
        [SerializeField] private bool _loop;

        [Tooltip("셀 하나의 크기. 셀 루트의 sizeDelta 를 이 값으로 덮어쓴다.")]
        [SerializeField] private Vector2 _cellSize = new(100f, 100f);

        [Tooltip("셀 사이 간격. x 는 가로, y 는 세로. 순환에서는 반복 경계에도 같은 간격이 들어간다.")]
        [SerializeField] private Vector2 _spacing;

        [Tooltip("Content 가장자리 여백. 순환에서는 교차축 여백만 쓴다.")]
        [SerializeField] private RectOffset _padding = new();

        [Tooltip("한 줄에 놓이는 셀 수. 수직 스크롤이면 열 수, 수평이면 행 수다. 1 이면 리스트.")]
        [Min(1)]
        [SerializeField] private int _fixedCount = 1;

        [Tooltip("뷰포트 앞뒤로 미리 만들어 둘 줄 수.")]
        [Min(0)]
        [SerializeField] private int _extraLines = 1;

        private readonly FixedScrollLayout _fixedLayout = new();
        private readonly LoopScrollLayout _loopLayout = new();

        private ScrollRect _scrollRect;
        private RectTransform _content;
        private RectTransform _viewport;
        private RectTransform _staging;
        private ScrollItemPool _pool;
        private ScrollVirtualizer _virtualizer;
        private bool _setUp;

        private IScrollDataSource _source;
        private int _itemCount;
        // 소스를 바꾸거나 비울 때마다 오른다. 그 전에 걸린 이동 요청을 가려낸다. 셀의 바인딩 세대와는 별개다.
        private int _sourceVersion;
        private bool _countMismatchReported;

        // 실제로 적용된 모드. 드래그 중 토글은 손을 뗀 뒤에 반영되므로 _loop 와 잠시 다를 수 있다.
        private bool _appliedLoop;
        // 상대 인덱스 0 의 표시 인덱스. 유한 모드에서는 항상 0 이다.
        private long _origin;

        // 순환이 실행 중에만 바꾸는 ScrollRect 설정. 끄면 되돌린다. 직렬화 값은 건드리지 않는다.
        private ScrollRect.MovementType _savedMovement;
        private Scrollbar _savedHorizontalScrollbar;
        private Scrollbar _savedVerticalScrollbar;
        private bool _scrollRectOverridden;

        private bool _layoutDirty = true;
        private bool _relayout;
        private bool _rebindAll = true;
        private bool _busy;
        private bool _dragging;

        // 대기 중인 위치 요청. 마지막 한 건만 남는다.
        private MoveKind _moveKind;
        private int _moveIndex;
        private ScrollAlignment _moveAlignment;
        private int _moveSourceVersion;
        private int _anchorIndex;
        private double _anchorPixel;

        private string _reportedError;
        private ScrollDisplayRange _visibleRange;
        private double _recenterDistance;

        public IScrollDataSource DataSource => _source;

        /// <summary>마지막 SetDataSource/Reload 시점의 항목 수. 목록 구조를 바꿨다면 Reload 로 갱신한다.</summary>
        public int ItemCount => _itemCount;

        /// <summary>
        /// 목록을 양방향으로 끝없이 반복할지. 한 줄 리스트만 지원한다.
        /// 바꾸면 뷰포트 시작에 걸린 항목을 유지한 채 다음 LateUpdate 에서 전환하고, 드래그 중이면 손을 뗀 뒤에 적용한다.
        /// </summary>
        public bool Loop
        {
            get => _loop;
            set
            {
                ThrowIfBusy();
                _loop = value;
            }
        }

        /// <summary>
        /// 뷰포트와 실제로 겹치는 항목 구간. end 는 포함하지 않고, 여유 줄로 미리 만든 셀은 넣지 않는다.
        /// 보이는 항목이 없으면 length 가 0 이다. LateUpdate 에서 셀 배치를 마친 뒤 갱신된다.
        /// 순환 모드에서는 반복 경계에서 항목 구간이 끊겨 표현할 수 없으므로 <see cref="VisibleDisplayRange"/> 를 쓴다.
        /// </summary>
        public RangeInt VisibleRange
        {
            get
            {
                if (_appliedLoop)
                {
                    throw new InvalidOperationException(
                        "[UISystem] 순환 모드에서는 VisibleRange 를 쓸 수 없다. 반복 경계에서 항목 구간이 끊기므로 VisibleDisplayRange 를 쓴다.");
                }

                return new RangeInt((int)_visibleRange.Start, _visibleRange.Count);
            }
        }

        /// <summary>
        /// 보이는 표시 구간. 유한 모드에서는 Start 가 항목 인덱스와 같고, 순환 모드에서는 반복을 이어 세는 표시 인덱스다.
        /// 표시 인덱스의 항목 인덱스는 <see cref="ToDataIndex"/> 로 구한다.
        /// </summary>
        public ScrollDisplayRange VisibleDisplayRange => _visibleRange;

        /// <summary>
        /// 보이는 구간이 바뀌었을 때. 그 범위의 셀 바인딩을 마친 뒤 LateUpdate 에서 부르므로 여기서 이 뷰를 조작해도 된다.
        /// 범위는 같고 데이터만 바뀐 경우와, 순환 모드에서 원점만 옮긴 경우에는 부르지 않는다.
        /// </summary>
        public event Action VisibleRangeChanged;

        /// <summary>이 뷰가 만든 셀 오브젝트 수. 풀에서 쉬는 셀을 포함하며 항목 수가 아니라 뷰포트 크기에 비례한다.</summary>
        public int CreatedCellCount => _pool?.CreatedCount ?? 0;

        internal ScrollItemPool Pool => _pool;
        internal ScrollVirtualizer Virtualizer => _virtualizer;
        internal bool IsDragging => _dragging;
        internal bool IsLoopApplied => _appliedLoop;

        /// <summary>테스트가 원점을 직접 넣는 통로. 넣은 뒤에는 모든 셀을 다시 바인딩한다.</summary>
        internal long Origin
        {
            get => _origin;
            set
            {
                _origin = value;
                _rebindAll = true;
            }
        }

        /// <summary>원점을 옮기는 거리. 테스트가 짧게 줄여 보정 경로를 검사한다. 0 이면 기본값이다.</summary>
        internal double RecenterDistance
        {
            get => _recenterDistance > 0 ? _recenterDistance : Math.Max(MinRecenterDistance, _loopLayout.Stride * 2);
            set => _recenterDistance = value;
        }

        private IScrollLayout Layout => _appliedLoop ? _loopLayout : (IScrollLayout)_fixedLayout;

        private bool IsVertical => _axis == RectTransform.Axis.Vertical;

        /// <summary>표시 인덱스가 가리키는 항목 인덱스. 유한 모드는 그대로 돌려주며, 목록 밖이거나 항목이 없으면 -1 이다.</summary>
        public int ToDataIndex(long displayIndex)
        {
            if (_itemCount <= 0)
                return -1;

            if (!_appliedLoop)
                return displayIndex >= 0 && displayIndex < _itemCount ? (int)displayIndex : -1;

            return LoopScrollLayout.ToDataIndex(displayIndex, _itemCount);
        }

        /// <summary>
        /// 데이터 소스를 연결하고 시작 위치로 돌아간다. null 은 Clear 와 같다.
        /// 셀 타입이 맞지 않거나 설정이 잘못되면 예외를 던지며, 이때 기존 소스·셀·위치는 그대로 남는다.
        /// 소스와 그 데이터의 소유권은 호출한 쪽에 남는다.
        /// </summary>
        public void SetDataSource(IScrollDataSource source)
        {
            ThrowIfBusy();

            if (source == null)
            {
                Clear();
                return;
            }

            var error = GetSettingsError();
            if (error == null)
                TrySetUp(out error);
            if (error != null)
                throw new InvalidOperationException($"[UISystem] {error}");

            if (!source.CanBind(_itemPrefab))
            {
                throw new ArgumentException(
                    $"[UISystem] 데이터 소스 '{source.GetType().Name}' 는 셀 프리팹 '{_itemPrefab.GetType().Name}' 을 바인딩할 수 없다.",
                    nameof(source));
            }

            var count = source.Count;
            if (count < 0)
                throw new ArgumentException($"[UISystem] 데이터 소스의 Count 가 음수다: {count}", nameof(source));

            // 여기부터 교체한다. 위 검사를 모두 통과해야 기존 상태가 바뀐다.
            _sourceVersion++;
            UnbindRealized();

            _source = source;
            ResetCount(count);
            RequestMove(MoveKind.ToStart);
        }

        /// <summary>
        /// 항목 수와 레이아웃을 다시 읽고 보이는 셀을 모두 다시 바인딩한다. 목록을 삽입·삭제·정렬한 직후에 부른다.
        /// keepPosition 이면 유한 모드는 픽셀 오프셋을 유지하되 줄어든 범위 안으로 맞추고,
        /// 순환 모드는 뷰포트 시작에 걸린 항목과 그 칸 안의 픽셀 위치를 유지하되 목록이 줄어 없어진 항목이면 마지막 항목으로 맞춘다.
        /// </summary>
        /// <remarks>순환 모드에서 드래그 중이면 손가락 아래 목록을 옮기지 않고 그 자리에서 새 개수로 다시 바인딩한다.</remarks>
        public void Reload(bool keepPosition = true)
        {
            ThrowIfBusy();

            if (_source == null)
                return;

            var count = _source.Count;
            if (count < 0)
                throw new InvalidOperationException($"[UISystem] 데이터 소스의 Count 가 음수다: {count}");

            var previousCount = _itemCount;

            UnbindRealized();
            ResetCount(count);

            if (!keepPosition)
                RequestMove(MoveKind.ToStart);
            else if (_appliedLoop)
                RequestLoopAnchor(previousCount, count);
            else if (_moveKind == MoveKind.None || (_moveKind == MoveKind.ToIndex && _moveIndex >= count))
                RequestMove(MoveKind.KeepInRange); // 줄어든 목록에서 갈 수 없는 대기 이동은 버린다.
        }

        /// <summary>
        /// 그 항목을 표시하는 활성 셀을 다시 바인딩한다. 보이지 않는 항목은 나중에 바인딩될 때 최신 데이터가 들어간다.
        /// 순환 모드에서 같은 항목이 여러 칸에 보이면 그 칸을 모두 갱신한다.
        /// </summary>
        public void RefreshItem(int dataIndex)
        {
            ThrowIfBusy();
            ThrowIfOutOfRange(dataIndex);

            // 전부 다시 바인딩할 예정이거나 꺼져 있으면 그때 최신 데이터가 들어간다.
            if (_rebindAll || _virtualizer == null || !isActiveAndEnabled)
                return;

            var range = _virtualizer.Range;
            if (!_appliedLoop && !range.Contains(dataIndex))
                return;
            if (!IsCountInSync())
                return;

            _busy = true;
            try
            {
                for (var index = range.Start; index < range.End; index++)
                {
                    if (ToDataIndex(_origin + index) == dataIndex)
                        _virtualizer.Rebind(index);
                }
            }
            finally
            {
                _busy = false;
            }
        }

        /// <summary>
        /// 관성을 멈추고 항목이 alignment 위치에 오도록 애니메이션 없이 옮긴다.
        /// 유한 모드는 스크롤 범위를 넘으면 끝에 맞추고, 순환 모드는 그 항목을 표시하는 칸 중 가장 가까운 칸으로 간다(동률이면 증가 방향).
        /// 적용은 LateUpdate 에서 하며 드래그 중이면 손을 뗀 뒤에 한다. 대기 중인 이동은 마지막 한 건만 남는다.
        /// </summary>
        public void ScrollToIndex(int dataIndex, ScrollAlignment alignment = ScrollAlignment.Start)
        {
            ThrowIfBusy();
            ThrowIfOutOfRange(dataIndex);

            RequestMove(MoveKind.ToIndex);
            _moveIndex = dataIndex;
            _moveAlignment = alignment;
        }

        /// <summary>소스 연결과 활성 바인딩을 해제하고 위치를 처음으로 되돌린다. 셀 풀은 재사용을 위해 남긴다.</summary>
        public void Clear()
        {
            ThrowIfBusy();

            _sourceVersion++;
            UnbindRealized();

            _source = null;
            ResetCount(0);
            RequestMove(MoveKind.ToStart);
        }

        private void Awake()
        {
            _scrollRect = GetComponent<ScrollRect>();
            _appliedLoop = _loop;
        }

        private void OnEnable()
        {
            _layoutDirty = true;
            _rebindAll = true;
        }

        private void OnDisable()
        {
            _dragging = false;

            // 부모가 꺼지는 도중일 수 있어 계층과 활성 상태는 건드리지 않는다. 바인딩만 풀고 다시 켜질 때 재구성한다.
            UnbindRealized();
            _rebindAll = true;
        }

        private void OnDestroy()
        {
            _sourceVersion++;
            UnbindRealized();
            _pool?.DestroyAll();

            if (_staging != null)
                Destroy(_staging.gameObject);

            // 소스는 호출한 쪽의 것이다. 참조만 놓고 Dispose 하지 않는다.
            _source = null;
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            // 플레이 중 인스펙터 수정은 다음 갱신에서 다시 배치한다. Loop 토글도 그때 전환된다.
            _layoutDirty = true;
            _reportedError = null;
        }
#endif

        private void LateUpdate()
        {
            if (!_busy)
                Refresh();
        }

        internal void Refresh()
        {
            var error = GetSettingsError();
            if (error == null)
                TrySetUp(out error);

            // 드래그 중 토글은 손을 뗀 뒤에 반영한다. 그때까지는 이전 모드로 계속 그린다.
            if (error == null && _loop != _appliedLoop && !_dragging)
                BeginModeChange();

            if (error == null && _layoutDirty)
                ApplyLayout();

            // 뷰포트 크기는 매 프레임 직접 읽는다. 레이아웃이 나중에 바꾼 크기도 다음 프레임에 따라잡는다.
            var viewportMain = error == null ? MainOf(_viewport.rect.size) : 0f;
            if (error == null && viewportMain > 0f && !Layout.FitsRealized(viewportMain, _extraLines, MaxRealizedCells))
                error = TooManyCells;

            if (error != null)
            {
                Report(error);
                return;
            }

            _reportedError = null;

            if (viewportMain <= 0f)
                return;

            if (!_dragging)
            {
                ApplyPendingMove(viewportMain);

                // 드래그 중에는 원점을 옮기지 않는다. 드래그 이동량은 화면 크기를 넘지 않아 좌표가 커지지 않고,
                // ScrollRect 가 드래그 시작 좌표를 기준으로 위치를 덮어쓰기 때문이다.
                if (_appliedLoop)
                    Recenter();
            }

            var offset = GetOffset();
            var next = Layout.GetRealizedRange(offset, viewportMain, _extraLines);

            // 원점 + 상대 인덱스가 long 을 넘으면 같은 항목 대응을 갖는 작은 원점으로 다시 번호를 매긴다.
            if (_appliedLoop && !next.IsEmpty && !FitsOrigin(next))
                RecoverOverflow();

            if (_rebindAll || _relayout || !next.Equals(_virtualizer.Range))
            {
                if (!next.IsEmpty && !IsCountInSync())
                    return;

                _busy = true;
                try
                {
                    _virtualizer.Apply(next, _rebindAll, _relayout);
                }
                finally
                {
                    _busy = false;
                }

                _rebindAll = false;
                _relayout = false;
            }

            // 목록 끝처럼 만들어 둔 범위는 그대로여도 보이는 범위는 바뀔 수 있어 따로 비교한다.
            var visible = Layout.GetVisibleRange(offset, viewportMain);
            var display = visible.IsEmpty ? default : new ScrollDisplayRange(_origin + visible.Start, visible.Count);
            if (!display.Equals(_visibleRange))
            {
                _visibleRange = display;
                VisibleRangeChanged?.Invoke();
            }
        }

        private bool TrySetUp(out string error)
        {
            error = null;
            if (_setUp)
                return true;

            if (_scrollRect == null)
                _scrollRect = GetComponent<ScrollRect>();

            var content = _scrollRect.content;
            if (content == null)
            {
                error = ContentMissing;
                return false;
            }

            if (content.TryGetComponent<LayoutGroup>(out _) || content.TryGetComponent<ContentSizeFitter>(out _))
            {
                error = ContentHasLayout;
                return false;
            }

            // 프리팹은 플레이 중 바뀌지 않으므로 계층 검사는 처음 한 번만 한다.
            if (_itemPrefab.GetComponentInChildren<Canvas>(true) != null)
            {
                error = PrefabHasCanvas;
                return false;
            }

            _content = content;
            _viewport = _scrollRect.viewport != null ? _scrollRect.viewport : (RectTransform)_scrollRect.transform;

            // 좌상단 기준으로 맞춘다. 이 뒤로 Content 의 크기와 위치는 이 컴포넌트와 ScrollRect 만 만진다.
            _content.anchorMin = TopLeft;
            _content.anchorMax = TopLeft;
            _content.pivot = TopLeft;
            _content.anchoredPosition = Vector2.zero;

            var staging = new GameObject("ScrollItemStaging", typeof(RectTransform));
            staging.SetActive(false);
            staging.transform.SetParent(transform, false);
            _staging = (RectTransform)staging.transform;

            _pool = new ScrollItemPool(_itemPrefab, _content, _staging);
            _virtualizer = new ScrollVirtualizer(_pool, this);
            _setUp = true;
            return true;
        }

        /// <summary>모드를 바꾸기 전 위치를 기록해 두고, 새 모드에서 같은 항목이 뷰포트 시작에 오게 한다.</summary>
        private void BeginModeChange()
        {
            // 단락 평가로 out 변수가 비지 않게 먼저 초기화한다.
            var index = 0;
            var pixel = 0.0;
            var anchored = _itemCount > 0 && TryCaptureAnchor(_itemCount, out index, out pixel);

            _appliedLoop = _loop;
            _origin = 0;
            _layoutDirty = true;
            _rebindAll = true;
            UnbindRealized();

            if (anchored)
            {
                _anchorIndex = index;
                _anchorPixel = pixel;
                RequestMove(MoveKind.ToAnchor);
            }
            else
            {
                RequestMove(MoveKind.ToStart);
            }
        }

        private void ApplyLayout()
        {
            var vertical = IsVertical;

            if (_appliedLoop)
            {
                // 순환에서는 주축 패딩을 쓰지 않는다. 반복 경계에도 셀 간격이 들어간다.
                _loopLayout.Configure(
                    _itemCount, MainOf(_cellSize), CrossOf(_cellSize), MainOf(_spacing),
                    vertical ? _padding.left : _padding.top, vertical ? _padding.right : _padding.bottom);
            }
            else
            {
                _fixedLayout.Configure(
                    _itemCount, _fixedCount,
                    vertical ? _cellSize.y : _cellSize.x, vertical ? _cellSize.x : _cellSize.y,
                    vertical ? _spacing.y : _spacing.x, vertical ? _spacing.x : _spacing.y,
                    vertical ? _padding.top : _padding.left, vertical ? _padding.bottom : _padding.right,
                    vertical ? _padding.left : _padding.top, vertical ? _padding.right : _padding.bottom);
            }

            _scrollRect.vertical = vertical;
            _scrollRect.horizontal = !vertical;
            ApplyScrollRectMode();

            var main = (float)Layout.ContentMain;
            var cross = (float)Layout.ContentCross;
            _content.sizeDelta = vertical ? new Vector2(cross, main) : new Vector2(main, cross);

            // 스크롤하지 않는 축은 원점에 둔다. 축을 바꾼 뒤 이전 축의 오프셋이 남지 않게 한다.
            var position = _content.anchoredPosition;
            if (vertical)
                position.x = 0f;
            else
                position.y = 0f;
            _content.anchoredPosition = position;

            _layoutDirty = false;
            _relayout = true;
        }

        /// <summary>순환 동안만 이동 제한과 위치 스크롤바를 끈다. 끄면 켜기 전 값으로 되돌린다.</summary>
        private void ApplyScrollRectMode()
        {
            if (_appliedLoop)
            {
                if (!_scrollRectOverridden)
                {
                    _savedMovement = _scrollRect.movementType;
                    _savedHorizontalScrollbar = _scrollRect.horizontalScrollbar;
                    _savedVerticalScrollbar = _scrollRect.verticalScrollbar;
                    _scrollRectOverridden = true;
                }

                // 끝이 없어 탄성 경계도 진행률 스크롤바도 의미가 없다.
                _scrollRect.movementType = ScrollRect.MovementType.Unrestricted;
                _scrollRect.horizontalScrollbar = null;
                _scrollRect.verticalScrollbar = null;
                return;
            }

            if (!_scrollRectOverridden)
                return;

            _scrollRect.movementType = _savedMovement;
            _scrollRect.horizontalScrollbar = _savedHorizontalScrollbar;
            _scrollRect.verticalScrollbar = _savedVerticalScrollbar;
            _scrollRectOverridden = false;
        }

        private void ApplyPendingMove(float viewportMain)
        {
            if (_moveKind == MoveKind.None)
                return;

            var kind = _moveKind;
            _moveKind = MoveKind.None;

            // 소스가 바뀌기 전에 걸린 요청이다.
            if (_moveSourceVersion != _sourceVersion)
                return;

            switch (kind)
            {
                case MoveKind.ToStart:
                    _scrollRect.StopMovement();
                    SetOrigin(0);
                    SetOffset(0f);
                    return;

                case MoveKind.ToAnchor:
                    if (_anchorIndex >= _itemCount)
                        return;

                    if (_appliedLoop)
                    {
                        // 기준 항목이 원점 칸에 오게 번호를 다시 매기고 칸 안의 픽셀 위치만 남긴다.
                        // 보던 자리를 유지하는 보정이라 관성은 멈추지 않는다.
                        SetOrigin(_anchorIndex);
                        ShiftOffset(_anchorPixel - GetOffset());
                        return;
                    }

                    _scrollRect.StopMovement();
                    SetOffset((float)_fixedLayout.ClampOffset(
                        _fixedLayout.GetLineOffset(_anchorIndex) + _anchorPixel, viewportMain));
                    return;

                case MoveKind.ToIndex:
                    if (_moveIndex >= _itemCount)
                        return;

                    _scrollRect.StopMovement();
                    if (_appliedLoop)
                        MoveToNearest(viewportMain);
                    else
                        SetOffset((float)_fixedLayout.GetScrollOffset(_moveIndex, _moveAlignment, viewportMain));
                    return;

                default:
                    var current = GetOffset();
                    var target = _fixedLayout.ClampOffset(current, viewportMain);
                    // 범위 안이면 관성도 건드리지 않는다.
                    if (target == current)
                        return;

                    _scrollRect.StopMovement();
                    SetOffset((float)target);
                    return;
            }
        }

        /// <summary>목표 항목을 표시하는 칸 중 가장 가까운 칸으로 옮긴다. 멀면 Content 에 큰 좌표를 넣지 않고 원점을 옮긴다.</summary>
        private void MoveToNearest(float viewportMain)
        {
            var relative = _loopLayout.GetNearestRelative(_origin, _moveIndex, _moveAlignment, GetOffset(), viewportMain);
            var alignment = _loopLayout.GetAlignment(_moveAlignment, viewportMain);
            var target = _loopLayout.GetMainPosition(relative) + alignment;

            if (Math.Abs(target) < RecenterDistance)
            {
                SetOffset((float)target);
                return;
            }

            if (!TryAdd(_origin, relative, out var origin))
            {
                RecoverOverflow();
                origin = _origin + relative;
            }

            SetOrigin(origin);
            SetOffset((float)alignment);
        }

        /// <summary>
        /// Content 좌표가 원점에서 멀어졌으면 셀 간격의 정수배만큼 원점을 옮기고 Content·셀 좌표를 되돌린다.
        /// 화면 위치와 바인딩은 그대로다.
        /// </summary>
        private void Recenter()
        {
            var offset = (double)GetOffset();
            if (Math.Abs(offset) < RecenterDistance)
                return;

            var cells = offset / _loopLayout.Stride;
            if (double.IsNaN(cells) || Math.Abs(cells) > int.MaxValue / 2.0)
            {
                // 외부에서 비정상적으로 큰 좌표를 넣었다. 원점은 그대로 두고 좌표만 되돌린다.
                ShiftOffset(-offset);
                return;
            }

            var shift = (long)Math.Floor(cells);
            if (shift == 0)
                return;

            if (!TryAdd(_origin, shift, out var origin))
            {
                RecoverOverflow();
                origin = _origin + shift;
            }

            _origin = origin;

            var range = _virtualizer.Range;
            if (range.Start - shift >= int.MinValue && (long)range.End - shift <= int.MaxValue)
                _virtualizer.ShiftRange((int)-shift);
            else
                _rebindAll = true;

            ShiftOffset(-shift * _loopLayout.Stride);
            _relayout = true;
        }

        /// <summary>
        /// 원점을 같은 항목 대응을 갖는 0 이상 개수 미만의 값으로 바꾼다. 상대 인덱스와 Content 좌표는 그대로라
        /// 화면 위치·드래그·관성은 유지되고, 표시 인덱스만 새로 매겨지므로 모든 활성 셀을 다시 바인딩한다.
        /// </summary>
        private void RecoverOverflow()
        {
            _origin = _itemCount > 0 ? LoopScrollLayout.ToDataIndex(_origin, _itemCount) : 0;
            _rebindAll = true;
        }

        private bool FitsOrigin(IndexRange range)
            => TryAdd(_origin, range.Start, out _) && TryAdd(_origin, range.End, out _);

        private static bool TryAdd(long a, long b, out long sum)
        {
            sum = unchecked(a + b);
            // 부호가 같은 두 수를 더해 결과의 부호가 바뀌면 넘친 것이다.
            return ((a ^ sum) & (b ^ sum)) >= 0;
        }

        private void SetOrigin(long origin)
        {
            if (origin == _origin)
                return;

            _origin = origin;
            _rebindAll = true;
        }

        /// <summary>순환 모드에서 개수가 바뀌었을 때 뷰포트 시작 항목을 유지하도록 이동을 건다.</summary>
        private void RequestLoopAnchor(int previousCount, int count)
        {
            if (count == 0)
            {
                RequestMove(MoveKind.ToStart);
                return;
            }

            // 줄어든 목록에서 갈 수 없는 대기 이동은 버린다.
            if (_moveKind == MoveKind.ToIndex && _moveIndex >= count)
                _moveKind = MoveKind.None;

            // 개수가 같으면 표시 인덱스와 항목 인덱스의 대응이 그대로다. 명시적인 이동 요청과 드래그 중에는 위치를 건드리지 않는다.
            if (count == previousCount || _moveKind == MoveKind.ToStart || _moveKind == MoveKind.ToIndex || _dragging)
                return;

            if (_moveKind == MoveKind.ToAnchor)
            {
                _anchorIndex = Math.Min(_anchorIndex, count - 1);
            }
            else if (TryCaptureAnchor(previousCount, out var index, out var pixel))
            {
                _anchorIndex = Math.Min(index, count - 1);
                _anchorPixel = pixel;
            }
            else
            {
                _anchorIndex = 0;
                _anchorPixel = 0;
            }

            RequestMove(MoveKind.ToAnchor);
        }

        /// <summary>지금 모드 기준으로 뷰포트 시작에 걸린 항목과 그 칸 안의 픽셀 위치를 구한다.</summary>
        private bool TryCaptureAnchor(int previousCount, out int dataIndex, out double pixel)
        {
            dataIndex = 0;
            pixel = 0;

            if (!_setUp || previousCount <= 0)
                return false;

            var stride = Layout.Stride;
            if (!(stride > 0))
                return false;

            var offset = (double)GetOffset();
            if (double.IsNaN(offset) || double.IsInfinity(offset))
                return false;

            if (_appliedLoop)
            {
                var relative = _loopLayout.GetAnchor(offset, out pixel);
                dataIndex = LoopScrollLayout.ToDataIndex(_origin, relative, previousCount);
                return true;
            }

            var line = Math.Floor((offset - _fixedLayout.PaddingStart) / stride);
            if (line < 0)
                line = 0;

            var index = Math.Min((long)line * _fixedLayout.PerLine, previousCount - 1L);
            dataIndex = (int)index;
            pixel = offset - _fixedLayout.GetLineOffset(dataIndex);
            if (pixel < 0)
                pixel = 0;
            return true;
        }

        private bool IsCountInSync()
        {
            if (_source == null || _source.Count == _itemCount)
                return true;

            if (!_countMismatchReported)
            {
                _countMismatchReported = true;
                Debug.LogError(
                    $"[UISystem] 데이터 소스의 개수가 {_itemCount} 에서 {_source.Count} 로 바뀌었는데 Reload 가 불리지 않았다. Reload 전까지 셀 갱신을 멈춘다.",
                    this);
            }

            return false;
        }

        private void ResetCount(int count)
        {
            _itemCount = count;
            _countMismatchReported = false;
            _layoutDirty = true;
            _rebindAll = true;
        }

        private void RequestMove(MoveKind kind)
        {
            _moveKind = kind;
            _moveSourceVersion = _sourceVersion;
        }

        private void UnbindRealized()
        {
            if (_virtualizer == null || _busy)
                return;

            _busy = true;
            try
            {
                _virtualizer.UnbindAll();
            }
            finally
            {
                _busy = false;
            }
        }

        private string GetSettingsError()
        {
            if (_itemPrefab == null)
                return PrefabMissing;
            if (!(_cellSize.x > 0f) || !(_cellSize.y > 0f))
                return InvalidCellSize;
            if (!(_spacing.x >= 0f) || !(_spacing.y >= 0f) || _padding == null
                || _padding.left < 0 || _padding.right < 0 || _padding.top < 0 || _padding.bottom < 0)
                return InvalidSpacing;
            if (_fixedCount < 1)
                return InvalidFixedCount;
            if (_extraLines < 0)
                return InvalidExtraLines;
            if (_loop && _fixedCount != 1)
                return LoopNeedsList;
            return null;
        }

        private void Report(string error)
        {
            // 같은 설정 오류를 매 프레임 찍지 않는다.
            if (error == _reportedError)
                return;

            _reportedError = error;
            Debug.LogError($"[UISystem] {error}", this);
        }

        private void ThrowIfBusy()
        {
            if (_busy)
                throw new InvalidOperationException("[UISystem] 셀 바인딩·해제 훅 안에서는 스크롤 뷰를 조작할 수 없다. 훅이 끝난 뒤에 호출한다.");
        }

        private void ThrowIfOutOfRange(int dataIndex)
        {
            if ((uint)dataIndex >= (uint)_itemCount)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(dataIndex), dataIndex, $"[UISystem] 항목 인덱스는 0 이상 {_itemCount} 미만이어야 한다.");
            }
        }

        private float GetOffset() => IsVertical ? _content.anchoredPosition.y : -_content.anchoredPosition.x;

        private void SetOffset(float offset)
        {
            var position = _content.anchoredPosition;
            if (IsVertical)
                position.y = offset;
            else
                position.x = -offset;
            _content.anchoredPosition = position;
        }

        /// <summary>
        /// offset 을 delta 만큼 옮기고 ScrollRect 가 기록해 둔 이전 위치도 맞춘다.
        /// 맞추지 않으면 다음 프레임에 드래그가 시작될 때 속도에 이동량이 통째로 들어간다.
        /// </summary>
        private void ShiftOffset(double delta)
        {
            if (delta == 0)
                return;

            SetOffset(GetOffset() + (float)delta);

            // Rebuild(PostLayout) 이 UpdateBounds 와 UpdatePrevData 를 부른다. 드래그 기준 좌표는 드래그 중이 아니라 건드릴 것이 없다.
            _scrollRect.Rebuild(CanvasUpdate.PostLayout);
        }

        private float MainOf(Vector2 size) => IsVertical ? size.y : size.x;

        private float CrossOf(Vector2 size) => IsVertical ? size.x : size.y;

        // ScrollRect 는 드래그 상태를 공개하지 않으므로 같은 오브젝트에서 같은 조건으로 따라 센다.
        void IBeginDragHandler.OnBeginDrag(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left && _scrollRect != null && _scrollRect.IsActive())
                _dragging = true;
        }

        void IEndDragHandler.OnEndDrag(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left)
                _dragging = false;
        }

        void IScrollCellBinder.Place(ScrollItem cell, int index)
        {
            Layout.GetItemPosition(index, out var main, out var cross);

            var rect = cell.RectTransform;
            rect.anchorMin = TopLeft;
            rect.anchorMax = TopLeft;
            rect.pivot = TopLeft;
            rect.sizeDelta = _cellSize;
            rect.anchoredPosition = IsVertical
                ? new Vector2((float)cross, (float)-main)
                : new Vector2((float)main, (float)-cross);
        }

        bool IScrollCellBinder.Bind(ScrollItem cell, int index)
        {
            // 갱신 전에 FitsOrigin 으로 넘치지 않음을 확인했다.
            var display = _origin + index;
            var data = _appliedLoop ? LoopScrollLayout.ToDataIndex(display, _itemCount) : index;

            try
            {
                _source.BindItem(cell, new ScrollItemContext(data, display));
            }
            catch (Exception e)
            {
                Debug.LogException(e, cell);
                cell.Unbind();
                return false;
            }

            if (cell.IsBound && cell.Context.DataIndex == data && cell.Context.DisplayIndex == display)
                return true;

            Debug.LogError($"[UISystem] '{_source.GetType().Name}.BindItem' 이 {data} 번 셀을 바인딩하지 않았다.", this);
            cell.Unbind();
            return false;
        }

        /// <summary>테스트가 인스펙터 대신 설정을 넣는 통로.</summary>
        internal void Configure(
            ScrollItem prefab, RectTransform.Axis axis, Vector2 cellSize, Vector2 spacing,
            RectOffset padding, int fixedCount, int extraLines, bool loop = false)
        {
            _itemPrefab = prefab;
            _axis = axis;
            _cellSize = cellSize;
            _spacing = spacing;
            _padding = padding ?? new RectOffset();
            _fixedCount = fixedCount;
            _extraLines = extraLines;
            _loop = loop;
            _appliedLoop = loop;
            _layoutDirty = true;
        }
    }
}
