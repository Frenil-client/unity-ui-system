using NUnit.Framework;
using UISystem.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace UISystem.Tests
{
    public sealed class RecyclableScrollViewSetupTests
    {
        private GameObject _root;
        private RecyclableScrollView _view;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("Scroll", typeof(RectTransform));
            _view = _root.AddComponent<RecyclableScrollView>();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_root);
            Undo.ClearAll();
        }

        [Test]
        public void EmptyObject_CreatesUsableHierarchyWithoutChangingRootArea()
        {
            var rect = (RectTransform)_root.transform;
            rect.anchorMin = new Vector2(.2f, .3f);
            rect.anchorMax = new Vector2(.8f, .9f);
            rect.pivot = new Vector2(.3f, .7f);
            rect.sizeDelta = new Vector2(-25, -45);
            rect.anchoredPosition = new Vector2(14, 29);

            RecyclableScrollViewSetup.Apply(_view);

            Assert.That(_view, Is.InstanceOf<UIElement>());
            Assert.That(rect.anchorMin, Is.EqualTo(new Vector2(.2f, .3f)));
            Assert.That(rect.anchorMax, Is.EqualTo(new Vector2(.8f, .9f)));
            Assert.That(rect.pivot, Is.EqualTo(new Vector2(.3f, .7f)));
            Assert.That(rect.sizeDelta, Is.EqualTo(new Vector2(-25, -45)));
            Assert.That(rect.anchoredPosition, Is.EqualTo(new Vector2(14, 29)));
            Assert.That(_root.GetComponent<Canvas>().overrideSorting, Is.False);
            Assert.That(_root.GetComponent<GraphicRaycaster>(), Is.Not.Null);
            Assert.That(_root.GetComponent<CanvasScaler>(), Is.Null);
            Assert.That(_root.GetComponent<Image>().raycastTarget, Is.True);

            var scroll = _root.GetComponent<ScrollRect>();
            Assert.That(scroll.viewport.parent, Is.EqualTo(rect));
            Assert.That(scroll.content.parent, Is.EqualTo(scroll.viewport));
            Assert.That(scroll.viewport.GetComponent<RectMask2D>(), Is.Not.Null);
            Assert.That(scroll.viewport.anchorMin, Is.EqualTo(Vector2.zero));
            Assert.That(scroll.viewport.anchorMax, Is.EqualTo(Vector2.one));
            Assert.That(scroll.viewport.sizeDelta, Is.EqualTo(Vector2.zero));
            Assert.That(scroll.content.pivot, Is.EqualTo(new Vector2(0, 1)));
        }

        [Test]
        public void Reapply_PreservesExistingContentAndAppearance_AndUsesSelectedAxis()
        {
            RecyclableScrollViewSetup.Apply(_view);
            var scroll = _root.GetComponent<ScrollRect>();
            var viewport = scroll.viewport;
            var content = scroll.content;
            viewport.name = "CustomViewport";
            content.name = "CustomContent";
            var child = new GameObject("ExistingContent", typeof(RectTransform));
            child.transform.SetParent(content, false);
            viewport.sizeDelta = new Vector2(-10, -20);
            _root.GetComponent<Image>().color = Color.red;
            scroll.scrollSensitivity = 31;
            var settings = new SerializedObject(_view);
            settings.FindProperty("_axis").intValue = (int)RectTransform.Axis.Horizontal;
            settings.ApplyModifiedPropertiesWithoutUndo();

            RecyclableScrollViewSetup.Apply(_view);
            RecyclableScrollViewSetup.Apply(_view);

            Assert.That(scroll.viewport, Is.SameAs(viewport));
            Assert.That(scroll.content, Is.SameAs(content));
            Assert.That(child.transform.parent, Is.EqualTo(content));
            Assert.That(_root.transform.childCount, Is.EqualTo(1));
            Assert.That(viewport.childCount, Is.EqualTo(1));
            Assert.That(_root.GetComponents<Canvas>().Length, Is.EqualTo(1));
            Assert.That(_root.GetComponents<GraphicRaycaster>().Length, Is.EqualTo(1));
            Assert.That(viewport.sizeDelta, Is.EqualTo(new Vector2(-10, -20)));
            Assert.That(_root.GetComponent<Image>().color, Is.EqualTo(Color.red));
            Assert.That(scroll.scrollSensitivity, Is.EqualTo(31));
            Assert.That(scroll.horizontal, Is.True);
            Assert.That(scroll.vertical, Is.False);
        }

        [Test]
        public void Undo_RemovesGeneratedConfiguration_AndRedoRestoresReferences()
        {
            Undo.IncrementCurrentGroup();
            var group = Undo.GetCurrentGroup();
            RecyclableScrollViewSetup.Apply(_view);
            Undo.FlushUndoRecordObjects();
            Undo.CollapseUndoOperations(group);

            Undo.PerformUndo();

            Assert.That(_root.transform.childCount, Is.Zero);
            Assert.That(_root.GetComponent<Canvas>(), Is.Null);
            Assert.That(_root.GetComponent<GraphicRaycaster>(), Is.Null);
            Assert.That(_root.GetComponent<Image>(), Is.Null);
            Assert.That(_root.GetComponent<ScrollRect>().content, Is.Null);

            Undo.PerformRedo();
            var scroll = _root.GetComponent<ScrollRect>();
            Assert.That(scroll.viewport, Is.Not.Null);
            Assert.That(scroll.content.parent, Is.EqualTo(scroll.viewport));
            Assert.That(_root.GetComponent<GraphicRaycaster>(), Is.Not.Null);
        }
    }
}
