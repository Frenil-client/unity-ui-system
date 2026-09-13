using System;
using UnityEngine;

namespace UISystem
{
    /// <summary>
    /// 재사용 스크롤의 셀 베이스. 바인딩 수명과 세대 번호는 여기서 관리하고,
    /// 소비 프로젝트는 <see cref="ScrollItem{T}"/> 를 상속해 훅만 채운다.
    /// 인스턴스는 풀링되어 여러 데이터를 번갈아 표시하므로 선택·장착 같은 상태의 원본이 되면 안 된다.
    /// </summary>
    /// <remarks>
    /// 스크롤 뷰가 만든 셀은 꺼진 채로 바인딩을 마친 뒤 켜진다. 그래서 첫 OnBind 가 Awake 보다 먼저 온다.
    /// UI 참조 캐시는 Awake 가 아닌 <see cref="OnInitialize"/> 에서 하고, OnBind 는 활성 상태에 기대지 않는다.
    /// 꺼진 셀에서는 코루틴을 시작할 수 없다.
    /// </remarks>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RectTransform))]
    public abstract class ScrollItem : UIElement
    {
        private RectTransform _rect;
        private bool _initialized;
        private int _bindingVersion;

        public RectTransform RectTransform
        {
            get
            {
                EnsureInitialized();
                return _rect;
            }
        }

        /// <summary>데이터가 바인딩되어 있는지. OnUnbind 가 도는 동안에는 이미 false 다.</summary>
        public bool IsBound { get; private set; }

        /// <summary>현재 바인딩의 자리 정보. 바인딩되지 않았으면 default 다.</summary>
        public ScrollItemContext Context { get; private set; }

        /// <summary>
        /// version 이 지금 바인딩의 세대인지. 해제·재바인딩·파괴 뒤에는 false 가 된다.
        /// 늦게 도착한 비동기 결과는 이 검사를 통과한 뒤에만 UI 에 반영한다.
        /// </summary>
        public bool IsCurrentBinding(int version) => IsBound && version == _bindingVersion;

        /// <summary>첫 바인딩 전에 한 번 불린다. 이때 셀은 꺼져 있을 수 있다.</summary>
        protected virtual void OnInitialize() { }

        /// <summary>파생 클래스에서 재정의하면 base.OnDestroy() 를 호출해야 한다.</summary>
        protected virtual void OnDestroy() => Unbind();

        internal void EnsureInitialized()
        {
            if (_initialized)
                return;

            _initialized = true;
            _rect = (RectTransform)transform;
            OnInitialize();
        }

        /// <summary>새 세대를 발급하고 바인딩 상태로 들어간다. 이전 바인딩은 먼저 해제되어 있어야 한다.</summary>
        private protected ScrollItemContext BeginBinding(in ScrollItemContext context)
        {
            IsBound = true;
            _bindingVersion++;
            Context = context.WithBindingVersion(_bindingVersion);
            return Context;
        }

        /// <summary>
        /// 바인딩을 해제한다. 스크롤 뷰와 재바인딩 경로만 부르며, 이미 해제된 셀에서는 아무 일도 하지 않는다.
        /// 세대를 먼저 무효화하고 훅을 부르므로 해제 도중 끝나는 비동기 요청도 이전 바인딩으로 취급된다.
        /// 훅의 예외는 기록만 하고 삼킨다. 뷰가 셀 목록을 도는 도중이라 여기서 끊기면 목록과 풀이 어긋난다.
        /// </summary>
        internal void Unbind()
        {
            if (!IsBound)
                return;

            IsBound = false;
            _bindingVersion++;

            try
            {
                InvokeUnbind();
            }
            catch (Exception e)
            {
                Debug.LogException(e, this);
            }
            finally
            {
                Context = default;
                ClearData();
            }
        }

        // 외부 어셈블리가 이 클래스를 직접 상속하지 못하게 막는 역할도 한다. 셀은 ScrollItem<T> 로만 만든다.
        private protected abstract void InvokeUnbind();
        private protected abstract void ClearData();
    }

    /// <summary>
    /// T 를 표시하는 셀. 제네릭 클래스는 컴포넌트로 붙일 수 없으므로 구체 클래스를 만들어 쓴다.
    /// <code>public sealed class InventorySlot : ScrollItem&lt;ItemData&gt; { ... }</code>
    /// </summary>
    public abstract class ScrollItem<T> : ScrollItem
    {
        /// <summary>현재 바인딩된 데이터. OnUnbind 안에서는 이전 데이터가 아직 남아 있어 구독 해제에 쓸 수 있다.</summary>
        public T Data { get; private set; }

        /// <summary>
        /// 데이터를 바인딩한다. 이미 바인딩되어 있으면 이전 바인딩을 먼저 해제한다.
        /// OnBind 가 예외를 던지면 해제 상태로 되돌린 뒤 다시 던진다.
        /// </summary>
        public void Bind(T data, ScrollItemContext context)
        {
            EnsureInitialized();
            Unbind();

            Data = data;
            var bound = BeginBinding(context);

            try
            {
                OnBind(data, bound);
            }
            catch
            {
                Unbind();
                throw;
            }
        }

        /// <summary>텍스트·아이콘·선택 표시 등을 현재 데이터로 설정한다. 셀이 꺼져 있을 수 있다.</summary>
        protected abstract void OnBind(T data, ScrollItemContext context);

        /// <summary>데이터별 구독과 임시 표시 상태를 정리한다. 영구 리스너는 여기서 떼지 않는다.</summary>
        protected virtual void OnUnbind() { }

        private protected override void InvokeUnbind() => OnUnbind();

        private protected override void ClearData() => Data = default;
    }
}
