"""Final analysis: comparison chain, ablation, stress tests, unseen demand mix and failure cases.

Every number of the final paper's results section comes from this script and the runs.csv files of the experiments.

Usage (from the repository root, after the final experiments):
    python tools/analyze_final.py results --out results/final

Reads results/<experiment>/runs.csv for final_main, stress_stock80, stress_stock60, stress_split80, stress_split160 and
unseen_mix, and writes into --out:
    table_final_main.csv/.tex  per load level and policy: mean ± std of profit, service, lateness, split, stock-out, distance
    comparisons.csv            paired differences (same seed and regime, n = 90 per load level) for the comparison chain
                               and the ablation, with 95 % CI, t-test, Wilcoxon, Cohen dz, and Holm-adjusted p over the family
    stress.csv                 LinUCB, Thompson and Utility against LowestCost and each other under every test condition
    failure_cases.csv          (condition, load, regime) cells where LinUCB is significantly worse than Utility
    worst_episodes.csv         the ten episodes where LinUCB lost most profit against Utility
    figures/final_*.png|pdf    profit difference and lateness per load; stress test profit differences
"""

import argparse
import sys
from pathlib import Path

import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
import numpy as np
import pandas as pd
from scipy import stats

sys.path.insert(0, str(Path(__file__).resolve().parent))
from analyze import DIRECTION, SCENARIOS, SCENARIO_TR, REGIME_TR, ci95, style_axes  # noqa: E402

POLICIES = ["Nearest", "LowestCost", "Utility", "Evolved", "LinUCB", "Thompson", "LinUCB-Frozen", "LinUCB-Scratch"]
POLICY_TR = {"Nearest": "Nearest", "LowestCost": "LowestCost", "Utility": "Utility", "Evolved": "Evolved",
             "LinUCB": "LinUCB", "Thompson": "Thompson Sampling", "LinUCB-Frozen": "LinUCB, uyarlama kapalı",
             "LinUCB-Scratch": "LinUCB, ön eğitimsiz"}
CONDITIONS = {"final_main": "Varsayılan", "stress_stock80": "Stok %80", "stress_stock60": "Stok %60",
              "stress_split80": "Split 80 TL", "stress_split160": "Split 160 TL", "unseen_mix": "Görülmemiş talep"}
# (focus, versus, role): the brief's chain baseline -> fixed Utility -> adaptive policy, then the ablation.
PAIRS = [("Utility", "LowestCost", "zincir"), ("LinUCB", "LowestCost", "zincir"), ("LinUCB", "Utility", "zincir"),
         ("Thompson", "Utility", "zincir"), ("LinUCB", "Evolved", "zincir"),
         ("LinUCB", "LinUCB-Frozen", "ablation: uyarlama açık/kapalı"), ("LinUCB", "LinUCB-Scratch", "ablation: ön eğitim"),
         ("LinUCB", "Thompson", "ablation: LinUCB/Thompson")]
KEY_METRICS = ["profit", "late_rate", "service_level"]
INK, INK_MUTED = "#0b0b0b", "#52514e"


def tr(x: float, digits: int = 0, sign: bool = False) -> str:
    if round(x, digits) == 0:
        x, sign = 0.0, False
    text = f"{x:{'+' if sign else ''},.{digits}f}"
    return text.replace(",", "\0").replace(".", ",").replace("\0", ".").replace("-", "−")


def holm(p: pd.Series) -> pd.Series:
    """Holm–Bonferroni adjusted p-values (NaN stays NaN)."""
    valid = p.dropna().sort_values()
    m = len(valid)
    adjusted, running = {}, 0.0
    for rank, (idx, value) in enumerate(valid.items()):
        running = max(running, min(1.0, (m - rank) * value))
        adjusted[idx] = running
    return p.index.to_series().map(adjusted).astype(float)


def paired_diff(runs: pd.DataFrame, a: str, b: str, scenario: str, metric: str) -> dict:
    g = runs[runs.scenario == scenario]
    wide = g.pivot_table(index=["regime", "seed"], columns="policy", values=metric, aggfunc="first")
    d = (wide[a] - wide[b]).dropna().to_numpy(float)
    lo, hi = ci95(d)
    sd = d.std(ddof=1)
    p = stats.ttest_rel(wide[a], wide[b]).pvalue if sd > 0 else float("nan")
    try:
        w = stats.wilcoxon(d, zero_method="zsplit").pvalue if np.any(d != 0) else float("nan")
    except ValueError:
        w = float("nan")
    return {"n": len(d), "mean_diff": d.mean(), "ci95_low": lo, "ci95_high": hi, "t_test_p": p, "wilcoxon_p": w,
            "cohen_dz": d.mean() / sd if sd > 0 else float("nan"), "focus_better": int(np.sum(np.sign(d) * DIRECTION[metric] > 0))}


