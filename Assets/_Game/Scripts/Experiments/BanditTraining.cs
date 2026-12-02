using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Fulfilment.AI;
using Fulfilment.Simulation;

namespace Fulfilment.Experiments
{
    /// <summary>A training experiment for a contextual bandit (configs/experiments/train_linucb.json, train_thompson.json).</summary>
    [Serializable]
    public sealed class BanditTrainingConfig
    {
        public string name;
        public string description;

        /// <summary>File under configs/policies/ the selected bandit is written to.</summary>
        public string policyFile = "linucb.json";

        /// <summary>"linucb" or "thompson".</summary>
        public string algorithm = "linucb";

        /// <summary>Settings to try; each is trained separately and compared on the validation seeds.</summary>
        public BanditCandidate[] candidates;

        public string[] scenarios;
        public string[] regimes;

        /// <summary>Training seeds; must all come from the training set.</summary>
        public int[] trainSeeds;

        /// <summary>How many times the training episodes are played.</summary>
        public int passes = 1;

        public double lambda = 1.0;
        public double costScale = 600;

        public string[] validationScenarios;
        public string[] validationRegimes;

        public List<string> Validate()
        {
            var errors = new List<string>();
            if (string.IsNullOrWhiteSpace(name)) errors.Add("name is missing");
            if (string.IsNullOrWhiteSpace(policyFile)) errors.Add("policyFile is missing");
            if (algorithm != "linucb" && algorithm != "thompson") errors.Add("algorithm must be linucb or thompson");
            if (candidates == null || candidates.Length == 0) errors.Add("no candidates");
            else if (candidates.Any(c => c.exploration < 0)) errors.Add("exploration must not be negative");
            else if (candidates.Any(c => c.discount <= 0 || c.discount > 1)) errors.Add("discount must be in (0, 1]");
            if (scenarios == null || scenarios.Length == 0) errors.Add("no scenarios");
            if (regimes == null || regimes.Length == 0) errors.Add("no regimes");
            if (trainSeeds == null || trainSeeds.Length == 0) errors.Add("no training seeds");
            else
                foreach (int s in trainSeeds)
                    if (!SeedSets.Train.Contains(s))
                        errors.Add($"seed {s} is not a training seed; the agent must never train on validation or test seeds");
            if (passes < 1) errors.Add("passes must be at least 1");
            if (lambda <= 0) errors.Add("lambda must be positive");
            if (validationScenarios == null || validationScenarios.Length == 0) errors.Add("no validation scenarios");
            if (validationRegimes == null || validationRegimes.Length == 0) errors.Add("no validation regimes");
            return errors;
        }
    }

    [Serializable]
    public sealed class BanditCandidate
    {
        /// <summary>LinUCB alpha or Thompson Sampling v.</summary>
        public double exploration = 0.5;

        /// <summary>Weight of the opportunity cost in the reward (1 = profit minus opportunity cost, 0 = profit only).</summary>
        public double opportunityWeight = 1;

        /// <summary>Forgetting factor γ of the arm models (1 = no forgetting).</summary>
        public double discount = 1.0;

        public override string ToString() =>
            $"exploration={exploration.ToString(CultureInfo.InvariantCulture)} w={opportunityWeight.ToString(CultureInfo.InvariantCulture)} discount={discount.ToString(CultureInfo.InvariantCulture)}";
    }

    /// <summary>
    /// Trains a contextual bandit by playing: every candidate plays all training episodes in a fixed order and learns from
    /// each delivered order (exploration comes from the algorithm itself: the LinUCB bonus or the Thompson draw). Each
    /// trained bandit then runs on the validation seeds exactly as it will run on the test seeds (still learning online,
    /// starting from the trained state in every episode); the candidate with the highest profit per order is selected.
    /// Test seeds are never used. Writes learning.csv (one row per training episode), candidates.csv and meta.json.
    /// </summary>
    public static class BanditTraining
    {
        public sealed class CandidateResult
        {
            public int Index;
            public BanditCandidate Candidate;
            public ContextualBanditConfig Trained;
            public double ValidationProfitPerOrder;
            public double ValidationMeanReward;
            public double Seconds;
            public List<string> LearningRows = new List<string>();
        }

