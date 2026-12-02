using System;
using System.Collections.Generic;
using System.Linq;
using Fulfilment.AI.Bandit;
using Fulfilment.Simulation;

namespace Fulfilment.AI
{
    /// <summary>Settings and learned state of a contextual bandit (policies/linucb.json, policies/thompson.json).</summary>
    [Serializable]
    public sealed class ContextualBanditConfig
    {
        /// <summary>"linucb" or "thompson".</summary>
        public string algorithm = "linucb";

        /// <summary>LinUCB: weight of the uncertainty bonus. Thompson Sampling: scale v of the sampling covariance.</summary>
        public double exploration = 0.5;

        /// <summary>Ridge regulariser: every arm starts from A = λI.</summary>
        public double lambda = 1.0;

        /// <summary>Forgetting factor γ of every arm model (1 = no forgetting); see <see cref="LinearArmModel.Discount"/>.</summary>
        public double discount = 1.0;

        /// <summary>Whether the arm models keep learning from every delivered order while the agent runs (the adaptation).</summary>
        public bool onlineLearning = true;

        /// <summary>Loss (TL) that maps to reward 0; reward = 1 − loss / costScale, clipped to 0–1.</summary>
        public double costScale = 600;

        /// <summary>How much of the plan's opportunity cost (stock taken below safety, an estimate) counts as loss; 1 follows the design.</summary>
        public double opportunityWeight = 1;

        /// <summary>Learned A⁻¹, b and count of every arm, one after another; empty means untrained.</summary>
        public double[] state = new double[0];

        public string source;
        public double validationProfitPerOrder;

        public bool IsThompson => string.Equals(algorithm, "thompson", StringComparison.OrdinalIgnoreCase);

        public ContextualBanditConfig Clone()
        {
            var copy = (ContextualBanditConfig)MemberwiseClone();
            copy.state = (double[])(state ?? new double[0]).Clone();
            return copy;
        }
    }

    /// <summary>
    /// Mandatory AI 2: a linear contextual bandit that adapts the Utility AI's weights over time. Each arriving order is a
    /// round. The agent reads the order's context (<see cref="BanditContext"/>: stock, demand, shipping cost, delay and
    /// split information) and, for each Utility weight profile (the arms: balanced, cost-first, speed-first, stock-saving),
    /// estimates the reward with a ridge-regression model. LinUCB picks the profile with the highest mean plus uncertainty
    /// bonus; Thompson Sampling picks the profile whose randomly drawn estimate is highest. The Utility AI then decides
    /// with that profile, so every decision keeps its per-criterion explanation. When the order's last parcel is
    /// delivered the realised outcome comes back and the models are updated (Sherman–Morrison).
    /// Reward = 1 − loss / costScale, loss = order margin if everything shipped − (realised profit − w · opportunity cost).
    /// Profiles whose Utility decision is the same plan as the chosen one would have had exactly the same outcome, so their
    /// models are updated with the same reward; on most orders the profiles agree.
    /// </summary>
    public sealed class ContextualBanditPolicy : IFulfilmentPolicy, IExplainablePolicy
    {
        private sealed class Pending
        {
            public double[] Context;
            public int Arm;
            public double FullMargin;
            public bool[] SamePlan;
        }

        private readonly ContextualBanditConfig config;
        private readonly UtilityScorer scorer;
        private readonly WeightProfilesConfig profiles;
        private readonly LinearArmModel[] arms;
        private readonly Dictionary<int, Pending> pending = new Dictionary<int, Pending>();
        private readonly Queue<int> arrivals = new Queue<int>();
        private SeededRng rng = new SeededRng(0, RngStream.Policy);

        public string Name { get; }
        public DecisionTrace LastTrace { get; private set; }
        public bool OnlineLearning { get; set; }
        public int ArmCount => arms.Length;
        public static int Dimension => BanditContext.Count + 1; // the eleven context values and a constant 1

        // Per-episode statistics, cleared by Reset.
        public int Decisions { get; private set; }
        public int Observed { get; private set; }
        public int Updates { get; private set; }
        public int Contested { get; private set; }
        public double RewardSum { get; private set; }
        public int[] ArmCounts { get; private set; }
        public double MeanReward => Observed > 0 ? RewardSum / Observed : 0;
        public int PendingCount => pending.Count;

        // The last decision, for the decision panel and the tests.
        public double[] LastContext { get; private set; }
        public double[] LastMeans { get; private set; }
        public double[] LastScores { get; private set; }
        public int LastArm { get; private set; } = -1;
        public bool LastContested { get; private set; }

        public ContextualBanditPolicy(ContextualBanditConfig config, UtilityConfig utility, WeightProfilesConfig profiles, string name = null)
        {
            this.config = config ?? throw new ArgumentNullException(nameof(config));
            this.profiles = profiles ?? throw new ArgumentNullException(nameof(profiles));
            scorer = new UtilityScorer(utility);
            List<string> errors = profiles.Validate(scorer.Keys.Count);
            if (errors.Count > 0) throw new ArgumentException("Invalid weight profiles:\n- " + string.Join("\n- ", errors));
            if (config.exploration < 0) throw new ArgumentException("exploration must not be negative");
            if (config.costScale <= 0) throw new ArgumentException("costScale must be positive");

            if (config.discount <= 0 || config.discount > 1) throw new ArgumentException("discount must be in (0, 1]");
            arms = Enumerable.Range(0, profiles.profiles.Length).Select(_ => new LinearArmModel(Dimension, config.lambda, config.discount)).ToArray();
            if (config.state != null && config.state.Length > 0)
            {
                int length = LinearArmModel.StateLength(Dimension);
                if (config.state.Length != length * arms.Length)
                    throw new ArgumentException($"The learned state has {config.state.Length} values, expected {length * arms.Length}.");
                for (int a = 0; a < arms.Length; a++) arms[a].LoadState(config.state, a * length);
            }
            OnlineLearning = config.onlineLearning;
            Name = name ?? (config.IsThompson ? "Thompson" : "LinUCB");
            ArmCounts = new int[arms.Length];
        }

