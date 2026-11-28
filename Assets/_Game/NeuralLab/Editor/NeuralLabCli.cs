using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Fulfilment.Editor;
using Fulfilment.Experiments;
using Fulfilment.Simulation;
using UnityEditor;
using UnityEngine;
using ProjectAnn = Fulfilment.AI.Neural.ANN;

namespace Fulfilment.NeuralLab.Editor
{
    /// <summary>
    /// The Week 4–6 class experiments on the unchanged lecture scripts, run headless:
    /// - Perceptron (Week 4): OR, AND, XOR and the 14-object classification set of the SimpleGrapher scene, 200 epochs,
    ///   total error per epoch, exactly the loop of Perceptron.Train (called through reflection, the code is untouched);
    /// - ANN (Week 5): XOR and XNOR with one hidden layer of 2 neurons, learning rate 0.8 and 0.1, 1000 epochs, sum of
    ///   squared error per epoch; the same runs on the project's copy (Fulfilment.AI.Neural.ANN) with the lecture's tanh
    ///   and with the Week 5 sigmoid.
    /// Seeds 1–10 (UnityEngine.Random.InitState for the lecture code, SeededRng for the project copy).
    /// Batchmode: -executeMethod Fulfilment.NeuralLab.Editor.NeuralLabCli.Run [-out results/neurallab]
    /// </summary>
    public static class NeuralLabCli
    {
        private const string Marker = "[NeuralLab]";
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        private static readonly int[] Seeds = Enumerable.Range(1, 10).ToArray();
        private const int PerceptronEpochs = 200;
        private const int AnnEpochs = 1000;
        private static readonly double[] Alphas = { 0.8, 0.1 };

        /// <summary>ders_tanh: the unchanged lecture ANN; proje_*: the project copy with the lecture's tanh or Week 5 sigmoid.</summary>
        private static readonly string[] Implementations = { "ders_tanh", "proje_tanh", "proje_sigmoid" };

        /// <summary>Training sets: two inputs, one target. CLASSIFY is the SimpleGrapher scene's Perceptron.ts.</summary>
        public static readonly Dictionary<string, double[][]> Sets = new Dictionary<string, double[][]>
        {
            ["OR"] = new[] { new[] { 0.0, 0, 0 }, new[] { 0.0, 1, 1 }, new[] { 1.0, 0, 1 }, new[] { 1.0, 1, 1 } },
            ["AND"] = new[] { new[] { 0.0, 0, 0 }, new[] { 0.0, 1, 0 }, new[] { 1.0, 0, 0 }, new[] { 1.0, 1, 1 } },
            ["XOR"] = new[] { new[] { 0.0, 0, 0 }, new[] { 0.0, 1, 1 }, new[] { 1.0, 0, 1 }, new[] { 1.0, 1, 0 } },
            ["XNOR"] = new[] { new[] { 0.0, 0, 1 }, new[] { 0.0, 1, 0 }, new[] { 1.0, 0, 0 }, new[] { 1.0, 1, 1 } },
            ["CLASSIFY"] = new[]
            {
                new[] { 0.5, 1, 1 }, new[] { 0.0, 0.8, 1 }, new[] { 0.2, 1, 1 }, new[] { 0.1, 0.5, 1 }, new[] { 0.3, 0.5, 1 },
                new[] { 0.3, 0.8, 1 }, new[] { 0.5, 0.9, 1 }, new[] { 0.8, 1, 1 }, new[] { 0.1, 0, 0 }, new[] { 0.5, 0.3, 0 },
                new[] { 0.6, 0.3, 0 }, new[] { 0.6, 0.1, 0 }, new[] { 0.7, 0, 0 }, new[] { 0.9, 0, 0 }
            }
        };

        [MenuItem("Fulfilment/Neural Lab (Week 4-6) Experiments")]
        public static void RunMenu() => RunAll(null);

        public static void Run()
        {
            int exitCode = 0;
            try
            {
                string[] args = Environment.GetCommandLineArgs();
                int i = Array.IndexOf(args, "-out");
                RunAll(i >= 0 && i + 1 < args.Length ? args[i + 1] : null);
            }
            catch (Exception e)
            {
                Debug.LogError($"{Marker} FAILED {e}");
                exitCode = 1;
            }
            EditorApplication.Exit(exitCode);
        }

