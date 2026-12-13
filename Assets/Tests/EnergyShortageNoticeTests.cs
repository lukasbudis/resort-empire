using System;
using NUnit.Framework;

namespace ResortEmpire
{
    public class EnergyShortageNoticeTests
    {
        [TestCase(3, 0, 3)]
        [TestCase(3, 1, 2)]
        [TestCase(3, 3, 0)]
        [TestCase(3, 10, 0)]
        [TestCase(3, -2, 3)]
        public void GetMissingEnergy_ReturnsShortfallNeverBelowZero(int cost, int energy, int expected)
        {
            Assert.AreEqual(expected, EnergyShortageNotice.GetMissingEnergy(cost, energy));
        }

        [Test]
        public void NewNotice_IsHidden()
        {
            var notice = new EnergyShortageNotice();

            Assert.IsFalse(notice.IsVisible);
            Assert.IsNull(notice.Need);
        }

        [Test]
        public void Show_WithZeroEnergy_ShowsFullCostForThatNeed()
        {
            var notice = new EnergyShortageNotice();

            bool shown = notice.Show(NeedType.Food, 3, 0);

            Assert.IsTrue(shown);
            Assert.AreEqual(NeedType.Food, notice.Need);
            Assert.AreEqual(3, notice.MissingEnergy);
            Assert.AreEqual(EnergyShortageNotice.DefaultDisplaySeconds, notice.RemainingSeconds);
        }

        [Test]
        public void Show_WithEnoughEnergy_StaysHidden()
        {
            var notice = new EnergyShortageNotice();

            Assert.IsFalse(notice.Show(NeedType.Food, 3, 3));
            Assert.IsFalse(notice.IsVisible);
        }

        [Test]
        public void Advance_HidesAfterTwoSeconds()
        {
            var notice = new EnergyShortageNotice();
            notice.Show(NeedType.Food, 3, 1);

            // 1.5 + 0.5 is exact in float; 1.9 + 0.1 would leave 2e-8 s and keep the notice open.
            notice.Advance(1.5f);
            Assert.IsTrue(notice.IsVisible);

            notice.Advance(0.5f);
            Assert.IsFalse(notice.IsVisible);
            Assert.AreEqual(0, notice.MissingEnergy);
        }

        [Test]
        public void SecondShow_ReplacesNeedAndRestartsTimer()
        {
            var notice = new EnergyShortageNotice();
            notice.Show(NeedType.Food, 3, 0);
            notice.Advance(1.5f);

            notice.Show(NeedType.Drinks, 3, 2);

            Assert.AreEqual(NeedType.Drinks, notice.Need);
            Assert.AreEqual(1, notice.MissingEnergy);
            Assert.AreEqual(EnergyShortageNotice.DefaultDisplaySeconds, notice.RemainingSeconds);
        }

        [Test]
        public void Hide_RaisesChangedOnlyWhenVisible()
        {
            var notice = new EnergyShortageNotice();
            int changes = 0;
            notice.Changed += () => changes++;

            notice.Hide();
            notice.Show(NeedType.Food, 3, 0);
            notice.Hide();

            Assert.AreEqual(2, changes);
            Assert.IsFalse(notice.IsVisible);
        }

        [Test]
        public void OnEnergyChanged_UpdatesAmountAndHidesWhenEnough()
        {
            var notice = new EnergyShortageNotice();
            notice.Show(NeedType.Food, 3, 0);

            notice.OnEnergyChanged(3, 2);
            Assert.AreEqual(1, notice.MissingEnergy);

            notice.OnEnergyChanged(3, 5);
            Assert.IsFalse(notice.IsVisible);
        }

        [TestCase(0f)]
        [TestCase(-1f)]
        [TestCase(float.NaN)]
        public void Constructor_RejectsInvalidDuration(float seconds)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new EnergyShortageNotice(seconds));
        }
    }
}
