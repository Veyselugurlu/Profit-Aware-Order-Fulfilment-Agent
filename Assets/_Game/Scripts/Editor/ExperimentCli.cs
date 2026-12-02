using System;
using System.Diagnostics;
using System.IO;
using Fulfilment.Experiments;
using Fulfilment.Presentation;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Fulfilment.Editor
{
    /// <summary>
    /// Runs an experiment from configs/experiments/&lt;name&gt;.json and writes results/&lt;name&gt;/runs.csv and meta.json.
    /// Batch: -executeMethod Fulfilment.Editor.ExperimentCli.Run -experiment vize_prelim [-out dir]
    /// </summary>
    public static class ExperimentCli
    {
        private const string Marker = "[ExperimentCli]";

        [MenuItem("Fulfilment/Run Experiment/smoke_train (training seeds)")]
        public static void RunSmoke() => RunNamed("smoke_train", null);

        [MenuItem("Fulfilment/Run Experiment/vize_prelim (test seeds)")]
        public static void RunVize() => RunNamed("vize_prelim", null);

        [MenuItem("Fulfilment/Run Experiment/evolve_profiles (GA, training + validation seeds)")]
        public static void RunEvolveMenu() => Evolve("evolve_profiles", null);

        /// <summary>Batch: -executeMethod Fulfilment.Editor.ExperimentCli.Evolve -experiment evolve_profiles [-out dir]</summary>
        public static void Evolve()
        {
            int exitCode = 0;
            try
            {
                string[] args = Environment.GetCommandLineArgs();
                Evolve(Arg(args, "-experiment") ?? "evolve_profiles", Arg(args, "-out"));
            }
            catch (Exception e)
            {
                Debug.LogError($"{Marker} FAILED {e}");
                exitCode = 1;
            }
            EditorApplication.Exit(exitCode);
        }

        private static void Evolve(string name, string outDir)
        {
            string projectRoot = Path.GetDirectoryName(Application.dataPath) ?? ".";
            outDir ??= Path.Combine(projectRoot, "results", name);
            ExperimentProvenance provenance = GitProvenance(projectRoot);
            var runs = ExperimentLauncher.RunEvolution(name, outDir, provenance, line => Debug.Log($"{Marker} {line}"));
            AssetDatabase.Refresh();
            Debug.Log($"{Marker} evolution done: {runs.Count} runs, commit {provenance.GitCommit}{(provenance.GitDirty ? " (uncommitted changes)" : "")} → {outDir}");
        }

        [MenuItem("Fulfilment/Run Experiment/train_linucb (bandit, training + validation seeds)")]
        public static void TrainLinUcbMenu() => TrainBandit("train_linucb", null);

        [MenuItem("Fulfilment/Run Experiment/train_thompson (bandit, training + validation seeds)")]
        public static void TrainThompsonMenu() => TrainBandit("train_thompson", null);

        /// <summary>Batch: -executeMethod Fulfilment.Editor.ExperimentCli.TrainBandit -experiment train_linucb [-out dir]</summary>
        public static void TrainBandit()
        {
            int exitCode = 0;
            try
            {
                string[] args = Environment.GetCommandLineArgs();
                TrainBandit(Arg(args, "-experiment") ?? "train_linucb", Arg(args, "-out"));
            }
            catch (Exception e)
            {
                Debug.LogError($"{Marker} FAILED {e}");
                exitCode = 1;
            }
            EditorApplication.Exit(exitCode);
        }

        private static void TrainBandit(string name, string outDir)
        {
            string projectRoot = Path.GetDirectoryName(Application.dataPath) ?? ".";
            outDir ??= Path.Combine(projectRoot, "results", name);
            ExperimentProvenance provenance = GitProvenance(projectRoot);
            var result = ExperimentLauncher.RunBanditTraining(name, outDir, provenance, line => Debug.Log($"{Marker} {line}"));
            AssetDatabase.Refresh();
            Debug.Log($"{Marker} bandit training done: {result.Candidates.Count} candidates, commit {provenance.GitCommit}{(provenance.GitDirty ? " (uncommitted changes)" : "")} → {outDir}");
        }

        public static void Run()
        {
            int exitCode = 0;
            try
            {
                string[] args = Environment.GetCommandLineArgs();
                string name = Arg(args, "-experiment") ?? throw new ArgumentException("-experiment <name> is required");
                RunNamed(name, Arg(args, "-out"));
            }
            catch (Exception e)
            {
                Debug.LogError($"{Marker} FAILED {e}");
                exitCode = 1;
            }
            EditorApplication.Exit(exitCode);
        }

        private static void RunNamed(string name, string outDir)
        {
            string projectRoot = Path.GetDirectoryName(Application.dataPath) ?? ".";
            outDir ??= Path.Combine(projectRoot, "results", name);
            ExperimentProvenance provenance = GitProvenance(projectRoot);
            var results = ExperimentLauncher.Run(name, outDir, provenance, line => Debug.Log($"{Marker} {line}"));
            Debug.Log($"{Marker} done: {results.Count} episodes, commit {provenance.GitCommit}{(provenance.GitDirty ? " (uncommitted changes)" : "")} → {outDir}");
        }

        public static ExperimentProvenance GitProvenance(string projectRoot)
        {
            var provenance = new ExperimentProvenance();
            string commit = Git(projectRoot, "rev-parse HEAD");
            if (!string.IsNullOrWhiteSpace(commit))
            {
                provenance.GitCommit = commit.Trim();
                // Result files are outputs, not inputs: rerunning an experiment over committed results must not mark it dirty.
                provenance.GitDirty = !string.IsNullOrWhiteSpace(Git(projectRoot, "status --porcelain --untracked-files=no -- . :(exclude)results"));
            }
            return provenance;
        }

        private static string Git(string workingDirectory, string arguments)
        {
            try
            {
                var info = new ProcessStartInfo("git", arguments)
                {
                    WorkingDirectory = workingDirectory,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using Process p = Process.Start(info);
                string output = p?.StandardOutput.ReadToEnd() ?? "";
                p?.WaitForExit(5000);
                return p != null && p.ExitCode == 0 ? output : "";
            }
            catch (Exception)
            {
                return "";
            }
        }

        private static string Arg(string[] args, string name)
        {
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
    }
}
