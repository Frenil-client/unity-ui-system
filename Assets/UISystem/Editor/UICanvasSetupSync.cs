using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace UISystem.Editor
{
    /// <summary>
    /// UI 프리팹과 열린 씬의 루트 Canvas 구성을 공통 설정(UILayerSettings)에 맞춘다.
    /// 실행 중 자동 구성은 안전장치일 뿐이다. 프리팹에 저장해 두어야 편집 화면이 실행 결과와 같고, 실행 중에 컴포넌트가 생기지 않는다.
    /// </summary>
    public static class UICanvasSetupSync
    {
        [MenuItem("UI System/Canvas 설정 동기화")]
        public static void SyncAll()
        {
            if (!UIRenderProfile.TryFindEditorSource(out var settings))
            {
                Debug.LogError("[UISystem] 공통 설정을 찾지 못했다. Resources/UIBootstrap 을 두거나 UILayerSettings 에셋을 하나만 둔다.");
                return;
            }

            var prefabs = SyncPrefabs(settings, "Assets");
            var sceneObjects = SyncOpenScenes(settings);
            Debug.Log($"[UISystem] Canvas 설정 동기화 완료. 프리팹 {prefabs}개, 열린 씬의 UI {sceneObjects}개를 고쳤다. 씬은 저장해야 반영된다.", settings);
        }

        /// <summary>폴더 아래 UI·Dim 프리팹을 맞춘다. 바뀐 것이 있는 프리팹만 저장한다.</summary>
        /// <returns>저장한 프리팹 수.</returns>
        public static int SyncPrefabs(UILayerSettings settings, params string[] searchFolders)
        {
            var profile = UIRenderProfile.From(settings);
            var saved = 0;

            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", searchFolders))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (asset == null || (asset.GetComponentInChildren<UIBase>(true) == null && asset.GetComponentInChildren<UIDim>(true) == null))
                    continue;

                var root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    if (SyncHierarchy(root, profile) == 0)
                        continue;

                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    saved++;
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }

            return saved;
        }

        private static int SyncOpenScenes(UILayerSettings settings)
        {
            var profile = UIRenderProfile.From(settings);
            var changed = 0;

            for (var i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded)
                    continue;

                var before = changed;
                foreach (var root in scene.GetRootGameObjects())
                    changed += SyncHierarchy(root, profile);

                if (changed != before)
                    EditorSceneManager.MarkSceneDirty(scene);
            }

            return changed;
        }

        private static int SyncHierarchy(GameObject root, in UIRenderProfile profile)
        {
            var changed = 0;

            foreach (var view in root.GetComponentsInChildren<UIBase>(true))
            {
                if (SyncView(view, profile))
                    changed++;
            }

            foreach (var dim in root.GetComponentsInChildren<UIDim>(true))
            {
                if (profile.Apply(dim.GetComponent<Canvas>(), warnIfAdded: false))
                    changed++;
            }

            return changed;
        }

        private static bool SyncView(UIBase view, in UIRenderProfile profile)
        {
            var go = view.gameObject;
            var canvas = view.GetComponent<Canvas>();

            // 씬에 놓인 화면은 저작한 배율을 존중한다. 없는 Scaler 만 공통 값으로 붙이고 다르면 알린다.
            var changed = view is UIScreen
                ? profile.ApplyMissing(canvas, warnIfAdded: false)
                : profile.Apply(canvas, warnIfAdded: false);

            changed |= UIRenderProfile.EnsureComponent<CanvasGroup>(go, false, out _);

            if (view.AcceptsPointerInput)
                changed |= UIRenderProfile.EnsureComponent<GraphicRaycaster>(go, false, out _);

            return changed;
        }
    }
}
