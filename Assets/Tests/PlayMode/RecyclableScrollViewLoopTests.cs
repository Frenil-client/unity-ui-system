using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.TestTools.Constraints;
using UnityEngine.UI;
using Is = NUnit.Framework.Is;
using Object = UnityEngine.Object;
using Vector2 = UnityEngine.Vector2;
using Vector3 = UnityEngine.Vector3;

namespace UISystem.Tests
{
    /// <summary>
    /// Loop 를 켠 같은 컴포넌트의 동작. 기본 구성은 뷰포트 300x300, 셀 100x100, 간격·패딩 0, 수직 리스트, 여유 1 줄이다.
    /// offset 은 Content.y 이고 원점 기준 상대 인덱스 r 의 셀은 [r * 100, r * 100 + 100) 을 차지한다.
    /// </summary>
    public sealed class RecyclableScrollViewLoopTests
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
        public IEnumerator RepeatsDataInBothDirections()
        {
            var rig = CreateRig();
            rig.View.SetDataSource(Source(Values(5)));
            yield return null;

            Assert.That(rig.View.Virtualizer.Range, Is.EqualTo(new IndexRange(-1, 5)));
            Assert.That(ActiveCells(rig).Select(c => c.Data), Is.EqualTo(new[] { 4, 0, 1, 2, 3 }));
            Assert.That(ActiveCells(rig).Select(c => c.Context.DisplayIndex), Is.EqualTo(new long[] { -1, 0, 1, 2, 3 }));
            Assert.That(rig.View.VisibleDisplayRange, Is.EqualTo(new ScrollDisplayRange(0, 3)));
            Assert.That(rig.View.ToDataIndex(-6), Is.EqualTo(4));
            Assert.That(rig.ScrollRect.movementType, Is.EqualTo(ScrollRect.MovementType.Unrestricted));
        }

        [UnityTest]
        public IEnumerator SingleItem_FillsViewportWithSameData()
        {
            var rig = CreateRig();
            rig.View.SetDataSource(Source(Values(1)));
            yield return null;

            Assert.That(rig.View.CreatedCellCount, Is.EqualTo(5));
            Assert.That(ActiveCells(rig).All(c => c.IsBound && c.Data == 0), Is.True);
            Assert.That(ActiveCells(rig).Select(c => c.Context.DisplayIndex).Distinct().Count(), Is.EqualTo(5));
        }

        [UnityTest]
        public IEnumerator EmptyList_HasNoCells()
        {
            var rig = CreateRig();
            rig.View.SetDataSource(Source(Values(0)));
            yield return null;

            Assert.That(rig.View.Virtualizer.Range.IsEmpty, Is.True);
            Assert.That(rig.View.VisibleDisplayRange.IsEmpty, Is.True);
            Assert.That(rig.View.ToDataIndex(3), Is.EqualTo(-1));
        }

        [UnityTest]
        public IEnumerator Recenter_KeepsCellsBindingsAndScreenPositions()
        {
            var rig = CreateRig();
            var notifications = 0;
            rig.View.VisibleRangeChanged += () => notifications++;
            rig.View.SetDataSource(Source(Values(10)));
            yield return null;

            SetOffset(rig, 250);
            yield return null;

            var cells = ActiveCells(rig).ToList();
            var displays = cells.Select(c => c.Context.DisplayIndex).ToList();
            var positions = cells.Select(c => c.RectTransform.position).ToList();
            var binds = cells.Sum(c => c.BindCount);
            var visible = rig.View.VisibleDisplayRange;
            var notified = notifications;

            // 250 이 보정 거리 200 을 넘어 원점이 2 칸 옮겨 가고 offset 은 50 이 된다.
            rig.View.RecenterDistance = 200;
            yield return null;

            Assert.That(rig.View.Origin, Is.EqualTo(2));
            Assert.That(GetOffset(rig), Is.EqualTo(50f).Within(0.001f));
            Assert.That(ActiveCells(rig), Is.EqualTo(cells));
            Assert.That(ActiveCells(rig).Select(c => c.Context.DisplayIndex), Is.EqualTo(displays));
            Assert.That(cells.Sum(c => c.BindCount), Is.EqualTo(binds), "보정만으로 다시 바인딩하지 않는다");
            for (var i = 0; i < cells.Count; i++)
                Assert.That(Vector3.Distance(cells[i].RectTransform.position, positions[i]), Is.LessThan(0.01f));
            Assert.That(rig.View.VisibleDisplayRange, Is.EqualTo(visible));
            Assert.That(notifications, Is.EqualTo(notified), "보정만으로 범위 알림을 보내지 않는다");
        }

