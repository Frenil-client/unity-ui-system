namespace UISystem.Tests
{
    /// <summary>타입 불일치 검사용. TestItem 프리팹에는 이 셀의 데이터 소스를 연결할 수 없다.</summary>
    public sealed class TestTextItem : ScrollItem<string>
    {
        protected override void OnBind(string data, ScrollItemContext context) { }
    }
}
