using System;

namespace UISystem
{
    /// <summary>
    /// 스크롤 뷰가 보여 주는 표시 구간 [Start, Start + Count). 유한 목록에서는 Start 가 항목 인덱스와 같고, 순환에서는 반복을 이어 세는 순번이라 long 이다.
    /// 데이터 인덱스는 반복 경계에서 끊기므로 이 구간을 데이터 구간으로 읽지 않는다.
    /// 각 표시 인덱스의 항목은 <see cref="RecyclableScrollView.ToDataIndex"/> 로 구한다.
    /// </summary>
    public readonly struct ScrollDisplayRange : IEquatable<ScrollDisplayRange>
    {
        public readonly long Start;
        public readonly int Count;

        public ScrollDisplayRange(long start, int count)
        {
            Start = start;
            Count = count;
        }

        public bool IsEmpty => Count <= 0;

        public bool Equals(ScrollDisplayRange other) => Start == other.Start && Count == other.Count;
        public override bool Equals(object obj) => obj is ScrollDisplayRange other && Equals(other);
        public override int GetHashCode() => unchecked(Start.GetHashCode() * 397) ^ Count;
        public override string ToString() => $"[{Start}, +{Count})";
    }
}
