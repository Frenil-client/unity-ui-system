using System;
using System.Collections.Generic;

namespace UISystem.Tests
{
    /// <summary>바인딩 수명을 기록하는 테스트 셀. 정적 기록은 각 테스트의 SetUp 에서 비운다.</summary>
    public sealed class TestItem : ScrollItem<int>
    {
        public static readonly List<string> Log = new();
        public static readonly List<int> BoundValues = new();
        public static Func<int, bool> ThrowOnBind;
        public static Action<TestItem, int> OnBindHook;

        public int InitializeCount;
        public int AwakeCount;
        public int DisableCount;
        public int BindCount;
        public int UnbindCount;

        public static void ResetStatics()
        {
            Log.Clear();
            BoundValues.Clear();
            ThrowOnBind = null;
            OnBindHook = null;
        }

        protected override void OnInitialize()
        {
            InitializeCount++;
            Log.Add("init");
        }

        private void Awake()
        {
            AwakeCount++;
            Log.Add("awake");
        }

        private void OnDisable() => DisableCount++;

        protected override void OnBind(int data, ScrollItemContext context)
        {
            BindCount++;
            BoundValues.Add(data);
            Log.Add("bind");

            OnBindHook?.Invoke(this, data);

            if (ThrowOnBind != null && ThrowOnBind(data))
                throw new InvalidOperationException("test bind failure");
        }

        protected override void OnUnbind() => UnbindCount++;
    }
}
