using System;
using UnityEngine;

namespace UISystem
{
    [CreateAssetMenu(fileName = "UILayerSettings", menuName = "UI System/UI Layer Settings")]
    public sealed class UILayerSettings : ScriptableObject
    {
        [Serializable]
        public struct LayerDefinition
        {
            public string Name;

            /// <summary>
            /// 레이어 구간의 시작 정렬 번호. 이 레이어의 UI 는 아래에서부터 Base + 1, Base + 3 … 을 받고,
            /// 사이 칸은 그 위 UI 의 Dim 자리다.
            /// </summary>
            public int BaseSortingOrder;

            /// <summary>구간 크기. 열린 UI 하나가 두 칸을 쓰므로 동시에 열 수 있는 수는 절반이다.</summary>
            public int OrderCapacity;

            [Tooltip("UIRoot 아래에 이 레이어의 그룹(Canvas 없음)을 만든다. Screen 은 씬에 남으므로 끈다.")]
            public bool CreateCanvas;
        }

        [SerializeField]
        private LayerDefinition[] _layers =
        {
            new() { Name = "Screen", BaseSortingOrder = 0, OrderCapacity = 1000, CreateCanvas = false },
            new() { Name = "Window", BaseSortingOrder = 1000, OrderCapacity = 1000, CreateCanvas = true },
            new() { Name = "Popup", BaseSortingOrder = 2000, OrderCapacity = 1000, CreateCanvas = true },
            new() { Name = "Overlay", BaseSortingOrder = 3000, OrderCapacity = 1000, CreateCanvas = true },
            new() { Name = "Toast", BaseSortingOrder = 4000, OrderCapacity = 1000, CreateCanvas = true },
        };

        [Header("모든 루트 Canvas 공통 스케일 설정")]
        [SerializeField] private Vector2 _referenceResolution = new(1080, 1920);
        [SerializeField, Range(0f, 1f)] private float _matchWidthOrHeight = 0.5f;

        /// <summary>씬에 놓인 UIScreen 의 CanvasScaler 도 이 값과 같아야 배율이 어긋나지 않는다.</summary>
        public Vector2 ReferenceResolution => _referenceResolution;

        public float MatchWidthOrHeight => _matchWidthOrHeight;

        public int Count => _layers?.Length ?? 0;

        /// <summary>값이 바뀌었을 때. 실행 중인 UIManager 가 열린 UI 의 배율을 다시 맞춘다.</summary>
        internal event Action Changed;

        internal void NotifyChanged() => Changed?.Invoke();

#if UNITY_EDITOR
        private void OnValidate() => NotifyChanged();
#endif

        public bool TryGet(UILayerId id, out LayerDefinition definition)
        {
            var index = id.Index;
            if (_layers == null || index < 0 || index >= _layers.Length)
            {
                definition = default;
                return false;
            }

            definition = _layers[index];
            return true;
        }
    }
}
