namespace UISystem
{
    /// <summary>ScrollToIndex 가 항목을 뷰포트의 어디에 맞출지.</summary>
    public enum ScrollAlignment
    {
        /// <summary>항목 앞이 뷰포트 시작에서 시작 패딩만큼 떨어진다. 첫 항목이면 맨 앞이다.</summary>
        Start,

        /// <summary>항목 중심이 뷰포트 중심에 온다.</summary>
        Center,

        /// <summary>항목 끝이 뷰포트 끝에서 끝 패딩만큼 떨어진다. 마지막 항목이면 맨 끝이다.</summary>
        End,
    }
}
