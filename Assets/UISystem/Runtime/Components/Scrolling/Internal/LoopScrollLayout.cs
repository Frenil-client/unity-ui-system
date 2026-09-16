using System;

namespace UISystem
{
    /// <summary>
    /// 순환 리스트의 배치 계산. Unity 오브젝트 없이 수치만 다룬다.
    /// 끝이 없는 한 줄 목록을 원점 기준 상대 인덱스로 다룬다. 상대 인덱스 r 의 셀은 주축 [r * Stride, r * Stride + CellMain) 을 차지하고,
    /// offset 은 원점에서 뷰포트 시작까지의 주축 거리다. 논리 표시 인덱스는 원점 + r 이고 데이터 인덱스는 그것을 개수로 나눈 양의 나머지다.
    /// </summary>
    /// <remarks>
    /// 상대 인덱스와 offset 은 뷰가 원점을 옮겨 작게 유지한다. 원점과 더하는 long 산술의 넘침 검사는 뷰가 맡는다.
    /// </remarks>
    internal sealed class LoopScrollLayout : IScrollLayout
    {
        public int ItemCount { get; private set; }
        public double CellMain { get; private set; } = 1;
        public double CellCross { get; private set; } = 1;
        public double SpacingMain { get; private set; }
        public double PaddingCrossStart { get; private set; }
        public double PaddingCrossEnd { get; private set; }

        public double Stride => CellMain + SpacingMain;
        public double ContentCross => PaddingCrossStart + CellCross + PaddingCrossEnd;

        /// <summary>끝이 없어 Content 주축 길이는 의미가 없다. 셀 하나 길이를 쓴다.</summary>
        public double ContentMain => CellMain;

        public void Configure(
            int itemCount, double cellMain, double cellCross, double spacingMain,
            double paddingCrossStart, double paddingCrossEnd)
        {
            if (itemCount < 0)
                throw new ArgumentOutOfRangeException(nameof(itemCount));
            if (!(cellMain > 0) || !(cellCross > 0))
                throw new ArgumentOutOfRangeException(nameof(cellMain), "셀 크기는 양수여야 한다.");
            if (!(spacingMain >= 0))
                throw new ArgumentOutOfRangeException(nameof(spacingMain), "간격은 음수일 수 없다.");
            if (!(paddingCrossStart >= 0) || !(paddingCrossEnd >= 0))
                throw new ArgumentOutOfRangeException(nameof(paddingCrossStart), "패딩은 음수일 수 없다.");

            ItemCount = itemCount;
            CellMain = cellMain;
            CellCross = cellCross;
            SpacingMain = spacingMain;
            PaddingCrossStart = paddingCrossStart;
            PaddingCrossEnd = paddingCrossEnd;
        }

        /// <summary>표시 인덱스의 데이터 인덱스. 음수는 뒤에서부터 감긴다.</summary>
        public static int ToDataIndex(long displayIndex, int count)
        {
            if (count <= 0)
                throw new ArgumentOutOfRangeException(nameof(count));

            var remainder = displayIndex % count;
            return (int)(remainder < 0 ? remainder + count : remainder);
        }

        /// <summary>origin + relative 의 데이터 인덱스. 합을 직접 구하지 않아 long 끝값 근처에서도 넘치지 않는다.</summary>
        public static int ToDataIndex(long origin, long relative, int count)
            => (int)((ToDataIndex(origin, count) + (long)ToDataIndex(relative, count)) % count);

        /// <summary>뷰포트와 겹치는 상대 인덱스 구간. 경계에 딱 닿기만 한 셀과 간격만 걸친 경우는 넣지 않는다.</summary>
        public IndexRange GetVisibleRange(double offset, double viewportMain) => GetRange(offset, viewportMain, 0);

        /// <summary>보이는 셀 앞뒤로 extraCells 개를 더한 구간. 실제로 셀을 만들어 둘 범위다.</summary>
        public IndexRange GetRealizedRange(double offset, double viewportMain, int extraCells)
            => GetRange(offset, viewportMain, extraCells);

        /// <summary>한 번에 만들 셀 수가 max 이하인지. 셀이 지나치게 작거나 여유 셀이 커서 int 구간을 넘는 설정을 거른다.</summary>
        public bool FitsRealized(double viewportMain, int extraCells, int max)
            => viewportMain / Stride + 2.0 + 2.0 * extraCells <= max;

        private IndexRange GetRange(double offset, double viewportMain, int extraCells)
        {
            if (ItemCount == 0 || !(viewportMain > 0) || double.IsNaN(offset) || double.IsInfinity(offset))
                return default;

            // 셀 r 은 [r * Stride, 그 + CellMain) 을 차지한다. 끝이 offset 보다 뒤인 첫 셀과 시작이 뷰 끝보다 앞인 마지막 셀을 구한다.
            var first = (long)Math.Floor((offset - CellMain) / Stride) + 1;
            var last = (long)Math.Ceiling((offset + viewportMain) / Stride) - 1;
            if (first > last)
                return default;

            first -= extraCells;
            last += extraCells;
            return new IndexRange((int)first, (int)(last - first + 1));
        }

        /// <summary>상대 인덱스 셀 앞쪽 모서리의 주축 좌표.</summary>
        public double GetMainPosition(long relative) => relative * Stride;

        public void GetItemPosition(int index, out double main, out double cross)
        {
            main = GetMainPosition(index);
            cross = PaddingCrossStart;
        }

        /// <summary>셀 앞쪽 모서리에서 alignment 위치에 맞출 때 offset 에 더하는 값.</summary>
        public double GetAlignment(ScrollAlignment alignment, double viewportMain) => alignment switch
        {
            ScrollAlignment.Center => CellMain * 0.5 - viewportMain * 0.5,
            ScrollAlignment.End => CellMain - viewportMain,
            _ => 0,
        };

        /// <summary>
        /// 현재 offset 에서 가장 가까운, dataIndex 를 표시하는 상대 인덱스. 거리는 alignment 를 적용한 목표 offset 기준이며
        /// 동률이면 증가 방향을 고른다.
        /// </summary>
        public long GetNearestRelative(long origin, int dataIndex, ScrollAlignment alignment, double offset, double viewportMain)
        {
            if ((uint)dataIndex >= (uint)ItemCount)
                throw new ArgumentOutOfRangeException(nameof(dataIndex));

            // 이 상대 위치에 목표 셀이 오면 정렬이 맞는다. 셀 간격이 일정해 칸 수 거리가 곧 픽셀 거리다.
            var exact = (offset - GetAlignment(alignment, viewportMain)) / Stride;
            var floor = (long)Math.Floor(exact);

            // floor 칸이 표시하는 데이터에서 목표 데이터까지 뒤로 몇 칸인지.
            var back = (ToDataIndex(origin, floor, ItemCount) - dataIndex + ItemCount) % ItemCount;
            var lower = floor - back;
            var upper = lower + ItemCount;

            return upper - exact <= exact - lower ? upper : lower;
        }

        /// <summary>offset 이 속한 칸(셀과 뒤따르는 간격)의 상대 인덱스와 그 칸 안의 픽셀 위치.</summary>
        public long GetAnchor(double offset, out double pixel)
        {
            var relative = (long)Math.Floor(offset / Stride);
            pixel = offset - relative * Stride;
            return relative;
        }
    }
}