def write_tex(table: pd.DataFrame, path: Path) -> None:
    cols = list(table.columns)
    esc = lambda s: str(s).replace("%", r"\%").replace("±", r"$\pm$")
    lines = [r"\begin{tabular}{ll" + "r" * (len(cols) - 2) + "}", r"\hline", " & ".join(esc(c) for c in cols) + r" \\", r"\hline"]
    lines += [" & ".join(esc(row[c]) for c in cols) + r" \\" for _, row in table.iterrows()]
    lines += [r"\hline", r"\end{tabular}"]
    path.write_text("\n".join(lines) + "\n", encoding="utf-8")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("results", type=Path)
    parser.add_argument("--out", type=Path, default=Path("results/final"))
    args = parser.parse_args()
    for stream in (sys.stdout, sys.stderr):
        stream.reconfigure(encoding="utf-8")
    out: Path = args.out
    (out / "figures").mkdir(parents=True, exist_ok=True)

    runs = {name: pd.read_csv(args.results / name / "runs.csv") for name in CONDITIONS if (args.results / name / "runs.csv").exists()}
    main_runs = runs["final_main"]

    # 1) Main table: per load level and policy, pooled over regimes (3 x 30 = 90 episodes).
    rows = []
    for s in SCENARIOS:
        for p in POLICIES:
            v = main_runs[(main_runs.scenario == s) & (main_runs.policy == p)]
            if v.empty:
                continue
            f = lambda col, scale, d: f"{tr(v[col].mean() * scale, d)} ± {tr(v[col].std(ddof=1) * scale, d)}"
            rows.append({"Yük": SCENARIO_TR[s], "Politika": POLICY_TR[p], "Kâr (bin TL)": f("profit", 1e-3, 1),
                         "Servis (%)": f("service_level", 100, 1), "Gecikme (%)": f("late_rate", 100, 2),
                         "Split (%)": f("split_rate", 100, 2), "Stock-out (%)": f("stockout_rate", 100, 2),
                         "Mesafe (km)": f("avg_fulfilment_km", 1, 2), "n": len(v)})
    table = pd.DataFrame(rows)
    table.to_csv(out / "table_final_main.csv", index=False, encoding="utf-8")
    write_tex(table.drop(columns="n"), out / "table_final_main.tex")

    # 2) Comparison chain and ablation on the default condition, Holm over the whole family.
    rows = []
    for focus, versus, role in PAIRS:
        for s in SCENARIOS:
            for metric in KEY_METRICS:
                rows.append({"role": role, "focus": focus, "versus": versus, "scenario": s, "metric": metric,
                             **paired_diff(main_runs, focus, versus, s, metric)})
    comp = pd.DataFrame(rows)
    comp["holm_p"] = holm(comp.t_test_p)
    comp["significant_holm_05"] = comp.holm_p < 0.05
    comp.to_csv(out / "comparisons.csv", index=False, encoding="utf-8")

    # 3) Stress tests and unseen mix: same pairs of interest under every condition, Holm within this family.
    rows = []
    for cond, df in runs.items():
        for focus, versus in (("LinUCB", "Utility"), ("Thompson", "Utility"), ("Utility", "LowestCost"), ("LinUCB", "LowestCost"),
                              ("LinUCB", "LinUCB-Frozen"), ("Evolved", "Utility")):
            if focus not in df.policy.unique() or versus not in df.policy.unique():
                continue
            for s in SCENARIOS:
                for metric in KEY_METRICS:
                    rows.append({"condition": cond, "focus": focus, "versus": versus, "scenario": s, "metric": metric,
                                 **paired_diff(df, focus, versus, s, metric)})
    stress = pd.DataFrame(rows)
    stress["holm_p"] = holm(stress.t_test_p)
    stress.to_csv(out / "stress.csv", index=False, encoding="utf-8")

    # 4) Failure cases: cells (condition, load, regime) where the agent is worse than Utility at 5 % (unadjusted).
    rows, worst = [], []
    for cond, df in runs.items():
        if "LinUCB" not in df.policy.unique():
            continue
        for (s, r), g in df.groupby(["scenario", "regime"]):
            wide = g.pivot_table(index="seed", columns="policy", values=["profit", "late_rate", "service_level", "split_rate"], aggfunc="first")
            for metric in ("profit", "late_rate", "service_level"):
                d = (wide[(metric, "LinUCB")] - wide[(metric, "Utility")]).to_numpy(float)
                lo, hi = ci95(d)
                gain = d.mean() * DIRECTION[metric]
                worse = (DIRECTION[metric] > 0 and hi < 0) or (DIRECTION[metric] < 0 and lo > 0)
                rows.append({"condition": cond, "scenario": s, "regime": r, "metric": metric, "n": len(d), "mean_diff": d.mean(),
                             "ci95_low": lo, "ci95_high": hi, "agent_better": gain > 0, "agent_significantly_worse": worse})
            dp = wide[("profit", "LinUCB")] - wide[("profit", "Utility")]
            for seed, value in dp.items():
                worst.append({"condition": cond, "scenario": s, "regime": r, "seed": seed, "profit_diff": value,
                              "late_diff_pts": 100 * (wide[("late_rate", "LinUCB")][seed] - wide[("late_rate", "Utility")][seed]),
                              "split_diff_pts": 100 * (wide[("split_rate", "LinUCB")][seed] - wide[("split_rate", "Utility")][seed])})
    cells = pd.DataFrame(rows)
    cells.to_csv(out / "failure_cases.csv", index=False, encoding="utf-8")
    pd.DataFrame(worst).sort_values("profit_diff").head(10).to_csv(out / "worst_episodes.csv", index=False, encoding="utf-8")

    # 5) Figures.
    plt.rcParams.update({"font.family": "DejaVu Sans"})
    focus_pairs = [("LinUCB", "Utility"), ("Thompson", "Utility"), ("LinUCB-Frozen", "Utility"), ("LinUCB-Scratch", "Utility"),
                   ("Evolved", "Utility")]
    colours = ["#2a78d6", "#7fb2ef", "#d07a1b", "#8a4fbf", "#1f9e74"]
    fig, axes = plt.subplots(1, 2, figsize=(11, 3.6))
    for ax, metric, scale, label in ((axes[0], "profit", 1e-3, "Kâr farkı (bin TL, aynı seed)"),
                                     (axes[1], "late_rate", 100, "Gecikme farkı (puan)")):
        style_axes(ax)
        ax.axhline(0, color=INK_MUTED, linewidth=1)
        for k, ((a, b), colour) in enumerate(zip(focus_pairs, colours)):
            for i, s in enumerate(SCENARIOS):
                q = paired_diff(main_runs, a, b, s, metric)
                x = i + (k - 2) * 0.13
                ax.errorbar([x], [q["mean_diff"] * scale], yerr=[[q["mean_diff"] * scale - q["ci95_low"] * scale],
                            [q["ci95_high"] * scale - q["mean_diff"] * scale]], fmt="o", ms=5, color=colour, elinewidth=2,
                            capsize=0, label=f"{POLICY_TR[a]} − Utility" if i == 0 else None)
        ax.set_xticks(range(3), [SCENARIO_TR[s] for s in SCENARIOS])
        ax.set_ylabel(label, fontsize=9, color=INK_MUTED)
    handles, labels = axes[0].get_legend_handles_labels()
    fig.legend(handles, labels, loc="upper center", ncol=3, frameon=False, fontsize=8.5, bbox_to_anchor=(0.5, 0.99))
    fig.tight_layout(rect=(0, 0, 1, 0.8))
    for ext in ("png", "pdf"):
        fig.savefig(out / "figures" / f"final_vs_utility.{ext}", dpi=200)
    plt.close(fig)

    fig, axes = plt.subplots(1, 3, figsize=(11, 3.4), sharey=True)
    conds = [c for c in CONDITIONS if c in runs]
    for ax, s in zip(axes, SCENARIOS):
        style_axes(ax)
        ax.axhline(0, color=INK_MUTED, linewidth=1)
        for k, ((a, b), colour, name) in enumerate(zip((("LinUCB", "Utility"), ("Utility", "LowestCost")), ("#2a78d6", "#1f9e74"),
                                                         ("LinUCB − Utility", "Utility − LowestCost"))):
            for i, cond in enumerate(conds):
                q = paired_diff(runs[cond], a, b, s, "profit")
                x = i + (k - 0.5) * 0.25
                ax.errorbar([x], [q["mean_diff"] / 1000], yerr=[[q["mean_diff"] / 1000 - q["ci95_low"] / 1000],
                            [q["ci95_high"] / 1000 - q["mean_diff"] / 1000]], fmt="o", ms=5, color=colour, elinewidth=2,
                            capsize=0, label=name if i == 0 else None)
        ax.set_xticks(range(len(conds)), [CONDITIONS[c] for c in conds], rotation=35, ha="right", fontsize=8)
        ax.set_title(SCENARIO_TR[s], fontsize=10, color=INK)
    axes[0].set_ylabel("Kâr farkı (bin TL, aynı seed)", fontsize=9, color=INK_MUTED)
    handles, labels = axes[0].get_legend_handles_labels()
    fig.legend(handles, labels, loc="upper center", ncol=2, frameon=False, fontsize=9, bbox_to_anchor=(0.5, 1.03))
    fig.tight_layout(rect=(0, 0, 1, 0.9))
    for ext in ("png", "pdf"):
        fig.savefig(out / "figures" / f"final_stress.{ext}", dpi=200)
    plt.close(fig)

    # Console summary.
    print(table.drop(columns="n").to_string(index=False))
    show = comp[comp.metric.isin(["profit", "late_rate"])].copy()
    show["fark"] = [tr(v * (100 if m != "profit" else 1), 2 if m != "profit" else 0, True) for v, m in zip(show.mean_diff, show.metric)]
    print(show[["role", "focus", "versus", "scenario", "metric", "fark", "t_test_p", "holm_p", "focus_better"]].to_string(index=False))
    print(stress[(stress.metric == "profit") & (stress.focus == "LinUCB") & (stress.versus == "Utility")]
          [["condition", "scenario", "mean_diff", "ci95_low", "ci95_high", "t_test_p", "holm_p", "focus_better"]].round(3).to_string(index=False))
    bad = cells[cells.agent_significantly_worse]
    print(f"LinUCB'nin Utility'den anlamlı kötü olduğu hücre: {len(bad)}/{len(cells)}")
    print(bad.round(4).to_string(index=False))


if __name__ == "__main__":
    main()
