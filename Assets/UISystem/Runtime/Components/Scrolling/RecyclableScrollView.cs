using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace UISystem
{
    /// <summary>
    /// 고정 크기 셀을 재사용하는 스크롤 뷰. 입력·드래그·관성·스크롤바는 같은 오브젝트의 ScrollRect 가 맡고,
    /// 이 컴포넌트는 Content 크기와 셀 배치, 보이는 범위의 셀만 만들어 돌려 쓰는 일을 맡는다.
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
    /// </remarks>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(ScrollRect))]
    [DefaultExecutionOrder(ExecutionOrder)]
    public sealed class RecyclableScrollView : UIElement, IBeginDragHandler, IEndDragHandler, IScrollCellBinder
    {
        // ScrollRect(기본 순서 0) 의 LateUpdate 가 관성 이동을 마친 뒤에 좌표를 읽는다.
        private const int ExecutionOrder = 100;

        private const string PrefabMissing = "셀 프리팹이 연결되지 않았다.";
        private const string PrefabHasCanvas = "셀 프리팹에 Canvas 가 있다. 셀마다 배칭 경계가 생기므로 두지 않는다. 떼어 낼 필요가 있으면 스크롤 영역 단위로 둔다.";
        private const string ContentMissing = "ScrollRect 에 Content 가 연결되지 않았다.";
        private const string ContentHasLayout = "Content 에 LayoutGroup 이나 ContentSizeFitter 를 함께 쓸 수 없다. 셀 배치는 RecyclableScrollView 가 맡는다.";
        private const string InvalidCellSize = "셀 크기는 양수여야 한다.";
        private const string InvalidSpacing = "간격과 패딩은 음수일 수 없다.";
        private const string InvalidFixedCount = "한 줄의 셀 수는 1 이상이어야 한다.";
        private const string InvalidExtraLines = "여유 줄 수는 음수일 수 없다.";

        private static readonly Vector2 TopLeft = new(0f, 1f);

        private enum MoveKind
        {
            None,
            ToStart,
            KeepInRange,
            ToIndex,
        }

        [Tooltip("셀로 복제할 프리팹. ScrollItem<T> 를 상속한 구체 컴포넌트가 루트에 있어야 한다. 플레이 중 교체는 지원하지 않는다.")]
        [SerializeField] private ScrollItem _itemPrefab;

        [Tooltip("스크롤 방향. 한 축으로만 움직인다.")]
        [SerializeField] private RectTransform.Axis _axis = RectTransform.Axis.Vertical;

        [Tooltip("셀 하나의 크기. 셀 루트의 sizeDelta 를 이 값으로 덮어쓴다.")]
        [SerializeField] private Vector2 _cellSize = new(100f, 100f);

        [Tooltip("셀 사이 간격. x 는 가로, y 는 세로.")]
        [SerializeField] private Vector2 _spacing;

        [SerializeField] private RectOffset _padding = new();

        [Tooltip("한 줄에 놓이는 셀 수. 수직 스크롤이면 열 수, 수평이면 행 수다. 1 이면 리스트.")]
        [Min(1)]
        [SerializeField] private int _fixedCount = 1;

        [Tooltip("뷰포트 앞뒤로 미리 만들어 둘 줄 수.")]
        [Min(0)]
        [SerializeField] private int _extraLines = 1;

        private readonly FixedScrollLayout _layout = new();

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

        private string _reportedError;
        private IndexRange _visibleRange;

        public IScrollDataSource DataSource => _source;

        /// <summary>마지막 SetDataSource/Reload 시점의 항목 수. 목록 구조를 바꿨다면 Reload 로 갱신한다.</summary>
        public int ItemCount => _itemCount;

        /// <summary>
        /// 뷰포트와 실제로 겹치는 항목 구간. end 는 포함하지 않고, 여유 줄로 미리 만든 셀은 넣지 않는다.
        /// 보이는 항목이 없으면 length 가 0 이다. LateUpdate 에서 셀 배치를 마친 뒤 갱신된다.
        /// </summary>
        public RangeInt VisibleRange => new(_visibleRange.Start, _visibleRange.Count);

        /// <summary>
        /// VisibleRange 가 바뀌었을 때. 그 범위의 셀 바인딩을 마친 뒤 LateUpdate 에서 부르므로 여기서 이 뷰를 조작해도 된다.
        /// 범위는 같고 데이터만 바뀐 경우에는 부르지 않는다.
        /// </summary>
        public event Action VisibleRangeChanged;

        /// <summary>이 뷰가 만든 셀 오브젝트 수. 풀에서 쉬는 셀을 포함하며 항목 수가 아니라 뷰포트 크기에 비례한다.</summary>
        public int CreatedCellCount => _pool?.CreatedCount ?? 0;

        internal ScrollItemPool Pool => _pool;
        internal ScrollVirtualizer Virtualizer => _virtualizer;
        internal bool IsDragging => _dragging;

        private bool IsVertical => _axis == RectTransform.Axis.Vertical;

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
        /// keepPosition 이면 픽셀 오프셋을 유지하되 줄어든 범위 안으로 맞추고, 아니면 시작 위치로 돌아간다.
        /// </summary>
        public void Reload(bool keepPosition = true)
        {
            ThrowIfBusy();

            if (_source == null)
                return;

            var count = _source.Count;
            if (count < 0)
                throw new InvalidOperationException($"[UISystem] 데이터 소스의 Count 가 음수다: {count}");

            UnbindRealized();
            ResetCount(count);

            if (!keepPosition)
                RequestMove(MoveKind.ToStart);
            else if (_moveKind == MoveKind.None || (_moveKind == MoveKind.ToIndex && _moveIndex >= count))
                RequestMove(MoveKind.KeepInRange); // 줄어든 목록에서 갈 수 없는 대기 이동은 버린다.
        }

        /// <summary>
        /// 보이는 해당 항목만 다시 바인딩한다. 보이지 않는 항목은 나중에 바인딩될 때 최신 데이터가 들어간다.
        /// </summary>
        public void RefreshItem(int dataIndex)
        {
            ThrowIfBusy();
            ThrowIfOutOfRange(dataIndex);

            // 전부 다시 바인딩할 예정이거나 꺼져 있으면 그때 최신 데이터가 들어간다.
            if (_rebindAll || _virtualizer == null || !isActiveAndEnabled)
                return;

            if (!_virtualizer.Range.Contains(dataIndex) || !IsCountInSync())
                return;

            _busy = true;
            try
            {
                _virtualizer.Rebind(dataIndex);
            }
            finally
            {
                _busy = false;
            }
        }

        /// <summary>
        /// 관성을 멈추고 항목이 alignment 위치에 오도록 애니메이션 없이 옮긴다. 스크롤 범위를 넘으면 끝에 맞춘다.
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

        private void Awake() => _scrollRect = GetComponent<ScrollRect>();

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
            // 플레이 중 인스펙터 수정은 다음 갱신에서 다시 배치한다.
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
            if (error != null)
            {
                Report(error);
                return;
            }

            _reportedError = null;

            if (_layoutDirty)
                ApplyLayout();

            // 뷰포트 크기는 매 프레임 직접 읽는다. 레이아웃이 나중에 바꾼 크기도 다음 프레임에 따라잡는다.
            var viewportMain = MainOf(_viewport.rect.size);
            if (viewportMain <= 0f)
                return;

            if (!_dragging)
                ApplyPendingMove(viewportMain);

            var offset = GetOffset();
            var next = _layout.GetRealizedRange(offset, viewportMain, _extraLines);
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
            var visible = _layout.GetVisibleRange(offset, viewportMain);
            if (!visible.Equals(_visibleRange))
            {
                _visibleRange = visible;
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

        private void ApplyLayout()
        {
            var vertical = IsVertical;

            _layout.Configure(
                _itemCount, _fixedCount,
                vertical ? _cellSize.y : _cellSize.x, vertical ? _cellSize.x : _cellSize.y,
                vertical ? _spacing.y : _spacing.x, vertical ? _spacing.x : _spacing.y,
                vertical ? _padding.top : _padding.left, vertical ? _padding.bottom : _padding.right,
                vertical ? _padding.left : _padding.top, vertical ? _padding.right : _padding.bottom);

            _scrollRect.vertical = vertical;
            _scrollRect.horizontal = !vertical;

            var main = (float)_layout.ContentMain;
            var cross = (float)_layout.ContentCross;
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

        private void ApplyPendingMove(float viewportMain)
        {
            if (_moveKind == MoveKind.None)
                return;

            var kind = _moveKind;
            _moveKind = MoveKind.None;

            // 소스가 바뀌기 전에 걸린 요청이다.
            if (_moveSourceVersion != _sourceVersion)
                return;

            double target;
            switch (kind)
            {
                case MoveKind.ToStart:
                    target = 0;
                    break;

                case MoveKind.ToIndex:
                    if (_moveIndex >= _itemCount)
                        return;
                    target = _layout.GetScrollOffset(_moveIndex, _moveAlignment, viewportMain);
                    break;

                default:
                    var current = GetOffset();
                    target = _layout.ClampOffset(current, viewportMain);
                    // 범위 안이면 관성도 건드리지 않는다.
                    if (target == current)
                        return;
                    break;
            }

            _scrollRect.StopMovement();
            SetOffset((float)target);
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

        private float MainOf(Vector2 size) => IsVertical ? size.y : size.x;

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
            _layout.GetItemPosition(index, out var main, out var cross);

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
            try
            {
                _source.BindItem(cell, new ScrollItemContext(index, index));
            }
            catch (Exception e)
            {
                Debug.LogException(e, cell);
                cell.Unbind();
                return false;
            }

            if (cell.IsBound && cell.Context.DataIndex == index)
                return true;

            Debug.LogError($"[UISystem] '{_source.GetType().Name}.BindItem' 이 {index} 번 셀을 바인딩하지 않았다.", this);
            cell.Unbind();
            return false;
        }

        /// <summary>테스트가 인스펙터 대신 설정을 넣는 통로.</summary>
        internal void Configure(
            ScrollItem prefab, RectTransform.Axis axis, Vector2 cellSize, Vector2 spacing,
            RectOffset padding, int fixedCount, int extraLines)
        {
            _itemPrefab = prefab;
            _axis = axis;
            _cellSize = cellSize;
            _spacing = spacing;
            _padding = padding ?? new RectOffset();
            _fixedCount = fixedCount;
            _extraLines = extraLines;
            _layoutDirty = true;
        }
    }
}
