using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace UISystem.Samples
{
    /// <summary>
    /// 그리드와 수평 리스트 예시. 같은 셀 프리팹을 두 스크롤 뷰가 각자 풀링한다.
    /// 1만 개를 넣어도 만들어지는 셀 오브젝트 수는 화면 크기에 비례한다는 것을 상태 줄로 보여 준다.
    /// 스크롤 상태는 ScrollRect 를 직접 보지 않고 RecyclableScrollView 가 알려 주는 보이는 범위로 읽는다.
    /// </summary>
    public sealed class SampleScrollGridPopup : UIPopup
    {
        private const int GridCount = 10_000;
        private const int RecentCount = 30;

        [SerializeField] private RecyclableScrollView _grid;
        [SerializeField] private RecyclableScrollView _recent;
        [SerializeField] private Text _status;
        [SerializeField] private Button _startButton;
        [SerializeField] private Button _endButton;
        [SerializeField] private Button _closeButton;

        private List<SampleItemData> _items;
        private List<SampleItemData> _recentItems;

        private void Awake()
        {
            // 보이는 범위가 바뀔 때만 불려 픽셀마다 오는 ScrollRect.onValueChanged 보다 갱신이 적다.
            _grid.VisibleRangeChanged += UpdateStatus;

            _startButton.onClick.AddListener(() => _grid.ScrollToIndex(0));
            _endButton.onClick.AddListener(() => _grid.ScrollToIndex(_items.Count - 1, ScrollAlignment.End));
            _closeButton.onClick.AddListener(Close);
        }

        protected override void OnOpened()
        {
            if (_items == null)
            {
                _items = SampleItemData.CreateList(GridCount);
                _recentItems = _items.GetRange(GridCount - RecentCount, RecentCount);
                _recentItems.Reverse();
            }

            // 기본 어댑터로 충분한 경우. 목록 원소를 그대로 셀에 넘긴다.
            _grid.SetDataSource(new ScrollDataSource<SampleItemData, SampleGridItem>(_items));
            _recent.SetDataSource(new ScrollDataSource<SampleItemData, SampleGridItem>(_recentItems));
            UpdateStatus();
        }

        private void UpdateStatus()
        {
            if (_items == null)
                return;

            var visible = _grid.VisibleRange;
            var shown = visible.length > 0 ? $"{visible.start}~{visible.end - 1}번" : "없음";
            _status.text = $"항목 {_items.Count:N0}개 · 보이는 {shown} · 셀 오브젝트 {_grid.CreatedCellCount}개";
        }
    }
}