        public LinearArmModel Arm(int index) => arms[index];

        public double[] SaveState() => arms.SelectMany(a => a.SaveState()).ToArray();

        /// <summary>New episode: forget orders in flight and the episode counts; the arm models keep what they learned.</summary>
        public void Reset(int seed)
        {
            rng = new SeededRng(seed, RngStream.Policy);
            pending.Clear();
            arrivals.Clear();
            LastTrace = null;
            Decisions = Observed = Updates = Contested = 0;
            RewardSum = 0;
            ArmCounts = new int[arms.Length];
            LastContext = LastMeans = LastScores = null;
            LastArm = -1;
            LastContested = false;
        }

        public int Choose(DecisionContext context)
        {
            while (arrivals.Count > 0 && arrivals.Peek() <= context.Tick - 60) arrivals.Dequeue();
            double[] features = BanditContext.Features(context, arrivals.Count);
            arrivals.Enqueue(context.Tick);
            double[] x = features.Append(1.0).ToArray();

            double[] means = arms.Select(a => a.Mean(x)).ToArray();
            double[] scores = config.IsThompson
                ? arms.Select(a => a.SampleScore(x, config.exploration, rng)).ToArray()
                : arms.Select(a => a.UpperConfidence(x, config.exploration)).ToArray();
            int arm = ArgMax(scores);

            // What every profile would decide; where they agree the choice does not change the outcome.
            DecisionTrace[] traces = profiles.profiles.Select(p => scorer.Score(context, p.weights, Name)).ToArray();
            bool[] samePlan = traces.Select(t => t.Chosen == traces[arm].Chosen).ToArray();
            bool contested = samePlan.Any(s => !s);

            pending[context.Order.Id] = new Pending { Context = x, Arm = arm, FullMargin = BanditContext.FullMargin(context), SamePlan = samePlan };
            Decisions++;
            if (contested) Contested++;
            ArmCounts[arm]++;
            LastContext = features;
            LastMeans = means;
            LastScores = scores;
            LastArm = arm;
            LastContested = contested;

            WeightProfile profile = profiles.profiles[arm];
            LastTrace = traces[arm];
            LastTrace.Rule = config.IsThompson
                ? "Thompson Sampling: her ağırlık profili için ödül tahmini belirsizliğiyle birlikte rastgele çekilir, en yüksek çıkan profil seçilir; planları o profille Utility AI puanlar. Teslimde gelen gerçek sonuçtan öğrenir."
                : "LinUCB: her ağırlık profili için ödül tahminine belirsizlik payı eklenir, en yüksek skor seçilir; planları o profille Utility AI puanlar. Teslimde gelen gerçek sonuçtan öğrenir.";
            LastTrace.Note =
                $"Skor (tahmin): {string.Join(", ", profiles.profiles.Select((p, i) => $"{p.label} {scores[i]:0.000} ({means[i]:0.000})"))} → {profile.label}" +
                (contested ? "" : " · dört profil de aynı planı seçiyor") +
                $"\nBağlam: stok örtüsü {features[1]:0.00} · yakın kuyruk {features[3]:0.00} · talep hızı {features[5]:0.00} · " +
                $"en ucuz kargo {features[6]:0.00} · süre payı {features[8]:0.00} · split gerekli {(features[9] > 0 ? "evet" : "hayır")}" +
                $"\nÖğrenme: bu episode {Updates} güncelleme, ortalama ödül {MeanReward:0.000}, profillerin ayrıştığı sipariş " +
                $"%{(Decisions > 0 ? 100.0 * Contested / Decisions : 0):0} · {profile.label} modeli {arms[arm].Observations} gözlem" +
                (config.discount < 1 ? $" · unutma γ = {config.discount:0.####} (hafıza ≈ {1.0 / (1.0 - config.discount):0} gözlem)" : "");
            return LastTrace.Chosen;
        }

        public void Observe(DecisionFeedback feedback)
        {
            if (feedback?.Order == null || !pending.TryGetValue(feedback.Order.Id, out Pending p)) return;
            pending.Remove(feedback.Order.Id);
            double reward = Reward(p.FullMargin, feedback.RealisedProfit,
                config.opportunityWeight * (feedback.Evaluation?.OpportunityCost ?? 0), config.costScale);
            RewardSum += reward;
            Observed++;
            if (!OnlineLearning) return;
            for (int a = 0; a < arms.Length; a++)
                if (p.SamePlan[a])
                {
                    arms[a].Update(p.Context, reward);
                    Updates++;
                }
        }

        public static double Reward(double fullMargin, double realisedProfit, double opportunityCost, double costScale)
        {
            double loss = fullMargin - (realisedProfit - opportunityCost);
            double r = 1.0 - loss / costScale;
            return r < 0 ? 0 : r > 1 ? 1 : r;
        }

        private static int ArgMax(double[] values)
        {
            int best = 0;
            for (int i = 1; i < values.Length; i++)
                if (values[i] > values[best]) best = i;
            return best;
        }
    }
}
