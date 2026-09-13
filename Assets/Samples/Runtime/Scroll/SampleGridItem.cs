using UnityEngine;
using UnityEngine.UI;

namespace UISystem.Samples
{
    /// <summary>그리드 슬롯. 바인딩한 데이터의 색·번호·개수를 그 자리에서 칠한다.</summary>
    public sealed class SampleGridItem : ScrollItem<SampleItemData>
    {
        [SerializeField] private Image _icon;
        [SerializeField] private Text _idLabel;
        [SerializeField] private Text _countLabel;

        protected override void OnBind(SampleItemData data, ScrollItemContext context)
        {
            _icon.color = data.Color;
            _idLabel.text = data.Id.ToString();
            _countLabel.text = data.Count.ToString();
        }
    }
}
