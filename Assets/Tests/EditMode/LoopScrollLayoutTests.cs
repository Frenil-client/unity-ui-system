using System.Numerics;
using NUnit.Framework;

namespace UISystem.Tests
{
    /// <summary>기본 구성: 항목 10 개, 셀 100, 간격 0, 뷰포트 300.</summary>
    public sealed class LoopScrollLayoutTests
    {
        private static LoopScrollLayout Layout(int count = 10, double cellMain = 100, double spacing = 0)
        {
            var layout = new LoopScrollLayout();
            layout.Configure(count, cellMain, 50, spacing, 0, 0);
            return layout;
        }

        private static int BigMod(BigInteger value, int count) => (int)(((value % count) + count) % count);

        [TestCase(0L, 5, 0)]
        [TestCase(4L, 5, 4)]
        [TestCase(5L, 5, 0)]
        [TestCase(-1L, 5, 4)]
        [TestCase(-5L, 5, 0)]
        [TestCase(-6L, 5, 4)]
        public void ToDataIndex_WrapsNegativeDisplayIndexes(long display, int count, int expected)
        {
            Assert.That(LoopScrollLayout.ToDataIndex(display, count), Is.EqualTo(expected));
        }

        [Test]
        public void ToDataIndex_NearLongLimits_MatchesExactModulo()
        {
            Assert.That(LoopScrollLayout.ToDataIndex(long.MinValue, 7), Is.EqualTo(BigMod(long.MinValue, 7)));
            Assert.That(LoopScrollLayout.ToDataIndex(long.MaxValue, 7), Is.EqualTo(BigMod(long.MaxValue, 7)));

            // 합이 long 을 넘어도 원점과 상대 인덱스를 따로 나눠 구한다.
            Assert.That(LoopScrollLayout.ToDataIndex(long.MaxValue, 5, 7),
                Is.EqualTo(BigMod(new BigInteger(long.MaxValue) + 5, 7)));
            Assert.That(LoopScrollLayout.ToDataIndex(long.MinValue, -3, 7),
                Is.EqualTo(BigMod(new BigInteger(long.MinValue) - 3, 7)));
        }

        [Test]
        public void Ranges_ExtendInBothDirectionsWithoutClamping()
        {
            var layout = Layout();

            Assert.That(layout.GetVisibleRange(0, 300), Is.EqualTo(new IndexRange(0, 3)));
            Assert.That(layout.GetRealizedRange(0, 300, 1), Is.EqualTo(new IndexRange(-1, 5)));

            // 뷰 [-250, 50) 은 -3 ~ 0 번 셀과 겹친다.
            Assert.That(layout.GetVisibleRange(-250, 300), Is.EqualTo(new IndexRange(-3, 4)));
        }

        [Test]
        public void ViewInsideSpacingGap_HasNoVisibleCell()
        {
            // 셀 [0, 100) 뒤 간격 [100, 120). 뷰 [110, 115) 는 어느 셀과도 겹치지 않는다.
            var layout = Layout(spacing: 20);

            Assert.That(layout.GetVisibleRange(110, 5).IsEmpty, Is.True);
        }

        [Test]
        public void EmptyList_HasNoRange()
        {
            var layout = Layout(count: 0);

            Assert.That(layout.GetRealizedRange(0, 300, 3).IsEmpty, Is.True);
        }

        [Test]
        public void Nearest_PicksCloserRepeat_AndTiesTowardIncrease()
        {
            var layout = Layout();

            // 9 번은 -1 칸(-100)이 9 칸(900)보다 가깝다.
            Assert.That(layout.GetNearestRelative(0, 9, ScrollAlignment.Start, 0, 300), Is.EqualTo(-1));

            // 5 번은 -5 칸과 5 칸이 같은 거리라 증가 방향을 고른다.
            Assert.That(layout.GetNearestRelative(0, 5, ScrollAlignment.Start, 0, 300), Is.EqualTo(5));

            // 원점이 3 이면 상대 2 칸이 데이터 5 번이다.
            Assert.That(layout.GetNearestRelative(3, 5, ScrollAlignment.Start, 0, 300), Is.EqualTo(2));
        }

        [Test]
        public void Nearest_AppliesAlignmentBeforeMeasuringDistance()
        {
            var layout = Layout();

            // Center 정렬 보정은 50 - 150 = -100. offset 0 에서 0 번을 가운데 두려면 상대 0 칸, offset -100 이다.
            var relative = layout.GetNearestRelative(0, 0, ScrollAlignment.Center, 0, 300);

            Assert.That(relative, Is.EqualTo(0));
            Assert.That(layout.GetMainPosition(relative) + layout.GetAlignment(ScrollAlignment.Center, 300), Is.EqualTo(-100));
        }

        [Test]
        public void Nearest_WithSingleItem_IsAdjacentCell()
        {
            var layout = Layout(count: 1);

            Assert.That(layout.GetNearestRelative(0, 0, ScrollAlignment.Start, 40, 300), Is.EqualTo(0));
            Assert.That(layout.GetNearestRelative(0, 0, ScrollAlignment.Start, 60, 300), Is.EqualTo(1));
        }

        [Test]
        public void Anchor_SplitsOffsetIntoCellAndPixel()
        {
            var layout = Layout(spacing: 20);

            Assert.That(layout.GetAnchor(250, out var pixel), Is.EqualTo(2));
            Assert.That(pixel, Is.EqualTo(10));

            Assert.That(layout.GetAnchor(-30, out pixel), Is.EqualTo(-1));
            Assert.That(pixel, Is.EqualTo(90));
        }

        [Test]
        public void FitsRealized_RejectsTinyCellsAndHugeExtraCounts()
        {
            Assert.That(Layout().FitsRealized(300, 2, RecyclableScrollView.MaxRealizedCells), Is.True);
            Assert.That(Layout(cellMain: 0.001).FitsRealized(300, 0, RecyclableScrollView.MaxRealizedCells), Is.False);
            Assert.That(Layout().FitsRealized(300, int.MaxValue, RecyclableScrollView.MaxRealizedCells), Is.False);
        }
    }
}
