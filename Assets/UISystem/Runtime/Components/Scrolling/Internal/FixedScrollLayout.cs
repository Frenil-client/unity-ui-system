using System;

namespace UISystem
{
    /// <summary>[Start, Start + Count) 의 연속 인덱스 구간. 비어 있으면 default 로 둔다.</summary>
    internal readonly struct IndexRange : IEquatable<IndexRange>
    {
        public readonly int Start;
        public readonly int Count;

        public IndexRange(int start, int count)
        {
            Start = start;
            Count = count;
        }

        public int End => Start + Count;
        public bool IsEmpty => Count <= 0;

        public bool Contains(int index) => index >= Start && index < End;

        public bool Equals(IndexRange other) => Start == other.Start && Count == other.Count;
        public override bool Equals(object obj) => obj is IndexRange other && Equals(other);
        public override int GetHashCode() => unchecked(Start * 397) ^ Count;
        public override string ToString() => $"[{Start}, {End})";
    }

    /// <summary>
    /// 고정 크기 셀의 줄 배치 계산. Unity 오브젝트 없이 수치만 다룬다.
    /// 스크롤 방향을 주축(main), 그 수직을 교차축(cross)이라 부르고, 한 줄에 PerLine 개가 놓인다.
    /// 수직 스크롤이면 줄은 행이고 PerLine 은 열 수, 수평이면 줄은 열이고 PerLine 은 행 수다.
    /// offset 은 콘텐츠 시작에서 뷰포트 시작까지의 주축 거리다.
    /// </summary>
    /// <remarks>
    /// 중간 계산은 double 이지만 최종 RectTransform 좌표는 float 이다. 총 길이가 커지면 좌표 정밀도가 먼저 떨어진다.
    /// </remarks>
    internal sealed class FixedScrollLayout : IScrollLayout
    {
        public int ItemCount { get; private set; }
        public int PerLine { get; private set; } = 1;
        public int LineCount { get; private set; }

        public double CellMain { get; private set; } = 1;
        public double CellCross { get; private set; } = 1;
        public double SpacingMain { get; private set; }
        public double SpacingCross { get; private set; }
        public double PaddingStart { get; private set; }
        public double PaddingEnd { get; private set; }
        public double PaddingCrossStart { get; private set; }
        public double PaddingCrossEnd { get; private set; }

        public double ContentMain { get; private set; }
        public double ContentCross { get; private set; }

        public double Stride => CellMain + SpacingMain;

        public void Configure(
            int itemCount, int perLine,
            double cellMain, double cellCross,
            double spacingMain, double spacingCross,
            double paddingStart, double paddingEnd,
            double paddingCrossStart, double paddingCrossEnd)
        {
            if (itemCount < 0)
                throw new ArgumentOutOfRangeException(nameof(itemCount));
            if (perLine < 1)
                throw new ArgumentOutOfRangeException(nameof(perLine));
            if (!(cellMain > 0) || !(cellCross > 0))
                throw new ArgumentOutOfRangeException(nameof(cellMain), "셀 크기는 양수여야 한다.");
            if (!(spacingMain >= 0) || !(spacingCross >= 0))
                throw new ArgumentOutOfRangeException(nameof(spacingMain), "간격은 음수일 수 없다.");
            if (!(paddingStart >= 0) || !(paddingEnd >= 0) || !(paddingCrossStart >= 0) || !(paddingCrossEnd >= 0))
                throw new ArgumentOutOfRangeException(nameof(paddingStart), "패딩은 음수일 수 없다.");

            ItemCount = itemCount;
            PerLine = perLine;
            CellMain = cellMain;
            CellCross = cellCross;
            SpacingMain = spacingMain;
            SpacingCross = spacingCross;
            PaddingStart = paddingStart;
            PaddingEnd = paddingEnd;
            PaddingCrossStart = paddingCrossStart;
            PaddingCrossEnd = paddingCrossEnd;

            LineCount = itemCount == 0 ? 0 : (itemCount - 1) / perLine + 1;

            var lines = LineCount == 0 ? 0 : LineCount * cellMain + (LineCount - 1) * spacingMain;
            ContentMain = paddingStart + lines + paddingEnd;
            ContentCross = paddingCrossStart + perLine * cellCross + (perLine - 1) * spacingCross + paddingCrossEnd;
        }

