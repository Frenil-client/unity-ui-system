# 재사용 스크롤 가이드

`RecyclableScrollView` 는 데이터가 몇 개든 **화면에 보이는 만큼만 셀을 만들어 돌려 쓰는** 스크롤 뷰다.
uGUI `ScrollRect` 에 붙여 쓴다. 입력·드래그·관성·스크롤바는 `ScrollRect` 가 그대로 맡고,
Content 크기 계산과 셀 배치, 셀 재사용은 `RecyclableScrollView` 가 맡는다.

1만 개를 넣어도 셀 오브젝트는 뷰포트와 앞뒤 여유 줄을 채울 만큼만 생긴다.
스크롤 중에는 화면 밖으로 나간 셀이 들어오는 자리로 곧장 옮겨 가므로 Instantiate 도, 켜고 끄기도 일어나지 않는다.

| 지원 | 아직 없음 |
| --- | --- |
| 고정 크기 셀, 셀 프리팹 하나 | 가변 크기 셀, 여러 종류의 프리팹 |
| 수직 또는 수평 한 축 | 두 축 동시 스크롤 |
| 리스트, 열(행) 수가 고정된 그리드 | 추가 로딩(무한 스크롤), 드래그 정렬 |

유한한 목록을 끝없이 반복해 보여 주려면 인스펙터의 **Loop** 를 켠다. 셀과 데이터 소스는 그대로 쓴다. [순환 스크롤](#11-순환-스크롤)에 정리했다.

[빠른 시작](#빠른-시작) · [계층 구성](#1-계층-구성) · [셀 만들기](#2-셀-만들기) · [데이터 연결](#3-데이터-연결) ·
[API](#4-api) · [데이터가 바뀔 때](#5-데이터가-바뀔-때) · [비동기 로딩](#6-비동기-로딩) ·
[팝업 안에서 쓰기](#7-팝업-안에서-쓰기) · [제약](#8-제약과-주의) · [문제 해결](#9-문제-해결) · [샘플](#10-샘플) ·
[순환 스크롤](#11-순환-스크롤)

---

## 빠른 시작

```csharp
// 1. 셀: ScrollItem<T> 를 상속한 구체 클래스. 셀 프리팹 루트에 붙인다.
public sealed class InventorySlot : ScrollItem<ItemData>
{
    [SerializeField] private Text _name;

    protected override void OnBind(ItemData data, ScrollItemContext context)
    {
        _name.text = data.Name;
    }
}

// 2. 데이터 연결: 목록과 셀 타입을 잇는 기본 어댑터를 넘긴다.
_scroll.SetDataSource(new ScrollDataSource<ItemData, InventorySlot>(items));
```

씬이나 프리팹에서는 다음 순서로 만든다.

1. `UIBase` 아래에 빈 UI 오브젝트를 만들고 `RectTransform`으로 스크롤 영역을 정한다.
2. `RecyclableScrollView`를 추가한다. `ScrollRect`는 자동으로 함께 붙는다.
3. 인스펙터의 **기본 설정 적용**을 누른다. 루트 영역은 유지하고 `Canvas`, `GraphicRaycaster`, 투명 입력용 `Image`, `Viewport / Content`, `RectMask2D`와 연결을 구성한다.
4. 셀 프리팹·셀 크기·방향 등을 지정하고 데이터 소스를 연결한다. 방향을 바꾼 뒤 기본 설정을 다시 적용하면 `ScrollRect`의 방향도 맞춰진다.

보조 컴포넌트는 설정 후 접힌 상태로 표시되며 필요할 때 펼쳐 편집한다. 기존 Viewport·Content 연결과 콘텐츠, 배경색, 관성·스크롤 감도는 유지한다. 반복 적용해도 중복 생성하지 않고 실행 취소로 되돌릴 수 있다. 실행 중에는 설정 버튼을 사용할 수 없다.

스크롤은 `UIElement`를 상속한다. 공통 인스펙터 `UIElementEditor`의 `ApplyDefaults`를 확장하면 다른 Element도 같은 기본 설정 버튼을 사용할 수 있다. 모든 Element에 Canvas를 붙이지는 않는다.

스크롤 루트 Canvas는 `overrideSorting = false`인 서브 Canvas로, 부모 UI의 배율과 정렬을 따른다. 별도 `CanvasScaler`는 추가하지 않는다. `GraphicRaycaster`는 서브 Canvas 안의 셀 입력을 처리한다. 기존 Unity Scroll View에도 기본 설정을 적용할 수 있다.

---

## 1. 계층 구성

```
ScrollView      ← ScrollRect + RecyclableScrollView + Image(빈 곳을 잡아도 드래그되게)
└─ Viewport     ← RectMask2D
   └─ Content   ← 비워 둔다. 셀은 실행 중에 여기 생긴다
```

- `RecyclableScrollView` 는 **`ScrollRect` 와 같은 오브젝트**에 붙인다. 붙이면 `ScrollRect` 가 자동으로 추가된다.
- **기본 설정 적용**이 Viewport·Content 생성과 연결을 처리한다. 직접 구성할 수도 있으며 Viewport 를 비우면 런타임은 `ScrollRect` 자신의 영역을 뷰포트로 쓴다.
- **Content 에 `LayoutGroup`, `ContentSizeFitter` 를 붙이지 않는다.** Content 의 크기와 셀 위치는 이 컴포넌트가 정한다.
- Content 의 앵커·피벗은 실행 시 좌상단으로 맞춰진다. `ScrollRect` 의 가로/세로 체크도 스크롤 방향에 맞춰 바뀐다.
- 실행 중 스크롤 뷰 아래에 `ScrollItemStaging` 이라는 꺼진 오브젝트가 생긴다. 셀을 꺼진 채로 만들기 위한 대기소다.

### 인스펙터

| 필드 | 설명 |
| --- | --- |
| Item Prefab | 셀 프리팹. 루트에 `ScrollItem<T>` 를 상속한 컴포넌트가 있어야 한다 |
| Axis | 스크롤 방향. Vertical 또는 Horizontal |
| Cell Size | 셀 하나의 크기. 셀 루트의 크기를 이 값으로 덮어쓴다 |
| Spacing | 셀 사이 간격. x 는 가로, y 는 세로 |
| Padding | Content 가장자리 여백 |
| Fixed Count | 한 줄에 놓이는 셀 수. 수직이면 열 수, 수평이면 행 수. **1 이면 리스트**다 |
| Extra Lines | 뷰포트 앞뒤로 미리 만들어 둘 줄 수. 빠르게 넘길 때 빈 칸이 보이면 늘린다 |

그리드 폭은 `패딩 좌우 + 셀 폭 × 열 수 + 간격 × (열 수 - 1)` 이다. 뷰포트 폭에 맞춰 셀 크기를 정한다.
그리드가 뷰포트보다 좁으면 왼쪽(수평이면 위쪽)에 붙는다.

---

## 2. 셀 만들기

셀은 `ScrollItem<T>` 를 상속한 구체 클래스다. 제네릭 클래스는 컴포넌트로 붙일 수 없으므로 반드시 구체 타입을 만든다.
셀은 `UIElement` 계열이라 `UIManager` 스택에는 들어가지 않는다.

```csharp
public sealed class InventorySlot : ScrollItem<ItemData>
{
    [SerializeField] private Image _icon;
    [SerializeField] private Text _count;
    [SerializeField] private Button _button;

    // 셀이 처음 만들어질 때 한 번. 버튼 리스너 같은 영구 연결은 여기서 한다.
    protected override void OnInitialize() => _button.onClick.AddListener(OnClicked);

    // 이 셀이 새 데이터를 표시하게 될 때마다.
    protected override void OnBind(ItemData data, ScrollItemContext context)
    {
        _icon.sprite = data.Icon;
        _count.text = data.Count.ToString();
        data.CountChanged += OnCountChanged;   // 데이터별 구독
    }

    // 다른 데이터로 넘어가기 전, 풀로 돌아가기 전, 파괴될 때.
    protected override void OnUnbind()
    {
        Data.CountChanged -= OnCountChanged;   // Data 는 여기서 아직 이전 데이터다
    }

    private void OnClicked()
    {
        if (IsBound)
            Inventory.Select(Data.Id);         // 누른 순간 표시 중인 데이터로 판단한다
    }

    private void OnCountChanged() => _count.text = Data.Count.ToString();
}
```

### 수명

```
생성(꺼진 채) → OnInitialize → OnBind → 켜짐(Awake · OnEnable)
                                 │
            스크롤로 다른 자리에 재사용 ─→ OnUnbind → OnBind → …
                                 │
            풀로 반납 · 스크롤 뷰 비활성화 ─→ OnUnbind
                                 │
                            파괴 ─→ OnUnbind (바인딩돼 있었다면)
```

### 규칙

- **참조 준비는 `OnInitialize` 에서 한다.** 셀은 꺼진 채로 첫 바인딩을 받으므로 첫 `OnBind` 가 `Awake` 보다 먼저 온다.
- **`OnBind` 는 셀이 꺼져 있을 수 있다.** 코루틴을 시작할 수 없다. 기다려야 하면 `Awaitable` 이나 async 를 쓴다.
- **셀을 상태의 원본으로 쓰지 않는다.** 선택·체크·장착 여부는 데이터나 선택 모델에 두고 셀은 읽어서 표시만 한다.
  셀은 풀링되어 다른 데이터에 재사용되므로 셀에 둔 상태는 엉뚱한 칸으로 따라간다.
- **버튼 리스너는 `OnInitialize` 에서 한 번만 단다.** `OnBind` 마다 달면 리스너가 쌓인다. 리스너 안에서는 그 순간의 `Data` 를 읽는다.
- **데이터별 구독은 `OnBind` 에서 걸고 `OnUnbind` 에서 푼다.** `Data` 는 `OnUnbind` 가 끝난 뒤에 비워진다.
- **셀 루트의 크기·앵커는 스크롤 뷰가 덮어쓴다.** 셀 루트에 `LayoutElement`, `ContentSizeFitter` 를 두지 않는다. 셀 안쪽의 레이아웃은 괜찮다.
- **셀 프리팹에 `Canvas` 를 두지 않는다.** 셀마다 배칭 경계가 생긴다. 갱신이 잦은 영역을 떼어 내야 하면 스크롤 영역 단위로
  `overrideSorting` 없는 Canvas 를 둔다.
- `OnDestroy` 를 재정의하면 `base.OnDestroy()` 를 호출한다. 그래야 파괴될 때 바인딩이 해제된다.
- `Bind` 는 데이터 소스가 부르는 통로다. 셀 코드에서 직접 부르지 않는다. `Unbind` 는 스크롤 뷰만 부른다.

---

## 3. 데이터 연결

### 기본 어댑터

대부분은 `ScrollDataSource<T, TItem>` 로 충분하다. `IReadOnlyList<T>` 를 받아 원소를 그대로 셀에 넘긴다.
목록을 복사하지 않고 참조한다.

```csharp
_scroll.SetDataSource(new ScrollDataSource<ItemData, InventorySlot>(_items));
```

셀 프리팹이 `InventorySlot` 이 아니면 `SetDataSource` 가 `ArgumentException` 을 던지고, 기존 소스·셀·위치는 그대로 남는다.

### 직접 구현

원소 말고 다른 것도 함께 넘기고 싶거나, 목록이 아닌 저장소에서 읽을 때는 `IScrollDataSource` 를 구현한다.
아래는 원소에 선택 모델을 붙여 구조체로 넘기는 예다. 구조체라 바인딩마다 할당이 없다.

```csharp
public readonly struct SlotRow
{
    public readonly ItemData Item;
    public readonly Selection Selection;
    public SlotRow(ItemData item, Selection selection) { Item = item; Selection = selection; }
}

public sealed class SlotSource : IScrollDataSource
{
    private readonly IReadOnlyList<ItemData> _items;
    private readonly Selection _selection;

    public SlotSource(IReadOnlyList<ItemData> items, Selection selection)
    {
        _items = items;
        _selection = selection;
    }

    public int Count => _items.Count;

    // SetDataSource 가 교체 전에 묻는다. 셀 프리팹 타입을 확인한다.
    public bool CanBind(ScrollItem prefab) => prefab is SlotItem;

    // 받은 context 를 그대로 Bind 에 넘긴다.
    public void BindItem(ScrollItem item, ScrollItemContext context)
        => ((SlotItem)item).Bind(new SlotRow(_items[context.DataIndex], _selection), context);
}
```

- 데이터 조회와 `Bind` 호출만 한다. 해제, 풀 반환, 셀 수명은 스크롤 뷰가 맡는다.
- 메인 스레드에서만 쓰고, 바인딩 도중에 목록 구조를 바꾸지 않는다.
- 소스와 데이터의 소유권은 호출한 쪽에 남는다. 스크롤 뷰는 파괴될 때도 소스를 Dispose 하지 않는다.

---

## 4. API

| 멤버 | 하는 일 |
| --- | --- |
| `SetDataSource(source)` | 소스를 연결하고 시작 위치로 돌아간다. `null` 은 `Clear()` 와 같다 |
| `Reload(keepPosition = true)` | 개수와 레이아웃을 다시 읽고 보이는 셀을 모두 다시 바인딩한다. `true` 면 픽셀 위치를 유지하되 줄어든 범위 안으로 맞춘다 |
| `RefreshItem(index)` | 보이는 해당 항목만 다시 바인딩한다. 안 보이는 항목은 나중에 보일 때 최신 데이터로 바인딩된다 |
| `ScrollToIndex(index, alignment)` | 관성을 멈추고 항목이 `Start`·`Center`·`End` 위치에 오도록 애니메이션 없이 옮긴다. 범위를 넘으면 끝에 맞춘다 |
| `Clear()` | 소스 연결과 바인딩을 해제하고 위치를 처음으로 되돌린다. 셀 풀은 재사용을 위해 남긴다 |
| `DataSource` | 연결된 소스 |
| `ItemCount` | 마지막 `SetDataSource`·`Reload` 때 읽은 항목 수 |
| `VisibleRange` | 뷰포트와 실제로 겹치는 항목 구간(`RangeInt`, end 미포함). 여유 줄로 미리 만든 셀은 넣지 않고, 보이는 항목이 없으면 length 가 0 |
| `VisibleDisplayRange` | 같은 구간을 표시 인덱스로 돌려준다(`ScrollDisplayRange`). 유한 목록에서는 Start 가 항목 인덱스와 같다. 순환에서는 이것만 쓸 수 있다 |
| `Loop` · `ToDataIndex(displayIndex)` | [순환 스크롤](#11-순환-스크롤) 참고 |
| `VisibleRangeChanged` | `VisibleRange` 가 바뀌었을 때. 그 범위의 셀 바인딩을 마친 뒤 `LateUpdate` 에서 불리므로 핸들러에서 뷰를 조작해도 된다. 범위는 같고 데이터만 바뀌면 불리지 않는다 |
| `CreatedCellCount` | 이 뷰가 만든 셀 오브젝트 수(풀에서 쉬는 셀 포함) |

스크롤 상태가 필요할 때는 같은 오브젝트의 `ScrollRect` 를 직접 보지 말고 위 멤버를 쓴다.
`ScrollRect.onValueChanged` 는 픽셀마다 오지만 `VisibleRangeChanged` 는 보이는 항목이 바뀔 때만 온다.

`ScrollAlignment.Start` 는 항목 앞이 뷰포트 시작에서 시작 패딩만큼 떨어지는 위치, `End` 는 항목 끝이 뷰포트 끝에서 끝 패딩만큼
떨어지는 위치다. 그래서 첫 항목의 `Start` 는 맨 앞, 마지막 항목의 `End` 는 맨 끝이다.

범위를 벗어난 인덱스를 넘기면 `ArgumentOutOfRangeException` 이 난다.

### 적용 시점

`SetDataSource`·`Reload`·`Clear` 는 **호출 즉시** 검사와 이전 바인딩 해제만 하고,
셀 배치와 바인딩은 **그 프레임의 `LateUpdate`** 에서 한 번에 한다. `ScrollToIndex` 도 그때 적용된다.

- 같은 프레임에 여러 번 불러도 마지막 상태로 한 번만 바인딩된다.
- `ScrollToIndex` 직후 Content 위치를 읽으면 아직 이전 값이다.
- 스크롤 뷰가 꺼져 있으면 다음에 켜질 때 적용된다. 뷰포트 크기가 아직 0 이면 크기가 잡힌 뒤에 적용된다.

### 드래그 중에 호출하면

데이터와 Content 크기는 바로 반영되고, **위치를 옮기는 요청만 손을 뗀 뒤에** 적용된다.
`ScrollRect` 가 드래그를 시작한 좌표를 기준으로 위치를 계속 덮어쓰기 때문이다.
드래그 중 `SetDataSource` 를 부르면 내용은 그 자리에서 바뀌고, 시작 위치로의 이동은 손을 뗄 때 일어난다.
대기 중인 이동 요청은 마지막 한 건만 남는다.

---

## 5. 데이터가 바뀔 때

| 무엇이 바뀌었나 | 부를 것 |
| --- | --- |
| 보이는 항목의 내용(개수, 선택 표시 등) | `RefreshItem(index)` |
| 삽입, 삭제, 정렬, 필터 | 같은 호출 흐름에서 `Reload()` |
| 전혀 다른 목록 | `SetDataSource(new …)` |
| 목록 비우기 | `Clear()` |

**구조를 바꿨으면 반드시 `Reload()` 를 부른다.** 스크롤 뷰는 개수를 `SetDataSource`·`Reload` 때 캐시하고 목록을 계속 감시하지 않는다.

- 개수가 바뀌었는데 `Reload` 가 없으면 오류를 한 번 찍고, `Reload` 전까지 셀 갱신을 멈춘다(범위 밖 인덱스로 바인딩하지 않으려고).
- 개수가 같은 재정렬은 알아챌 수 없다. 보이는 셀이 옛 순서의 데이터를 계속 표시한다.

**인덱스를 영구 식별자로 쓰지 않는다.** 정렬·필터·추가로 바뀐다. 선택처럼 오래 기억할 것은 도메인 Id 로 두고,
갱신할 때 Id 를 현재 인덱스로 바꿔 `RefreshItem` 에 넘긴다.

```csharp
private void OnSelectionChanged(int previousId, int selectedId)
{
    // 바뀐 두 항목만 다시 그린다. 화면 밖이면 RefreshItem 이 알아서 건너뛴다.
    if (_indexById.TryGetValue(previousId, out var a)) _scroll.RefreshItem(a);
    if (_indexById.TryGetValue(selectedId, out var b)) _scroll.RefreshItem(b);
}
```

---

## 6. 비동기 로딩

이미지를 받아오는 동안 사용자가 스크롤하면, 결과가 도착했을 때 그 셀은 이미 다른 데이터를 표시하고 있을 수 있다.
바인딩할 때 받은 **세대 번호**를 들고 있다가, 결과를 반영하기 전에 `IsCurrentBinding` 으로 확인한다.

```csharp
protected override void OnBind(ItemData data, ScrollItemContext context)
{
    _icon.sprite = _placeholder;
    LoadIcon(data, context.BindingVersion);
}

private async void LoadIcon(ItemData data, int version)
{
    var sprite = await IconLoader.LoadAsync(data.IconKey);

    // 기다리는 동안 재바인딩·해제·파괴됐으면 버린다.
    if (!IsCurrentBinding(version))
        return;

    _icon.sprite = sprite;
}
```

- **받은 결과는 캐시한다.** 셀은 스크롤할 때마다 다른 항목으로 재사용되므로, 캐시가 없으면 이미 본 항목도 다시 기다리며 자리표시가 비친다.
  캐시에 있으면 `OnBind` 에서 바로 칠하고, 없을 때만 요청한다.
- **미리 요청하려면 Extra Lines 를 늘린다.** 여유 줄의 셀은 화면에 들어오기 전에 바인딩되므로 로딩이 그만큼 먼저 시작된다.
- 세대는 재바인딩, 해제, 파괴 때마다 바뀐다. 해제 훅이 도는 동안 끝난 요청도 이전 바인딩으로 취급된다.
- 취소할 수 있는 요청이면 `OnUnbind` 에서 취소한다. 스크롤 뷰가 요청마다 취소 토큰을 만들어 주지는 않는다.
- 셀은 꺼진 채로 바인딩될 수 있으니 코루틴 대신 `Awaitable`·async 를 쓴다.

---

## 7. 팝업 안에서 쓰기

스크롤 뷰는 `UIPopup`·`UIWindow` 프리팹 안에 그대로 넣는다. 데이터 연결은 `OnOpened` 에서 한다.

```csharp
public sealed class InventoryPopup : UIPopup
{
    [SerializeField] private RecyclableScrollView _scroll;

    protected override void OnOpened()
    {
        _scroll.SetDataSource(new ScrollDataSource<ItemData, InventorySlot>(Inventory.Items));
    }
}
```

- **풀링되는 팝업을 다시 열 때도 안전하다.** `UIManager` 는 풀에서 꺼낸 팝업을 켠 뒤 `OnOpened` 를 부른다.
  스크롤 뷰는 켜진 프레임의 마지막 소스로 한 번만 바인딩하므로, 이전에 보던 데이터가 먼저 바인딩되지 않는다.
- **닫히면 바인딩이 풀린다.** 팝업이 꺼질 때 모든 셀의 `OnUnbind` 가 불려 구독이 정리된다. 셀 오브젝트와 풀은 그대로 남는다.
  다시 켜면 보관한 소스와 위치로 재구성되고, `OnOpened` 에서 새 소스를 넣으면 그것으로 바뀐다.
- **위에 `UIWindow` 가 덮여도 바인딩은 유지된다.** 아래 가림은 UI 의 루트 Canvas 만 끄고 오브젝트를 끄지 않기 때문이다.
- UI 마다 자기 루트 Canvas 가 있고, 기본 설정으로 만든 스크롤은 서브 Canvas를 둔다. 같은 UI 안에서도 스크롤 갱신 영역과 고정 영역의 배칭을 분리한다. 셀마다 Canvas를 두지는 않는다.

---

## 8. 제약과 주의

- **바인딩·해제 훅 안에서 스크롤 뷰를 조작하지 않는다.** `OnBind`·`OnUnbind` 안에서 `Reload` 등을 부르면 `InvalidOperationException` 이 난다.
  필요하면 훅이 끝난 뒤(버튼 콜백, 다음 프레임 등)에 부른다.
- **훅의 예외는 그 셀에서 끝난다.** `OnBind` 가 예외를 던지면 기록한 뒤 그 셀만 숨기고 나머지는 계속 표시한다.
  다음 `Reload`·`RefreshItem` 때 다시 시도한다. `OnUnbind` 의 예외는 기록만 한다.
- **아주 긴 목록은 좌표 정밀도를 확인한다.** RectTransform 좌표가 float 이라 Content 총 길이가 수백만 픽셀을 넘으면 떨림이 생길 수 있다.
  지원 상한은 항목 수가 아니라 총 길이로 본다.
- **플레이 중 셀 프리팹 교체는 지원하지 않는다.** 셀 크기·간격·열 수 같은 수치는 인스펙터에서 바꾸면 다음 프레임에 다시 배치된다.
- **할당.** 워밍업 뒤 같은 목록을 스크롤할 때 스크롤 뷰 쪽 할당은 없다. `OnBind` 에서 만드는 문자열 등은 셀 코드의 몫이다.

---

## 9. 문제 해결

| 증상 · 메시지 | 원인과 해결 |
| --- | --- |
| `셀 프리팹이 연결되지 않았다` | 인스펙터의 Item Prefab 이 비었다 |
| `ScrollRect 에 Content 가 연결되지 않았다` | 같은 오브젝트의 `ScrollRect` 에 Content 를 연결한다 |
| `Content 에 LayoutGroup 이나 ContentSizeFitter 를 함께 쓸 수 없다` | Content 에서 두 컴포넌트를 뗀다 |
| `셀 프리팹에 Canvas 가 있다` | 셀 프리팹 안의 Canvas 를 뗀다. 필요하면 스크롤 영역 단위로 둔다 |
| `셀 크기는 양수여야 한다` 등 | Cell Size, Spacing, Padding, Fixed Count, Extra Lines 값을 확인한다 |
| `데이터 소스 '…' 는 셀 프리팹 '…' 을 바인딩할 수 없다` | 어댑터의 셀 타입(`TItem`)과 프리팹의 셀 컴포넌트가 다르다 |
| `데이터 소스의 개수가 … 로 바뀌었는데 Reload 가 불리지 않았다` | 목록을 바꾼 뒤 `Reload()` 를 부른다 |
| `… BindItem 이 … 번 셀을 바인딩하지 않았다` | 직접 구현한 소스의 `BindItem` 이 `Bind` 를 부르지 않았거나 받은 context 를 넘기지 않았다 |
| `셀 바인딩·해제 훅 안에서는 스크롤 뷰를 조작할 수 없다` | 훅 밖으로 옮긴다 |
| 셀이 비어 보이거나 이전 내용이 비친다 | `OnBind` 가 모든 표시 요소를 덮어쓰는지 확인한다. 셀은 재사용된다 |
| 선택 표시가 엉뚱한 칸에 붙는다 | 선택 상태를 셀에 저장하고 있다. 데이터·선택 모델로 옮긴다 |
| 첫 `OnBind` 에서 참조가 null | 참조 준비를 `Awake` 에서 하고 있다. `OnInitialize` 로 옮긴다 |
| 드래그해도 움직이지 않는다 | 씬에 `EventSystem` 이 있는지, 스크롤 뷰 루트에 레이캐스트를 받는 Graphic 이 있는지 확인한다 |
| 빠르게 넘기면 가장자리가 잠깐 빈다 | Extra Lines 를 늘린다 |

---

## 10. 샘플

저장소에 샘플 씬과 프리팹이 들어 있다. `SampleLobby` 씬을 실행하고 왼쪽 위 버튼으로 세 팝업을 연다.
샘플 화면이 씬에 `EventSystem` 이 없으면 하나 만들어 드래그와 버튼 입력을 받는다.

| 팝업 | 보여 주는 것 |
| --- | --- |
| 스크롤 리스트 팝업 | 수직 리스트 1,000개. 선택 모델과 `RefreshItem`, 섞기 후 `Reload`, 추가 후 `ScrollToIndex(…, End)`, 직접 구현한 데이터 소스 |
| 스크롤 그리드 팝업 | 8열 그리드 1만 개와 수평 리스트. 기본 어댑터, `VisibleRangeChanged` 로 보이는 범위와 셀 오브젝트 수 표시 |
| 순환 스크롤 팝업 | 12개(개수 바꾸기로 3개)를 수평 캐러셀과 수직 리스트로 반복. 같은 항목의 모든 칸 선택 표시, 가장 가까운 반복 위치로 `ScrollToIndex`, 개수 변경 후 `Reload` |

| 파일 | 내용 |
| --- | --- |
| `Assets/Samples/Runtime/Scroll/SampleItemData.cs` | 샘플 데이터. 패키지 타입을 상속하지 않는 평범한 클래스 |
| `Assets/Samples/Runtime/Scroll/SampleSelection.cs` | 선택 상태의 원본 |
| `Assets/Samples/Runtime/Scroll/SampleListSource.cs` | `IScrollDataSource` 직접 구현 |
| `Assets/Samples/Runtime/Scroll/SampleListItem.cs` | 리스트 셀. 영구 버튼 리스너 |
| `Assets/Samples/Runtime/Scroll/SampleGridItem.cs` | 그리드 셀. 데이터를 바인딩 즉시 표시 |
| `Assets/Samples/Runtime/Scroll/SampleScrollListPopup.cs` | 리스트 팝업 |
| `Assets/Samples/Runtime/Scroll/SampleScrollGridPopup.cs` | 그리드·수평 리스트 팝업 |
| `Assets/Samples/Runtime/Scroll/SampleLoopScrollPopup.cs` | 순환 스크롤 팝업 |
| `Assets/Samples/Generated/Sample*Item.prefab`, `SampleScroll*Popup.prefab`, `SampleLoopScrollPopup.prefab` | 셀·팝업 프리팹 |

샘플은 패키지 밖에 있어 UPM 으로 설치한 프로젝트에는 들어가지 않는다.

---

## 11. 순환 스크롤

인스펙터의 **Loop** 를 켜면 같은 컴포넌트가 목록을 **양방향으로 끝없이 반복**한다. 캐러셀이나 반복 메뉴처럼 끝이 없는 목록에 쓴다.
끝에 닿으면 데이터를 더 받아 오는 추가 로딩(무한 스크롤)과는 다르다.

셀(`ScrollItem<T>`), 데이터 소스, 풀링, 적용 시점, 훅 규칙은 유한 목록과 같다. 달라지는 것은 배치와 위치 관련 몇 가지뿐이다.

```csharp
_carousel.Loop = true;   // 인스펙터에서 켜 두어도 된다
_carousel.SetDataSource(new ScrollDataSource<ItemData, ItemSlot>(items));
_carousel.ScrollToIndex(3, ScrollAlignment.Center);
```

| 지원 | 아직 없음 |
| --- | --- |
| 고정 크기 셀, 셀 프리팹 하나 | 가변 크기 셀, 여러 종류의 프리팹 |
| 수직 또는 수평 한 축 리스트 | 순환 그리드(Fixed Count 2 이상) |

### 켜면 달라지는 것

| 항목 | 순환에서 |
| --- | --- |
| Fixed Count | 1 이어야 한다. 2 이상이면 설정 오류로 멈춘다 |
| Padding | 교차축만 쓴다. 스크롤 방향 패딩은 무시하며 인스펙터가 알려 준다. 반복 경계에는 셀 간격이 들어간다 |
| `ScrollRect` 이동 방식 | 실행 중 `Unrestricted` 로 바꾼다. 끄면 켜기 전 값으로 되돌리고, 저장된 값은 건드리지 않는다 |
| 위치 스크롤바 | 끝이 없어 진행률이 없으므로 실행 중 연결을 해제한다. 끄면 되돌린다 |
| `VisibleRange` | 반복 경계에서 항목 구간이 끊겨 쓸 수 없다. 읽으면 `InvalidOperationException` 이 난다 |
| `VisibleDisplayRange` | 보이는 구간을 표시 인덱스로 돌려준다. 순환에서는 이것을 쓴다 |
| `ScrollToIndex` | 그 항목을 표시하는 칸 중 가장 가까운 칸으로 간다. 같은 거리면 증가 방향(수직은 아래, 수평은 오른쪽) |
| `Reload(true)` | 뷰포트 시작에 걸린 항목과 칸 안의 픽셀 위치를 유지한다. 목록이 줄어 그 항목이 없어졌으면 마지막 항목으로 맞춘다 |
| `RefreshItem` | 같은 항목이 여러 칸에 보이면 그 칸을 모두 갱신한다 |

드래그 중에 `Reload` 로 개수가 바뀌면 손가락 아래 목록을 옮기지 않고 그 자리에서 새 개수로 다시 바인딩한다. 이때는 기준 항목을 유지하지 않는다.

### 표시 인덱스와 항목 인덱스

셀이 받는 `ScrollItemContext` 에는 두 인덱스가 있다. `DisplayIndex`(long)는 화면에 늘어선 순번이고, `DataIndex` 는 표시할 항목의 인덱스다.
유한 목록에서는 둘이 같고, 순환에서는 표시 인덱스를 항목 수로 나눈 나머지가 항목 인덱스다.

```
DisplayIndex  …  -2  -1   0   1   2   3   4   5   6  …
DataIndex     …   3   4   0   1   2   3   4   0   1  …    (항목 5개)
```

- 같은 항목이 한 화면에 여러 칸 보일 수 있다. 셀을 구분할 때는 `DisplayIndex` 를 쓴다.
- 데이터 소스는 두 모드 모두 `context.DataIndex` 로 읽고, 받은 context 를 그대로 `Bind` 에 넘긴다.
- 표시 인덱스의 항목 인덱스는 `ToDataIndex(displayIndex)` 로 구한다. 유한 목록에서는 그대로 돌려주고, 목록 밖이거나 항목이 없으면 -1 이다.
- 항목이 1개이거나 화면보다 적어도 반복해서 화면을 채운다. 0개면 빈 목록이다.

### 실행 중에 켜고 끄기

`Loop` 를 바꾸면 **뷰포트 시작에 걸린 항목과 그 칸 안의 픽셀 위치를 유지한 채** 다음 `LateUpdate` 에서 전환한다.
드래그 중에 바꾸면 손을 뗀 뒤에 적용되고, 바인딩 훅 안에서 바꾸면 `InvalidOperationException` 이 난다.

### 좌표를 작게 유지하는 방법

끝없이 스크롤해도 Content 좌표는 커지지 않는다. Content 가 원점에서 일정 거리(4096 픽셀과 셀 간격 두 칸 중 큰 값) 이상 멀어지면
셀 간격 단위로 원점을 옮기고 Content 와 셀 좌표를 함께 되돌린다.

- 화면 위치, 바인딩, `VisibleDisplayRange` 는 바뀌지 않는다. 셀을 다시 바인딩하지 않는다.
- **드래그 중에는 옮기지 않는다.** 드래그 이동량은 화면 크기를 넘지 않아 좌표가 커지지 않고, `ScrollRect` 가 드래그 시작 좌표로 위치를 덮어쓰기 때문이다. 손을 뗀 뒤 옮긴다.
- 옮긴 뒤 `ScrollRect` 가 기록해 둔 이전 위치도 맞춘다. 그래서 다음 프레임에 드래그를 시작해도 관성 속도가 튀지 않는다.
- 멀리 떨어진 칸으로 `ScrollToIndex` 할 때도 Content 에 큰 좌표를 넣지 않고 목표 칸을 원점으로 삼는다. 이때는 셀을 다시 바인딩한다.

### 문제 해결

| 증상 · 메시지 | 원인과 해결 |
| --- | --- |
| `순환은 한 줄 리스트만 지원한다` | Fixed Count 를 1 로 두거나 Loop 를 끈다 |
| `순환 모드에서는 VisibleRange 를 쓸 수 없다` | `VisibleDisplayRange` 와 `ToDataIndex` 로 바꾼다 |
| `한 번에 만들 셀이 상한을 넘는다` | 뷰포트에 비해 셀이 너무 작거나 Extra Lines 가 너무 크다 |
| 스크롤 방향 여백이 적용되지 않는다 | 순환에서는 주축 패딩을 쓰지 않는다. 간격으로 조절한다 |
| 스크롤바가 움직이지 않는다 | 순환에서는 진행률이 없어 실행 중 연결을 해제한다. 끄면 되돌아온다 |