        [UnityTest]
        public IEnumerator Recenter_WaitsForDragToEnd_AndKeepsDragContinuity()
        {
            var rig = CreateRig();
            rig.View.SetDataSource(Source(Values(10)));
            yield return null;

            SetOffset(rig, 250);
            yield return null;

            var pointer = Pointer(new Vector2(400, 300));
            rig.ScrollRect.OnBeginDrag(pointer);
            ((IBeginDragHandler)rig.View).OnBeginDrag(pointer);

            rig.View.RecenterDistance = 200;
            yield return null;

            // 드래그 이동량은 화면 크기를 넘지 않아 좌표가 커지지 않는다. 손을 뗄 때까지 원점을 옮기지 않는다.
            Assert.That(rig.View.Origin, Is.EqualTo(0));
            Assert.That(GetOffset(rig), Is.EqualTo(250f));

            pointer.position += new Vector2(0, 30);
            rig.ScrollRect.OnDrag(pointer);
            Assert.That(GetOffset(rig), Is.EqualTo(280f).Within(0.01f));

            ((IEndDragHandler)rig.View).OnEndDrag(pointer);
            rig.ScrollRect.OnEndDrag(pointer);
            yield return null;

            Assert.That(rig.View.Origin, Is.EqualTo(2));
            Assert.That(GetOffset(rig), Is.EqualTo(80f).Within(0.01f));
        }

        [UnityTest]
        public IEnumerator Recenter_SyncsPreviousPosition_SoNextDragHasNoVelocitySpike()
        {
            var rig = CreateRig();
            rig.ScrollRect.inertia = true;
            rig.View.SetDataSource(Source(Values(10)));
            yield return null;

            SetOffset(rig, 250);
            yield return null;

            rig.View.RecenterDistance = 200;
            yield return null;
            Assert.That(GetOffset(rig), Is.EqualTo(50f).Within(0.001f));

            // 이전 위치를 맞추지 않으면 다음 프레임 드래그 속도에 이동량 -200 이 통째로 들어간다.
            var pointer = Pointer(new Vector2(400, 300));
            rig.ScrollRect.OnBeginDrag(pointer);
            ((IBeginDragHandler)rig.View).OnBeginDrag(pointer);
            yield return null;

            Assert.That(Mathf.Abs(rig.ScrollRect.velocity.y), Is.LessThan(1f));

            ((IEndDragHandler)rig.View).OnEndDrag(pointer);
            rig.ScrollRect.OnEndDrag(pointer);
        }

        [UnityTest]
        public IEnumerator ScrollToIndex_PicksNearestRepeat_AndTiesTowardIncrease()
        {
            var rig = CreateRig();
            rig.View.SetDataSource(Source(Values(10)));
            yield return null;

            rig.View.ScrollToIndex(9);
            yield return null;
            Assert.That(GetOffset(rig), Is.EqualTo(-100f));
            Assert.That(Cell(rig, -1).Data, Is.EqualTo(9));
            Assert.That(rig.View.VisibleDisplayRange.Start, Is.EqualTo(-1));

            rig.View.ScrollToIndex(0);
            yield return null;
            Assert.That(GetOffset(rig), Is.EqualTo(0f));

            rig.View.ScrollToIndex(5);
            yield return null;
            Assert.That(GetOffset(rig), Is.EqualTo(500f), "-500 과 500 이 같은 거리라 증가 방향");

            rig.View.ScrollToIndex(5, ScrollAlignment.Center);
            yield return null;
            Assert.That(GetOffset(rig), Is.EqualTo(400f));
            Assert.That(rig.View.Origin, Is.EqualTo(0));

            Assert.Throws<ArgumentOutOfRangeException>(() => rig.View.ScrollToIndex(10));
            Assert.Throws<ArgumentOutOfRangeException>(() => rig.View.RefreshItem(-1));
        }

