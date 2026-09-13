using System;

namespace UISystem.Samples
{
    /// <summary>
    /// 선택 상태의 원본. 셀은 풀링되어 다른 데이터에 재사용되므로 선택 여부를 셀에 두면 엉뚱한 칸이 선택돼 보인다.
    /// 셀은 여기서 읽어 표시만 한다.
    /// </summary>
    public sealed class SampleSelection
    {
        public const int None = -1;

        public int SelectedId { get; private set; } = None;

        /// <summary>(이전 Id, 새 Id). 둘 중 하나는 None 일 수 있다.</summary>
        public event Action<int, int> Changed;

        public bool IsSelected(int id) => id != None && id == SelectedId;

        public void Toggle(int id)
        {
            var previous = SelectedId;
            SelectedId = previous == id ? None : id;
            Changed?.Invoke(previous, SelectedId);
        }
    }
}
