using NUnit.Framework;

namespace UISystem.Tests
{
    public sealed class UIStackStateTests
    {
        private static readonly UIStackState.Entry Screen = new(false, false, false);
        private static readonly UIStackState.Entry Window = new(false, true, false);
        private static readonly UIStackState.Entry Popup = new(true, false, false);
        private static readonly UIStackState.Entry Toast = new(false, false, false);
        private static readonly UIStackState.Entry ClosingPopup = new(true, false, true);

        private static int Run(out UIStackState.Result[] results, params UIStackState.Entry[] entries)
        {
            results = new UIStackState.Result[entries.Length];
            return UIStackState.Compute(entries, results);
        }

        private static void AssertState(UIStackState.Result result, bool visible, bool input, bool covered)
        {
            Assert.That(result.Visible, Is.EqualTo(visible), "Visible");
            Assert.That(result.InputAllowed, Is.EqualTo(input), "InputAllowed");
            Assert.That(result.Covered, Is.EqualTo(covered), "Covered");
        }

        [Test]
        public void Empty_HasNoDim()
        {
            Assert.That(Run(out _), Is.EqualTo(-1));
        }

        [Test]
        public void PopupOverScreen_BlocksScreenInputAndOwnsDim()
        {
            var dim = Run(out var r, Screen, Popup);

            Assert.That(dim, Is.EqualTo(1));
            AssertState(r[0], visible: true, input: false, covered: true);
            AssertState(r[1], visible: true, input: true, covered: false);
        }

        [Test]
        public void HideBelowWindow_HidesEverythingBelow()
        {
            var dim = Run(out var r, Screen, Window, Window);

            Assert.That(dim, Is.EqualTo(-1));
            AssertState(r[0], visible: false, input: false, covered: true);
            AssertState(r[1], visible: false, input: false, covered: true);
            AssertState(r[2], visible: true, input: true, covered: false);
        }

        [Test]
        public void Toast_DoesNotBlockBelow()
        {
            var dim = Run(out var r, Screen, Popup, Toast);

            Assert.That(dim, Is.EqualTo(1));
            AssertState(r[1], visible: true, input: true, covered: false);
            AssertState(r[2], visible: true, input: true, covered: false);
        }

        [Test]
        public void TopModal_OwnsTheSingleDim()
        {
            var dim = Run(out var r, Screen, Popup, Popup);

            Assert.That(dim, Is.EqualTo(2));
            AssertState(r[1], visible: true, input: false, covered: true);
        }

        [Test]
        public void ClosingModal_KeepsBlockingButLosesOwnInput()
        {
            var dim = Run(out var r, Screen, ClosingPopup);

            Assert.That(dim, Is.EqualTo(1));
            AssertState(r[0], visible: true, input: false, covered: true);
            AssertState(r[1], visible: true, input: false, covered: false);
        }

        [Test]
        public void PopupOverWindow_WindowStaysVisibleButBlocked()
        {
            var dim = Run(out var r, Screen, Window, Popup);

            Assert.That(dim, Is.EqualTo(2));
            AssertState(r[0], visible: false, input: false, covered: true);
            AssertState(r[1], visible: true, input: false, covered: true);
        }

        [Test]
        public void HiddenModal_DoesNotOwnDim()
        {
            var dim = Run(out var r, Popup, Window);

            Assert.That(dim, Is.EqualTo(-1));
            AssertState(r[0], visible: false, input: false, covered: true);
        }
    }
}
