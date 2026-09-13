using System.Collections.Generic;
using UnityEngine;

namespace UISystem.Samples
{
    /// <summary>
    /// 샘플용 게임 데이터. 패키지 타입을 상속하지 않는 평범한 클래스다.
    /// Id 가 영구 식별자이고, 목록 인덱스는 정렬·추가로 바뀐다.
    /// </summary>
    public sealed class SampleItemData
    {
        public readonly int Id;
        public readonly string Name;
        public readonly Color Color;
        public readonly int Count;

        public SampleItemData(int id, int count)
        {
            Id = id;
            Name = $"아이템 {id:0000}";
            Color = Color.HSVToRGB(id * 0.618034f % 1f, 0.55f, 0.95f);
            Count = count;
        }

        public static List<SampleItemData> CreateList(int count)
        {
            var items = new List<SampleItemData>(count);
            for (var id = 0; id < count; id++)
                items.Add(new SampleItemData(id, id * 7 % 99 + 1));
            return items;
        }
    }
}
