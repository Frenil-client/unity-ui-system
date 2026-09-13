using System.Runtime.CompilerServices;

// 스크롤 엔진의 internal 계산과 상태를 테스트가 직접 검사한다. 테스트 어셈블리는 패키지 밖에 있다.
[assembly: InternalsVisibleTo("UISystem.Tests.EditMode")]
[assembly: InternalsVisibleTo("UISystem.Tests.PlayMode")]

// 패키지 에디터 도구가 런타임과 같은 공통 설정 적용 코드를 쓴다.
[assembly: InternalsVisibleTo("UISystem.Editor")]
