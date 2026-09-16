using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace UISystem.Samples
{
    /// <summary>
    /// 순환 스크롤 예시. 짧은 목록을 수직 리스트와 수평 캐러셀로 끝없이 반복한다.
    /// 목록이 화면보다 짧아 같은 항목이 한 화면에 여러 번 보이므로, 선택이 바뀌면 RefreshItem 이 그 항목을 표시하는 모든 칸을 다시 그린다.
    /// </summary>
    public sealed class SampleLoopScrollPopup : UIPopup
    {
        private const int FullCount = 12;
        private const int ShortCount = 3;

        [SerializeField] private RecyclableScrollView _list;
        [SerializeField] private RecyclableScrollView _carousel;
        [SerializeField] private Text _status;
        [SerializeField] private Button _firstButton;
        [SerializeField] private Button _lastButton;
        [SerializeField] private Button _resizeButton;
        [SerializeField] private Button _closeButton;

        private readonly SampleSelection _selection = new();
        private readonly List<SampleItemData> _items = new();
        private List<SampleItemData> _all;

        private void Awake()
        {
            // 보이는 범위가 바뀔 때만 불린다. 원점 보정만으로는 불리지 않는다.
            _list.VisibleRangeChanged += UpdateStatus;

            // 같은 항목이 위아래에 여러 번 있어도 지금 위치에서 가장 가까운 칸으로 간다.
            _firstButton.onClick.AddListener(() => _list.ScrollToIndex(0, ScrollAlignment.Center));
            _lastButton.onClick.AddListener(() => _list.ScrollToIndex(_items.Count - 1, ScrollAlignment.Center));
            _resizeButton.onClick.AddListener(Resize);
            _closeButton.onClick.AddListener(Close);
            _selection.Changed += OnSelectionChanged;
        }

        protected override void OnOpened()
        {
            if (_all == null)
            {
                _all = SampleItemData.CreateList(FullCount);
                _items.AddRange(_all);
            }

            _list.SetDataSource(new SampleListSource(_items, _selection));
            _carousel.SetDataSource(new ScrollDataSource<SampleItemData, SampleGridItem>(_items));
            UpdateStatus();
        }

        private void OnSelectionChanged(int previousId, int selectedId)
        {
            // 이 샘플은 Id 와 목록 인덱스가 같다. 목록을 줄여도 앞쪽 항목만 남긴다.
            RefreshById(previousId);
            RefreshById(selectedId);
            UpdateStatus();
        }

        private void RefreshById(int id)
        {
            if (id >= 0 && id < _items.Count)
                _list.RefreshItem(id);
        }

        private void Resize()
        {
            // 개수가 바뀌면 Reload 가 뷰포트 시작에 걸린 항목과 그 안의 픽셀 위치를 유지한다.
            // 목록이 줄어 그 항목이 없어졌으면 마지막 항목으로 맞춘다.
            var count = _items.Count == FullCount ? ShortCount : FullCount;
            _items.Clear();
            _items.AddRange(_all.GetRange(0, count));

            _list.Reload();
            _carousel.Reload();
            UpdateStatus();
        }

        private void UpdateStatus()
        {
            if (_all == null)
                return;

            var visible = _list.VisibleDisplayRange;
            var top = visible.IsEmpty ? "없음" : $"아이템 {_list.ToDataIndex(visible.Start):0000}";
            _status.text = $"{_items.Count}개 반복 · 맨 위 {top} · 셀 오브젝트 {_list.CreatedCellCount}개";
        }
    }
}
