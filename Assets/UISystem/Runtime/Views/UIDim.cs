using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace UISystem
{
    /// <summary>
    /// 모달 UI 뒤에 깔리는 반투명 판. UIRoot 아래 독립 루트 Canvas 로 하나만 두고, 서비스가 정렬 번호만 바꿔 쓴다.
    /// 재부모화하지 않는다. 색과 알파는 이 오브젝트의 Graphic 에서 잡고, 입력 차단은 raycastTarget 이 그대로 해준다.
    /// 인스턴스가 하나뿐이라 반투명이 겹쳐 짙어지는 일이 구조적으로 생기지 않는다.
    /// </summary>
    [RequireComponent(typeof(Canvas), typeof(GraphicRaycaster), typeof(CanvasScaler))]
    public sealed class UIDim : MonoBehaviour, IPointerClickHandler
    {
        private Canvas _canvas;
        private UIBase _owner;

        private void Awake()
        {
            _canvas = GetComponent<Canvas>();
            gameObject.SetActive(false);
        }

#if UNITY_EDITOR
        // 새로 붙이면 공통 배율을 바로 넣는다. 실행 중에는 UIManager 가 설정값만 다시 맞춘다.
        private void Reset()
        {
            if (UIRenderProfile.TryFindEditorSource(out var settings))
                UIRenderProfile.From(settings).Apply(GetComponent<Canvas>(), warnIfAdded: false);
        }
#endif

        /// <param name="sortingOrder">주인 UI 바로 아래 칸. 루트 Canvas 라 켜기 전에 줘도 유지된다.</param>
        internal void Attach(UIBase owner, int sortingOrder)
        {
            _owner = owner;

            if (_canvas == null)
                _canvas = GetComponent<Canvas>();

            _canvas.sortingOrder = sortingOrder;

            if (!gameObject.activeSelf)
                gameObject.SetActive(true);
        }

        internal void Detach()
        {
            _owner = null;

            if (gameObject.activeSelf)
                gameObject.SetActive(false);
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (_owner == null || _owner.Options.BlockClose || _owner.Options.BlockDimClose)
                return;

            _owner.Close(UICloseReason.Dismissed);
        }
    }
}
