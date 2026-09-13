using NUnit.Framework;
using UISystem.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace UISystem.Tests
{
    public sealed class UICanvasSetupSyncTests
    {
        private const string Folder = "Assets/__UISystemSyncTest";

        private UILayerSettings _settings;

        [SetUp]
        public void SetUp()
        {
            _settings = ScriptableObject.CreateInstance<UILayerSettings>();
            AssetDatabase.CreateFolder("Assets", "__UISystemSyncTest");
        }

        [TearDown]
        public void TearDown()
        {
            AssetDatabase.DeleteAsset(Folder);
            Object.DestroyImmediate(_settings);
        }

        [Test]
        public void SyncPrefabs_AppliesProfile_AndIsIdempotent()
        {
            var go = new GameObject("Dim", typeof(RectTransform), typeof(Image));
            go.AddComponent<UIDim>();
            go.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            go.GetComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;

            var path = $"{Folder}/Dim.prefab";
            PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);

            Assert.That(UICanvasSetupSync.SyncPrefabs(_settings, Folder), Is.EqualTo(1));

            var saved = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var scaler = saved.GetComponent<CanvasScaler>();
            Assert.That(saved.GetComponent<Canvas>().renderMode, Is.EqualTo(RenderMode.ScreenSpaceOverlay));
            Assert.That(scaler.uiScaleMode, Is.EqualTo(CanvasScaler.ScaleMode.ScaleWithScreenSize));
            Assert.That(scaler.referenceResolution, Is.EqualTo(_settings.ReferenceResolution));
            Assert.That(scaler.matchWidthOrHeight, Is.EqualTo(_settings.MatchWidthOrHeight));

            Assert.That(UICanvasSetupSync.SyncPrefabs(_settings, Folder), Is.EqualTo(0), "이미 맞으면 저장하지 않는다");
        }
    }
}
