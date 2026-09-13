using UnityEngine;
using UnityEngine.UI;

namespace UISystem.Samples
{
    /// <summary>
    /// 리스트 한 줄. 누르면 선택을 토글한다.
    /// 버튼 리스너는 초기화 때 한 번만 달고, 누른 순간 바인딩된 Data 를 읽는다. Bind 마다 달면 리스너가 쌓인다.
    /// </summary>
    public sealed class SampleListItem : ScrollItem<SampleListRow>
    {
        private static readonly Color NormalColor = new(0.20f, 0.23f, 0.28f);
        private static readonly Color SelectedColor = new(0.85f, 0.58f, 0.18f);

        [SerializeField] private Image _background;
        [SerializeField] private Image _swatch;
        [SerializeField] private Text _nameLabel;
        [SerializeField] private Text _countLabel;
        [SerializeField] private Button _button;

        // 셀은 꺼진 채로 첫 바인딩을 받으므로 참조 준비는 Awake 가 아니라 여기서 한다.
        protected override void OnInitialize() => _button.onClick.AddListener(OnClicked);

        protected override void OnBind(SampleListRow row, ScrollItemContext context)
        {
            var item = row.Item;
            _swatch.color = item.Color;
            _nameLabel.text = item.Name;
            _countLabel.text = $"x{item.Count}";
            _background.color = row.Selection.IsSelected(item.Id) ? SelectedColor : NormalColor;
        }

        private void OnClicked()
        {
            if (IsBound)
                Data.Selection.Toggle(Data.Item.Id);
        }
    }
}
