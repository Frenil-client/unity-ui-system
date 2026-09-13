using System;
using NUnit.Framework;

namespace UISystem.Tests
{
    public sealed class FixedScrollLayoutTests
    {
        private static FixedScrollLayout Layout(
            int count, int perLine = 1,
            double cellMain = 100, double cellCross = 100,
            double spacingMain = 0, double spacingCross = 0,
            double padStart = 0, double padEnd = 0,
            double padCrossStart = 0, double padCrossEnd = 0)
        {
            var layout = new FixedScrollLayout();
            layout.Configure(count, perLine, cellMain, cellCross, spacingMain, spacingCross,
                padStart, padEnd, padCrossStart, padCrossEnd);
            return layout;
        }

        [Test]
        public void EmptyList_HasOnlyPaddingAndNoRange()
        {
            var layout = Layout(0, padStart: 5, padEnd: 7);

            Assert.That(layout.LineCount, Is.EqualTo(0));
            Assert.That(layout.ContentMain, Is.EqualTo(12));
            Assert.That(layout.GetRealizedRange(0, 300, 2).IsEmpty, Is.True);
        }

        [Test]
        public void SingleItem_ContentIsPaddingPlusCell()
        {
            var layout = Layout(1, padStart: 5, padEnd: 7);

            Assert.That(layout.ContentMain, Is.EqualTo(112));
            Assert.That(layout.GetRealizedRange(0, 300, 2), Is.EqualTo(new IndexRange(0, 1)));
        }

        [Test]
        public void ContentMain_HasSpacingOnlyBetweenLines()
        {
            var layout = Layout(10, spacingMain: 10, padStart: 5, padEnd: 5);

            Assert.That(layout.ContentMain, Is.EqualTo(5 + 10 * 100 + 9 * 10 + 5));
        }

        [Test]
        public void Grid_CountsIncompleteLastLine()
        {
            var layout = Layout(7, perLine: 3, cellCross: 50, spacingCross: 4, padCrossStart: 2, padCrossEnd: 3);

            Assert.That(layout.LineCount, Is.EqualTo(3));
            Assert.That(layout.ContentCross, Is.EqualTo(2 + 3 * 50 + 2 * 4 + 3));
            Assert.That(layout.GetRealizedRange(0, 1000, 1), Is.EqualTo(new IndexRange(0, 7)));
        }

        [Test]
        public void FewerItemsThanViewport_RealizesAll()
        {
            var layout = Layout(2);

            Assert.That(layout.GetRealizedRange(0, 1000, 3), Is.EqualTo(new IndexRange(0, 2)));
            Assert.That(layout.GetMaxOffset(1000), Is.EqualTo(0));
        }

        [Test]
        public void VisibleLines_AtStart()
        {
            var layout = Layout(100);

            Assert.That(layout.GetVisibleLines(0, 250), Is.EqualTo(new IndexRange(0, 3)));
        }

        [Test]
        public void VisibleLines_ExcludeLinesThatOnlyTouchTheEdge()
        {
            var layout = Layout(100);

            // 뷰 [100, 300): 0 번 줄은 100 에서 끝나고 3 번 줄은 300 에서 시작한다.
            Assert.That(layout.GetVisibleLines(100, 200), Is.EqualTo(new IndexRange(1, 2)));
        }

        [Test]
        public void VisibleLines_EmptyWhenViewportIsInsideSpacing()
        {
            var layout = Layout(100, spacingMain: 20);

            // 0 번 줄은 100 에서 끝나고 1 번 줄은 120 에서 시작한다.
            Assert.That(layout.GetVisibleLines(105, 10).IsEmpty, Is.True);
        }

        [Test]
        public void VisibleLines_ZeroViewportIsEmpty()
        {
            var layout = Layout(100);

            Assert.That(layout.GetVisibleLines(0, 0).IsEmpty, Is.True);
        }

        [Test]
        public void Overscroll_IsClampedToValidRange()
        {
            var layout = Layout(100);
            var max = layout.GetMaxOffset(300);

            Assert.That(layout.GetRealizedRange(-50, 300, 1), Is.EqualTo(layout.GetRealizedRange(0, 300, 1)));
            Assert.That(layout.GetRealizedRange(max + 1e6, 300, 1), Is.EqualTo(layout.GetRealizedRange(max, 300, 1)));
            Assert.That(layout.ClampOffset(double.NaN, 300), Is.EqualTo(0));
        }

