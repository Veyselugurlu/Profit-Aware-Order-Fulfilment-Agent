using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Fulfilment.NeuralLab.Editor;
using Fulfilment.Simulation;
using NUnit.Framework;
using UnityEngine;
using ProjectAnn = Fulfilment.AI.Neural.ANN;

namespace Fulfilment.NeuralLab.Tests
{
    /// <summary>The Week 4–6 lecture scripts (unchanged) and the project's copy of the lecture ANN.</summary>
    public class NeuralLabTests
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        // Perceptron.Train(epochs) step by step; returns the first epoch with zero total error, or -1.
        private static int PerceptronEpochsToLearn(string task, int seed, int epochs)
        {
            var go = new GameObject("Perceptron");
            try
            {
                var p = go.AddComponent<Perceptron>();
                p.ts = NeuralLabCli.Sets[task].Select(r => new TrainingSet { input = new[] { r[0], r[1] }, output = r[2] }).ToArray();
                Type t = typeof(Perceptron);
                FieldInfo total = t.GetField("totalError", Private);
                UnityEngine.Random.InitState(seed);
                t.GetMethod("InitialiseWeights", Private).Invoke(p, null);
                for (int e = 1; e <= epochs; e++)
                {
                    total.SetValue(p, 0.0);
                    for (int i = 0; i < p.ts.Length; i++)
                        t.GetMethod("UpdateWeights", Private).Invoke(p, new object[] { i });
                    if ((double)total.GetValue(p) == 0) return e;
                }
                return -1;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Perceptron_LearnsOrWithinTenEpochs()
        {
            for (int seed = 1; seed <= 10; seed++)
                Assert.That(PerceptronEpochsToLearn("OR", seed, 200), Is.InRange(1, 10), $"seed {seed}");
        }

        [Test]
        public void Perceptron_NeverLearnsXor()
        {
            for (int seed = 1; seed <= 10; seed++)
                Assert.AreEqual(-1, PerceptronEpochsToLearn("XOR", seed, 200), $"seed {seed}");
        }

        [Test]
        public void ProjectAnn_LearnsExactlyLikeTheLectureAnn()
        {
            UnityEngine.Random.InitState(7);
            var lecture = new ANN(2, 1, 1, 2, 0.8);
            var project = new ProjectAnn(2, 1, 1, 2, 0.8, new SeededRng(1, RngStream.Neural));

            // Copy the lecture network's starting weights and biases into the project copy.
            var layers = (List<Layer>)typeof(ANN).GetField("layers", Private).GetValue(lecture);
            project.LoadState(layers.SelectMany(l => l.neurons).SelectMany(n => n.weights.Append(n.bias)).ToList());

            double[][] xor = NeuralLabCli.Sets["XOR"];
            for (int step = 0; step < 2000; step++)
            {
                double[] r = xor[step % 4];
                double a = lecture.Train(new List<double> { r[0], r[1] }, new List<double> { r[2] })[0];
                double b = project.Train(new List<double> { r[0], r[1] }, new List<double> { r[2] })[0];
                Assert.AreEqual(a, b, 0.0, $"step {step}");
            }
        }

        // XOR with 2 hidden neurons, learning rate 0.8, 1000 epochs (the class setting). The Week 5 sigmoid matches the
        // gradient o·(1 − o): it never diverges and solves XOR for at least half of the seeds; the lecture's tanh
        // with the same gradient blows up to the worst error (10) for some seeds.
        private static double XorSse(ProjectAnn.Activation activation, int seed)
        {
            var ann = new ProjectAnn(2, 1, 1, 2, 0.8, new SeededRng(seed, RngStream.Neural), activation);
            double sse = 0;
            for (int e = 0; e < 1000; e++)
            {
                sse = 0;
                foreach (double[] r in NeuralLabCli.Sets["XOR"])
                    sse += Math.Pow(ann.Train(new List<double> { r[0], r[1] }, new List<double> { r[2] })[0] - r[2], 2);
            }
            return sse;
        }

        [Test]
        public void ProjectAnn_SigmoidIsStableOnXorWhileTanHCanDiverge()
        {
            double[] sigmoid = Enumerable.Range(1, 10).Select(s => XorSse(ProjectAnn.Activation.Sigmoid, s)).ToArray();
            double[] tanh = Enumerable.Range(1, 10).Select(s => XorSse(ProjectAnn.Activation.TanH, s)).ToArray();
            Assert.That(sigmoid.Max(), Is.LessThan(1.1));
            Assert.That(sigmoid.Count(v => v < 0.01), Is.GreaterThanOrEqualTo(5));
            Assert.That(tanh.Max(), Is.GreaterThan(9.0));
        }

        [Test]
        public void ProjectAnn_SameSeedGivesTheSameNetwork()
        {
            var a = new ProjectAnn(6, 4, 1, 5, 0.1, new SeededRng(42, RngStream.Neural));
            var b = new ProjectAnn(6, 4, 1, 5, 0.1, new SeededRng(42, RngStream.Neural));
            var c = new ProjectAnn(6, 4, 1, 5, 0.1, new SeededRng(43, RngStream.Neural));
            CollectionAssert.AreEqual(a.SaveState(), b.SaveState());
            CollectionAssert.AreNotEqual(a.SaveState(), c.SaveState());
            Assert.AreEqual((6 + 1) * 5 + (5 + 1) * 4, a.SaveState().Length);
        }

        [Test]
        public void ProjectAnn_SaveAndLoadKeepWeightsAndBiases()
        {
            var trained = new ProjectAnn(2, 1, 1, 2, 0.8, new SeededRng(3, RngStream.Neural), ProjectAnn.Activation.Sigmoid);
            foreach (double[] r in NeuralLabCli.Sets["XOR"])
                trained.Train(new List<double> { r[0], r[1] }, new List<double> { r[2] });
            var copy = new ProjectAnn(2, 1, 1, 2, 0.8, new SeededRng(99, RngStream.Neural), ProjectAnn.Activation.Sigmoid);
            copy.LoadState(trained.SaveState());
            foreach (double[] r in NeuralLabCli.Sets["XOR"])
                Assert.AreEqual(trained.CalcOutput(new List<double> { r[0], r[1] })[0], copy.CalcOutput(new List<double> { r[0], r[1] })[0], 0.0);
            Assert.That(trained.PrintWeights(), Does.Not.Contain(";"));
            Assert.That(trained.PrintWeights().Split(',').Length, Is.EqualTo(2 * 2 + 2 * 1));
        }

        [Test]
        public void ProjectAnn_RejectsAWrongNumberOfInputs()
        {
            var ann = new ProjectAnn(3, 1, 1, 2, 0.1, new SeededRng(1, RngStream.Neural));
            Assert.Throws<ArgumentException>(() => ann.CalcOutput(new List<double> { 1, 2 }));
            Assert.Throws<ArgumentException>(() => ann.LoadState(new double[3]));
        }
    }
}
