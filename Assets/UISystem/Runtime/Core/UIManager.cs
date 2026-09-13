using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace UISystem
{
    /// <summary>
    /// UI 스택의 단일 진입점. UI 마다 자기 루트 Canvas 를 갖고, 매니저는 그 Canvas 하나의 정렬 번호·표시·입력만 정한다.
    /// 레이어 그룹은 Canvas 없는 정리용 부모라 전역 정렬을 결정하지 않는다. 순서의 원본은 (레이어, 연 순서)다.
    /// </summary>
    public sealed class UIManager : IDisposable
    {
        /// <summary>
        /// 앱에 하나뿐인 인스턴스. UIBootstrap 이 첫 씬보다 먼저 채우고 도메인 리로드 때 되돌린다.
        /// 조립에 실패하면 null 이고, 그 사유는 UIBootstrap 이 이미 로그로 남긴 뒤다.
        /// </summary>
        public static UIManager Instance { get; internal set; }

        private readonly IUIRootProvider _rootProvider;
        private readonly IUIPrefabProvider _prefabProvider;
        private readonly UILayerSettings _layers;
        private UIRenderProfile _profile;
        private readonly UIDim _dim;

        /// <summary>프리팹을 복제하고 풀링된 UI 가 쉬는 꺼진 대기 영역. 여기서 복제하면 Awake 가 열 때까지 미뤄진다.</summary>
        private readonly Transform _inactiveRoot;

        private readonly List<UIBase> _stack = new();
        private readonly HashSet<UIBase> _opening = new();
        private readonly HashSet<UIBase> _closing = new();
        private readonly Dictionary<Type, Stack<UIBase>> _pools = new();
        private readonly List<UIBase> _adoptBuffer = new();
        private readonly List<UIStackState.Entry> _entries = new();
        private UIStackState.Result[] _results = new UIStackState.Result[8];

        private long _openSequence;
        private bool _dimMissingLogged;
        private bool _disposed;

        /// <param name="layers">레이어 정렬 구간과 공통 렌더 설정의 원본.</param>
        /// <param name="dim">UIRoot 아래 두는 공유 반투명 판. 없으면 입력 차단 판 없이 동작한다.</param>
        public UIManager(IUIRootProvider rootProvider, IUIPrefabProvider prefabProvider, UILayerSettings layers, UIDim dim = null)
        {
            _rootProvider = rootProvider ?? throw new ArgumentNullException(nameof(rootProvider));
            _prefabProvider = prefabProvider ?? throw new ArgumentNullException(nameof(prefabProvider));
            _layers = layers != null ? layers : throw new ArgumentNullException(nameof(layers));
            _profile = UIRenderProfile.From(layers);
            _dim = dim;

            ValidateLayers(layers);
            if (_dim != null)
                PrepareDim(_dim);

            var inactiveRoot = new GameObject("[UIInactivePool]");
            inactiveRoot.SetActive(false);
            if (Application.isPlaying)
                Object.DontDestroyOnLoad(inactiveRoot);
            _inactiveRoot = inactiveRoot.transform;

            SceneManager.sceneLoaded += OnSceneLoaded;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
            _layers.Changed += OnLayersChanged;
        }

        [Obsolete("정렬 번호는 레이어 설정으로 계산한다. UILayerSettings 를 받는 생성자를 쓴다.")]
        public UIManager(IUIRootProvider rootProvider, IUIPrefabProvider prefabProvider, SortingOrderAllocator allocator, UIDim dim = null)
            : this(rootProvider, prefabProvider, (allocator ?? throw new ArgumentNullException(nameof(allocator))).Settings, dim)
        {
        }

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            _layers.Changed -= OnLayersChanged;
            _prefabProvider.ReleaseAll();

            if (_inactiveRoot != null)
                DestroyObject(_inactiveRoot.gameObject);
        }

        public int OpenCount => _stack.Count;

        public async Awaitable<T> OpenAsync<T>(CancellationToken cancellationToken = default) where T : UIBase
        {
            if (_disposed)
            {
                Debug.LogError($"[UISystem] 해제된 UIManager 로 '{typeof(T).Name}' 을 열 수 없다.");
                return null;
            }

            var view = await AcquireAsync(typeof(T), cancellationToken);
            if (view == null)
                return null;

            // 로드를 기다리는 동안 매니저가 해제됐다.
            if (_disposed || !AttachToStack(view, SceneManager.GetActiveScene()))
            {
                Discard(view);
                return null;
            }

            var animation = view.PlayOpenAsync(cancellationToken);
            if (animation == null)
                return (T)view;

            // 열리는 동안 자기 입력만 막는다.
            _opening.Add(view);
            RefreshStackState();

            try
            {
                await animation;
            }
            catch
            {
                // 연출 도중 취소되거나 실패하면 열린 적이 없던 상태로 되돌린다.
                // 되감지 않으면 화면에 없는 뷰가 스택과 정렬 구간을 계속 붙잡는다.
                DetachAndRelease(view, UICloseReason.ClosedByService);
                throw;
            }
            finally
            {
                if (_opening.Remove(view) && _stack.Contains(view))
                    RefreshStackState();
            }

            return (T)view;
        }

        /// <summary>
        /// 씬에 미리 배치된 UI 를 스택에 편입시킨다. 프리팹에서 태어나지 않았으므로
        /// 닫혀도 파괴하지 않고 비활성화만 한다.
        /// </summary>
        public void Adopt(UIBase view)
        {
            if (view == null || _stack.Contains(view))
                return;

            var ownerScene = view.gameObject.scene;
            view.MarkSceneOwned();

            if (view is UIScreen && Find<UIScreen>() != null)
            {
                Debug.LogWarning(
                    $"[UISystem] '{ownerScene.name}' 씬의 '{view.GetType().Name}' 을 붙이는데 이미 다른 UIScreen 이 열려 있다. " +
                    "씬마다 하나가 규약이다. 겹친 씬은 Window 를 쓰는 것이 맞다.", view);
            }

            if (!AttachToStack(view, ownerScene))
                Debug.LogError($"[UISystem] 씬에 배치된 '{view.GetType().Name}' 을 스택에 넣지 못했다.", view);
        }

        /// <summary>부모 지정, 루트 Canvas 준비, 스택 삽입까지. 열기와 입양이 함께 쓴다. 실패하면 스택을 바꾸지 않는다.</summary>
        private bool AttachToStack(UIBase view, Scene ownerScene)
        {
            if (!_layers.TryGet(view.Layer, out var layer))
            {
                Debug.LogError($"[UISystem] 정의되지 않은 레이어: {view.Layer}", view);
                return false;
            }

            // 열린 UI 하나가 두 칸(Dim 자리 + 루트)을 쓴다. 넘치면 스택을 바꾸기 전에 거절한다.
            if ((CountInLayer(view.Layer) + 1) * 2 > layer.OrderCapacity)
            {
                Debug.LogError(
                    $"[UISystem] '{layer.Name}' 레이어의 정렬 구간({layer.OrderCapacity})이 가득 차 '{view.GetType().Name}' 을 열지 않는다.", view);
                return false;
            }

            // UIScreen 은 씬에 놓인 채로 둔다. 씬이 소유권을 갖고, 씬에서 저작한 모습이 그대로 실행돼야 한다.
            if (view is not UIScreen)
            {
                var group = _rootProvider.GetRoot(view.Layer);
                if (group == null)
                    return false;

                view.transform.SetParent(group, false);
                view.transform.SetAsLastSibling();
            }

            // 위에 다른 Canvas 가 있으면 뷰 Canvas 가 루트가 되지 못해 배율과 정렬을 부모에게 뺏긴다. 고치지 않고 알린다.
            var parent = view.transform.parent;
            if (parent != null && parent.GetComponentInParent<Canvas>(true) != null)
            {
                Debug.LogError(
                    $"[UISystem] '{view.GetType().Name}' 위에 다른 Canvas 가 있다. UI 는 자기 Canvas 가 루트여야 한다. " +
                    "레이어 그룹과 그 부모에서 Canvas 를 제거한다.", view);
                return false;
            }

            // 풀에서 다시 여는 UI 도 그 사이 바뀐 공통 설정을 따르게 한다. 같은 값이면 쓰지 않는다.
            if (view.Controller == null)
                view.Controller = new UICanvasController(view, _profile);
            else
                view.Controller.ApplyProfile(_profile);

            view.OwnerScene = ownerScene;
            view.OpenSequence = ++_openSequence;
            _stack.Insert(FindInsertIndex(view), view);

            // 정렬·표시·입력을 정한 뒤 켠다. 루트 Canvas 라 켜기 전에 준 값도 그대로 유지된다.
            RefreshStackState();
            view.gameObject.SetActive(true);
            view.NotifyOpened(this);
            return true;
        }

        public async Awaitable CloseAsync(UIBase view, UICloseReason reason = UICloseReason.ClosedByService)
        {
            if (view == null || !_stack.Contains(view))
                return;

            if (!_closing.Add(view))
                return;

            // 닫히는 동안 자기 입력은 막고, Dim 과 아래 차단은 연출이 끝날 때까지 유지한다.
            RefreshStackState();

            try
            {
                var animation = view.PlayCloseAsync(default);
                if (animation != null)
                    await animation;
            }
            finally
            {
                // 연출이 실패해도 스택에서 뺀다. 남겨 두면 다시 닫을 수도 없는 뷰가 된다.
                DetachAndRelease(view, reason);
            }
        }

        /// <summary>
        /// 스택에서 빼고 처분한다. 정상적으로 닫을 때와 열기가 도중에 엎어졌을 때가 같은 뒷정리를 쓴다.
        /// 씬 언로드가 먼저 정리한 뷰면 아무것도 하지 않는다.
        /// </summary>
        private void DetachAndRelease(UIBase view, UICloseReason reason)
        {
            _opening.Remove(view);
            _closing.Remove(view);

            if (!_stack.Remove(view))
                return;

            view.NotifyClosing(new UIResult(reason));
            RefreshStackState();

            Release(view);
        }

        /// <summary>지정한 타입만 닫는다. T 를 UIScreen 으로 주면 화면도 닫힌다. 그건 명시적 요청이므로 그대로 따른다.</summary>
        public Awaitable CloseAllAsync<T>() where T : UIBase => CloseWhereAsync(static v => v is T);

        /// <summary>
        /// 스택을 비우되 UIScreen 은 남긴다. 화면은 씬이 소유하는 바닥이라 씬이 살아 있는 한 닫을 대상이 아니다.
        /// 화면까지 걷어내는 것은 씬 언로드와 Reset 의 일이다.
        /// </summary>
        public Awaitable CloseAllAsync() => CloseWhereAsync(static v => v is not UIScreen);

        public bool TryGetTop(out UIBase view)
        {
            if (_stack.Count == 0)
            {
                view = null;
                return false;
            }

            view = _stack[^1];
            return true;
        }

        public T Find<T>() where T : UIBase
        {
            for (var i = _stack.Count - 1; i >= 0; i--)
            {
                if (_stack[i] is T match)
                    return match;
            }

            return null;
        }

        public bool IsOpen<T>() where T : UIBase => Find<T>() != null;

        public bool OnBackPressed()
        {
            for (var i = _stack.Count - 1; i >= 0; i--)
            {
                var view = _stack[i];

                if (!view.Options.BlockClose)
                {
                    view.Close(UICloseReason.Dismissed);
                    return true;
                }

                // 못 닫는 모달은 아래로 전파시키지 않고 여기서 소비한다.
                if (view.UseDim)
                    return true;
            }

            return false;
        }

        public void Reset()
        {
            for (var i = _stack.Count - 1; i >= 0; i--)
            {
                var view = _stack[i];
                if (view == null)
                    continue;

                view.NotifyClosing(new UIResult(UICloseReason.ClosedByService));

                if (!view.IsSceneOwned)
                    Object.Destroy(view.gameObject);
            }

            foreach (var pool in _pools.Values)
            {
                foreach (var pooled in pool)
                {
                    if (pooled != null)
                        Object.Destroy(pooled.gameObject);
                }
            }

            _stack.Clear();
            _opening.Clear();
            _closing.Clear();
            _pools.Clear();

            if (_dim != null)
                _dim.Detach();
        }

        private async Awaitable<UIBase> AcquireAsync(Type type, CancellationToken cancellationToken)
        {
            if (TryRent(type, out var pooled))
                return pooled;

            var prefab = await _prefabProvider.LoadPrefabAsync(type, cancellationToken);
            if (prefab == null)
            {
                Debug.LogError($"[UISystem] '{type.Name}' 프리팹을 불러오지 못했다.");
                return null;
            }

            if (_disposed)
                return null;

            // 꺼진 대기 영역 아래에서 복제해 Awake 를 열 때까지 미룬다. 그룹으로 옮길 때 켜지지 않도록 자신도 끈다.
            var instance = Object.Instantiate(prefab, _inactiveRoot, false);
            instance.name = type.Name;
            instance.SetActive(false);

            var view = instance.GetComponent(type) as UIBase;
            if (view == null)
            {
                Debug.LogError($"[UISystem] '{type.Name}' 프리팹에 해당 컴포넌트가 없다.", instance);
                Object.Destroy(instance);
                return null;
            }

            return view;
        }

        private async Awaitable CloseWhereAsync(Predicate<UIBase> filter)
        {
            // 닫는 도중 스택이 바뀌므로 대상을 먼저 복사해 둔다.
            var targets = new List<UIBase>();
            for (var i = _stack.Count - 1; i >= 0; i--)
            {
                var view = _stack[i];
                if (filter(view))
                    targets.Add(view);
            }

            foreach (var view in targets)
                await CloseAsync(view);
        }

        /// <summary>
        /// 스택이 바뀔 때마다 정렬 번호, 표시·입력·가림, Dim 위치를 다시 정한다. 바뀐 값만 Canvas 에 쓴다.
        /// </summary>
        private void RefreshStackState()
        {
            ApplySortingOrders();

            _entries.Clear();
            foreach (var view in _stack)
                _entries.Add(new UIStackState.Entry(view.UseDim, view.HideBelow, _opening.Contains(view) || _closing.Contains(view)));

            if (_results.Length < _entries.Count)
                _results = new UIStackState.Result[Math.Max(_entries.Count, _results.Length * 2)];

            var dimOwner = UIStackState.Compute(_entries, _results);

            for (var i = 0; i < _stack.Count; i++)
            {
                var view = _stack[i];
                if (view == null)
                    continue;

                var state = _results[i];
                view.Controller.SetVisible(state.Visible);
                view.Controller.SetInputAllowed(state.InputAllowed && view.AcceptsPointerInput);
                view.NotifyCovered(state.Covered);
            }

            RefreshDim(dimOwner >= 0 ? _stack[dimOwner] : null);
        }

        /// <summary>
        /// 레이어마다 아래에서부터 Base + 1, Base + 3 … 을 준다. 사이 칸은 그 위 UI 의 Dim 자리다.
        /// 매번 앞에서부터 다시 매기므로 닫힌 자리의 구멍이 쌓이지 않는다.
        /// </summary>
        private void ApplySortingOrders()
        {
            var layerIndex = int.MinValue;
            var baseOrder = 0;
            var slot = 0;

            foreach (var view in _stack)
            {
                if (view == null)
                    continue;

                if (view.Layer.Index != layerIndex)
                {
                    layerIndex = view.Layer.Index;
                    baseOrder = _layers.TryGet(view.Layer, out var definition) ? definition.BaseSortingOrder : 0;
                    slot = 0;
                }

                view.Controller.SetOrder(baseOrder + slot * 2 + 1);
                slot++;
            }
        }

        /// <summary>
        /// 씬이 올라오면 거기 배치된 UI 를 찾아 스택에 넣는다. 씬마다 별도의 컴포넌트를 둘 필요가 없다.
        /// 우리가 만든 인스턴스는 영속 루트에 있으므로 이 스캔에 걸리지 않는다.
        /// </summary>
        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            _adoptBuffer.Clear();

            foreach (var rootObject in scene.GetRootGameObjects())
                _adoptBuffer.AddRange(rootObject.GetComponentsInChildren<UIBase>(true));

            if (_adoptBuffer.Count == 0)
                return;

            // 디자이너가 잡아둔 순서를 유지한 채 아래에서부터 넣는다.
            _adoptBuffer.Sort(static (a, b) => AuthoredOrder(a).CompareTo(AuthoredOrder(b)));

            foreach (var view in _adoptBuffer)
                Adopt(view);

            _adoptBuffer.Clear();
        }

        private static int AuthoredOrder(UIBase view)
        {
            var canvas = view.GetComponent<Canvas>();
            return canvas != null ? canvas.sortingOrder : 0;
        }

        /// <summary>
        /// 씬이 내려가면 그 씬이 소유하던 뷰를 스택에서 정리한다. 영속 UIManager 의 유일한 누수 방어선이다.
        /// 입양된 뷰는 이 시점에 이미 Unity 가 파괴했으므로 fake-null 인 것도 함께 걷어낸다.
        /// </summary>
        private void OnSceneUnloaded(Scene scene)
        {
            var removed = false;

            for (var i = _stack.Count - 1; i >= 0; i--)
            {
                var view = _stack[i];
                var alive = view != null;

                if (alive && view.OwnerScene != scene)
                    continue;

                _stack.RemoveAt(i);
                _opening.Remove(view);
                _closing.Remove(view);
                removed = true;

                if (!alive)
                    continue;

                view.NotifyClosing(new UIResult(UICloseReason.ClosedByService));

                // 입양된 뷰는 영속 루트로 옮겨져 있어 Unity 가 대신 지워주지 않는다.
                // 자기 씬이 사라진 이상 주인이 없으므로 여기서 파괴한다.
                if (view.IsSceneOwned)
                    Object.Destroy(view.gameObject);
                else
                    Release(view);
            }

            if (removed)
                RefreshStackState();
        }

        private void RefreshDim(UIBase owner)
        {
            if (owner == null)
            {
                if (_dim != null)
                    _dim.Detach();

                return;
            }

            // 씬에 UIDim 을 안 두었거나, 두었던 것이 씬과 함께 파괴된 경우.
            // 뒤쪽 입력이 그대로 통과하므로 기능 결함으로 다룬다.
            if (_dim == null)
            {
                if (!_dimMissingLogged)
                {
                    _dimMissingLogged = true;
                    Debug.LogError($"[UISystem] '{owner.GetType().Name}' 은 UseDim 이지만 UIManager 에 UIDim 이 없다. 뒤쪽 입력이 막히지 않는다.");
                }

                return;
            }

            _dimMissingLogged = false;

            // 주인 바로 아래 칸. 아래 UI 들보다는 위, 주인보다는 아래에 그려진다.
            _dim.Attach(owner, owner.Controller.Order - 1);
        }

        /// <summary>공통 설정이 바뀌면 열린 UI 와 Dim 의 배율을 다시 맞춘다. 풀에서 쉬는 UI 는 다시 열 때 맞춘다.</summary>
        private void OnLayersChanged()
        {
            _profile = UIRenderProfile.From(_layers);

            foreach (var view in _stack)
            {
                if (view != null)
                    view.Controller?.ApplyProfile(_profile);
            }

            if (_dim != null)
                _profile.Apply(_dim.GetComponent<Canvas>());
        }

        private void PrepareDim(UIDim dim)
        {
            var parent = dim.transform.parent;
            if (parent != null && parent.GetComponentInParent<Canvas>(true) != null)
                Debug.LogError("[UISystem] UIDim 은 독립 루트 Canvas 여야 한다. Canvas 가 있는 부모 아래에 두지 않는다.", dim);

            _profile.Apply(dim.GetComponent<Canvas>());
        }

        private int CountInLayer(UILayerId layer)
        {
            var count = 0;
            foreach (var view in _stack)
            {
                if (view != null && view.Layer == layer)
                    count++;
            }

            return count;
        }

        private int FindInsertIndex(UIBase view)
        {
            var layer = view.Layer.Index;
            var sequence = view.OpenSequence;

            for (var i = _stack.Count - 1; i >= 0; i--)
            {
                var other = _stack[i];
                var otherLayer = other.Layer.Index;

                if (otherLayer < layer || (otherLayer == layer && other.OpenSequence < sequence))
                    return i + 1;
            }

            return 0;
        }

        private bool TryRent(Type type, out UIBase view)
        {
            view = null;
            if (!_pools.TryGetValue(type, out var pool))
                return false;

            while (pool.Count > 0)
            {
                var candidate = pool.Pop();
                if (candidate == null)
                    continue;

                view = candidate;
                return true;
            }

            return false;
        }

        private void Release(UIBase view)
        {
            // 씬이 소유한 것은 우리가 만들지 않았으므로 파괴하지도 풀에 넣지도 않는다.
            if (view.IsSceneOwned)
            {
                view.gameObject.SetActive(false);
                return;
            }

            if (!view.Options.Pooled)
            {
                Object.Destroy(view.gameObject);
                return;
            }

            // 끈 다음 옮긴다. 꺼지는 도중(OnDisable)에 계층을 바꾸지 않기 위해서다.
            view.gameObject.SetActive(false);
            view.transform.SetParent(_inactiveRoot, false);

            var type = view.GetType();
            if (!_pools.TryGetValue(type, out var pool))
            {
                pool = new Stack<UIBase>();
                _pools[type] = pool;
            }

            pool.Push(view);
        }

        /// <summary>스택에 들어가기 전에 실패한 인스턴스를 정리한다.</summary>
        private static void Discard(UIBase view)
        {
            if (view != null)
                Object.Destroy(view.gameObject);
        }

        private static void DestroyObject(Object target)
        {
            if (Application.isPlaying)
                Object.Destroy(target);
            else
                Object.DestroyImmediate(target);
        }

        /// <summary>레이어 정렬 구간이 서로 겹치지 않고 Canvas 정렬 값 범위 안인지 시작할 때 확인한다.</summary>
        private static void ValidateLayers(UILayerSettings layers)
        {
            for (var i = 0; i < layers.Count; i++)
            {
                layers.TryGet(new UILayerId(i), out var a);

                if (a.OrderCapacity < 2 || a.BaseSortingOrder < short.MinValue || a.BaseSortingOrder + a.OrderCapacity - 1 > short.MaxValue)
                {
                    Debug.LogError(
                        $"[UISystem] '{a.Name}' 레이어의 정렬 구간이 잘못됐다. 용량은 2 이상, 구간은 Canvas 정렬 값 범위(-32768~32767) 안이어야 한다.",
                        layers);
                }

                for (var j = i + 1; j < layers.Count; j++)
                {
                    layers.TryGet(new UILayerId(j), out var b);

                    if (a.BaseSortingOrder < b.BaseSortingOrder + b.OrderCapacity && b.BaseSortingOrder < a.BaseSortingOrder + a.OrderCapacity)
                        Debug.LogError($"[UISystem] '{a.Name}' 와 '{b.Name}' 레이어의 정렬 구간이 겹친다.", layers);
                }
            }
        }
    }
}