        [Test]
        public void ExtraLines_StopAtBothEnds()
        {
            var layout = Layout(100);
            var max = layout.GetMaxOffset(300);

            Assert.That(layout.GetRealizedRange(0, 300, 2).Start, Is.EqualTo(0));
            Assert.That(layout.GetRealizedRange(max, 300, 2).End, Is.EqualTo(100));
        }

        [Test]
        public void RealizedRange_ExtendsVisibleLinesByExtraLines()
        {
            var layout = Layout(100, perLine: 2);

            // 뷰 [150, 450): 1~4 번 줄. 앞뒤로 한 줄씩 더하면 0~5 번 줄, 항목 0~11.
            Assert.That(layout.GetRealizedRange(150, 300, 1), Is.EqualTo(new IndexRange(0, 12)));
        }

        [Test]
        public void VisibleRange_ExcludesExtraLines_AndStopsAtIncompleteLastLine()
        {
            var layout = Layout(10, perLine: 4);

            // 3 줄(0~3, 4~7, 8~9), 콘텐츠 300. 뷰포트 100 이면 최대 오프셋 200, 뷰 [150, 250) 은 1~2 번 줄이다.
            Assert.That(layout.GetVisibleRange(150, 100), Is.EqualTo(new IndexRange(4, 6)));
            Assert.That(layout.GetRealizedRange(150, 100, 1), Is.EqualTo(new IndexRange(0, 10)));
            Assert.That(Layout(0).GetVisibleRange(0, 300).IsEmpty, Is.True);
        }

        [Test]
        public void RealizedCount_IsBoundedByViewportForLargeLists()
        {
            const int perLine = 4;
            const int extra = 2;
            const double viewport = 1000;
            var layout = Layout(10_000, perLine: perLine, spacingMain: 7);

            // 부분적으로 걸친 줄 둘을 포함해 보이는 줄은 ceil(viewport / stride) + 1 을 넘지 않는다.
            var maxLines = (int)Math.Ceiling(viewport / 107) + 1 + extra * 2;
            var max = layout.GetMaxOffset(viewport);

            for (double offset = 0; offset <= max; offset += 37.3)
                Assert.That(layout.GetRealizedRange(offset, viewport, extra).Count, Is.LessThanOrEqualTo(maxLines * perLine));
        }

        [Test]
        public void ItemPosition_InGrid()
        {
            var layout = Layout(10, perLine: 3, cellMain: 50, cellCross: 100,
                spacingMain: 5, spacingCross: 10, padStart: 3, padCrossStart: 7);

            layout.GetItemPosition(4, out var main, out var cross);

            Assert.That(main, Is.EqualTo(3 + 1 * 55));
            Assert.That(cross, Is.EqualTo(7 + 1 * 110));
        }

        [Test]
        public void ScrollOffset_Alignments()
        {
            var layout = Layout(100, padStart: 10, padEnd: 20);
            const double viewport = 300;

            Assert.That(layout.GetScrollOffset(0, ScrollAlignment.Start, viewport), Is.EqualTo(0));
            Assert.That(layout.GetScrollOffset(5, ScrollAlignment.Start, viewport), Is.EqualTo(500));
            Assert.That(layout.GetScrollOffset(10, ScrollAlignment.Center, viewport), Is.EqualTo(10 + 1000 + 50 - 150));
            Assert.That(layout.GetScrollOffset(99, ScrollAlignment.End, viewport), Is.EqualTo(layout.GetMaxOffset(viewport)));
        }

        [Test]
        public void ScrollOffset_IsClampedToScrollRange()
        {
            var layout = Layout(100);

            Assert.That(layout.GetScrollOffset(99, ScrollAlignment.Start, 300), Is.EqualTo(layout.GetMaxOffset(300)));
            Assert.That(layout.GetScrollOffset(0, ScrollAlignment.End, 300), Is.EqualTo(0));
            Assert.That(Layout(2).GetScrollOffset(1, ScrollAlignment.Start, 300), Is.EqualTo(0));
        }

        [Test]
        public void Configure_RejectsInvalidSettings()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => Layout(10, cellMain: 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => Layout(10, cellCross: double.NaN));
            Assert.Throws<ArgumentOutOfRangeException>(() => Layout(10, perLine: 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => Layout(10, spacingMain: -1));
            Assert.Throws<ArgumentOutOfRangeException>(() => Layout(10, padCrossEnd: -1));
            Assert.Throws<ArgumentOutOfRangeException>(() => Layout(-1));
        }
    }
}
