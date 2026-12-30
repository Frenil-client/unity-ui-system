# 변경 이력

이 문서는 [Keep a Changelog](https://keepachangelog.com/ko/1.1.0/) 형식을 따르고,
버전은 [유의적 버전](https://semver.org/lang/ko/)을 지킨다.

## [Unreleased]

## [0.3.2] - 2026-12-30

### 추가

- `UIViewOptions.BlockDimClose` — 켜면 Dim 을 눌러도 닫히지 않고 뒤로가기로는 닫힌다. 기본은 꺼짐이라 기존 UI 의 동작은 그대로다.

## [0.3.1] - 2026-09-16

### 추가

- **순환 스크롤** — `RecyclableScrollView` 에 `Loop` 를 켜면 같은 컴포넌트가 목록을 양방향으로 끝없이 반복한다.
  셀·데이터 소스·풀링·적용 시점은 유한 목록과 같고, 한 줄 리스트만 지원한다.
  셀을 원점 기준 상대 위치에 놓고 Content 좌표가 멀어지면 셀 간격 단위로 원점을 옮겨 좌표를 작게 유지한다.
  보정은 드래그 중이 아닐 때만 하며 화면 위치와 바인딩을 바꾸지 않고, ScrollRect 가 기록한 이전 위치까지 맞춰 관성이 튀지 않는다.
- 표시 인덱스 API — `ScrollDisplayRange VisibleDisplayRange`, `ToDataIndex(displayIndex)`.
  유한 목록에서는 표시 인덱스가 항목 인덱스와 같다.
- 순환에서 달라지는 동작 — 가장 가까운 반복 위치로 가는 `ScrollToIndex`, 같은 항목을 표시하는 모든 칸을 갱신하는 `RefreshItem`,
  뷰포트 시작 항목을 유지하는 `Reload(true)`.
- 순환 스크롤 테스트와 수평 캐러셀·수직 리스트 샘플 팝업.

### 변경

- 샘플을 1920x1080 가로 화면 기준으로 배치하고, 리스트와 8열 그리드의 크기를 조정한다.
- README와 재사용 스크롤 가이드에 순환 스크롤 사용법과 제약을 반영한다.
- 순환을 켜 두는 동안 ScrollRect 의 이동 방식은 `Unrestricted` 로, 위치 스크롤바는 해제된 상태로 동작한다. 끄면 켜기 전 값으로 되돌린다. 직렬화 값은 바뀌지 않는다.
- 순환 모드에서 `VisibleRange`(RangeInt) 는 반복 경계에서 항목 구간이 끊겨 예외를 던진다. `VisibleDisplayRange` 를 쓴다.

## [0.3.0] - 2026-09-13

캔버스 구조를 레이어 단위에서 UI 단위로 옮기고, 대량 목록용 재사용 스크롤을 더한 판.
기존 프리팹과 UIRoot 구성을 바꿔야 하므로 [README 의 이전 안내](../../README.md#설치) 를 따른다.

### 추가

- **재사용 스크롤** `RecyclableScrollView` — 보이는 만큼만 셀을 만들어 돌려 쓴다.
  수직·수평 리스트와 열(행) 수가 고정된 그리드, `ScrollItem<T>` · `ScrollDataSource<TData, TItem>` · `IScrollDataSource`,
  `ScrollToIndex` · `RefreshItem` · `Reload`, `VisibleRange` · `VisibleRangeChanged` · `CreatedCellCount`.
  같은 프레임의 여러 변경은 한 번만 바인딩하고, 드래그 중 위치 이동은 손을 뗀 뒤 적용한다.
  늦게 도착한 비동기 결과는 `IsCurrentBinding` 으로 버린다. 사용법은 `Documentation/RecyclableScroll.md`.
- `UIStackState` — 표시·포인터 입력·가림·Dim 소유 UI 계산을 Unity 오브젝트 없이 떼어 냈다.
- `UICanvasController` — UI 루트 Canvas 의 렌더 모드·배율·정렬 번호·표시·입력을 바뀐 값만 적용한다.
- 에디터 메뉴 **UI System ▸ Canvas 설정 동기화** — UI·Dim 프리팹과 열린 씬의 루트 Canvas 를 공통 설정에 맞춘다.
- `UIElement` 인스펙터의 **기본 설정 적용** — 스크롤은 Viewport·Content·마스크·입력 영역·서브 Canvas 를 구성한다.
- EditMode · PlayMode 테스트와 리스트·그리드 스크롤 샘플.

### 변경

- **UI마다 독립 루트 Canvas 를 쓴다.** UIRoot 와 레이어 그룹에는 Canvas 가 없고, 그룹에 Canvas 가 남아 있으면 그 레이어의 UI 를 열지 않는다.
  역할 클래스가 `Canvas` · `CanvasScaler` · `CanvasGroup` (Toast 를 뺀 UI 는 `GraphicRaycaster` 까지) 를 요구한다.
- **정렬 번호를 스택 순서로 촘촘히 다시 매긴다.** 열린 UI 하나가 레이어에서 두 칸(Dim 자리, UI 루트)을 쓰고, 닫힌 자리에 구멍이 남지 않는다.
  `SortingOrderAllocator` 를 받는 `UIManager` 생성자는 `[Obsolete]` 가 되었고 `UILayerSettings` 를 받는 생성자를 쓴다.
- **`UIDim` 은 독립 루트 Canvas 로 고정되고 정렬 번호만 바뀐다.** 다른 UI 아래로 옮겨 다니지 않는다.
- 가려진 UI 는 루트 Canvas 를 끄고, 모달 아래는 `CanvasGroup.blocksRaycasts` 로 포인터 입력만 막는다. 오브젝트는 켜진 채라 상태가 유지된다.
- 공통 배율은 `UILayerSettings` 에서 관리하고 값을 바꾸면 열린 UI 와 Dim 에 다시 적용한다. `UIScreen` 은 씬의 `CanvasScaler` 를 유지하고 다르면 경고한다.
- 프리팹은 꺼진 대기 영역에서 복제하고, 풀로 반납할 때는 먼저 끈 뒤 옮긴다.
- `UIBootstrap` 과 `UIRootProvider` 가 서로 다른 레이어 설정을 가리키면 시작할 때 경고한다.

### 수정

- 스크롤을 연 팝업에서 Dim 이 팝업보다 위에 그려지던 문제.
- 레이어 캔버스 아래에서 프리팹의 Canvas 설정이 실행 중 중첩 Canvas 로 바뀌어 편집 때와 다르게 보이던 문제.
- 닫기 연출이 실패해도 뷰가 스택에 남던 문제. 이제 스택에서 빠진다.

## [0.2.0] - 2026-09-07

DefenceGame 이식에서 드러난 마찰을 걷어낸 판. 실사용에서만 보이던 것들이라 API 표면이 조금 바뀐다.

### 추가

- `UIBase` 에 무인자 닫기 진입점 `Close()` · `CloseConfirmed()` · `CloseCancelled()`.
  인스펙터의 UnityEvent 는 선택 인자가 있는 메서드도, 열거형을 받는 메서드도 목록에 올리지 않는다.
  이제 버튼 `OnClick` 에서 뷰를 끌어다 셋 중 하나를 바로 고를 수 있다.
- MIT 라이선스. `package.json` 에 `license` 필드가 생겼고 본문은 저장소 루트 `LICENSE` 에 있다.

### 변경

- **`CloseAllAsync()` 가 `UIScreen` 을 남긴다.** 이전에는 스택 바닥의 화면까지 닫아서
  팝업만 정리하려다 HUD 가 통째로 사라졌다. 화면까지 걷어내는 것은 씬 언로드와 `Reset()` 의 일이다.
  화면을 명시적으로 닫으려면 `CloseAllAsync<UIScreen>()` 을 쓴다.
- **`Close(UICloseReason)` 에서 기본값이 빠졌다.** 인자를 주던 기존 호출부는 그대로 동작하고,
  인자 없이 부르던 곳은 새 `Close()` 로 해석된다.

### 수정

- **열기가 도중에 엎어지면 스택을 되감는다.** `PlayOpenAsync` 연출 중 취소되거나 예외가 나면
  예외만 전파되고 뷰는 스택과 정렬 구간을 계속 붙잡고 있었다. 화면에 없는 뷰가 레이어 용량을
  점유하고 가림 계산에도 끼어들던 문제다. 이제 열린 적 없던 상태로 되돌린 뒤 예외를 다시 던진다.

## [0.1.0] - 2026-09-07

UI 스택 시스템의 기초. 스택 관리, 레이어 분리, 정렬 순서 배정, 씬 전환에 걸친 수명 관리의 뼈대를 세웠다.

### 추가

**스택 관리**
- `UIManager` — 열린 UI 를 (레이어, 정렬 순서) 오름차순 단일 스택으로 관리한다.
  열기/닫기, 가림 상태 재계산, 타입별 풀링, 뒤로가기 라우팅을 담당한다.
- `UIBase` — 스택에 참여하는 모든 UI 의 베이스. `WaitForCloseAsync()` 로 닫힘 결과를 기다린다.
- `UIViewOptions` — 인스턴스마다 갈리는 값은 `BlockClose`, `Pooled` 둘뿐이다.
- `UICloseReason` — `Confirmed` / `Cancelled` / `Dismissed` / `ClosedByService`.

**레이어와 뷰 타입**
- 뷰 타입이 자기 레이어를 `sealed override` 로 고정한다.
  `UIScreen` / `UIWindow` / `UIPopup` / `UIOverlay` / `UIToast`.
- `UIElement` — 스택에 참여하지 않는 부품용 베이스.
- `UILayerSettings` — 레이어 이름, `BaseSortingOrder`, 용량, 캔버스 생성 여부와 공통 스케일 설정.
- `UIScreen` 은 `UIRoot` 로 옮기지 않고 씬에 놓인 채로 추적만 한다.
  루트 캔버스인 채로 남아 씬에서 저작한 모습이 그대로 실행된다.

**정렬 순서**
- `SortingOrderAllocator` — 레이어별 커서로 연속 구간을 예약하고, 반납된 구간은
  커서에 닿는 순간 연쇄적으로 회수한다. 용량 초과 시 열기를 거부한다.
- `UseDim` 인 뷰는 자기 캔버스 바로 아래 한 칸을 Dim 자리로 예약한다.

**입력 차단**
- `UIDim` — 앱에 하나뿐인 공유 반투명 판. 보이는 것 중 최상단 모달 자리로 옮겨 다닌다.
  인스턴스가 하나라 반투명이 겹쳐 짙어지지 않는다. 눌러서 닫는 통로도 겸한다.

**씬 수명 관리**
- `sceneLoaded` — 그 씬에 배치된 `UIBase` 를 저작 순서대로 자동 편입한다(`Adopt`).
  씬마다 등록용 컴포넌트를 붙일 필요가 없다.
- `sceneUnloaded` — 그 씬이 소유하던 뷰를 스택에서 빼고 정렬 구간을 반납한다.
  이미 파괴된 참조도 함께 걷어낸다.
- 뷰 출신에 따라 처분이 갈린다. 씬 소유 뷰는 비활성화, 프리팹 뷰는 풀 또는 파괴.

**부팅**
- `UIBootstrap` — `BeforeSceneLoad` 훅에서 영속 영역을 세운다.
  부트스트랩 씬을 강제하지 않아 작업하던 씬에서 그대로 Play 할 수 있다.
  `SubsystemRegistration` 훅으로 도메인 리로드를 꺼도 안전하다.
- `UIRootProvider` — 레이어 캔버스를 실행 시 생성하고 `CanvasScaler` 를 한 곳에서 통일한다.
- 접근점은 `UIManager.Instance` 하나. `UIManager` 의 정적 멤버도 이것뿐이라
  나머지는 전부 생성자 주입이고, DI 컨테이너에 직접 등록해도 된다.

**교체 지점**
- `IUIPrefabProvider` — 프리팹 공급원. 기본 구현은 타입과 프리팹을 직접 참조로 묶는 `UIPrefabTable`.
  Addressables 나 번들로 갈아탈 때 이 구현만 바꾸면 된다.
- `IUIRootProvider` — 레이어 루트 공급원.
- `PlayOpenAsync` / `PlayCloseAsync` — 뷰별 연출. `null` 을 반환하면 즉시 진행한다.

### 알려진 제한

- 테스트가 없다.
- 규약(§규약)을 검사하는 무결성 툴이 없어 어겨도 실행해 봐야 안다.
- `UIToast` 에 자동 소멸이 없다. 호출부가 직접 `Close` 해야 한다.
- `PlayOpenAsync` 도중 취소되면 예외는 나가지만 뷰는 스택에 남는다.

[Unreleased]: https://github.com/Frenil-client/unity-ui-system/compare/v0.3.2...HEAD
[0.3.2]: https://github.com/Frenil-client/unity-ui-system/compare/v0.3.1...v0.3.2
[0.3.1]: https://github.com/Frenil-client/unity-ui-system/compare/v0.3.0...v0.3.1
[0.3.0]: https://github.com/Frenil-client/unity-ui-system/compare/v0.2.0...v0.3.0
[0.2.0]: https://github.com/Frenil-client/unity-ui-system/compare/v0.1.0...v0.2.0
[0.1.0]: https://github.com/Frenil-client/unity-ui-system/releases/tag/v0.1.0
