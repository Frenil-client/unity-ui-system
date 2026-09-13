using System.Collections.Generic;
using UnityEngine;

namespace UISystem
{
    /// <summary>
    /// 뷰 하나가 쓰는 셀 풀. 쉬는 셀은 Content 아래에 꺼 둔 채로 두어 재부모화하지 않는다.
    /// UIBase 용 타입별 풀과는 별개다.
    /// </summary>
    internal sealed class ScrollItemPool
    {
        private readonly ScrollItem _prefab;
        private readonly RectTransform _parent;
        private readonly Transform _staging;
        private readonly Stack<ScrollItem> _inactive = new();
        private readonly List<ScrollItem> _created = new();

        /// <param name="staging">꺼진 대기소. 여기서 복제해 Awake 를 바인딩 뒤로 미룬다.</param>
        public ScrollItemPool(ScrollItem prefab, RectTransform parent, Transform staging)
        {
            _prefab = prefab;
            _parent = parent;
            _staging = staging;
        }

        public int CreatedCount => _created.Count;
        public int InactiveCount => _inactive.Count;

        /// <summary>꺼진 셀을 하나 꺼낸다. 켜는 것은 바인딩을 마친 호출부의 몫이다.</summary>
        public ScrollItem Get()
        {
            while (_inactive.Count > 0)
            {
                var cell = _inactive.Pop();
                if (cell != null)
                    return cell;
            }

            return Create();
        }

        public void Return(ScrollItem cell)
        {
            if (cell == null)
                return;

            if (cell.gameObject.activeSelf)
                cell.gameObject.SetActive(false);

            _inactive.Push(cell);
        }

        public void DestroyAll()
        {
            foreach (var cell in _created)
            {
                if (cell != null)
                    Object.Destroy(cell.gameObject);
            }

            _created.Clear();
            _inactive.Clear();
        }

        private ScrollItem Create()
        {
            // 꺼진 대기소 아래에서 복제하면 Awake 가 돌지 않는다. 자기 자신도 끈 다음 Content 로 옮겨야
            // 옮기는 순간 켜지지 않는다. 생성은 워밍업 때만 일어나므로 이 재부모화는 스크롤 중에는 없다.
            var cell = Object.Instantiate(_prefab, _staging, false);
            cell.gameObject.SetActive(false);
            cell.transform.SetParent(_parent, false);
            cell.EnsureInitialized();

            _created.Add(cell);
            return cell;
        }
    }
}
