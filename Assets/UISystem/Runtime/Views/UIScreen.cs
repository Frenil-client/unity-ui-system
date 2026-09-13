using UnityEngine;
using UnityEngine.UI;

namespace UISystem
{
    /// <summary>
    /// 씬의 주 화면. 로비, 전투 HUD 등. 씬마다 하나 놓아두고 UIManager 가 추적만 한다.
    /// 다른 UI 와 같이 자기 루트 Canvas 를 쓰지만, UIRoot 로 옮기지 않고 씬 소유로 남는다.
    /// 씬에서 저작한 모습이 실행 결과와 같아야 하므로 시스템은 있는 CanvasScaler 를 덮어쓰지 않는다.
    /// 없으면 공통 설정으로 붙이고, 공통 설정(UILayerSettings)과 다르면 경고한다.
    /// </summary>
    [RequireComponent(typeof(GraphicRaycaster))]
    public abstract class UIScreen : UIBase
    {
        public sealed override UILayerId Layer => UILayerId.Screen;
        public sealed override bool UseDim => false;
        public sealed override bool HideBelow => false;

        // 스택 바닥이므로 흘려보내 닫히면 안 된다. 종료 확인은 앱이 처리한다.
        protected override UIViewOptions DefaultOptions => new() { BlockClose = true };
    }
}
