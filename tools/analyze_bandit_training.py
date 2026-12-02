"""Analyse the training of the contextual bandits (LinUCB, Thompson Sampling).

Usage (from the repository root, after Fulfilment.Editor.ExperimentCli.TrainBandit for both experiments):
    python tools/analyze_bandit_training.py results/train_linucb results/train_thompson --out results/bandit_training

Reads learning.csv, candidates.csv and meta.json of every training and writes into --out:
    candidates_summary.csv/.tex  per algorithm and candidate: exploration, opportunity-cost weight, validation profit per
                                 order and the difference to the fixed Utility AI on the same validation episodes
    figures/bandit_training.png|pdf  mean reward per training episode (moving average) of the selected candidates, profile
                                     shares of the selected LinUCB per block of 60 episodes, share of orders where the
                                     profiles disagree
"""

import argparse
import json
import sys
from pathlib import Path

import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
import pandas as pd

sys.path.insert(0, str(Path(__file__).resolve().parent))
from analyze import style_axes  # noqa: E402

INK, INK_MUTED = "#0b0b0b", "#52514e"
ALGO_COLOURS = {"linucb": "#2a78d6", "thompson": "#d07a1b"}
ALGO_TR = {"linucb": "LinUCB", "thompson": "Thompson Sampling"}
PROFILE_COLOURS = ["#2a78d6", "#1f9e74", "#d07a1b", "#8a4fbf"]
PROFILE_TR = ["Dengeli", "Maliyet öncelikli", "Hız öncelikli", "Stok koruyucu"]


def tr(x: float, digits: int) -> str:
    return f"{x:.{digits}f}".replace(".", ",")


def write_table(table: pd.DataFrame, stem: Path) -> None:
    table.to_csv(stem.with_suffix(".csv"), index=False, encoding="utf-8")
    cols = list(table.columns)
    esc = lambda s: str(s).replace("%", r"\%")
    lines = [r"\begin{tabular}{l" + "r" * (len(cols) - 1) + "}", r"\hline", " & ".join(esc(c) for c in cols) + r" \\", r"\hline"]
    lines += [" & ".join(esc(row[c]) for c in cols) + r" \\" for _, row in table.iterrows()]
    lines += [r"\hline", r"\end{tabular}"]
    stem.with_suffix(".tex").write_text("\n".join(lines) + "\n", encoding="utf-8")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("trainings", type=Path, nargs="+")
    parser.add_argument("--out", type=Path, default=Path("results/bandit_training"))
    args = parser.parse_args()
    for stream in (sys.stdout, sys.stderr):
        stream.reconfigure(encoding="utf-8")
    out: Path = args.out
    (out / "figures").mkdir(parents=True, exist_ok=True)

    rows, runs = [], {}
    for folder in args.trainings:
        meta = json.loads((folder / "meta.json").read_text(encoding="utf-8"))
        algo = meta["algorithm"]
        cands = pd.read_csv(folder / "candidates.csv")
        learning = pd.read_csv(folder / "learning.csv")
        utility = meta["utility_validation_profit_per_order"]
        runs[algo] = (cands, learning)
        for _, c in cands.iterrows():
            rows.append({
                "Algoritma": ALGO_TR[algo], "Keşif": tr(c.exploration, 2),
                "Fırsat maliyeti": "düşülür" if c.opportunity_weight else "düşülmez",
                "Doğrulama kâr (TL/sipariş)": tr(c.validation_profit_per_order, 2),
                "Utility'ye göre": ("+" if c.validation_profit_per_order >= utility else "−") + tr(abs(c.validation_profit_per_order - utility), 2),
                "Seçildi": "evet" if c.selected else "",
            })
        print(f"{ALGO_TR[algo]}: Utility doğrulama {tr(utility, 2)} TL/sipariş")
    table = pd.DataFrame(rows)
    write_table(table, out / "candidates_summary")

    plt.rcParams.update({"font.family": "DejaVu Sans"})
    fig, axes = plt.subplots(1, 3, figsize=(11, 3.4))
    ax = axes[0]
    style_axes(ax)
    for algo, (cands, learning) in runs.items():
        sel = int(cands[cands.selected == 1].candidate.iloc[0])
        g = learning[learning.candidate == sel].sort_values("episode")
        ax.plot(g.episode, g.mean_reward.rolling(27, min_periods=1).mean(), color=ALGO_COLOURS[algo], linewidth=2, label=ALGO_TR[algo])
    ax.set_title("Ortalama ödül (seçilen ayar, 27 ep. kayan ort.)", fontsize=9.5, color=INK)
    ax.set_xlabel("Eğitim episode'u", fontsize=9, color=INK_MUTED)
    ax.legend(frameon=False, fontsize=8)

    algo = "linucb" if "linucb" in runs else next(iter(runs))
    cands, learning = runs[algo]
    sel = int(cands[cands.selected == 1].candidate.iloc[0])
    s = learning[learning.candidate == sel].copy()
    s["block"] = (s.episode - 1) // 60
    arms = s.groupby("block")[["arm0", "arm1", "arm2", "arm3"]].sum()
    share = arms.div(arms.sum(axis=1), axis=0)
    labels = [f"{60 * b + 1}–{60 * (b + 1)}" for b in share.index]
    ax = axes[1]
    style_axes(ax)
    bottom = None
    for i, col in enumerate(share.columns):
        ax.bar(labels, share[col], bottom=bottom, color=PROFILE_COLOURS[i], label=PROFILE_TR[i], edgecolor="white", linewidth=1)
        bottom = share[col] if bottom is None else bottom + share[col]
    ax.set_title(f"{ALGO_TR[algo]}: profil payları", fontsize=10, color=INK)
    ax.set_xlabel("Eğitim episode'ları", fontsize=9, color=INK_MUTED)
    ax.tick_params(axis="x", labelsize=7)
    ax.legend(frameon=False, fontsize=7.5, loc="upper center", bbox_to_anchor=(0.5, -0.28), ncol=2)

    ax = axes[2]
    style_axes(ax)
    for algo2, (cands2, learning2) in runs.items():
        sel2 = int(cands2[cands2.selected == 1].candidate.iloc[0])
        g = learning2[learning2.candidate == sel2].copy()
        g["block"] = (g.episode - 1) // 60
        b = g.groupby("block").contested_share.mean() * 100
        ax.plot(labels[:len(b)], b.values, color=ALGO_COLOURS[algo2], linewidth=2, marker="o", label=ALGO_TR[algo2])
    ax.set_ylim(0, 40)
    ax.set_title("Profillerin ayrıştığı sipariş (%)", fontsize=10, color=INK)
    ax.set_xlabel("Eğitim episode'ları", fontsize=9, color=INK_MUTED)
    ax.tick_params(axis="x", labelsize=7)
    ax.legend(frameon=False, fontsize=8, loc="lower left")

    fig.tight_layout()
    for ext in ("png", "pdf"):
        fig.savefig(out / "figures" / f"bandit_training.{ext}", dpi=200)
    print(table.to_string(index=False))


if __name__ == "__main__":
    main()