        public double GetMaxOffset(double viewportMain) => Math.Max(0, ContentMain - viewportMain);

        /// <summary>Elastic 오버스크롤로 범위를 벗어난 offset 을 유효 범위로 제한한다. 범위 계산에만 쓴다.</summary>
        public double ClampOffset(double offset, double viewportMain)
        {
            if (double.IsNaN(offset) || offset < 0)
                return 0;

            var max = GetMaxOffset(viewportMain);
            return offset > max ? max : offset;
        }

        /// <summary>뷰포트와 겹치는 줄 구간. 경계에 딱 닿기만 한 줄은 넣지 않는다.</summary>
        public IndexRange GetVisibleLines(double offset, double viewportMain)
        {
            if (LineCount == 0 || !(viewportMain > 0))
                return default;

            var viewStart = ClampOffset(offset, viewportMain);
            var viewEnd = viewStart + viewportMain;

            // 줄 i 는 [PaddingStart + i * Stride, 그 + CellMain) 을 차지한다.
            // 끝이 viewStart 보다 뒤인 첫 줄과, 시작이 viewEnd 보다 앞인 마지막 줄을 구한다.
            var first = (long)Math.Floor((viewStart - PaddingStart - CellMain) / Stride) + 1;
            var last = (long)Math.Ceiling((viewEnd - PaddingStart) / Stride) - 1;

            if (first < 0)
                first = 0;
            if (last > LineCount - 1)
                last = LineCount - 1;
            if (first > last)
                return default;

            return new IndexRange((int)first, (int)(last - first + 1));
        }

        /// <summary>뷰포트와 겹치는 항목 구간. 여유 줄은 넣지 않는다. 마지막 줄이 덜 찼으면 항목 수에서 끊는다.</summary>
        public IndexRange GetVisibleRange(double offset, double viewportMain)
            => LinesToItems(GetVisibleLines(offset, viewportMain), 0);

        /// <summary>보이는 줄 앞뒤로 extraLines 줄을 더한 항목 구간. 실제로 셀을 만들어 둘 범위다.</summary>
        public IndexRange GetRealizedRange(double offset, double viewportMain, int extraLines)
            => LinesToItems(GetVisibleLines(offset, viewportMain), extraLines);

        private IndexRange LinesToItems(IndexRange lines, int extraLines)
        {
            if (lines.IsEmpty)
                return default;

            var firstLine = Math.Max(0L, (long)lines.Start - extraLines);
            var lastLine = Math.Min(LineCount - 1L, lines.End - 1L + extraLines);

            var start = firstLine * PerLine;
            var end = Math.Min((lastLine + 1) * PerLine, ItemCount);
            return new IndexRange((int)start, (int)(end - start));
        }

        /// <summary>항목 앞쪽 모서리의 콘텐츠 기준 좌표. 둘 다 시작점에서 안쪽으로 증가한다.</summary>
        public void GetItemPosition(int index, out double main, out double cross)
        {
            var line = index / PerLine;
            var slot = index % PerLine;
            main = PaddingStart + line * Stride;
            cross = PaddingCrossStart + slot * (CellCross + SpacingCross);
        }

        /// <summary>줄의 첫 항목이 뷰포트 시작에 오는 offset. 기준 항목을 유지할 때 픽셀 위치의 기준이 된다.</summary>
        public double GetLineOffset(int index) => PaddingStart + index / PerLine * Stride;

        public bool FitsRealized(double viewportMain, int extraLines, int max)
            => viewportMain / Stride + 2.0 + 2.0 * extraLines * PerLine <= max;

        /// <summary>index 를 alignment 위치에 두는 offset. 스크롤 범위를 넘으면 끝에 맞춘다.</summary>
        public double GetScrollOffset(int index, ScrollAlignment alignment, double viewportMain)
        {
            var lineStart = PaddingStart + (index / PerLine) * Stride;

            var offset = alignment switch
            {
                ScrollAlignment.Center => lineStart + CellMain * 0.5 - viewportMain * 0.5,
                ScrollAlignment.End => lineStart + CellMain + PaddingEnd - viewportMain,
                _ => lineStart - PaddingStart,
            };

            return ClampOffset(offset, viewportMain);
        }
    }
}
