using System;
using System.Threading;
using UnityEngine;

namespace UISystem.Tests
{
    /// <summary>닫기 연출이 실패하는 팝업. 실패해도 스택에서 빠지는지 본다.</summary>
    public sealed class TestFailingClosePopup : UIPopup
    {
        // 테스트 어셈블리는 InternalsVisibleTo 대상이라 protected internal 그대로 재정의한다.
        protected internal override Awaitable PlayCloseAsync(CancellationToken cancellationToken)
        {
            var source = new AwaitableCompletionSource();
            source.SetException(new InvalidOperationException("close animation failed"));
            return source.Awaitable;
        }
    }
}
