using System.Collections.Generic;
using Fulfilment.Simulation;

namespace Fulfilment.AI.Neural
{
    /// <summary>The lecture's Layer (Week 5, ANN/Layer.cs): a list of neurons that all read the same inputs.</summary>
    public sealed class Layer
    {
        public int numNeurons;
        public List<Neuron> neurons = new List<Neuron>();

        public Layer(int nNeurons, int numNeuronInputs, SeededRng rng)
        {
            numNeurons = nNeurons;
            for (int i = 0; i < nNeurons; i++)
                neurons.Add(new Neuron(numNeuronInputs, rng));
        }
    }
}
