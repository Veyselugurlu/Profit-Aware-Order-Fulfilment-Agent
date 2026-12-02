using System;
using System.Linq;
using Fulfilment.AI;
using Fulfilment.AI.Bandit;
using Fulfilment.Simulation;
using NUnit.Framework;

namespace Fulfilment.Tests
{
    /// <summary>Mandatory AI 2: the linear contextual bandits (LinUCB, Thompson Sampling) that pick a Utility weight profile per order.</summary>
    public class ContextualBanditTests : SimulationTestBase
    {
        // ------------------------------------------------------------------ the arm model

        private static double[] RandomContext(SeededRng rng, int d) =>
            Enumerable.Range(0, d).Select(i => i == d - 1 ? 1.0 : rng.NextDouble()).ToArray();

        /// <summary>Gauss–Jordan inverse, used only to check the Sherman–Morrison updates.</summary>
        private static double[,] Inverse(double[,] m, int n)
        {
            var a = new double[n, 2 * n];
            for (int i = 0; i < n; i++)
            {
                for (int j = 0; j < n; j++) a[i, j] = m[i, j];
                a[i, n + i] = 1;
            }
            for (int c = 0; c < n; c++)
            {
                int pivot = Enumerable.Range(c, n - c).OrderByDescending(r => Math.Abs(a[r, c])).First();
                for (int j = 0; j < 2 * n; j++) (a[c, j], a[pivot, j]) = (a[pivot, j], a[c, j]);
                double div = a[c, c];
                for (int j = 0; j < 2 * n; j++) a[c, j] /= div;
                for (int r = 0; r < n; r++)
                    if (r != c)
                    {
                        double f = a[r, c];
                        for (int j = 0; j < 2 * n; j++) a[r, j] -= f * a[c, j];
                    }
            }
            var inv = new double[n, n];
            for (int i = 0; i < n; i++)
                for (int j = 0; j < n; j++)
                    inv[i, j] = a[i, n + j];
            return inv;
        }

        [Test]
        public void ShermanMorrison_MatchesTheDirectInverse()
        {
            const int d = 6;
            var rng = new SeededRng(1, RngStream.Policy);
            var model = new LinearArmModel(d, lambda: 2.0);
            var a = new double[d, d];
            for (int i = 0; i < d; i++) a[i, i] = 2.0;
            for (int t = 0; t < 200; t++)
            {
                double[] x = RandomContext(rng, d);
                model.Update(x, rng.NextDouble());
                for (int i = 0; i < d; i++)
                    for (int j = 0; j < d; j++)
                        a[i, j] += x[i] * x[j];
            }
            double[,] direct = Inverse(a, d), updated = model.InverseCopy();
            for (int i = 0; i < d; i++)
                for (int j = 0; j < d; j++)
                    Assert.AreEqual(direct[i, j], updated[i, j], 1e-9, $"[{i},{j}]");
            Assert.AreEqual(200, model.Observations);
        }

        [Test]
        public void DiscountedUpdates_MatchTheDirectInverseOfTheDiscountedMatrix()
        {
            const int d = 5;
            const double lambda = 1.5, gamma = 0.97;
            var rng = new SeededRng(4, RngStream.Policy);
            var model = new LinearArmModel(d, lambda, gamma);
            var a = new double[d, d];
            for (int i = 0; i < d; i++) a[i, i] = lambda;
            for (int t = 0; t < 300; t++)
            {
                double[] x = RandomContext(rng, d);
                model.Update(x, rng.NextDouble());
                // A ← γA + (1 − γ)λI + x xᵀ
                for (int i = 0; i < d; i++)
                    for (int j = 0; j < d; j++)
                        a[i, j] = gamma * a[i, j] + (i == j ? (1 - gamma) * lambda : 0) + x[i] * x[j];
            }
            double[,] direct = Inverse(a, d), updated = model.InverseCopy();
            for (int i = 0; i < d; i++)
                for (int j = 0; j < d; j++)
                    Assert.AreEqual(direct[i, j], updated[i, j], 1e-8, $"[{i},{j}]");
        }

