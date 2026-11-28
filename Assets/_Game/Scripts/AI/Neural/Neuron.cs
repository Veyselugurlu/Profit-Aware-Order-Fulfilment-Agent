using System.Collections.Generic;
using Fulfilment.Simulation;

namespace Fulfilment.AI.Neural
{
    /// <summary>
    /// The lecture's Neuron (Week 5, ANN/Neuron.cs) with the same fields and the same initial weight range ±2.4 / inputs.
    /// Only the random source differs: weights come from a seeded stream instead of UnityEngine.Random.
    /// </summary>
    public sealed class Neuron
    {
        public int numInputs;
        public double bias;
        public double output;
        public double errorGradient;
        public List<double> weights = new List<double>();
        public List<double> inputs = new List<double>();

        public Neuron(int nInputs, SeededRng rng)
        {
            double weightRange = 2.4 / nInputs;
            bias = rng.Range(-weightRange, weightRange);
            numInputs = nInputs;

            for (int i = 0; i < nInputs; i++)
                weights.Add(rng.Range(-weightRange, weightRange));
        }
    }
}
