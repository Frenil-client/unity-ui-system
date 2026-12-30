using System;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace UISystem.Tests
{
    /// <summary>
    /// UI 마다 루트 Canvas, Canvas 없는 레이어 그룹 구조에서 정렬·Dim·가림·입력·풀·실패 경로를 본다.
    /// 템플릿은 켜진 채 꺼진 보관소 아래에 두어 프리팹 에셋처럼 켜진 인스턴스로 복제되게 한다.
    /// </summary>
    public sealed class UIManagerStackTests
    {
        private sealed class GroupProvider : IUIRootProvider
        {
            private readonly Transform _parent;
            private readonly Dictionary<int, RectTransform> _groups = new();

            public GroupProvider(Transform parent) => _parent = parent;

            public Func<UILayerId, RectTransform> Override { get; set; }

            public RectTransform GetRoot(UILayerId layer)
            {
                if (Override != null)
                    return Override(layer);

                if (_groups.TryGetValue(layer.Index, out var group))
                    return group;

                group = (RectTransform)new GameObject($"Group{layer.Index}", typeof(RectTransform)).transform;
                group.SetParent(_parent, false);
                _groups[layer.Index] = group;
                return group;
            }
        }

        private sealed class TemplateProvider : IUIPrefabProvider
        {
            public readonly Dictionary<Type, GameObject> Templates = new();

            public Awaitable<GameObject> LoadPrefabAsync(Type viewType, CancellationToken cancellationToken = default)
            {
                var source = new AwaitableCompletionSource<GameObject>();
                source.SetResult(Templates.TryGetValue(viewType, out var template) ? template : null);
                return source.Awaitable;
            }

            public void ReleaseAll() { }
        }

        private readonly List<GameObject> _spawned = new();
        private GameObject _uiRoot;
        private GameObject _templateHolder;
        private GroupProvider _groups;
        private TemplateProvider _templates;
        private UILayerSettings _layers;
        private UIDim _dim;
        private UIManager _manager;

        [SetUp]
        public void SetUp()
        {
            _uiRoot = Spawn("UIRoot");

            var dimObject = new GameObject("Dim", typeof(RectTransform), typeof(Image));
            dimObject.transform.SetParent(_uiRoot.transform, false);
            _dim = dimObject.AddComponent<UIDim>();

            _templateHolder = Spawn("Templates");
            _templateHolder.SetActive(false);

            _groups = new GroupProvider(_uiRoot.transform);
            _templates = new TemplateProvider();
            _layers = ScriptableObject.CreateInstance<UILayerSettings>();
            _manager = new UIManager(_groups, _templates, _layers, _dim);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            _manager.Dispose();

            foreach (var go in _spawned)
            {
                if (go != null)
                    Object.Destroy(go);
            }

            _spawned.Clear();
            Object.Destroy(_layers);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Popups_AreRootCanvases_WithCompactOrders_AndDimBetween()
        {
            AddTemplate<TestPopup>();
            var opened = new List<UIBase>();
            yield return Open<TestPopup>(opened);
            yield return Open<TestPopup>(opened);

            var lower = CanvasOf(opened[0]);
            var upper = CanvasOf(opened[1]);
            var dim = _dim.GetComponent<Canvas>();

            Assert.That(lower.isRootCanvas && upper.isRootCanvas && dim.isRootCanvas, Is.True);
            Assert.That(lower.sortingOrder, Is.EqualTo(2001));
            Assert.That(upper.sortingOrder, Is.EqualTo(2003));
            Assert.That(dim.sortingOrder, Is.EqualTo(2002));
            Assert.That(_dim.transform.parent, Is.SameAs(_uiRoot.transform), "Dim 은 재부모화하지 않는다");

            opened[1].Close();
            yield return null;

            Assert.That(lower.sortingOrder, Is.EqualTo(2001));
            Assert.That(dim.sortingOrder, Is.EqualTo(2000));
            Assert.That(_dim.gameObject.activeSelf, Is.True);
        }

        [UnityTest]
        public IEnumerator System_ConfiguresRootCanvasFromProfile()
        {
            AddTemplate<TestPopup>(go => go.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace);
            var opened = new List<UIBase>();
            yield return Open<TestPopup>(opened);

            var view = opened[0];
            var scaler = view.GetComponent<CanvasScaler>();

            Assert.That(CanvasOf(view).renderMode, Is.EqualTo(RenderMode.ScreenSpaceOverlay));
            Assert.That(scaler, Is.Not.Null);
            Assert.That(scaler.uiScaleMode, Is.EqualTo(CanvasScaler.ScaleMode.ScaleWithScreenSize));
            Assert.That(scaler.referenceResolution, Is.EqualTo(_layers.ReferenceResolution));
            Assert.That(view.GetComponent<GraphicRaycaster>(), Is.Not.Null);
            Assert.That(view.GetComponent<CanvasGroup>(), Is.Not.Null);
        }

        [UnityTest]
        public IEnumerator HideBelow_HidesLowerWindowAndNestedCanvas_WithoutTouchingChildCanvases()
        {
            AddTemplate<TestWindow>(go =>
            {
                var area = AddChildCanvas(go, "ScrollArea");
                var cell = new GameObject("Cell", typeof(RectTransform), typeof(Image));
                cell.transform.SetParent(area.transform, false);

                AddChildCanvas(go, "UserDisabled").enabled = false;
            });

            var opened = new List<UIBase>();
            yield return Open<TestWindow>(opened);
            yield return Open<TestWindow>(opened);
            yield return null;

            var lower = opened[0];
            var area = lower.transform.Find("ScrollArea").GetComponent<Canvas>();
            var userDisabled = lower.transform.Find("UserDisabled").GetComponent<Canvas>();
            var cellGraphic = area.GetComponentInChildren<Image>();

            Assert.That(CanvasOf(lower).enabled, Is.False);
            Assert.That(cellGraphic.depth, Is.EqualTo(-1), "루트를 끄면 중첩 Canvas 의 그래픽도 그려지지 않는다");
            Assert.That(area.enabled, Is.True, "하위 Canvas 는 건드리지 않는다");
            Assert.That(area.overrideSorting, Is.False);

            opened[1].Close();
            yield return null;
            yield return null;

            Assert.That(CanvasOf(lower).enabled, Is.True);
            Assert.That(cellGraphic.depth, Is.Not.EqualTo(-1));
            Assert.That(userDisabled.enabled, Is.False, "사용자가 꺼 둔 하위 Canvas 를 다시 켜지 않는다");
        }

        [UnityTest]
        public IEnumerator CoveredViewsBlockInput_AndToastNeverTakesInput()
        {
            AddTemplate<TestPopup>();
            AddTemplate<TestToast>();

            var opened = new List<UIBase>();
            yield return Open<TestPopup>(opened);
            yield return Open<TestPopup>(opened);
            yield return Open<TestToast>(opened);

            var lower = opened[0].GetComponent<CanvasGroup>();
            var upper = opened[1].GetComponent<CanvasGroup>();
            var toast = opened[2];

            Assert.That(lower.blocksRaycasts, Is.False);
            Assert.That(upper.blocksRaycasts, Is.True, "Toast 는 아래 입력을 막지 않는다");
            Assert.That(toast.GetComponent<GraphicRaycaster>(), Is.Null);
            Assert.That(toast.GetComponent<CanvasGroup>().blocksRaycasts, Is.False);
            Assert.That(CanvasOf(toast).sortingOrder, Is.EqualTo(4001));
        }

        [UnityTest]
        public IEnumerator FullLayer_RefusesOpenWithoutChangingStack()
        {
            JsonUtility.FromJsonOverwrite(
                "{\"_layers\":[" +
                "{\"Name\":\"Screen\",\"BaseSortingOrder\":0,\"OrderCapacity\":1000,\"CreateCanvas\":false}," +
                "{\"Name\":\"Window\",\"BaseSortingOrder\":1000,\"OrderCapacity\":1000,\"CreateCanvas\":true}," +
                "{\"Name\":\"Popup\",\"BaseSortingOrder\":2000,\"OrderCapacity\":4,\"CreateCanvas\":true}," +
                "{\"Name\":\"Overlay\",\"BaseSortingOrder\":3000,\"OrderCapacity\":1000,\"CreateCanvas\":true}," +
                "{\"Name\":\"Toast\",\"BaseSortingOrder\":4000,\"OrderCapacity\":1000,\"CreateCanvas\":true}]}",
                _layers);

            AddTemplate<TestPopup>();
            var opened = new List<UIBase>();
            yield return Open<TestPopup>(opened);
            yield return Open<TestPopup>(opened);

            LogAssert.Expect(LogType.Error, new Regex("가득"));
            yield return Open<TestPopup>(opened, expectSuccess: false);

            Assert.That(_manager.OpenCount, Is.EqualTo(2));
            Assert.That(_dim.GetComponent<Canvas>().sortingOrder, Is.EqualTo(2002));
        }

        [UnityTest]
        public IEnumerator ViewUnderAnotherCanvas_IsRejected()
        {
            var canvasGroup = Spawn("CanvasGroupParent");
            canvasGroup.AddComponent<Canvas>();
            _groups.Override = _ => (RectTransform)canvasGroup.transform;

            AddTemplate<TestPopup>();
            var opened = new List<UIBase>();

            LogAssert.Expect(LogType.Error, new Regex("위에 다른 Canvas"));
            yield return Open<TestPopup>(opened, expectSuccess: false);

            Assert.That(_manager.OpenCount, Is.EqualTo(0));
        }

        [UnityTest]
        public IEnumerator PooledView_RestsInInactivePool_AndReopensAsSameInstance()
        {
            AddTemplate<TestPopup>(go => JsonUtility.FromJsonOverwrite("{\"_options\":{\"Pooled\":true}}", go.GetComponent<TestPopup>()));

            var opened = new List<UIBase>();
            yield return Open<TestPopup>(opened);
            var first = opened[0];
            var group = first.transform.parent;

            first.Close();
            yield return null;

            Assert.That(first.gameObject.activeSelf, Is.False);
            Assert.That(first.transform.parent.name, Is.EqualTo("[UIInactivePool]"));

            yield return Open<TestPopup>(opened);

            Assert.That(opened[1], Is.SameAs(first));
            Assert.That(first.transform.parent, Is.SameAs(group));
            Assert.That(first.gameObject.activeInHierarchy, Is.True);
            Assert.That(CanvasOf(first).sortingOrder, Is.EqualTo(2001));
        }

        /// <summary>BlockDimClose 는 Dim 클릭만, BlockClose 는 뒤로가기까지 막는다.</summary>
        [UnityTest]
        public IEnumerator DimClickAndBack_FollowCloseOptions([Values("", "BlockDimClose", "BlockClose")] string option)
        {
            AddTemplate<TestPopup>(go => JsonUtility.FromJsonOverwrite($"{{\"_options\":{{\"{option}\":true}}}}", go.GetComponent<TestPopup>()));
            yield return Open<TestPopup>(new List<UIBase>());

            _dim.OnPointerClick(new PointerEventData(null));
            Assert.That(_manager.IsOpen<TestPopup>(), Is.EqualTo(option != ""), "Dim 클릭");

            _manager.OnBackPressed();
            Assert.That(_manager.IsOpen<TestPopup>(), Is.EqualTo(option == "BlockClose"), "뒤로가기");
        }

        [UnityTest]
        public IEnumerator FailedCloseAnimation_StillLeavesStack()
        {
            AddTemplate<TestFailingClosePopup>();
            var opened = new List<UIBase>();
            yield return Open<TestFailingClosePopup>(opened);

            var awaiter = _manager.CloseAsync(opened[0]).GetAwaiter();
            while (!awaiter.IsCompleted)
                yield return null;

            Assert.Throws<InvalidOperationException>(() => awaiter.GetResult());
            Assert.That(_manager.OpenCount, Is.EqualTo(0));
            Assert.That(_dim.gameObject.activeSelf, Is.False);
        }

        [UnityTest]
        public IEnumerator LayerSettingsChange_ReappliesScalerToOpenViewsAndDim()
        {
            AddTemplate<TestPopup>();
            var opened = new List<UIBase>();
            yield return Open<TestPopup>(opened);

            JsonUtility.FromJsonOverwrite("{\"_referenceResolution\":{\"x\":1920.0,\"y\":1080.0},\"_matchWidthOrHeight\":1.0}", _layers);
            _layers.NotifyChanged();

            var expected = new Vector2(1920, 1080);
            var scaler = opened[0].GetComponent<CanvasScaler>();
            Assert.That(scaler.referenceResolution, Is.EqualTo(expected));
            Assert.That(scaler.matchWidthOrHeight, Is.EqualTo(1f));
            Assert.That(_dim.GetComponent<CanvasScaler>().referenceResolution, Is.EqualTo(expected));
        }

        [UnityTest]
        public IEnumerator RoleComponents_ArePresentWithoutRuntimeAdds()
        {
            // 스크립트를 붙이는 순간 요구 컴포넌트가 따라 붙으므로 열 때 붙일 것이 없고 경고도 나지 않는다.
            AddTemplate<TestPopup>();
            AddTemplate<TestToast>();
            var popupTemplate = _templates.Templates[typeof(TestPopup)];
            var toastTemplate = _templates.Templates[typeof(TestToast)];

            Assert.That(popupTemplate.GetComponent<CanvasScaler>(), Is.Not.Null);
            Assert.That(popupTemplate.GetComponent<CanvasGroup>(), Is.Not.Null);
            Assert.That(popupTemplate.GetComponent<GraphicRaycaster>(), Is.Not.Null);
            Assert.That(toastTemplate.GetComponent<GraphicRaycaster>(), Is.Null);

            var opened = new List<UIBase>();
            yield return Open<TestPopup>(opened);
            yield return Open<TestToast>(opened);

            Assert.That(opened[0].GetComponents<CanvasScaler>().Length, Is.EqualTo(1));
            Assert.That(opened[0].GetComponents<GraphicRaycaster>().Length, Is.EqualTo(1));
            LogAssert.NoUnexpectedReceived();
        }

        private IEnumerator Open<T>(List<UIBase> opened, bool expectSuccess = true) where T : UIBase
        {
            var awaiter = _manager.OpenAsync<T>().GetAwaiter();
            while (!awaiter.IsCompleted)
                yield return null;

            var view = awaiter.GetResult();
            if (expectSuccess)
            {
                Assert.That(view, Is.Not.Null, typeof(T).Name);
                opened.Add(view);
            }
            else
            {
                Assert.That(view, Is.Null, typeof(T).Name);
            }
        }

        private void AddTemplate<T>(Action<GameObject> build = null) where T : UIBase
        {
            var go = new GameObject(typeof(T).Name, typeof(RectTransform));
            go.transform.SetParent(_templateHolder.transform, false);
            go.AddComponent<T>();
            build?.Invoke(go);
            _templates.Templates[typeof(T)] = go;
        }

        private static Canvas AddChildCanvas(GameObject parent, string name)
        {
            var child = new GameObject(name, typeof(RectTransform));
            child.transform.SetParent(parent.transform, false);
            return child.AddComponent<Canvas>();
        }

        private static Canvas CanvasOf(UIBase view) => view.GetComponent<Canvas>();

        private GameObject Spawn(string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            _spawned.Add(go);
            return go;
        }
    }
}
