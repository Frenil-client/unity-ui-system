namespace UISystem
{
    /// <summary>
    /// 재사용 스크롤이 데이터를 읽는 창구. 데이터 조회와 타입별 Bind 호출만 맡는다.
    /// 해제·풀 반환·셀 수명은 스크롤 뷰가 맡는다. 메인 스레드에서만 쓰며 바인딩 중에 구조를 바꾸지 않는다.
    /// </summary>
    /// <remarks>
    /// 목록을 삽입·삭제·정렬했다면 같은 호출 흐름에서 <see cref="RecyclableScrollView.Reload"/> 를 불러야 한다.
    /// 뷰는 개수를 SetDataSource/Reload 시점에 캐시하므로, 통지 없이 바뀐 목록은 알아채지 못하거나 갱신을 멈춘다.
    /// </remarks>
    public interface IScrollDataSource
    {
        int Count { get; }

        /// <summary>이 소스가 prefab 의 셀 타입을 바인딩할 수 있는지. 뷰가 소스를 교체하기 전에 검사한다.</summary>
        bool CanBind(ScrollItem prefab);

        /// <summary>context.DataIndex 의 데이터로 item 을 바인딩한다. item 의 Bind 에 context 를 그대로 넘긴다.</summary>
        void BindItem(ScrollItem item, ScrollItemContext context);
    }
}
