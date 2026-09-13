namespace UISystem
{
    /// <summary>
    /// 셀 하나가 이번 바인딩에서 받은 자리 정보. 스크롤 뷰가 만들어 넘기며 소비 코드는 전달만 한다.
    /// </summary>
    public readonly struct ScrollItemContext
    {
        /// <summary>데이터 목록에서의 위치. 정렬·필터로 바뀌므로 영구 식별자로 쓰지 않는다.</summary>
        public readonly int DataIndex;

        /// <summary>화면에 늘어선 순번. 유한 목록에서는 DataIndex 와 같다.</summary>
        public readonly long DisplayIndex;

        /// <summary>셀이 바인딩할 때 발급한 세대. <see cref="ScrollItem.IsCurrentBinding"/> 에 넘겨 늦은 결과를 거른다.</summary>
        public readonly int BindingVersion;

        internal ScrollItemContext(int dataIndex, long displayIndex, int bindingVersion = 0)
        {
            DataIndex = dataIndex;
            DisplayIndex = displayIndex;
            BindingVersion = bindingVersion;
        }

        internal ScrollItemContext WithBindingVersion(int bindingVersion) => new(DataIndex, DisplayIndex, bindingVersion);
    }
}
