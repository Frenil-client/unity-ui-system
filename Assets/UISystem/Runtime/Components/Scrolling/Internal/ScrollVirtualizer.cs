using System.Collections.Generic;

namespace UISystem
{
    /// <summary>셀을 자리에 놓고 바인딩하는 방법. 가상화기는 언제 어느 셀에 시킬지만 정한다.</summary>
    internal interface IScrollCellBinder
    {
        void Place(ScrollItem cell, int index);

        /// <summary>바인딩에 성공하면 true. 실패한 셀은 표시하지 않는다.</summary>
        bool Bind(ScrollItem cell, int index);
    }

    /// <summary>
    /// 표시 인덱스별 활성 셀 목록. 범위가 바뀌면 나간 셀을 들어온 자리로 곧장 넘기고, 남는 셀만 풀에 돌려보낸다.
    /// 그래서 한 줄씩 넘길 때 셀을 켜고 끄지 않는다.
    /// </summary>
    internal sealed class ScrollVirtualizer
    {
        private readonly ScrollItemPool _pool;
        private readonly IScrollCellBinder _binder;
        private readonly Stack<ScrollItem> _spare = new();
        private List<ScrollItem> _cells = new();
        private List<ScrollItem> _next = new();

        public ScrollVirtualizer(ScrollItemPool pool, IScrollCellBinder binder)
        {
            _pool = pool;
            _binder = binder;
        }

        public IndexRange Range { get; private set; }

        public ScrollItem GetCell(int index) => Range.Contains(index) ? _cells[index - Range.Start] : null;

        /// <param name="rebindAll">남아 있는 셀도 다시 바인딩한다. 데이터가 바뀌었을 때.</param>
        /// <param name="relayout">남아 있는 셀도 다시 배치한다. 셀 크기·간격이 바뀌었을 때.</param>
        public void Apply(IndexRange next, bool rebindAll, bool relayout)
        {
            var current = Range;

            // 나가는 셀을 먼저 해제해 둔다. 이 셀들이 들어오는 자리로 곧장 옮겨 간다.
            for (var i = 0; i < _cells.Count; i++)
            {
                var cell = _cells[i];
                if (cell == null || next.Contains(current.Start + i))
                    continue;

                cell.Unbind();
                _spare.Push(cell);
            }

            _next.Clear();
            for (var index = next.Start; index < next.End; index++)
            {
                var cell = current.Contains(index) ? _cells[index - current.Start] : null;

                // 외부에서 파괴된 셀도 이 분기로 들어와 새 셀로 채워진다.
                if (cell != null)
                {
                    if (relayout)
                        _binder.Place(cell, index);
                    if (rebindAll)
                        Rebind(cell, index);
                }
                else
                {
                    cell = _spare.Count > 0 ? _spare.Pop() : _pool.Get();
                    _binder.Place(cell, index);
                    Rebind(cell, index);
                }

                _next.Add(cell);
            }

            // 들어온 자리를 다 채우고도 남은 셀만 끈다.
            while (_spare.Count > 0)
                _pool.Return(_spare.Pop());

            (_cells, _next) = (_next, _cells);
            _next.Clear();
            Range = next;
        }

        /// <summary>
        /// 셀 목록과 바인딩은 그대로 두고 인덱스 기준만 delta 만큼 옮긴다. 순환 스크롤이 원점을 k 칸 옮길 때 -k 를 넘긴다.
        /// 셀 좌표는 바꾸지 않으므로 호출부가 같은 갱신에서 relayout 으로 다시 배치한다.
        /// </summary>
        public void ShiftRange(int delta)
        {
            if (!Range.IsEmpty)
                Range = new IndexRange(Range.Start + delta, Range.Count);
        }

        public void Rebind(int index)
        {
            var cell = GetCell(index);
            if (cell != null)
                Rebind(cell, index);
        }

        /// <summary>계층과 활성 상태는 그대로 두고 바인딩만 푼다. 다시 켤 때 Apply 의 rebindAll 로 복구한다.</summary>
        public void UnbindAll()
        {
            foreach (var cell in _cells)
            {
                if (cell != null)
                    cell.Unbind();
            }
        }

        private void Rebind(ScrollItem cell, int index)
        {
            cell.Unbind();
            var bound = _binder.Bind(cell, index);

            // 처음 꺼낸 셀은 여기서 바인딩을 마친 뒤에야 켜진다.
            var go = cell.gameObject;
            if (go.activeSelf != bound)
                go.SetActive(bound);
        }
    }
}