        [UnityTest]
        public IEnumerator FarTarget_MovesOriginInsteadOfContent()
        {
            var rig = CreateRig();
            rig.View.SetDataSource(Source(Values(1000)));
            yield return null;

            rig.View.ScrollToIndex(500);
            yield return null;

            Assert.That(rig.View.Origin, Is.EqualTo(500));
            Assert.That(GetOffset(rig), Is.EqualTo(0f));
            Assert.That(Cell(rig, 0).Data, Is.EqualTo(500));
            Assert.That(Cell(rig, 0).Context.DisplayIndex, Is.EqualTo(500));
            Assert.That(rig.View.VisibleDisplayRange, Is.EqualTo(new ScrollDisplayRange(500, 3)));
        }

        [UnityTest]
        public IEnumerator RefreshItem_RebindsEveryActiveCellShowingThatData()
        {
            var rig = CreateRig();
            rig.View.SetDataSource(Source(Values(2)));
            yield return null;

            var cells = ActiveCells(rig).ToList();
            Assert.That(cells.Select(c => c.Data), Is.EqualTo(new[] { 1, 0, 1, 0, 1 }));
            var before = cells.Select(c => c.BindCount).ToList();

            rig.View.RefreshItem(1);

            for (var i = 0; i < cells.Count; i++)
                Assert.That(cells[i].BindCount - before[i], Is.EqualTo(cells[i].Data == 1 ? 1 : 0));
        }

        [UnityTest]
        public IEnumerator ReloadShrink_KeepsClampedAnchorItemAndPixel()
        {
            var rig = CreateRig();
            var values = Values(10);
            rig.View.SetDataSource(Source(values));
            yield return null;

            // 뷰포트 시작 830 은 8 번 칸의 30 픽셀 지점이다.
            SetOffset(rig, 830);
            yield return null;

            values.RemoveRange(3, 7);
            rig.View.Reload();
            yield return null;

            // 8 번은 없어져 마지막 2 번으로 맞춘다.
            Assert.That(rig.View.Origin, Is.EqualTo(2));
            Assert.That(GetOffset(rig), Is.EqualTo(30f).Within(0.001f));
            Assert.That(Cell(rig, 0).Data, Is.EqualTo(2));
            Assert.That(rig.View.VisibleDisplayRange.Start, Is.EqualTo(2));
            AssertBindingBalance(rig);
        }

        [UnityTest]
        public IEnumerator ReloadGrow_KeepsAnchorItem_AndSameCountKeepsOffset()
        {
            var rig = CreateRig();
            var values = Values(10);
            rig.View.SetDataSource(Source(values));
            yield return null;

            SetOffset(rig, 330);
            yield return null;

            values.AddRange(Values(5, 10));
            rig.View.Reload();
            yield return null;

            Assert.That(rig.View.Origin, Is.EqualTo(3));
            Assert.That(GetOffset(rig), Is.EqualTo(30f).Within(0.001f));
            Assert.That(Cell(rig, 0).Data, Is.EqualTo(3));

            values[3] = 333;
            rig.View.Reload();
            yield return null;

            Assert.That(rig.View.Origin, Is.EqualTo(3));
            Assert.That(GetOffset(rig), Is.EqualTo(30f).Within(0.001f));
            Assert.That(Cell(rig, 0).Data, Is.EqualTo(333));
        }

        [UnityTest]
        public IEnumerator ReloadToEmptyAndBack_StartsFromOrigin()
        {
            var rig = CreateRig();
            var values = Values(10);
            rig.View.SetDataSource(Source(values));
            yield return null;

            SetOffset(rig, 830);
            yield return null;

            values.Clear();
            rig.View.Reload();
            yield return null;

            Assert.That(rig.View.Virtualizer.Range.IsEmpty, Is.True);
            Assert.That(rig.View.Origin, Is.EqualTo(0));
            Assert.That(GetOffset(rig), Is.EqualTo(0f));

            values.AddRange(Values(5));
            rig.View.Reload();
            yield return null;

            Assert.That(rig.View.Origin, Is.EqualTo(0));
            Assert.That(GetOffset(rig), Is.EqualTo(0f));
            Assert.That(Cell(rig, -1).Data, Is.EqualTo(4));
        }