        [Test]
        public void Forgetting_FollowsAChangedEnvironmentFaster()
        {
            const int d = 3;
            double[] before = { 0.8, 0.1, 0.0 }, after = { 0.1, 0.8, 0.0 };
            var rng = new SeededRng(5, RngStream.Policy);
            var plain = new LinearArmModel(d);
            var forgetting = new LinearArmModel(d, 1.0, 0.99);
            for (int t = 0; t < 3000; t++)
            {
                double[] truth = t < 2500 ? before : after;
                double[] x = RandomContext(rng, d);
                double r = truth.Zip(x, (w, v) => w * v).Sum() + 0.02 * rng.NextNormal();
                plain.Update(x, r);
                forgetting.Update(x, r);
            }
            double Error(LinearArmModel m) => m.Theta.Zip(after, (u, v) => Math.Abs(u - v)).Sum();
            // With a memory of ~100 observations the ridge term still pulls the estimate a little towards zero.
            Assert.Less(Error(forgetting), 0.2, "the forgetting model has moved to the new coefficients");
            Assert.Greater(Error(plain), 0.5, "the plain model is still held by the 2500 old observations");
            Assert.Less(Error(forgetting), Error(plain) / 3);
        }

        [Test]
        public void ArmModel_LearnsALinearRewardAndGetsMoreCertain()
        {
            const int d = 4;
            double[] truth = { 0.3, -0.2, 0.5, 0.1 };
            var rng = new SeededRng(2, RngStream.Policy);
            var model = new LinearArmModel(d);
            double[] probe = { 0.5, 0.5, 0.5, 1.0 };
            double before = model.Variance(probe);
            for (int t = 0; t < 2000; t++)
            {
                double[] x = RandomContext(rng, d);
                double r = truth.Zip(x, (w, v) => w * v).Sum() + 0.05 * rng.NextNormal();
                model.Update(x, r);
            }
            double[] theta = model.Theta;
            for (int i = 0; i < d; i++) Assert.AreEqual(truth[i], theta[i], 0.03, $"θ[{i}]");
            Assert.Less(model.Variance(probe), before / 100, "uncertainty shrinks with observations");
            Assert.Greater(model.UpperConfidence(probe, 1.0), model.Mean(probe), "the LinUCB bonus is positive");
        }

        [Test]
        public void ArmModel_SaveLoadAndThompsonDrawsAreReproducible()
        {
            const int d = 5;
            var rng = new SeededRng(3, RngStream.Policy);
            var model = new LinearArmModel(d);
            for (int t = 0; t < 50; t++) model.Update(RandomContext(rng, d), rng.NextDouble());
            var copy = new LinearArmModel(d);
            copy.LoadState(model.SaveState(), 0);
            double[] x = RandomContext(rng, d);
            Assert.AreEqual(model.Mean(x), copy.Mean(x), 1e-12);
            Assert.AreEqual(model.Variance(x), copy.Variance(x), 1e-12);
            Assert.AreEqual(model.SampleScore(x, 0.1, new SeededRng(9, RngStream.Policy)), copy.SampleScore(x, 0.1, new SeededRng(9, RngStream.Policy)));
            Assert.AreEqual(model.Mean(x), model.SampleScore(x, 0.0, new SeededRng(9, RngStream.Policy)), 1e-12, "v = 0 gives the mean");

            double[,] inv = model.InverseCopy(), l = LinearArmModel.Cholesky(inv, d);
            for (int i = 0; i < d; i++)
                for (int j = 0; j < d; j++)
                    Assert.AreEqual(inv[i, j], Enumerable.Range(0, d).Sum(k => l[i, k] * l[j, k]), 1e-9);
        }

        // ------------------------------------------------------------------ the policy in the simulation

