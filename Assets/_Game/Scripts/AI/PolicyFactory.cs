using System;
using System.Collections.Generic;
using System.Linq;
using Fulfilment.Simulation;

namespace Fulfilment.AI
{
    /// <summary>Best genome found by the evolution experiment (policies/evolved_dna.json).</summary>
    [Serializable]
    public sealed class EvolvedDnaConfig
    {
        public int[] genes;
        public string source;
        public double validationFitness;
    }

    /// <summary>Everything the policies can be built from; loaded once with the other configs.</summary>
    public sealed class PolicySettings
    {
        public UtilityConfig Utility;
        public WeightProfilesConfig Profiles;
        public EvolvedDnaConfig Evolved;

        /// <summary>Learned LinUCB and Thompson Sampling bandits (policies/linucb.json, policies/thompson.json).</summary>
        public ContextualBanditConfig LinUcb;
        public ContextualBanditConfig Thompson;
    }

    /// <summary>Creates policies by name for the UI policy selector and the experiment runner.</summary>
    public static class PolicyFactory
    {
        public const string Nearest = "Nearest";
        public const string LowestCost = "LowestCost";
        public const string Utility = "Utility";
        public const string Evolved = "Evolved";
        public const string LinUcb = "LinUCB";
        public const string Thompson = "Thompson";

        public static readonly IReadOnlyList<string> Names = new[] { Nearest, LowestCost, Utility, Evolved, LinUcb, Thompson };

        // Ablation variants of LinUCB; experiments can run them, the UI lists only the policies above.
        public const string LinUcbFrozen = "LinUCB-Frozen";   // trained models, no learning while running (adaptation off)
        public const string LinUcbScratch = "LinUCB-Scratch"; // no pre-training: learns only inside the episode

        public static readonly IReadOnlyList<string> Variants = new[] { LinUcbFrozen, LinUcbScratch };

        /// <summary>
        /// Policies whose settings are present: Evolved needs the genome written by the evolution experiment, the bandits
        /// the state learned by their training experiment.
        /// </summary>
        public static IReadOnlyList<string> Available(PolicySettings settings) =>
            Names.Where(n => (n != Evolved || settings?.Evolved?.genes?.Length == DNA.StateCount)
                             && (n != LinUcb || Trained(settings?.LinUcb))
                             && (n != Thompson || Trained(settings?.Thompson))).ToList();

        private static bool Trained(ContextualBanditConfig c) => c?.state != null && c.state.Length > 0;

        public static IFulfilmentPolicy Create(string name, PolicySettings settings = null)
        {
            switch (name)
            {
                case Nearest: return new NearestPolicy();
                case LowestCost: return new LowestCostPolicy();
                case Utility:
                    if (settings?.Utility == null) throw new ArgumentException("The Utility policy needs a utility config.");
                    return new UtilityPolicy(settings.Utility);
                case Evolved:
                    if (settings?.Evolved?.genes == null)
                        throw new ArgumentException("The Evolved policy needs policies/evolved_dna.json (run the evolve_profiles experiment first).");
                    return new Brain(new DNA(settings.Evolved.genes), settings.Utility, settings.Profiles);
                case LinUcb:
                case Thompson:
                {
                    ContextualBanditConfig c = name == LinUcb ? settings?.LinUcb : settings?.Thompson;
                    if (!Trained(c))
                        throw new ArgumentException($"The {name} policy needs policies/{(name == LinUcb ? "linucb" : "thompson")}.json (run its training experiment first).");
                    return new ContextualBanditPolicy(c.Clone(), settings.Utility, settings.Profiles, name);
                }
                case LinUcbFrozen:
                case LinUcbScratch:
                {
                    if (!Trained(settings?.LinUcb))
                        throw new ArgumentException($"{name} needs policies/linucb.json (run the train_linucb experiment first).");
                    ContextualBanditConfig c = settings.LinUcb.Clone();
                    if (name == LinUcbFrozen) c.onlineLearning = false;
                    else c.state = new double[0];
                    return new ContextualBanditPolicy(c, settings.Utility, settings.Profiles, name);
                }
                default: throw new ArgumentException($"Unknown policy '{name}'. Known: {string.Join(", ", Names)}");
            }
        }
    }
}
