namespace UISystem
{
    /// <summary>
    /// 셀 배치 계산의 공통 창구. 유한 목록과 순환 목록이 각각 구현하고, 스크롤 뷰는 모드에 맞는 구현을 골라 쓴다.
    /// 인덱스는 모두 원점 기준 상대 인덱스다. 유한 목록은 원점이 0 이라 항목 인덱스와 같다.
    /// </summary>
    internal interface IScrollLayout
    {
        /// <summary>셀 하나가 차지하는 주축 길이(셀 크기 + 간격).</summary>
        double Stride { get; }

        /// <summary>Content 의 주축 길이. 순환 목록은 끝이 없어 셀 하나 길이를 쓴다.</summary>
        double ContentMain { get; }

        double ContentCross { get; }

        /// <summary>뷰포트와 겹치는 구간. 여유 셀은 넣지 않는다.</summary>
        IndexRange GetVisibleRange(double offset, double viewportMain);

        /// <summary>보이는 구간 앞뒤로 여유를 더한, 실제로 셀을 만들어 둘 구간.</summary>
        IndexRange GetRealizedRange(double offset, double viewportMain, int extraLines);

        /// <summary>셀 앞쪽 모서리의 Content 기준 좌표. 둘 다 시작점에서 안쪽으로 증가한다.</summary>
        void GetItemPosition(int index, out double main, out double cross);

        /// <summary>한 번에 만들 셀 수가 max 이하인지. 셀이 지나치게 작거나 여유가 커서 인덱스가 int 를 넘는 설정을 거른다.</summary>
        bool FitsRealized(double viewportMain, int extraLines, int max);
    }
}
