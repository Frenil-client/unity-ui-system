using System.Collections.Generic;

namespace UISystem
{
    /// <summary>
    /// 스택 순서에서 표시·입력·가림과 Dim 주인을 계산한다. Unity 오브젝트 없이 테스트할 수 있게 매니저에서 떼어 냈다.
    /// 위에서부터 내려가며 HideBelow 아래는 숨기고, 입력을 막는 UI(Dim 사용 또는 HideBelow) 아래는 입력과 가림 통지를 준다.
    /// Dim 은 반투명이 겹쳐 짙어지지 않도록 보이는 것 중 최상단 하나에만 깐다.
    /// </summary>
    internal static class UIStackState
    {
        public readonly struct Entry
        {
            public readonly bool UseDim;
            public readonly bool HideBelow;

            /// <summary>열기·닫기 연출 중. 자기 입력만 막고 아래 차단과 Dim 은 그대로 유지한다.</summary>
            public readonly bool Transitioning;

            public Entry(bool useDim, bool hideBelow, bool transitioning)
            {
                UseDim = useDim;
                HideBelow = hideBelow;
                Transitioning = transitioning;
            }
        }

        public readonly struct Result
        {
            public readonly bool Visible;
            public readonly bool InputAllowed;
            public readonly bool Covered;

            public Result(bool visible, bool inputAllowed, bool covered)
            {
                Visible = visible;
                InputAllowed = inputAllowed;
                Covered = covered;
            }
        }

        /// <param name="entries">아래에서 위 순서.</param>
        /// <param name="results">entries 와 같은 인덱스에 결과를 쓴다. 길이가 entries 이상이어야 한다.</param>
        /// <returns>Dim 을 깔 엔트리 인덱스. 없으면 -1.</returns>
        public static int Compute(IReadOnlyList<Entry> entries, Result[] results)
        {
            var hidden = false;
            var blocked = false;
            var dimOwner = -1;

            for (var i = entries.Count - 1; i >= 0; i--)
            {
                var entry = entries[i];
                var visible = !hidden;

                results[i] = new Result(visible, visible && !blocked && !entry.Transitioning, blocked);

                if (dimOwner < 0 && visible && entry.UseDim)
                    dimOwner = i;

                if (entry.HideBelow)
                    hidden = true;

                if (entry.UseDim || entry.HideBelow)
                    blocked = true;
            }

            return dimOwner;
        }
    }
}
