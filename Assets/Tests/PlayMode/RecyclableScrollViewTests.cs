using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.TestTools.Constraints;
using UnityEngine.UI;
using Is = NUnit.Framework.Is;
using Object = UnityEngine.Object;

namespace UISystem.Tests
{
    /// <summary>
    /// 기본 구성: 뷰포트 300x300, 셀 100x100, 간격·패딩 0, 수직 리스트, 여유 1 줄.
    /// 오프셋 y 에서 보이는 줄은 [y, y + 300) 과 겹치는 줄이다.
    /// </summary>
    public sealed class RecyclableScrollViewTests
    {
        private sealed class Rig
        {
            public RecyclableScrollView View;
            public ScrollRect ScrollRect;
            public RectTransform Root;
            public RectTransform Content;
        }

        private readonly List<GameObject> _spawned = new();
        private GameObject _templates;
        private TestItem _template;

        [SetUp]
        public void SetUp()
        {
            TestItem.ResetStatics();

            // 꺼진 보관소 아래의 템플릿은 Awake 가 돌지 않고 화면에도 나오지 않는다.
            _templates = Spawn("Templates");
            _templates.SetActive(false);
            _template = CreateTemplate<TestItem>();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (var go in _spawned)
            {
                if (go != null)
                    Object.Destroy(go);
            }

            _spawned.Clear();
            yield return null;
            TestItem.ResetStatics();
        }

        [UnityTest]
        public IEnumerator RealizesOnlyViewportAndExtraLines()
        {
            var rig = CreateRig();
            rig.View.SetDataSource(Source(Values(10_000)));
            yield return null;

            Assert.That(rig.View.Virtualizer.Range, Is.EqualTo(new IndexRange(0, 4)));
            Assert.That(rig.View.Pool.CreatedCount, Is.EqualTo(4));
            Assert.That(ActiveCells(rig).Select(c => c.Data), Is.EqualTo(new[] { 0, 1, 2, 3 }));
            Assert.That(ActiveCells(rig).All(c => c.IsBound && c.gameObject.activeSelf), Is.True);

            for (var y = 0f; y < 5000f; y += 173f)
            {
                SetOffset(rig, y);
                yield return null;
            }

            // 줄 경계에 걸친 위치에서 보이는 4 줄과 앞뒤 여유 1 줄씩이 최대다.
            Assert.That(rig.View.Pool.CreatedCount, Is.LessThanOrEqualTo(6));
            AssertBindingBalance(rig);
        }

        [UnityTest]
        public IEnumerator VisibleRange_ExcludesExtraLines_AndNotifiesOnlyOnChange()
        {
            var rig = CreateRig(extraLines: 2);
            var notifications = 0;
            rig.View.VisibleRangeChanged += () => notifications++;

            rig.View.SetDataSource(Source(Values(100)));
            yield return null;

            Assert.That(rig.View.VisibleRange, Is.EqualTo(new RangeInt(0, 3)));
            Assert.That(rig.View.Virtualizer.Range, Is.EqualTo(new IndexRange(0, 5)));
            Assert.That(rig.View.CreatedCellCount, Is.EqualTo(5));
            Assert.That(notifications, Is.EqualTo(1));

            SetOffset(rig, 10);
            yield return null;
            Assert.That(rig.View.VisibleRange, Is.EqualTo(new RangeInt(0, 4)));
            Assert.That(notifications, Is.EqualTo(2));

            yield return null;
            Assert.That(notifications, Is.EqualTo(2), "범위가 같으면 부르지 않는다");

            rig.View.Clear();
            yield return null;
            Assert.That(rig.View.VisibleRange.length, Is.EqualTo(0));
            Assert.That(notifications, Is.EqualTo(3));
        }