        public sealed class TrainingResult
        {
            public List<CandidateResult> Candidates;
            public CandidateResult Selected;
            public double UtilityValidationProfitPerOrder;
        }

        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static TrainingResult Run(BanditTrainingConfig config, ExperimentRunner.SetupFactory setups, PolicySettings settings,
            string outputDirectory, ExperimentProvenance provenance, Action<string> log)
        {
            List<string> errors = config.Validate();
            if (errors.Count > 0)
                throw new ArgumentException($"Invalid bandit training '{config.name}':\n- " + string.Join("\n- ", errors));
            Directory.CreateDirectory(outputDirectory);
            var total = Stopwatch.StartNew();

            var trainEpisodes = (from pass in Enumerable.Range(1, config.passes)
                                 from seed in config.trainSeeds
                                 from s in config.scenarios
                                 from r in config.regimes
                                 select (pass, s, r, seed)).ToList();
            var validationEpisodes = (from s in config.validationScenarios
                                      from r in config.validationRegimes
                                      from seed in SeedSets.Validation
                                      select (s, r, seed)).ToList();

            var results = new CandidateResult[config.candidates.Length];
            Parallel.For(0, config.candidates.Length, i =>
                results[i] = TrainCandidate(i, config, trainEpisodes, validationEpisodes, setups, settings));
            foreach (CandidateResult c in results)
                log?.Invoke($"candidate {c.Candidate}: validation {c.ValidationProfitPerOrder:0.00} TL/order, reward {c.ValidationMeanReward:0.000}, {c.Seconds:0}s");

            double utility = validationEpisodes.AsParallel().AsOrdered()
                .Select(e => ProfitPerOrder(setups(e.s, e.r, e.seed), new UtilityPolicy(settings.Utility))).Average();
            CandidateResult selected = results.OrderByDescending(c => c.ValidationProfitPerOrder).First();
            selected.Trained.source = $"{config.name}: {config.algorithm} {selected.Candidate}, commit {provenance.GitCommit}";
            selected.Trained.validationProfitPerOrder = Math.Round(selected.ValidationProfitPerOrder, 4);

            var learning = new StringBuilder("candidate,exploration,opportunity_weight,discount,episode,pass,scenario,regime,seed," +
                                             "orders,profit,profit_per_order,mean_reward,contested_share,arm0,arm1,arm2,arm3\n");
            foreach (CandidateResult c in results)
                foreach (string row in c.LearningRows)
                    learning.Append(row).Append('\n');
            File.WriteAllText(Path.Combine(outputDirectory, "learning.csv"), learning.ToString(), new UTF8Encoding(false));

            var candidates = new StringBuilder("candidate,algorithm,exploration,opportunity_weight,discount,validation_profit_per_order,validation_mean_reward,seconds,selected\n");
            foreach (CandidateResult c in results)
                candidates.Append(string.Join(",", c.Index.ToString(Inv), config.algorithm, c.Candidate.exploration.ToString(Inv),
                    c.Candidate.opportunityWeight.ToString(Inv), c.Candidate.discount.ToString(Inv), c.ValidationProfitPerOrder.ToString("0.####", Inv),
                    c.ValidationMeanReward.ToString("0.####", Inv), c.Seconds.ToString("0.#", Inv), c == selected ? "1" : "0")).Append('\n');
            File.WriteAllText(Path.Combine(outputDirectory, "candidates.csv"), candidates.ToString(), new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(outputDirectory, "meta.json"),
                Meta(config, provenance, selected, utility, trainEpisodes.Count, validationEpisodes.Count, total.Elapsed.TotalSeconds), new UTF8Encoding(false));

            return new TrainingResult { Candidates = results.ToList(), Selected = selected, UtilityValidationProfitPerOrder = utility };
        }

