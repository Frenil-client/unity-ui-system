using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace UISystem.Samples
{
    /// <summary>
    /// 수직 리스트 예시. 데이터 원본과 선택 모델은 팝업이 들고, 스크롤 뷰에는 그것을 읽는 소스만 넘긴다.
    /// 풀링되는 팝업이라 다시 열 때마다 OnOpened 에서 소스를 다시 연결한다.
    /// 뷰는 켜진 프레임에 마지막 소스로 한 번만 바인딩하므로 이전 데이터가 먼저 그려지지 않는다.
    /// </summary>
    public sealed class SampleScrollListPopup : UIPopup
    {
        private const int InitialCount = 1000;

        [SerializeField] private RecyclableScrollView _scroll;
        [SerializeField] private Text _status;
        [SerializeField] private Button _topButton;
        [SerializeField] private Button _middleButton;
        [SerializeField] private Button _shuffleButton;
        [SerializeField] private Button _addButton;
        [SerializeField] private Button _closeButton;

        private readonly SampleSelection _selection = new();
        private readonly Dictionary<int, int> _indexById = new();
        private List<SampleItemData> _items;
        private int _nextId;

        private void Awake()
        {
            _topButton.onClick.AddListener(() => _scroll.ScrollToIndex(0));
            _middleButton.onClick.AddListener(() => _scroll.ScrollToIndex(_items.Count / 2, ScrollAlignment.Center));
            _shuffleButton.onClick.AddListener(Shuffle);
            _addButton.onClick.AddListener(Add);
            _closeButton.onClick.AddListener(Close);
            _selection.Changed += OnSelectionChanged;
        }

        protected override void OnOpened()
        {
            if (_items == null)
            {
                _items = SampleItemData.CreateList(InitialCount);
                _nextId = InitialCount;
                RebuildIndex();
            }

            _scroll.SetDataSource(new SampleListSource(_items, _selection));
            UpdateStatus();
        }

        private void OnSelectionChanged(int previousId, int selectedId)
        {
            // 선택이 바뀐 두 항목만 다시 그린다. 화면 밖이면 RefreshItem 이 건너뛰고, 나중에 보일 때 최신 상태로 바인딩된다.
            RefreshById(previousId);
            RefreshById(selectedId);
            UpdateStatus();
        }

        private void RefreshById(int id)
        {
            if (_indexById.TryGetValue(id, out var index))
                _scroll.RefreshItem(index);
        }

        private void Shuffle()
        {
            for (var i = _items.Count - 1; i > 0; i--)
            {
                var j = Random.Range(0, i + 1);
                (_items[i], _items[j]) = (_items[j], _items[i]);
            }

            // 목록 순서가 바뀌었다. 같은 호출 흐름에서 Reload 해야 보이는 셀이 새 순서로 다시 바인딩된다.
            RebuildIndex();
            _scroll.Reload();
        }

        private void Add()
        {
            _items.Add(new SampleItemData(_nextId++, 1));
            _indexById[_items[^1].Id] = _items.Count - 1;

            _scroll.Reload();
            _scroll.ScrollToIndex(_items.Count - 1, ScrollAlignment.End);
            UpdateStatus();
        }

        private void RebuildIndex()
        {
            _indexById.Clear();
            for (var i = 0; i < _items.Count; i++)
                _indexById[_items[i].Id] = i;
        }

        private void UpdateStatus()
        {
            var selected = _selection.SelectedId == SampleSelection.None ? "없음" : $"아이템 {_selection.SelectedId:0000}";
            _status.text = $"{_items.Count}개 · 선택 {selected}";
        }
    }
}
