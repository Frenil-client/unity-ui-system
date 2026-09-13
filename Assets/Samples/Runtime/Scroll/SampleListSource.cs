using System;
using System.Collections.Generic;

namespace UISystem.Samples
{
    /// <summary>리스트 셀 하나가 받는 값. 데이터와 선택 모델을 함께 넘기려고 묶었다. 구조체라 바인딩마다 할당이 없다.</summary>
    public readonly struct SampleListRow
    {
        public readonly SampleItemData Item;
        public readonly SampleSelection Selection;

        public SampleListRow(SampleItemData item, SampleSelection selection)
        {
            Item = item;
            Selection = selection;
        }
    }

    /// <summary>
    /// IScrollDataSource 를 직접 구현한 예. 기본 어댑터 ScrollDataSource 는 목록의 원소를 그대로 넘기지만,
    /// 여기서는 원소에 선택 모델을 붙여 넘긴다. 목록은 복사하지 않고 참조만 한다.
    /// </summary>
    public sealed class SampleListSource : IScrollDataSource
    {
        private readonly IReadOnlyList<SampleItemData> _items;
        private readonly SampleSelection _selection;

        public SampleListSource(IReadOnlyList<SampleItemData> items, SampleSelection selection)
        {
            _items = items ?? throw new ArgumentNullException(nameof(items));
            _selection = selection ?? throw new ArgumentNullException(nameof(selection));
        }

        public int Count => _items.Count;

        public bool CanBind(ScrollItem prefab) => prefab is SampleListItem;

        public void BindItem(ScrollItem item, ScrollItemContext context)
            => ((SampleListItem)item).Bind(new SampleListRow(_items[context.DataIndex], _selection), context);
    }
}
