using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace ResortEmpire
{
    // SCRUM-185 (NFR-09): kedy sa ukáže ktorá nápoveda prvého hrania, bez scény.
    public class FirstPlayHintsTests
    {
        private const string MinimalConfig = "{\"workerConfig\":{\"unstaffedPerformanceMultiplier\":0.33}," +
            "\"needStateConfig\":{\"bottleneckThreshold\":4},\"resourceConfig\":{}";

        private List<string> savedProgress;

        [SetUp]
        public void SetUp()
        {
            savedProgress = HintProgress.GetShown();
            HintProgress.Reset();
            UtilConfig.loadConfig();
            UtilConfig.setFastMode(false);
        }

        [TearDown]
        public void TearDown()
        {
            UtilConfig.setFastMode(false);
            HintProgress.Restore(savedProgress);
        }

        private static FirstPlayHints Create(float delaySeconds) => new FirstPlayHints(() => delaySeconds);

        private static void Tick(FirstPlayHints hints, int count)
        {
            for (int i = 0; i < count; i++)
                hints.OnTick();
        }

        [Test]
        public void FirstStartHintShowsOnceBeforeTheFirstWave()
        {
            var hints = Create(10f);
            var changes = new List<FirstPlayHint>();
            hints.CurrentChanged += changes.Add;

            hints.OnGameReady(GameState.AwaitingWave, 0, false);

            Assert.AreEqual(FirstPlayHint.FirstStart, hints.Current);
            Assert.IsTrue(HintProgress.HasShown(HintProgress.FirstStart));
            CollectionAssert.AreEqual(new[] { FirstPlayHint.FirstStart }, changes);

            // The scene is loaded again (e.g. the game restarts) without New Game.
            var again = Create(10f);
            again.OnGameReady(GameState.AwaitingWave, 0, false);
            Assert.AreEqual(FirstPlayHint.None, again.Current);
        }

        [TestCase(GameState.AwaitingWave, 2, true)]
        [TestCase(GameState.AwaitingWave, 0, true)]
        [TestCase(GameState.WaveInProgress, 1, false)]
        [TestCase(GameState.AllWavesCompleted, 8, true)]
        public void FirstStartHintIsNotShownOutsideTheStartOfANewGame(GameState state, int waveId, bool hasResult)
        {
            var hints = Create(10f);

            hints.OnGameReady(state, waveId, hasResult);

            Assert.AreEqual(FirstPlayHint.None, hints.Current);
            Assert.IsFalse(HintProgress.HasShown(HintProgress.FirstStart));
        }

        [Test]
        public void FirstStartHintHidesWhenTheWaveStarts()
        {
            var hints = Create(10f);
            hints.OnGameReady(GameState.AwaitingWave, 0, false);

            hints.OnGameStateChanged(GameState.WaveInProgress);

            Assert.AreEqual(FirstPlayHint.None, hints.Current);
        }

        [Test]
        public void BottleneckHintWaitsForTheDelayInSimulationSteps()
        {
            var hints = Create(10f);
            hints.OnGameStateChanged(GameState.WaveInProgress);

            hints.OnNeedStateChanged(NeedState.Bottleneck);
            Tick(hints, 99);

            Assert.AreEqual(FirstPlayHint.None, hints.Current);
            Assert.IsTrue(hints.IsBottleneckCountdownRunning);
            Assert.IsFalse(HintProgress.HasShown(HintProgress.FirstBottleneck));

            hints.OnTick();

            Assert.AreEqual(FirstPlayHint.FirstBottleneck, hints.Current);
            Assert.IsFalse(hints.IsBottleneckCountdownRunning);
            Assert.IsTrue(HintProgress.HasShown(HintProgress.FirstBottleneck));
        }

        [Test]
        public void TicksBeforeTheBottleneckAndOtherStatesDoNotStartTheCountdown()
        {
            var hints = Create(10f);

            Tick(hints, 500);
            hints.OnNeedStateChanged(NeedState.Ok);
            hints.OnNeedStateChanged(NeedState.Recovering);
            hints.OnNeedStateChanged(NeedState.Satisfied);
            Tick(hints, 500);

            Assert.IsFalse(hints.IsBottleneckCountdownRunning);
            Assert.AreEqual(FirstPlayHint.None, hints.Current);
        }

        [TestCase(false, 10f, 100)]
        [TestCase(true, 1f, 10)]
        public void BottleneckDelayComesFromTheNormalOrTheFastConfig(bool fastMode, float expectedDelay, int expectedTicks)
        {
            UtilConfig.setFastMode(fastMode);
            Assert.AreEqual(expectedDelay, UtilConfig.getBottleneckHintDelay(), 0.0001f);

            var hints = new FirstPlayHints(UtilConfig.getBottleneckHintDelay);
            hints.OnNeedStateChanged(NeedState.Bottleneck);
            Tick(hints, expectedTicks - 1);
            Assert.AreEqual(FirstPlayHint.None, hints.Current);

            hints.OnTick();
            Assert.AreEqual(FirstPlayHint.FirstBottleneck, hints.Current);
        }

        [Test]
        public void WorkerMovedBeforeTheDelayCancelsTheHintAndMarksItShown()
        {
            var hints = Create(10f);
            hints.OnNeedStateChanged(NeedState.Bottleneck);
            Tick(hints, 50);

            hints.OnWorkerMoved();
            Tick(hints, 200);

            Assert.AreEqual(FirstPlayHint.None, hints.Current);
            Assert.IsFalse(hints.IsBottleneckCountdownRunning);
            Assert.IsTrue(HintProgress.HasShown(HintProgress.FirstBottleneck));
        }

        [Test]
        public void OpeningTheWorkerScreenBeforeTheDelayCancelsTheHint()
        {
            var hints = Create(10f);
            hints.OnNeedStateChanged(NeedState.Bottleneck);
            Tick(hints, 50);

            hints.OnWorkerScreenOpened();
            Tick(hints, 200);

            Assert.AreEqual(FirstPlayHint.None, hints.Current);
            Assert.IsTrue(HintProgress.HasShown(HintProgress.FirstBottleneck));
        }

        [Test]
        public void SecondBottleneckDoesNotRestartOrRearmTheHint()
        {
            var hints = Create(10f);
            hints.OnNeedStateChanged(NeedState.Bottleneck);
            Tick(hints, 60);

            // Another need enters BOTTLENECK during the countdown: the countdown does not restart.
            hints.OnNeedStateChanged(NeedState.Bottleneck);
            Tick(hints, 40);
            Assert.AreEqual(FirstPlayHint.FirstBottleneck, hints.Current);

            hints.Dismiss();
            hints.OnGameStateChanged(GameState.AwaitingWave);
            hints.OnGameStateChanged(GameState.WaveInProgress);
            hints.OnNeedStateChanged(NeedState.Bottleneck);
            Tick(hints, 500);

            Assert.IsFalse(hints.IsBottleneckCountdownRunning);
            Assert.AreEqual(FirstPlayHint.None, hints.Current);
        }

        [Test]
        public void BottleneckAfterACancelledHintDoesNotRearmIt()
        {
            var hints = Create(10f);
            hints.OnNeedStateChanged(NeedState.Bottleneck);
            hints.OnWorkerMoved();

            hints.OnNeedStateChanged(NeedState.Bottleneck);
            Tick(hints, 500);

            Assert.IsFalse(hints.IsBottleneckCountdownRunning);
            Assert.AreEqual(FirstPlayHint.None, hints.Current);
        }

        [Test]
        public void WaveEndingBeforeTheDelayUsesUpTheFirstBottleneck()
        {
            var hints = Create(10f);
            hints.OnNeedStateChanged(NeedState.Bottleneck);
            Tick(hints, 30);

            hints.OnGameStateChanged(GameState.AwaitingWave);
            Tick(hints, 200);

            Assert.AreEqual(FirstPlayHint.None, hints.Current);
            Assert.IsTrue(HintProgress.HasShown(HintProgress.FirstBottleneck));
        }

        [Test]
        public void PauseKeepsTheCountdown()
        {
            var hints = Create(10f);
            hints.OnNeedStateChanged(NeedState.Bottleneck);
            Tick(hints, 70);

            // During the pause the runner raises no ticks.
            hints.OnGameStateChanged(GameState.WavePaused);
            hints.OnGameStateChanged(GameState.WaveInProgress);
            Assert.IsTrue(hints.IsBottleneckCountdownRunning);

            Tick(hints, 30);
            Assert.AreEqual(FirstPlayHint.FirstBottleneck, hints.Current);
        }

        [Test]
        public void VisibleBottleneckHintHidesWhenAWorkerMovesOrTheWaveEnds()
        {
            var hints = Create(1f);
            hints.OnNeedStateChanged(NeedState.Bottleneck);
            Tick(hints, 10);
            Assert.AreEqual(FirstPlayHint.FirstBottleneck, hints.Current);

            hints.OnWorkerMoved();
            Assert.AreEqual(FirstPlayHint.None, hints.Current);

            HintProgress.Reset();
            hints = Create(1f);
            hints.OnNeedStateChanged(NeedState.Bottleneck);
            Tick(hints, 10);
            hints.OnGameStateChanged(GameState.AwaitingWave);
            Assert.AreEqual(FirstPlayHint.None, hints.Current);
        }

        [Test]
        public void ZeroDelayShowsTheBottleneckHintAtOnce()
        {
            var hints = Create(0f);

            hints.OnNeedStateChanged(NeedState.Bottleneck);

            Assert.AreEqual(FirstPlayHint.FirstBottleneck, hints.Current);
        }

        [Test]
        public void UpgradeHintShowsOnceAndHidesWhenS5Closes()
        {
            var hints = Create(10f);

            hints.OnUpgradeScreenVisibilityChanged(true);
            Assert.AreEqual(FirstPlayHint.FirstUpgrade, hints.Current);
            Assert.IsTrue(HintProgress.HasShown(HintProgress.FirstUpgrade));

            hints.OnUpgradeScreenVisibilityChanged(false);
            Assert.AreEqual(FirstPlayHint.None, hints.Current);

            hints.OnUpgradeScreenVisibilityChanged(true);
            Assert.AreEqual(FirstPlayHint.None, hints.Current);
        }

        [Test]
        public void AreaHintShowsOnceAndHidesWhenS9Closes()
        {
            var hints = Create(10f);

            hints.OnAreaScreenVisibilityChanged(true);
            Assert.AreEqual(FirstPlayHint.FirstArea, hints.Current);
            Assert.IsTrue(HintProgress.HasShown(HintProgress.FirstArea));

            hints.OnAreaScreenVisibilityChanged(false);
            Assert.AreEqual(FirstPlayHint.None, hints.Current);

            hints.OnAreaScreenVisibilityChanged(true);
            Assert.AreEqual(FirstPlayHint.None, hints.Current);
        }

        [Test]
        public void ClosingAnotherScreenDoesNotHideTheCurrentHint()
        {
            var hints = Create(10f);
            hints.OnAreaScreenVisibilityChanged(true);

            hints.OnUpgradeScreenVisibilityChanged(false);

            Assert.AreEqual(FirstPlayHint.FirstArea, hints.Current);
        }

        [Test]
        public void DismissHidesTheHintButItStaysShown()
        {
            var hints = Create(10f);
            hints.OnGameReady(GameState.AwaitingWave, 0, false);

            hints.Dismiss();

            Assert.AreEqual(FirstPlayHint.None, hints.Current);
            Assert.IsTrue(HintProgress.HasShown(HintProgress.FirstStart));
        }

        [Test]
        public void RestoredProgressSuppressesAllHints()
        {
            HintProgress.Restore(new[]
            {
                HintProgress.FirstStart, HintProgress.FirstBottleneck,
                HintProgress.FirstUpgrade, HintProgress.FirstArea
            });
            var hints = Create(1f);
            var changes = new List<FirstPlayHint>();
            hints.CurrentChanged += changes.Add;

            hints.OnGameReady(GameState.AwaitingWave, 0, false);
            hints.OnNeedStateChanged(NeedState.Bottleneck);
            Tick(hints, 100);
            hints.OnUpgradeScreenVisibilityChanged(true);
            hints.OnAreaScreenVisibilityChanged(true);

            CollectionAssert.IsEmpty(changes);
            Assert.IsFalse(hints.IsBottleneckCountdownRunning);
        }

        [Test]
        public void ResetAfterNewGameShowsTheFirstStartHintAgain()
        {
            Create(10f).OnGameReady(GameState.AwaitingWave, 0, false);

            HintProgress.Reset();
            var hints = Create(10f);
            hints.OnGameReady(GameState.AwaitingWave, 0, false);

            Assert.AreEqual(FirstPlayHint.FirstStart, hints.Current);
        }

        [Test]
        public void EveryHintHasAnIdAndAShortText()
        {
            foreach (FirstPlayHint hint in Enum.GetValues(typeof(FirstPlayHint)))
            {
                if (hint == FirstPlayHint.None)
                {
                    Assert.IsNull(FirstPlayHints.GetHintId(hint));
                    continue;
                }

                Assert.IsFalse(string.IsNullOrEmpty(FirstPlayHints.GetHintId(hint)), hint.ToString());
                string text = FirstPlayHints.GetText(hint);
                Assert.IsFalse(string.IsNullOrEmpty(text), hint.ToString());
                Assert.LessOrEqual(text.Length, 110, hint.ToString());
            }
        }

        [Test]
        public void HintSettingsAreReadFromTheProjectConfig()
        {
            Assert.AreEqual(10f, UtilConfig.getBottleneckHintDelay(), 0.0001f);
            Assert.AreEqual(8f, UtilConfig.getHintDuration(), 0.0001f);

            // The display time is real time, so fast mode keeps it.
            UtilConfig.setFastMode(true);
            Assert.AreEqual(1f, UtilConfig.getBottleneckHintDelay(), 0.0001f);
            Assert.AreEqual(8f, UtilConfig.getHintDuration(), 0.0001f);
        }

        [Test]
        public void ConfigWithoutHintSectionUsesDefaults()
        {
            var config = UtilConfig.ParseConfig(MinimalConfig + "}");

            Assert.IsNotNull(config.hint_settings);
            Assert.AreEqual(10f, config.hint_settings.bottleneck_hint_delay, 0.0001f);
            Assert.AreEqual(8f, config.hint_settings.hint_duration, 0.0001f);
        }

        [Test]
        public void HintSectionWithoutAKeyKeepsItsDefault()
        {
            var config = UtilConfig.ParseConfig(MinimalConfig + ",\"hint_settings\":{\"hint_duration\":5}}");

            Assert.AreEqual(10f, config.hint_settings.bottleneck_hint_delay, 0.0001f);
            Assert.AreEqual(5f, config.hint_settings.hint_duration, 0.0001f);
        }

        [Test]
        public void FastConfigWithoutHintSectionFallsBackToTheNormalDelay()
        {
            var fast = UtilConfig.ParseFastConfig("{\"wave_settings\":{\"wave_timer\":9}}");

            // JsonUtility creates the missing section with 0, which means "use config.json".
            Assert.IsTrue(fast.hint_settings == null || fast.hint_settings.bottleneck_hint_delay <= 0f);
        }

        [TestCase("{\"bottleneck_hint_delay\":-1}", "bottleneck_hint_delay")]
        [TestCase("{\"hint_duration\":0}", "hint_duration")]
        public void InvalidHintSettingsAreRejected(string hintSection, string expectedParam)
        {
            var error = Assert.Throws<ArgumentOutOfRangeException>(
                () => UtilConfig.ParseConfig(MinimalConfig + ",\"hint_settings\":" + hintSection + "}"));
            Assert.AreEqual(expectedParam, error.ParamName);
        }

        [TestCase(-1f, 10f)]
        [TestCase(float.NaN, 10f)]
        [TestCase(0f, 0f)]
        [TestCase(2.5f, 2.5f)]
        public void MissingOrInvalidDelayFallsBackToTheDefault(float configured, float expected)
        {
            Assert.AreEqual(expected, FirstPlayHints.ResolveBottleneckDelay(configured), 0.0001f);
        }

        [TestCase(-1f, 8f)]
        [TestCase(0f, 8f)]
        [TestCase(float.PositiveInfinity, 8f)]
        [TestCase(4f, 4f)]
        public void MissingOrInvalidDisplayTimeFallsBackToTheDefault(float configured, float expected)
        {
            Assert.AreEqual(expected, FirstPlayHints.ResolveDisplaySeconds(configured), 0.0001f);
        }

        [Test]
        public void MissingDelayProviderUsesTheDefaultDelay()
        {
            var hints = new FirstPlayHints(null);
            hints.OnNeedStateChanged(NeedState.Bottleneck);
            Tick(hints, 99);
            Assert.AreEqual(FirstPlayHint.None, hints.Current);

            hints.OnTick();
            Assert.AreEqual(FirstPlayHint.FirstBottleneck, hints.Current);
        }
    }
}
