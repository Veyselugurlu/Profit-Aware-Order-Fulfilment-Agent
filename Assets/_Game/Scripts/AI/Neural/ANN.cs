using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Fulfilment.Simulation;

namespace Fulfilment.AI.Neural
{
    /// <summary>
    /// The lecture's feed-forward network with back propagation (Week 5–6, ANN/ANN.cs), kept with the same names,
    /// layer layout, formulas and order of operations, so it learns exactly like the class code (a test checks this
    /// step by step). Differences, all outside the learning rule:
    /// - initial weights come from a seeded stream, so a run can be repeated;
    /// - a wrong input count throws instead of logging and returning an empty list;
    /// - weights are written with the invariant culture (the lecture's PrintWeights joins with commas, which breaks
    ///   under the Turkish decimal comma), and SaveState/LoadState also keep the biases, which LoadWeights skips.
    /// The lecture's Pong code uses tanh in every neuron while the error gradient is o·(1 − o), the derivative of the
    /// sigmoid; that is the default here. The class file also holds the Week 5 Sigmoid, which matches the gradient,
    /// so it can be chosen instead (the Week 4–6 lab measures both on XOR).
    /// </summary>
    public sealed class ANN
    {
        public enum Activation { TanH, Sigmoid }

        public int numInputs;
        public int numOutputs;
        public int numHidden;
        public int numNPerHidden;
        public double alpha;
        public readonly Activation activation;
        private readonly List<Layer> layers = new List<Layer>();

        public IReadOnlyList<Layer> Layers => layers;

        public ANN(int nI, int nO, int nH, int nPH, double a, SeededRng rng, Activation activation = Activation.TanH)
        {
            numInputs = nI;
            numOutputs = nO;
            numHidden = nH;
            numNPerHidden = nPH;
            alpha = a;
            this.activation = activation;

            if (numHidden > 0)
            {
                layers.Add(new Layer(numNPerHidden, numInputs, rng));

                for (int i = 0; i < numHidden - 1; i++)
                    layers.Add(new Layer(numNPerHidden, numNPerHidden, rng));

                layers.Add(new Layer(numOutputs, numNPerHidden, rng));
            }
            else
            {
                layers.Add(new Layer(numOutputs, numInputs, rng));
            }
        }

        public List<double> Train(List<double> inputValues, List<double> desiredOutput)
        {
            List<double> outputValues = CalcOutput(inputValues, desiredOutput);
            UpdateWeights(outputValues, desiredOutput);
            return outputValues;
        }

        public List<double> CalcOutput(List<double> inputValues, List<double> desiredOutput = null)
        {
            var outputValues = new List<double>();
            int currentInput = 0;

            if (inputValues.Count != numInputs)
                throw new ArgumentException($"Number of inputs must be {numInputs}, got {inputValues.Count}");

            var inputs = new List<double>(inputValues);
            for (int i = 0; i < numHidden + 1; i++)
            {
                if (i > 0)
                    inputs = new List<double>(outputValues);
                outputValues.Clear();

                for (int j = 0; j < layers[i].numNeurons; j++)
                {
                    double N = 0;
                    layers[i].neurons[j].inputs.Clear();

                    for (int k = 0; k < layers[i].neurons[j].numInputs; k++)
                    {
                        layers[i].neurons[j].inputs.Add(inputs[currentInput]);
                        N += layers[i].neurons[j].weights[k] * inputs[currentInput];
                        currentInput++;
                    }

                    N -= layers[i].neurons[j].bias;

                    if (i == numHidden)
                        layers[i].neurons[j].output = ActivationFunctionO(N);
                    else
                        layers[i].neurons[j].output = ActivationFunction(N);

                    outputValues.Add(layers[i].neurons[j].output);
                    currentInput = 0;
                }
            }
            return outputValues;
        }

        /// <summary>All weights in layer, neuron, input order, comma separated with a dot decimal point.</summary>
        public string PrintWeights() =>
            string.Join(",", layers.SelectMany(l => l.neurons).SelectMany(n => n.weights).Select(w => w.ToString("R", CultureInfo.InvariantCulture)));

        /// <summary>Weights then bias of every neuron, in layer and neuron order.</summary>
        public double[] SaveState() => layers.SelectMany(l => l.neurons).SelectMany(n => n.weights.Append(n.bias)).ToArray();

        public void LoadState(IReadOnlyList<double> state)
        {
            int expected = layers.Sum(l => l.neurons.Sum(n => n.numInputs + 1));
            if (state == null || state.Count != expected)
                throw new ArgumentException($"State must hold {expected} values, got {state?.Count ?? 0}");
            int w = 0;
            foreach (Layer l in layers)
            foreach (Neuron n in l.neurons)
            {
                for (int i = 0; i < n.weights.Count; i++)
                    n.weights[i] = state[w++];
                n.bias = state[w++];
            }
        }

        private void UpdateWeights(List<double> outputs, List<double> desiredOutput)
        {
            double error;
            for (int i = numHidden; i >= 0; i--)
            {
                for (int j = 0; j < layers[i].numNeurons; j++)
                {
                    if (i == numHidden)
                    {
                        error = desiredOutput[j] - outputs[j];
                        layers[i].neurons[j].errorGradient = outputs[j] * (1 - outputs[j]) * error;
                    }
                    else
                    {
                        layers[i].neurons[j].errorGradient = layers[i].neurons[j].output * (1 - layers[i].neurons[j].output);
                        double errorGradSum = 0;
                        for (int p = 0; p < layers[i + 1].numNeurons; p++)
                            errorGradSum += layers[i + 1].neurons[p].errorGradient * layers[i + 1].neurons[p].weights[j];
                        layers[i].neurons[j].errorGradient *= errorGradSum;
                    }
                    for (int k = 0; k < layers[i].neurons[j].numInputs; k++)
                    {
                        if (i == numHidden)
                        {
                            error = desiredOutput[j] - outputs[j];
                            layers[i].neurons[j].weights[k] += alpha * layers[i].neurons[j].inputs[k] * error;
                        }
                        else
                        {
                            layers[i].neurons[j].weights[k] += alpha * layers[i].neurons[j].inputs[k] * layers[i].neurons[j].errorGradient;
                        }
                    }
                    layers[i].neurons[j].bias += alpha * -1 * layers[i].neurons[j].errorGradient;
                }
            }
        }

        private double ActivationFunction(double value) => activation == Activation.Sigmoid ? Sigmoid(value) : TanH(value);

        private double ActivationFunctionO(double value) => activation == Activation.Sigmoid ? Sigmoid(value) : TanH(value);

        private static double TanH(double value)
        {
            double k = Math.Exp(-2 * value);
            return 2 / (1.0f + k) - 1;
        }

        private static double Sigmoid(double value)
        {
            double k = Math.Exp(value);
            return k / (1.0f + k);
        }
    }
}