        [UnityTest]
        public IEnumerator VisibleRange_ChangesEvenWhenRealizedRangeIsClampedAtBothEnds()
        {
            // 여유 줄이 목록 전체를 덮어 만들어 둔 범위는 늘 같다. 보이는 범위만 움직인다.
            var rig = CreateRig(extraLines: 10);
            var notifications = 0;
            rig.View.VisibleRangeChanged += () => notifications++;

            rig.View.SetDataSource(Source(Values(10)));
            yield return null;
            Assert.That(rig.View.Virtualizer.Range, Is.EqualTo(new IndexRange(0, 10)));
            Assert.That(rig.View.VisibleRange, Is.EqualTo(new RangeInt(0, 3)));

            SetOffset(rig, 650);
            yield return null;

            Assert.That(rig.View.Virtualizer.Range, Is.EqualTo(new IndexRange(0, 10)));
            Assert.That(rig.View.VisibleRange, Is.EqualTo(new RangeInt(6, 4)));
            Assert.That(notifications, Is.EqualTo(2));
        }

        [UnityTest]
        public IEnumerator SameRange_DoesNotRebind()
        {
            var rig = CreateRig();
            rig.View.SetDataSource(Source(Values(100)));
            yield return null;

            SetOffset(rig, 150);
            yield return null;
            var range = rig.View.Virtualizer.Range;
            var binds = TestItem.BoundValues.Count;

            SetOffset(rig, 190);
            yield return null;

            Assert.That(rig.View.Virtualizer.Range, Is.EqualTo(range));
            Assert.That(TestItem.BoundValues.Count, Is.EqualTo(binds));
        }

        [UnityTest]
        public IEnumerator OneLineScroll_HandsLeavingCellToEnteringIndexWithoutToggling()
        {
            var rig = CreateRig(extraLines: 0);
            rig.View.SetDataSource(Source(Values(100)));
            yield return null;

            Assert.That(rig.View.Virtualizer.Range, Is.EqualTo(new IndexRange(0, 3)));
            var leaving = Cell(rig, 0);

            SetOffset(rig, 100);
            yield return null;

            Assert.That(rig.View.Virtualizer.Range, Is.EqualTo(new IndexRange(1, 3)));
            Assert.That(Cell(rig, 3), Is.SameAs(leaving));
            Assert.That(leaving.Data, Is.EqualTo(3));
            Assert.That(leaving.UnbindCount, Is.EqualTo(1));
            Assert.That(rig.View.Pool.CreatedCount, Is.EqualTo(3));
            Assert.That(AllCells(rig).Sum(c => c.DisableCount), Is.EqualTo(0));
        }