        private sealed class Watch : IFulfilmentPolicy
        {
            private readonly ContextualBanditPolicy inner;
            private readonly Action<ContextualBanditPolicy> check;

            public Watch(ContextualBanditPolicy inner, Action<ContextualBanditPolicy> check)
            {
                this.inner = inner;
                this.check = check;
            }

            public string Name => inner.Name;
            public void Reset(int seed) => inner.Reset(seed);
            public void Observe(DecisionFeedback feedback) => inner.Observe(feedback);

            public int Choose(DecisionContext context)
            {
                int chosen = inner.Choose(context);
                check(inner);
                return chosen;
            }
        }

        private ContextualBanditPolicy Bandit(string algorithm = "linucb", bool online = true, double[] state = null, double exploration = 0.5) =>
            new ContextualBanditPolicy(new ContextualBanditConfig
            {
                algorithm = algorithm, exploration = exploration, onlineLearning = online, state = state ?? new double[0]
            }, Configs.Policies.Utility, Configs.Policies.Profiles);

        private SimulationEngine Play(IFulfilmentPolicy policy, string scenario = "high", int seed = 1)
        {
            var engine = new SimulationEngine(Setup(scenario, "volatile", seed), policy);
            engine.RunToEnd();
            return engine;
        }

        [Test]
        public void Context_CoversTheBriefsStateWithValuesBetweenZeroAndOne()
        {
            int decisions = 0;
            Play(new Watch(Bandit(), b =>
            {
                Assert.AreEqual(BanditContext.Count, b.LastContext.Length);
                Assert.That(b.LastContext, Is.All.InRange(0.0, 1.0));
                Assert.AreEqual(b.ArmCount, b.LastScores.Length);
                Assert.AreEqual(b.LastScores.Max(), b.LastScores[b.LastArm], "the highest score is chosen");
                decisions++;
            }));
            Assert.That(decisions, Is.GreaterThan(500));
            // stock, demand, shipping cost, delay and split information (brief, Project 2)
            foreach (string name in new[] { "stok örtüsü", "talep hızı", "en ucuz kargo", "süre payı", "split gerekli" })
                Assert.Contains(name, BanditContext.Names);
        }

        [Test]
        public void EveryDecision_GetsItsDelayedReward([Values("linucb", "thompson")] string algorithm)
        {
            ContextualBanditPolicy bandit = Bandit(algorithm, exploration: algorithm == "linucb" ? 0.5 : 0.1);
            SimulationEngine engine = Play(bandit);
            Assert.AreEqual(engine.Kpis.Orders, bandit.Decisions);
            Assert.AreEqual(bandit.Decisions, bandit.Observed, "every order's reward arrives once its last parcel is delivered");
            Assert.AreEqual(0, bandit.PendingCount);
            Assert.That(bandit.Updates, Is.GreaterThanOrEqualTo(bandit.Observed), "at least the chosen profile learns from every order");
            Assert.That(bandit.Contested, Is.InRange(1, bandit.Decisions - 1), "profiles disagree on some orders, not on all");
            Assert.That(bandit.MeanReward, Is.InRange(0.0, 1.0));
        }

        [Test]
        public void SameSeed_GivesTheSameEpisode([Values("linucb", "thompson")] string algorithm)
        {
            ContextualBanditPolicy a = Bandit(algorithm, exploration: 0.1), b = Bandit(algorithm, exploration: 0.1);
            Assert.AreEqual(Play(a).Kpis.Profit, Play(b).Kpis.Profit);
            CollectionAssert.AreEqual(a.ArmCounts, b.ArmCounts);
            CollectionAssert.AreEqual(a.SaveState(), b.SaveState());
        }

        [Test]
        public void OnlineLearning_ChangesTheModelsOnlyWhenSwitchedOn()
        {
            ContextualBanditPolicy frozen = Bandit(online: false), learning = Bandit(online: true);
            double[] start = frozen.SaveState();
            Play(frozen);
            Play(learning);
            CollectionAssert.AreEqual(start, frozen.SaveState());
            CollectionAssert.AreNotEqual(start, learning.SaveState());
            Assert.AreEqual(0, frozen.Updates);
        }

