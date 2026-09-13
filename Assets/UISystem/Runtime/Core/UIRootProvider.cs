using System.Collections.Generic;
using UnityEngine;

namespace UISystem
{
    /// <summary>
    /// 레이어 그룹을 제공한다. 그룹은 Canvas 없는 정리용 부모이고, 그 아래 UI 마다 자기 루트 Canvas 를 갖는다.
    /// 그룹은 전역 정렬을 결정하지 않는다. 없으면 설정의 레이어 이름으로 만든다.
    /// </summary>
    public sealed class UIRootProvider : MonoBehaviour, IUIRootProvider
    {
        [SerializeField] private UILayerSettings _settings;
        [SerializeField] private RectTransform _container;

        private readonly Dictionary<int, RectTransform> _roots = new();

        public UILayerSettings Settings => _settings;

        public RectTransform GetRoot(UILayerId layer)
        {
            if (_roots.TryGetValue(layer.Index, out var cached) && cached != null)
                return cached;

            if (_settings == null || !_settings.TryGet(layer, out var definition))
            {
                Debug.LogError($"[UISystem] 정의되지 않은 레이어: {layer}", this);
                return null;
            }

            if (!definition.CreateCanvas)
            {
                Debug.LogError($"[UISystem] '{definition.Name}' 레이어는 UIRoot 에 그룹을 두지 않는다. 여기 붙이려 하면 안 된다.", this);
                return null;
            }

            var parent = _container != null ? _container : (RectTransform)transform;
            var root = FindOrCreate(parent, definition);
            if (root != null)
                _roots[layer.Index] = root;

            return root;
        }

        private static RectTransform FindOrCreate(RectTransform parent, in UILayerSettings.LayerDefinition definition)
        {
            var existing = parent.Find(definition.Name) as RectTransform;
            if (existing != null)
            {
                // 예전 구조에서 저장된 레이어 Canvas 가 남아 있으면 그 아래 UI 가 루트 Canvas 가 되지 못한다. 고치지 않고 알린다.
                if (existing.TryGetComponent<Canvas>(out _))
                {
                    Debug.LogError(
                        $"[UISystem] 레이어 그룹 '{definition.Name}' 에 Canvas 가 있다. 그룹은 Canvas 없이 두고 UI 마다 루트 Canvas 를 쓴다. " +
                        "UIRoot 프리팹에서 이 오브젝트의 Canvas 를 제거한다.", existing);
                    return null;
                }

                return existing;
            }

            var go = new GameObject(definition.Name, typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            rect.localScale = Vector3.one;
            return rect;
        }
    }
}
