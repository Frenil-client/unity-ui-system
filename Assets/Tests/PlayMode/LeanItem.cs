namespace UISystem.Tests
{
    /// <summary>할당 측정용. 바인딩에서 아무것도 할당하지 않아 엔진 쪽 할당만 드러난다.</summary>
    public sealed class LeanItem : ScrollItem<int>
    {
        public int Value;

        protected override void OnBind(int data, ScrollItemContext context) => Value = data;
    }
}