        private static CandidateResult TrainCandidate(int index, BanditTrainingConfig config,
            List<(int pass, string s, string r, int seed)> trainEpisodes, List<(string s, string r, int seed)> validationEpisodes,
            ExperimentRunner.SetupFactory setups, PolicySettings settings)
        {
            var watch = Stopwatch.StartNew();
            BanditCandidate c = config.candidates[index];
            var untrained = new ContextualBanditConfig
            {
                algorithm = config.algorithm, exploration = c.exploration, lambda = config.lambda, discount = c.discount, onlineLearning = true,
                costScale = config.costScale, opportunityWeight = c.opportunityWeight
            };
            var policy = new ContextualBanditPolicy(untrained, settings.Utility, settings.Profiles);
            var result = new CandidateResult { Index = index, Candidate = c };

            for (int e = 0; e < trainEpisodes.Count; e++)
            {
                (int pass, string s, string r, int seed) = trainEpisodes[e];
                var engine = new SimulationEngine(setups(s, r, seed), policy);
                engine.RunToEnd();
                KpiTracker k = engine.Kpis;
                result.LearningRows.Add(string.Join(",", index.ToString(Inv), c.exploration.ToString(Inv), c.opportunityWeight.ToString(Inv), c.discount.ToString(Inv),
                    (e + 1).ToString(Inv), pass.ToString(Inv), s, r, seed.ToString(Inv), k.Orders.ToString(Inv), k.Profit.ToString("0.##", Inv),
                    (k.Orders > 0 ? k.Profit / k.Orders : 0).ToString("0.####", Inv), policy.MeanReward.ToString("0.####", Inv),
                    (policy.Decisions > 0 ? (double)policy.Contested / policy.Decisions : 0).ToString("0.####", Inv),
                    string.Join(",", policy.ArmCounts.Select(a => a.ToString(Inv)))));
            }

            ContextualBanditConfig trained = untrained.Clone();
            trained.state = policy.SaveState();
            result.Trained = trained;

            double profit = 0, reward = 0;
            foreach ((string s, string r, int seed) in validationEpisodes)
            {
                var run = new ContextualBanditPolicy(trained.Clone(), settings.Utility, settings.Profiles);
                profit += ProfitPerOrder(setups(s, r, seed), run);
                reward += run.MeanReward;
            }
            result.ValidationProfitPerOrder = profit / validationEpisodes.Count;
            result.ValidationMeanReward = reward / validationEpisodes.Count;
            result.Seconds = watch.Elapsed.TotalSeconds;
            return result;
        }

        private static double ProfitPerOrder(EpisodeSetup setup, IFulfilmentPolicy policy)
        {
            var engine = new SimulationEngine(setup, policy);
            engine.RunToEnd();
            return engine.Kpis.Orders > 0 ? engine.Kpis.Profit / engine.Kpis.Orders : 0.0;
        }

        private static string Meta(BanditTrainingConfig c, ExperimentProvenance p, CandidateResult selected, double utility,
            int trainEpisodes, int validationEpisodes, double seconds)
        {
            string Str(string s) => "\"" + (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
            var sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendLine($"  \"experiment\": {Str(c.name)},");
            sb.AppendLine($"  \"description\": {Str(c.description)},");
            sb.AppendLine($"  \"created_utc\": {Str(DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", Inv))},");
            sb.AppendLine($"  \"git_commit\": {Str(p.GitCommit)},");
            sb.AppendLine($"  \"git_dirty\": {(p.GitDirty ? "true" : "false")},");
            sb.AppendLine($"  \"config_sha256\": {Str(p.ConfigHash)},");
            sb.AppendLine($"  \"unity_version\": {Str(p.UnityVersion)},");
            sb.AppendLine($"  \"algorithm\": {Str(c.algorithm)},");
            sb.AppendLine($"  \"candidates\": [{string.Join(", ", c.candidates.Select(x => Str(x.ToString())))}],");
            sb.AppendLine($"  \"lambda\": {c.lambda.ToString(Inv)},");
            sb.AppendLine($"  \"train_seeds\": [{string.Join(", ", c.trainSeeds)}],");
            sb.AppendLine($"  \"scenarios\": [{string.Join(", ", c.scenarios.Select(Str))}],");
            sb.AppendLine($"  \"regimes\": [{string.Join(", ", c.regimes.Select(Str))}],");
            sb.AppendLine($"  \"passes\": {c.passes},");
            sb.AppendLine($"  \"training_episodes\": {trainEpisodes},");
            sb.AppendLine($"  \"cost_scale\": {c.costScale.ToString(Inv)},");
            sb.AppendLine($"  \"reward\": \"1 - (full order margin - (realised profit - w * opportunity cost)) / cost_scale, clipped to 0-1\",");
            sb.AppendLine($"  \"validation\": \"{validationEpisodes} episodes on seeds {SeedSets.Validation[0]}-{SeedSets.Validation[SeedSets.Validation.Count - 1]}, online learning on\",");
            sb.AppendLine($"  \"selected_candidate\": {Str(selected.Candidate.ToString())},");
            sb.AppendLine($"  \"selected_validation_profit_per_order\": {selected.ValidationProfitPerOrder.ToString("0.####", Inv)},");
            sb.AppendLine($"  \"utility_validation_profit_per_order\": {utility.ToString("0.####", Inv)},");
            sb.AppendLine($"  \"wall_seconds\": {seconds.ToString("0.#", Inv)}");
            sb.AppendLine("}");
            return sb.ToString();
        }
    }
}