        [UnityTest]
        public IEnumerator NewCell_IsInitializedAndBoundBeforeAwake()
        {
            var rig = CreateRig();
            rig.View.SetDataSource(Source(Values(1)));
            yield return null;

            Assert.That(TestItem.Log, Is.EqualTo(new[] { "init", "bind", "awake" }));

            var cell = Cell(rig, 0);
            Assert.That(cell.InitializeCount, Is.EqualTo(1));
            Assert.That(cell.AwakeCount, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator TypeMismatch_ThrowsAndKeepsCurrentState()
        {
            var rig = CreateRig();
            var source = Source(Values(100));
            rig.View.SetDataSource(source);
            yield return null;

            SetOffset(rig, 250);
            yield return null;
            var range = rig.View.Virtualizer.Range;

            Assert.Throws<ArgumentException>(() =>
                rig.View.SetDataSource(new ScrollDataSource<string, TestTextItem>(new List<string> { "a" })));

            Assert.That(rig.View.DataSource, Is.SameAs(source));
            Assert.That(ActiveCells(rig).All(c => c.IsBound), Is.True);

            yield return null;

            Assert.That(rig.View.Virtualizer.Range, Is.EqualTo(range));
            Assert.That(rig.Content.anchoredPosition.y, Is.EqualTo(250f));
        }

        [UnityTest]
        public IEnumerator LastSourceInSameFrame_IsTheOnlyOneBound()
        {
            var rig = CreateRig();
            rig.View.SetDataSource(Source(Values(100, 1000)));
            rig.View.SetDataSource(Source(Values(100, 2000)));
            yield return null;

            Assert.That(TestItem.BoundValues, Is.Not.Empty);
            Assert.That(TestItem.BoundValues, Is.All.GreaterThanOrEqualTo(2000));
        }

        [UnityTest]
        public IEnumerator Reenable_ThenNewSourceInSameFrame_BindsOnlyNewSource()
        {
            var rig = CreateRig();
            rig.View.SetDataSource(Source(Values(100, 1000)));
            yield return null;

            rig.Root.gameObject.SetActive(false);
            TestItem.BoundValues.Clear();

            // UIManager 가 풀에서 꺼낸 UI 를 켜고, 이어서 OnOpened 에서 새 데이터를 넣는 순서다.
            rig.Root.gameObject.SetActive(true);
            rig.View.SetDataSource(Source(Values(100, 2000)));
            yield return null;

            Assert.That(TestItem.BoundValues, Is.Not.Empty);
            Assert.That(TestItem.BoundValues, Is.All.GreaterThanOrEqualTo(2000));
        }

        [UnityTest]
        public IEnumerator Disable_UnbindsWithoutTouchingHierarchy_AndEnableRestores()
        {
            var rig = CreateRig();
            rig.View.SetDataSource(Source(Values(100)));
            yield return null;

            SetOffset(rig, 250);
            yield return null;

            var cells = ActiveCells(rig).ToList();
            var data = cells.Select(c => c.Data).ToList();

            rig.Root.gameObject.SetActive(false);

            Assert.That(cells.All(c => !c.IsBound), Is.True);
            Assert.That(cells.All(c => c.transform.parent == rig.Content && c.gameObject.activeSelf), Is.True);

            rig.Root.gameObject.SetActive(true);
            yield return null;

            Assert.That(ActiveCells(rig).Select(c => c.Data), Is.EqualTo(data));
            Assert.That(ActiveCells(rig).All(c => c.IsBound), Is.True);
            Assert.That(rig.Content.anchoredPosition.y, Is.EqualTo(250f));
            AssertBindingBalance(rig);
        }

        [UnityTest]
        public IEnumerator StaleBindingVersion_IsRejectedAfterRebindAndDestroy()
        {
            var rig = CreateRig();
            rig.View.SetDataSource(Source(Values(100)));
            yield return null;

            var cell = Cell(rig, 0);
            var version = cell.Context.BindingVersion;
            Assert.That(cell.IsCurrentBinding(version), Is.True);

            rig.View.RefreshItem(0);
            Assert.That(cell.IsCurrentBinding(version), Is.False);
            var refreshed = cell.Context.BindingVersion;
            Assert.That(cell.IsCurrentBinding(refreshed), Is.True);

            SetOffset(rig, 2000);
            yield return null;
            Assert.That(cell.IsCurrentBinding(refreshed), Is.False);

            var visible = Cell(rig, 20);
            var visibleVersion = visible.Context.BindingVersion;
            Object.Destroy(rig.Root.gameObject);
            yield return null;

            Assert.That(visible.IsCurrentBinding(visibleVersion), Is.False);
        }

        [UnityTest]
        public IEnumerator ScrollToIndex_MovesAlignsAndClamps()
        {
            var rig = CreateRig();
            rig.View.SetDataSource(Source(Values(100)));
            yield return null;

            rig.View.ScrollToIndex(50);
            yield return null;
            Assert.That(rig.Content.anchoredPosition.y, Is.EqualTo(5000f));
            Assert.That(Cell(rig, 50).Data, Is.EqualTo(50));

            rig.View.ScrollToIndex(10, ScrollAlignment.Center);
            yield return null;
            Assert.That(rig.Content.anchoredPosition.y, Is.EqualTo(900f));

            rig.View.ScrollToIndex(99);
            yield return null;
            Assert.That(rig.Content.anchoredPosition.y, Is.EqualTo(9700f));

            Assert.Throws<ArgumentOutOfRangeException>(() => rig.View.ScrollToIndex(100));
            Assert.Throws<ArgumentOutOfRangeException>(() => rig.View.ScrollToIndex(-1));
            Assert.Throws<ArgumentOutOfRangeException>(() => rig.View.RefreshItem(100));
        }

        [UnityTest]
        public IEnumerator ReloadAfterShrink_ClampsOffsetAndRebinds()
        {
            var rig = CreateRig();
            var values = Values(100);
            rig.View.SetDataSource(Source(values));
            yield return null;

            rig.View.ScrollToIndex(99);
            yield return null;

            values.RemoveRange(5, 95);
            rig.View.Reload();
            yield return null;

            // 5 개 × 100 = 500, 최대 오프셋 200. 뷰 [200, 500) 은 2~4 줄, 앞 여유 1 줄.
            Assert.That(rig.Content.sizeDelta.y, Is.EqualTo(500f));
            Assert.That(rig.Content.anchoredPosition.y, Is.EqualTo(200f));
            Assert.That(rig.View.Virtualizer.Range, Is.EqualTo(new IndexRange(1, 4)));
            Assert.That(ActiveCells(rig).Select(c => c.Data), Is.EqualTo(new[] { 1, 2, 3, 4 }));
            AssertBindingBalance(rig);
        }

        [UnityTest]
        public IEnumerator CountChangeWithoutReload_IsReportedOnceAndStopsUpdates()
        {
            var rig = CreateRig();
            var values = Values(100);
            rig.View.SetDataSource(Source(values));
            yield return null;

            values.RemoveRange(50, 50);
            LogAssert.Expect(LogType.Error, new Regex("Reload"));

            SetOffset(rig, 6000);
            yield return null;
            SetOffset(rig, 7000);
            yield return null;

            Assert.That(rig.View.Virtualizer.Range, Is.EqualTo(new IndexRange(0, 4)));
            LogAssert.NoUnexpectedReceived();

            rig.View.Reload();
            yield return null;

            Assert.That(rig.View.Virtualizer.Range.End, Is.EqualTo(50));
        }

        [UnityTest]
        public IEnumerator BindException_HidesOnlyThatCell()
        {
            TestItem.ThrowOnBind = data => data == 1;
            var rig = CreateRig();

            LogAssert.Expect(LogType.Exception, new Regex("test bind failure"));
            rig.View.SetDataSource(Source(Values(100)));
            yield return null;

            var failed = Cell(rig, 1);
            Assert.That(failed.IsBound, Is.False);
            Assert.That(failed.gameObject.activeSelf, Is.False);
            Assert.That(failed.UnbindCount, Is.EqualTo(1));
            Assert.That(Cell(rig, 0).IsBound, Is.True);
            Assert.That(Cell(rig, 2).IsBound, Is.True);
            AssertBindingBalance(rig);
        }

        [UnityTest]
        public IEnumerator ViewCallsInsideBindHook_AreRejected()
        {
            var rig = CreateRig();
            InvalidOperationException caught = null;
            TestItem.OnBindHook = (item, data) =>
            {
                if (data != 0)
                    return;

                try
                {
                    rig.View.Reload();
                }
                catch (InvalidOperationException e)
                {
                    caught = e;
                }
            };

            rig.View.SetDataSource(Source(Values(100)));
            yield return null;

            Assert.That(caught, Is.Not.Null);
            Assert.That(Cell(rig, 0).IsBound, Is.True);
        }

        [UnityTest]
        public IEnumerator Drag_DefersMoveUntilRelease_ButKeepsDataFresh()
        {
            var rig = CreateRig();
            var values = Values(100);
            rig.View.SetDataSource(Source(values));
            yield return null;

            var pointer = new PointerEventData(null) { button = PointerEventData.InputButton.Left };
            ((IBeginDragHandler)rig.View).OnBeginDrag(pointer);
            Assert.That(rig.View.IsDragging, Is.True);

            rig.View.ScrollToIndex(50);
            values[0] = 777;
            rig.View.Reload();
            yield return null;

            // 드래그 중에는 위치를 옮기지 않지만 데이터는 바로 다시 바인딩한다.
            Assert.That(rig.Content.anchoredPosition.y, Is.EqualTo(0f));
            Assert.That(Cell(rig, 0).Data, Is.EqualTo(777));

            ((IEndDragHandler)rig.View).OnEndDrag(pointer);
            yield return null;

            Assert.That(rig.Content.anchoredPosition.y, Is.EqualTo(5000f));
        }

        [UnityTest]
        public IEnumerator HorizontalGrid_PlacesCellsAlongRows()
        {
            var rig = CreateRig(
                RectTransform.Axis.Horizontal, viewport: new Vector2(300, 100), cellSize: new Vector2(80, 40),
                spacing: new Vector2(10, 5), padding: new RectOffset(3, 0, 7, 0), fixedCount: 2);
            rig.View.SetDataSource(Source(Values(10)));
            yield return null;

            Assert.That(rig.ScrollRect.horizontal, Is.True);
            Assert.That(rig.ScrollRect.vertical, Is.False);
            Assert.That(rig.Content.sizeDelta, Is.EqualTo(new Vector2(3 + 5 * 80 + 4 * 10, 7 + 2 * 40 + 5)));

            // 3 번은 1 번 열의 1 번 행이다.
            var rect = Cell(rig, 3).RectTransform;
            Assert.That(rect.anchoredPosition, Is.EqualTo(new Vector2(3 + 90, -(7 + 45))));
            Assert.That(rect.sizeDelta, Is.EqualTo(new Vector2(80, 40)));
        }

        [UnityTest]
        public IEnumerator Clear_ReturnsCellsToPoolAndResetsContent()
        {
            var rig = CreateRig();
            rig.View.SetDataSource(Source(Values(100)));
            yield return null;

            SetOffset(rig, 1000);
            yield return null;
            var created = rig.View.Pool.CreatedCount;
            var cells = ActiveCells(rig).ToList();

            rig.View.Clear();

            Assert.That(cells.All(c => !c.IsBound), Is.True);
            Assert.That(rig.View.DataSource, Is.Null);

            yield return null;

            Assert.That(rig.View.Virtualizer.Range.IsEmpty, Is.True);
            Assert.That(AllCells(rig).All(c => !c.gameObject.activeSelf), Is.True);
            Assert.That(rig.View.Pool.CreatedCount, Is.EqualTo(created));
            Assert.That(rig.View.Pool.InactiveCount, Is.EqualTo(created));
            Assert.That(rig.Content.anchoredPosition.y, Is.EqualTo(0f));
            Assert.That(rig.Content.sizeDelta.y, Is.EqualTo(0f));
        }

        [UnityTest]
        public IEnumerator Destroy_UnbindsEveryCell()
        {
            var rig = CreateRig();
            rig.View.SetDataSource(Source(Values(100)));
            yield return null;

            SetOffset(rig, 1000);
            yield return null;

            var cells = AllCells(rig);
            Object.Destroy(rig.Root.gameObject);
            yield return null;

            Assert.That(cells.All(c => c == null), Is.True);
            Assert.That(cells.All(c => !c.IsBound && c.BindCount == c.UnbindCount), Is.True);
        }

        [UnityTest]
        public IEnumerator ZeroViewport_WaitsForLayoutAndKeepsPendingMove()
        {
            var rig = CreateRig(viewport: new Vector2(300, 0));
            rig.View.SetDataSource(Source(Values(100)));
            rig.View.ScrollToIndex(20);
            yield return null;

            Assert.That(rig.View.Pool.CreatedCount, Is.EqualTo(0));
            Assert.That(rig.Content.anchoredPosition.y, Is.EqualTo(0f));

            rig.Root.sizeDelta = new Vector2(300, 300);
            yield return null;

            Assert.That(rig.Content.anchoredPosition.y, Is.EqualTo(2000f));
            Assert.That(rig.View.Virtualizer.Range.Contains(20), Is.True);
        }

        [UnityTest]
        public IEnumerator PrefabWithCanvas_IsRejectedAtSetUp()
        {
            var template = CreateTemplate<TestItem>();
            NewRect("Nested", template.transform).gameObject.AddComponent<Canvas>();
            var rig = CreateRig(template: template);

            Assert.Throws<InvalidOperationException>(() => rig.View.SetDataSource(Source(Values(10))));
            Assert.That(rig.View.DataSource, Is.Null);

            // 소스 없이 남은 뷰도 매 프레임 설정을 검사하며, 같은 오류는 한 번만 찍는다.
            LogAssert.Expect(LogType.Error, new Regex("Canvas"));
            yield return null;
            yield return null;

            Assert.That(rig.View.Pool, Is.Null);
        }

        [UnityTest]
        public IEnumerator SteadyScroll_DoesNotAllocateAfterWarmUp()
        {
            var rig = CreateRig(template: CreateTemplate<LeanItem>());
            rig.View.SetDataSource(new ScrollDataSource<int, LeanItem>(Values(1000)));
            yield return null;

            // 전 구간을 한 번 훑어 풀과 내부 목록의 용량을 채운다.
            for (var y = 0f; y <= 99_700f; y += 250f)
            {
                SetOffset(rig, y);
                rig.View.Refresh();
            }

            Assert.That(() =>
            {
                for (var y = 99_700f; y >= 0f; y -= 250f)
                {
                    SetOffset(rig, y);
                    rig.View.Refresh();
                }
            }, UnityEngine.TestTools.Constraints.Is.Not.AllocatingGCMemory());
        }

        private Rig CreateRig(
            RectTransform.Axis axis = RectTransform.Axis.Vertical,
            Vector2? viewport = null,
            Vector2? cellSize = null,
            Vector2 spacing = default,
            RectOffset padding = null,
            int fixedCount = 1,
            int extraLines = 1,
            ScrollItem template = null)
        {
            var canvasObject = Spawn("Canvas");
            canvasObject.AddComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;

            var root = NewRect("Scroll", canvasObject.transform);
            root.anchorMin = root.anchorMax = root.pivot = new Vector2(0.5f, 0.5f);
            root.sizeDelta = viewport ?? new Vector2(300, 300);

            var viewportRect = NewRect("Viewport", root);
            viewportRect.anchorMin = Vector2.zero;
            viewportRect.anchorMax = Vector2.one;
            viewportRect.offsetMin = Vector2.zero;
            viewportRect.offsetMax = Vector2.zero;
            viewportRect.pivot = new Vector2(0f, 1f);

            var content = NewRect("Content", viewportRect);

            var view = root.gameObject.AddComponent<RecyclableScrollView>();
            var scrollRect = root.GetComponent<ScrollRect>();
            scrollRect.viewport = viewportRect;
            scrollRect.content = content;
            scrollRect.inertia = false;

            view.Configure(template != null ? template : _template, axis, cellSize ?? new Vector2(100, 100),
                spacing, padding, fixedCount, extraLines);

            return new Rig { View = view, ScrollRect = scrollRect, Root = root, Content = content };
        }

        private T CreateTemplate<T>() where T : ScrollItem
        {
            var rect = NewRect(typeof(T).Name, _templates.transform);
            return rect.gameObject.AddComponent<T>();
        }

        private GameObject Spawn(string name)
        {
            var go = new GameObject(name);
            _spawned.Add(go);
            return go;
        }

        private static RectTransform NewRect(string name, Transform parent)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            return rect;
        }

        private static List<int> Values(int count, int start = 0) => Enumerable.Range(start, count).ToList();

        private static ScrollDataSource<int, TestItem> Source(List<int> values) => new(values);

        private static void SetOffset(Rig rig, float y) => rig.Content.anchoredPosition = new Vector2(0f, y);

        private static TestItem Cell(Rig rig, int index) => (TestItem)rig.View.Virtualizer.GetCell(index);

        private static IEnumerable<TestItem> ActiveCells(Rig rig)
        {
            var range = rig.View.Virtualizer.Range;
            for (var i = range.Start; i < range.End; i++)
                yield return Cell(rig, i);
        }

        private static TestItem[] AllCells(Rig rig) => rig.Content.GetComponentsInChildren<TestItem>(true);

        private static void AssertBindingBalance(Rig rig)
        {
            foreach (var cell in AllCells(rig))
                Assert.That(cell.BindCount - cell.UnbindCount, Is.EqualTo(cell.IsBound ? 1 : 0), cell.name);
        }
    }
}
