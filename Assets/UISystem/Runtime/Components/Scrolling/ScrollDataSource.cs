using System;
using System.Collections.Generic;

namespace UISystem
{
    /// <summary>
    /// IReadOnlyList 와 구체 셀 타입을 잇는 기본 어댑터.
    /// 목록을 복사하지 않고 참조하므로, 목록 구조를 바꿨다면 뷰의 Reload 를 불러야 한다.
    /// </summary>
    public sealed class ScrollDataSource<T, TItem> : IScrollDataSource where TItem : ScrollItem<T>
    {
        private readonly IReadOnlyList<T> _items;

        public ScrollDataSource(IReadOnlyList<T> items)
        {
            _items = items ?? throw new ArgumentNullException(nameof(items));
        }

        public IReadOnlyList<T> Items => _items;

        public int Count => _items.Count;

        public bool CanBind(ScrollItem prefab) => prefab is TItem;

        public void BindItem(ScrollItem item, ScrollItemContext context)
            => ((TItem)item).Bind(_items[context.DataIndex], context);
    }
}