        private static void RunAll(string outDir)
        {
            string root = Path.GetDirectoryName(Application.dataPath) ?? ".";
            outDir ??= Path.Combine(root, "results", "neurallab");
            Directory.CreateDirectory(outDir);
            ExperimentProvenance provenance = ExperimentCli.GitProvenance(root);
            DateTime start = DateTime.UtcNow;

            var perceptron = new StringBuilder("task,seed,epoch,total_error,w1,w2,bias\n");
            foreach (string task in new[] { "OR", "AND", "XOR", "CLASSIFY" })
                foreach (int seed in Seeds)
                    PerceptronRun(task, seed, perceptron);
            File.WriteAllText(Path.Combine(outDir, "perceptron.csv"), perceptron.ToString());

            var epochs = new StringBuilder("impl,task,alpha,seed,epoch,sse\n");
            var final = new StringBuilder("impl,task,alpha,seed,in1,in2,target,output\n");
            foreach (string task in new[] { "XOR", "XNOR" })
                foreach (double alpha in Alphas)
                    foreach (int seed in Seeds)
                        foreach (string impl in Implementations)
                            AnnRun(impl, task, alpha, seed, epochs, final);
            File.WriteAllText(Path.Combine(outDir, "ann_epochs.csv"), epochs.ToString());
            File.WriteAllText(Path.Combine(outDir, "ann_final.csv"), final.ToString());

            string meta = "{\n" +
                          $"  \"experiment\": \"neurallab\",\n  \"git_commit\": \"{provenance.GitCommit}\",\n" +
                          $"  \"git_dirty\": {(provenance.GitDirty ? "true" : "false")},\n  \"unity_version\": \"{Application.unityVersion}\",\n" +
                          $"  \"seeds\": [{string.Join(", ", Seeds)}],\n  \"perceptron_epochs\": {PerceptronEpochs},\n" +
                          $"  \"ann_epochs\": {AnnEpochs},\n  \"ann_layout\": \"2 input, 1 hidden layer x 2 neurons, 1 output\",\n" +
                          $"  \"ann_implementations\": [{string.Join(", ", Implementations.Select(s => $"\"{s}\""))}],\n" +
                          $"  \"alphas\": [{string.Join(", ", Alphas.Select(a => a.ToString(Inv)))}],\n" +
                          $"  \"wall_seconds\": {(DateTime.UtcNow - start).TotalSeconds.ToString("0.0", Inv)}\n}}\n";
            File.WriteAllText(Path.Combine(outDir, "meta.json"), meta);
            Debug.Log($"{Marker} done, commit {provenance.GitCommit}{(provenance.GitDirty ? " (uncommitted changes)" : "")} -> {outDir}");
        }

        // Perceptron.Train(epochs) without its per-update Debug.Log: InitialiseWeights, then UpdateWeights over the set per epoch.
        private static void PerceptronRun(string task, int seed, StringBuilder csv)
        {
            var go = new GameObject("Perceptron");
            try
            {
                var p = go.AddComponent<Perceptron>();
                p.ts = Sets[task].Select(r => new TrainingSet { input = new[] { r[0], r[1] }, output = r[2] }).ToArray();
                Type t = typeof(Perceptron);
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                MethodInfo init = t.GetMethod("InitialiseWeights", flags), update = t.GetMethod("UpdateWeights", flags);
                FieldInfo total = t.GetField("totalError", flags), weights = t.GetField("weights", flags), bias = t.GetField("bias", flags);

                UnityEngine.Random.InitState(seed);
                init.Invoke(p, null);
                for (int e = 1; e <= PerceptronEpochs; e++)
                {
                    total.SetValue(p, 0.0);
                    for (int i = 0; i < p.ts.Length; i++)
                        update.Invoke(p, new object[] { i });
                    var w = (double[])weights.GetValue(p);
                    csv.Append(string.Join(",", task, seed.ToString(Inv), e.ToString(Inv), Num((double)total.GetValue(p)),
                        Num(w[0]), Num(w[1]), Num((double)bias.GetValue(p)))).Append('\n');
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        private static void AnnRun(string impl, string task, double alpha, int seed, StringBuilder epochs, StringBuilder final)
        {
            Func<List<double>, List<double>, List<double>> train, calc;
            if (impl == "ders_tanh")
            {
                UnityEngine.Random.InitState(seed);
                var ann = new ANN(2, 1, 1, 2, alpha);
                train = ann.Train;
                calc = ann.CalcOutput;
            }
            else
            {
                var activation = impl == "proje_sigmoid" ? ProjectAnn.Activation.Sigmoid : ProjectAnn.Activation.TanH;
                var ann = new ProjectAnn(2, 1, 1, 2, alpha, new SeededRng(seed, RngStream.Neural), activation);
                train = ann.Train;
                calc = ann.CalcOutput;
            }

            double[][] set = Sets[task];
            for (int e = 1; e <= AnnEpochs; e++)
            {
                double sse = 0;
                foreach (double[] r in set)
                {
                    List<double> output = train(new List<double> { r[0], r[1] }, new List<double> { r[2] });
                    sse += Math.Pow(output[0] - r[2], 2);
                }
                epochs.Append(string.Join(",", impl, task, alpha.ToString(Inv), seed.ToString(Inv), e.ToString(Inv), Num(sse))).Append('\n');
            }
            foreach (double[] r in set)
            {
                double output = calc(new List<double> { r[0], r[1] }, new List<double> { r[2] })[0];
                final.Append(string.Join(",", impl, task, alpha.ToString(Inv), seed.ToString(Inv), Num(r[0]), Num(r[1]), Num(r[2]), Num(output)))
                    .Append('\n');
            }
        }

        private static string Num(double v) => v.ToString("0.########", Inv);
    }
}