        [UnityTest]
        public IEnumerator ReloadDuringDrag_RebindsInPlaceWithoutMovingContent()
        {
            var rig = CreateRig();
            var values = Values(10);
            rig.View.SetDataSource(Source(values));
            yield return null;

            SetOffset(rig, 830);
            yield return null;

            var pointer = Pointer(Vector2.zero);
            ((IBeginDragHandler)rig.View).OnBeginDrag(pointer);

            values.RemoveRange(3, 7);
            rig.View.Reload();
            yield return null;

            Assert.That(GetOffset(rig), Is.EqualTo(830f));
            Assert.That(rig.View.Origin, Is.EqualTo(0));
            Assert.That(Cell(rig, 8).Data, Is.EqualTo(2), "8 % 3");

            ((IEndDragHandler)rig.View).OnEndDrag(pointer);
            yield return null;

            // 손을 뗀 뒤에도 기준 항목을 다시 잡지 않는다. 좌표도 보정 거리 안이라 원점은 그대로다.
            Assert.That(GetOffset(rig), Is.EqualTo(830f));
            Assert.That(rig.View.Origin, Is.EqualTo(0));
            Assert.That(Cell(rig, 8).Data, Is.EqualTo(2));
        }

        [UnityTest]
        public IEnumerator OriginOverflow_RenumbersWithoutMovingContent()
        {
            var rig = CreateRig();
            var notifications = 0;
            rig.View.VisibleRangeChanged += () => notifications++;
            rig.View.SetDataSource(Source(Values(7)));
            yield return null;

            SetOffset(rig, 40);
            yield return null;

            var cells = ActiveCells(rig).ToList();
            var binds = cells.Select(c => c.BindCount).ToList();
            var notified = notifications;

            // 원점 + 여유 셀 끝(5) 이 long 을 넘는다.
            const long oldOrigin = long.MaxValue - 1;
            rig.View.Origin = oldOrigin;
            yield return null;

            var expected = (long)(new BigInteger(oldOrigin) % 7);
            Assert.That(rig.View.Origin, Is.EqualTo(expected));
            Assert.That(GetOffset(rig), Is.EqualTo(40f));

            var range = rig.View.Virtualizer.Range;
            for (var relative = range.Start; relative < range.End; relative++)
            {
                var cell = Cell(rig, relative);
                Assert.That(cell.Data, Is.EqualTo(BigMod(new BigInteger(oldOrigin) + relative, 7)));
                Assert.That(cell.Context.DisplayIndex, Is.EqualTo(expected + relative));
            }

            Assert.That(cells.Select((c, i) => c.BindCount > binds[i]).All(changed => changed), Is.True, "표시 인덱스가 바뀌어 모두 다시 바인딩");
            Assert.That(notifications, Is.GreaterThan(notified));
        }

        [UnityTest]
        public IEnumerator RecenterAtLongEdge_RecoversAndKeepsDataContinuity()
        {
            var rig = CreateRig();
            rig.View.SetDataSource(Source(Values(7)));
            yield return null;

            const long oldOrigin = long.MaxValue - 10;
            rig.View.Origin = oldOrigin;
            yield return null;

            // 원점 + 50 이 long 을 넘는다.
            SetOffset(rig, 5000);
            yield return null;

            Assert.That(rig.View.Origin, Is.EqualTo(BigMod(oldOrigin, 7) + 50));
            Assert.That(GetOffset(rig), Is.EqualTo(0f).Within(0.001f));
            Assert.That(Cell(rig, 0).Data, Is.EqualTo(BigMod(new BigInteger(oldOrigin) + 50, 7)));
        }

        [UnityTest]
        public IEnumerator Horizontal_PlacesCellsAlongXWithCrossPadding()
        {
            var rig = CreateRig(
                axis: RectTransform.Axis.Horizontal, viewport: new Vector2(300, 100), cellSize: new Vector2(80, 40),
                spacing: new Vector2(10, 0), padding: new RectOffset(0, 0, 7, 0));
            rig.View.SetDataSource(Source(Values(10)));
            yield return null;

            Assert.That(rig.ScrollRect.horizontal, Is.True);
            Assert.That(rig.ScrollRect.vertical, Is.False);
            Assert.That(Cell(rig, 1).RectTransform.anchoredPosition, Is.EqualTo(new Vector2(90, -7)));

            // 9 번은 -1 칸(-90)이 가깝다. 수평 offset 은 -Content.x 다.
            rig.View.ScrollToIndex(9);
            yield return null;
            Assert.That(rig.Content.anchoredPosition.x, Is.EqualTo(90f));
            Assert.That(Cell(rig, -1).Data, Is.EqualTo(9));
        }

