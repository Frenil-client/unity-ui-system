using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem.UI;
#endif

namespace UISystem.Samples
{
    /// <summary>
    /// 샘플 씬의 주 화면. 씬 전환·겹치기와 샘플 팝업 열기 버튼을 화면 안에 둔다.
    /// 로비와 전투 화면이 같은 버튼 구성을 쓰고 이동할 상대 씬만 다르다.
    /// </summary>
    public abstract class SampleNavigationScreen : UIScreen
    {
        [SerializeField] private string _otherScene;
        [SerializeField] private Text _status;
        [SerializeField] private Button _switchButton;
        [SerializeField] private Button _additiveButton;
        [SerializeField] private Button _unloadButton;
        [SerializeField] private Button _confirmPopupButton;
        [SerializeField] private Button _scrollListButton;
        [SerializeField] private Button _scrollGridButton;
        [SerializeField] private Button _loopScrollButton;
        [SerializeField] private Button _backButton;

        private int _shownActiveScene;
        private int _shownSceneCount = -1;
        private int _shownOpenCount = -1;

        protected virtual void Awake()
        {
            EnsureEventSystem();

            _switchButton.onClick.AddListener(() => SceneManager.LoadScene(_otherScene, LoadSceneMode.Single));
            _additiveButton.onClick.AddListener(() => SceneManager.LoadScene(_otherScene, LoadSceneMode.Additive));
            _unloadButton.onClick.AddListener(UnloadTopScene);
            _confirmPopupButton.onClick.AddListener(() => OpenPopup<SampleConfirmPopup>());
            _scrollListButton.onClick.AddListener(() => OpenPopup<SampleScrollListPopup>());
            _scrollGridButton.onClick.AddListener(() => OpenPopup<SampleScrollGridPopup>());
            // 나중에 추가된 버튼이라 그 전에 만든 씬에는 연결되지 않았을 수 있다.
            if (_loopScrollButton != null)
                _loopScrollButton.onClick.AddListener(() => OpenPopup<SampleLoopScrollPopup>());
            _backButton.onClick.AddListener(() => UIManager.Instance?.OnBackPressed());

            // 상대 씬 이름은 씬마다 다르므로 라벨은 실행 시 채운다.
            SetLabel(_switchButton, $"{_otherScene} 으로 전환 (Single)");
            SetLabel(_additiveButton, $"{_otherScene} 겹치기 (Additive)");
        }

        private void Update() => RefreshStatus();

        private void RefreshStatus()
        {
            var manager = UIManager.Instance;
            var openCount = manager?.OpenCount ?? -1;
            var active = SceneManager.GetActiveScene();
            var sceneCount = SceneManager.sceneCount;

            // 바뀌었을 때만 문자열을 만든다.
            if (active.handle == _shownActiveScene && sceneCount == _shownSceneCount && openCount == _shownOpenCount)
                return;

            _shownActiveScene = active.handle;
            _shownSceneCount = sceneCount;
            _shownOpenCount = openCount;
            _status.text = $"활성 씬 {active.name} · 로드된 씬 {sceneCount} · " +
                           (manager == null ? "UIManager 없음" : $"스택 {openCount}");
        }

        /// <summary>
        /// 버튼과 스크롤 드래그에 필요하다. 씬마다 두면 겹치기(Additive) 때 둘이 되므로
        /// 없을 때 하나만 만들어 씬 전환에도 남긴다.
        /// </summary>
        private static void EnsureEventSystem()
        {
            if (FindAnyObjectByType<EventSystem>() != null)
                return;

            var go = new GameObject("EventSystem", typeof(EventSystem));
#if ENABLE_INPUT_SYSTEM
            go.AddComponent<InputSystemUIInputModule>();
#else
            go.AddComponent<StandaloneInputModule>();
#endif
            DontDestroyOnLoad(go);
        }

        private static void UnloadTopScene()
        {
            if (SceneManager.sceneCount <= 1)
                return;

            SceneManager.UnloadSceneAsync(SceneManager.GetSceneAt(SceneManager.sceneCount - 1));
        }

        private static async void OpenPopup<T>() where T : UIPopup
        {
            var manager = UIManager.Instance;
            if (manager == null)
                return;

            await manager.OpenAsync<T>();
        }

        private static void SetLabel(Button button, string text)
        {
            var label = button.GetComponentInChildren<Text>(true);
            if (label != null)
                label.text = text;
        }
    }
}
