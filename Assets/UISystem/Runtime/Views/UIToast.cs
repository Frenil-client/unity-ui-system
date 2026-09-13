namespace UISystem
{
    /// <summary>
    /// 최상단 일시 알림. 입력을 통과시키고 스스로 사라진다.
    /// 시스템이 GraphicRaycaster 를 붙이지 않고 입력 그룹도 막는다. 프리팹에 Raycaster 가 있어도 입력을 받지 않는다.
    /// </summary>
    public abstract class UIToast : UIBase
    {
        public sealed override UILayerId Layer => UILayerId.Toast;
        public sealed override bool UseDim => false;
        public sealed override bool HideBelow => false;

        internal sealed override bool AcceptsPointerInput => false;

        protected override UIViewOptions DefaultOptions => new() { Pooled = true, BlockClose = true };
    }
}