        [UnityTest]
        public IEnumerator DisableEnable_RestoresOriginOffsetAndData()
        {
            var rig = CreateRig();
            rig.View.SetDataSource(Source(Values(10)));
            yield return null;

            SetOffset(rig, 5030);
            yield return null;
            Assert.That(rig.View.Origin, Is.EqualTo(50));

            var data = ActiveCells(rig).Select(c => c.Data).ToList();
            rig.Root.gameObject.SetActive(false);
            Assert.That(ActiveCells(rig).All(c => !c.IsBound), Is.True);

            rig.Root.gameObject.SetActive(true);
            yield return null;

            Assert.That(rig.View.Origin, Is.EqualTo(50));
            Assert.That(GetOffset(rig), Is.EqualTo(30f).Within(0.001f));
            Assert.That(ActiveCells(rig).Select(c => c.Data), Is.EqualTo(data));
            AssertBindingBalance(rig);
        }

        [UnityTest]
        public IEnumerator SetDataSource_ReturnsToDisplayIndexZero()
        {
            var rig = CreateRig();
            rig.View.SetDataSource(Source(Values(1000)));
            yield return null;

            rig.View.ScrollToIndex(500);
            yield return null;
            Assert.That(rig.View.Origin, Is.EqualTo(500));

            rig.View.SetDataSource(Source(Values(20, 100)));
            yield return null;

            Assert.That(rig.View.Origin, Is.EqualTo(0));
            Assert.That(GetOffset(rig), Is.EqualTo(0f));
            Assert.That(Cell(rig, 0).Data, Is.EqualTo(100));
        }

        [UnityTest]
        public IEnumerator VisibleRange_ThrowsWhileLooping_ButDisplayRangeWorksInBothModes()
        {
            var rig = CreateRig();
            rig.View.SetDataSource(Source(Values(10)));
            yield return null;

            Assert.Throws<InvalidOperationException>(() => _ = rig.View.VisibleRange);
            Assert.That(rig.View.VisibleDisplayRange, Is.EqualTo(new ScrollDisplayRange(0, 3)));

            rig.View.Loop = false;
            yield return null;

            Assert.That(rig.View.VisibleRange, Is.EqualTo(new RangeInt(0, 3)));
            Assert.That(rig.View.VisibleDisplayRange, Is.EqualTo(new ScrollDisplayRange(0, 3)));
        }

        [UnityTest]
        public IEnumerator ToggleLoop_KeepsAnchorItemInBothDirections()
        {
            var rig = CreateRig(loop: false);
            rig.View.SetDataSource(Source(Values(10)));
            yield return null;

            // 유한 모드에서 3 번 항목의 30 픽셀 지점.
            SetOffset(rig, 330);
            yield return null;

            rig.View.Loop = true;
            yield return null;

            Assert.That(rig.View.IsLoopApplied, Is.True);
            Assert.That(rig.View.Origin, Is.EqualTo(3));
            Assert.That(GetOffset(rig), Is.EqualTo(30f).Within(0.001f));
            Assert.That(Cell(rig, 0).Data, Is.EqualTo(3));
            Assert.That(Cell(rig, -1).Data, Is.EqualTo(2));

            rig.View.Loop = false;
            yield return null;

            Assert.That(rig.View.IsLoopApplied, Is.False);
            Assert.That(rig.View.Origin, Is.EqualTo(0));
            Assert.That(GetOffset(rig), Is.EqualTo(330f).Within(0.001f));
            Assert.That(Cell(rig, 3).Data, Is.EqualTo(3));
            AssertBindingBalance(rig);
        }

        [UnityTest]
        public IEnumerator ToggleLoop_DuringDrag_IsDeferredUntilRelease()
        {
            var rig = CreateRig(loop: false);
            rig.View.SetDataSource(Source(Values(10)));
            yield return null;

            SetOffset(rig, 330);
            yield return null;

            var pointer = Pointer(Vector2.zero);
            ((IBeginDragHandler)rig.View).OnBeginDrag(pointer);

            rig.View.Loop = true;
            yield return null;

            Assert.That(rig.View.IsLoopApplied, Is.False, "드래그 중에는 모드를 바꾸지 않는다");
            Assert.That(GetOffset(rig), Is.EqualTo(330f));

            ((IEndDragHandler)rig.View).OnEndDrag(pointer);
            yield return null;

            Assert.That(rig.View.IsLoopApplied, Is.True);
            Assert.That(rig.View.Origin, Is.EqualTo(3));
            Assert.That(GetOffset(rig), Is.EqualTo(30f).Within(0.001f));
        }