        [Test]
        public void LearnedState_IsLoadedAndKeptAcrossEpisodes()
        {
            ContextualBanditPolicy trained = Bandit();
            Play(trained, seed: 1);
            double[] state = trained.SaveState();
            CollectionAssert.AreEqual(state, Bandit(state: state).SaveState());
            Assert.Throws<ArgumentException>(() => Bandit(state: new double[7]));

            trained.Reset(2); // a new episode clears the episode counts but not what the models learned
            Assert.AreEqual(0, trained.Decisions);
            CollectionAssert.AreEqual(state, trained.SaveState());
        }

        [Test]
        public void Reward_IsTheShareOfTheOrderMarginKept()
        {
            Assert.AreEqual(0.9, ContextualBanditPolicy.Reward(500, 440, 0, 600), 1e-12);
            Assert.AreEqual(0.8, ContextualBanditPolicy.Reward(500, 500, 120, 600), 1e-12);
            Assert.AreEqual(1.0, ContextualBanditPolicy.Reward(500, 520, 0, 600));
            Assert.AreEqual(0.0, ContextualBanditPolicy.Reward(500, -400, 0, 600));
        }

        [Test]
        public void Factory_OffersTheBanditsOnlyWhenTrained()
        {
            var settings = new PolicySettings { Utility = Configs.Policies.Utility, Profiles = Configs.Policies.Profiles };
            Assert.That(PolicyFactory.Available(settings), Does.Not.Contain(PolicyFactory.LinUcb).And.Not.Contain(PolicyFactory.Thompson));
            Assert.Throws<ArgumentException>(() => PolicyFactory.Create(PolicyFactory.LinUcb, settings));

            double[] state = Bandit().SaveState();
            settings.LinUcb = new ContextualBanditConfig { algorithm = "linucb", state = state };
            settings.Thompson = new ContextualBanditConfig { algorithm = "thompson", exploration = 0.1, state = state };
            Assert.That(PolicyFactory.Available(settings), Does.Contain(PolicyFactory.LinUcb).And.Contain(PolicyFactory.Thompson));
            Assert.AreEqual(PolicyFactory.LinUcb, PolicyFactory.Create(PolicyFactory.LinUcb, settings).Name);
            Assert.AreEqual(PolicyFactory.Thompson, PolicyFactory.Create(PolicyFactory.Thompson, settings).Name);
            foreach (string variant in PolicyFactory.Variants)
                Assert.That(PolicyFactory.Available(settings), Does.Not.Contain(variant), "ablation variants are not offered in the UI");
        }

        [Test]
        public void AblationVariants_AreBuiltFromTheTrainedLinUcb()
        {
            ContextualBanditPolicy trained = Bandit();
            Play(trained);
            var settings = new PolicySettings
            {
                Utility = Configs.Policies.Utility, Profiles = Configs.Policies.Profiles,
                LinUcb = new ContextualBanditConfig { algorithm = "linucb", exploration = 0.5, state = trained.SaveState() }
            };
            var frozen = (ContextualBanditPolicy)PolicyFactory.Create(PolicyFactory.LinUcbFrozen, settings);
            Assert.IsFalse(frozen.OnlineLearning, "adaptation off");
            CollectionAssert.AreEqual(trained.SaveState(), frozen.SaveState());

            var scratch = (ContextualBanditPolicy)PolicyFactory.Create(PolicyFactory.LinUcbScratch, settings);
            Assert.IsTrue(scratch.OnlineLearning);
            CollectionAssert.AreEqual(Bandit().SaveState(), scratch.SaveState(), "no pre-training");
            Assert.AreEqual(PolicyFactory.LinUcbScratch, scratch.Name);
        }
    }
}