        [UnityTest]
        public IEnumerator LoopOverridesMovementAndScrollbar_AndRestoresThemWhenTurnedOff()
        {
            var rig = CreateRig(loop: false);
            var scrollbar = NewRect("Scrollbar", rig.Root).gameObject.AddComponent<Scrollbar>();
            rig.ScrollRect.movementType = ScrollRect.MovementType.Elastic;
            rig.ScrollRect.verticalScrollbar = scrollbar;

            rig.View.SetDataSource(Source(Values(10)));
            yield return null;
            Assert.That(rig.ScrollRect.movementType, Is.EqualTo(ScrollRect.MovementType.Elastic));

            rig.View.Loop = true;
            yield return null;

            Assert.That(rig.ScrollRect.movementType, Is.EqualTo(ScrollRect.MovementType.Unrestricted));
            Assert.That(rig.ScrollRect.verticalScrollbar, Is.Null);

            rig.View.Loop = false;
            yield return null;

            Assert.That(rig.ScrollRect.movementType, Is.EqualTo(ScrollRect.MovementType.Elastic));
            Assert.That(rig.ScrollRect.verticalScrollbar, Is.SameAs(scrollbar));
        }

        [UnityTest]
        public IEnumerator LoopWithGrid_IsRejected()
        {
            var rig = CreateRig(fixedCount: 2);

            Assert.Throws<InvalidOperationException>(() => rig.View.SetDataSource(Source(Values(10))));

            LogAssert.Expect(LogType.Error, new Regex("한 줄 리스트"));
            yield return null;
        }

        [UnityTest]
        public IEnumerator SteadyScrollWithRecenter_DoesNotAllocateAfterWarmUp()
        {
            var rig = CreateRig(template: CreateTemplate<LeanItem>());
            rig.View.SetDataSource(new ScrollDataSource<int, LeanItem>(Values(1000)));
            yield return null;

            rig.View.RecenterDistance = 1000;

            // 앞뒤로 한 번씩 훑어 풀과 내부 목록의 용량을 채운다. 130 씩 움직여 몇 걸음마다 원점을 옮긴다.
            Sweep(rig, 400, 130f);
            Sweep(rig, 400, -130f);

            Assert.That(() =>
            {
                Sweep(rig, 400, 130f);
                Sweep(rig, 400, -130f);
            }, UnityEngine.TestTools.Constraints.Is.Not.AllocatingGCMemory());

            Assert.That(Math.Abs(GetOffset(rig)), Is.LessThan(1000f + 130f));
        }

        private static void Sweep(Rig rig, int steps, float delta)
        {
            for (var i = 0; i < steps; i++)
            {
                rig.Content.anchoredPosition += new Vector2(0f, delta);
                rig.View.Refresh();
            }
        }

        private Rig CreateRig(
            bool loop = true,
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
                spacing, padding, fixedCount, extraLines, loop);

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

        private static PointerEventData Pointer(Vector2 position)
            => new(null) { button = PointerEventData.InputButton.Left, position = position };

        private static RectTransform NewRect(string name, Transform parent)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            return rect;
        }

        private static int BigMod(BigInteger value, int count) => (int)(((value % count) + count) % count);

        private static List<int> Values(int count, int start = 0) => Enumerable.Range(start, count).ToList();

        private static ScrollDataSource<int, TestItem> Source(List<int> values) => new(values);

        private static void SetOffset(Rig rig, float y) => rig.Content.anchoredPosition = new Vector2(0f, y);

        private static float GetOffset(Rig rig) => rig.Content.anchoredPosition.y;

        private static TestItem Cell(Rig rig, int relative) => (TestItem)rig.View.Virtualizer.GetCell(relative);

        private static IEnumerable<TestItem> ActiveCells(Rig rig)
        {
            var range = rig.View.Virtualizer.Range;
            for (var i = range.Start; i < range.End; i++)
                yield return Cell(rig, i);
        }

        private static void AssertBindingBalance(Rig rig)
        {
            foreach (var cell in rig.Content.GetComponentsInChildren<TestItem>(true))
                Assert.That(cell.BindCount - cell.UnbindCount, Is.EqualTo(cell.IsBound ? 1 : 0), cell.name);
        }
    }
}
