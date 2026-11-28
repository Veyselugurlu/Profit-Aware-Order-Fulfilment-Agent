"""Analyse the Week 4–6 class experiments run on the unchanged lecture scripts (Perceptron, ANN).

Usage (from the repository root, after Fulfilment.NeuralLab.Editor.NeuralLabCli.Run):
    python tools/analyze_neurallab.py results/neurallab

Reads perceptron.csv, ann_epochs.csv and ann_final.csv and writes:
    perceptron_summary.csv/.tex  per task: seeds that reach zero error, epochs to zero error (mean ± std, min–max)
    ann_summary.csv/.tex         per implementation, task and learning rate: final SSE (median, min–max),
                                 seeds that classify all four patterns correctly, seeds that diverge (SSE > 4)
    figures/neurallab.png|pdf    perceptron total error per epoch; ANN SSE per epoch (median over seeds)
"""

import argparse
import sys
from pathlib import Path

import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
import pandas as pd

INK, INK_MUTED, GRID = "#0b0b0b", "#52514e", "#e4e3df"
# Categorical colours in a fixed order; identity also carried by the legend and line style.
TASK_COLOURS = {"OR": "#2a78d6", "AND": "#1f9e74", "CLASSIFY": "#d07a1b", "XOR": "#c23b3b"}
IMPL_COLOURS = {"ders_tanh": "#c23b3b", "proje_tanh": "#d07a1b", "proje_sigmoid": "#2a78d6"}
IMPL_TR = {"ders_tanh": "Ders kodu (tanh)", "proje_tanh": "Proje kopyası (tanh)", "proje_sigmoid": "Proje kopyası (sigmoid)"}
TASK_TR = {"OR": "VEYA", "AND": "VE", "XOR": "XOR", "XNOR": "XNOR", "CLASSIFY": "Sınıflandırma (14 nesne)"}


def style_axes(ax) -> None:
    ax.grid(axis="y", color=GRID, linewidth=0.8)
    ax.set_axisbelow(True)
    for side in ("top", "right"):
        ax.spines[side].set_visible(False)
    for side in ("left", "bottom"):
        ax.spines[side].set_color(INK_MUTED)
    ax.tick_params(colors=INK_MUTED, labelsize=9)


def tr(x: float, digits: int) -> str:
    return f"{x:.{digits}f}".replace(".", ",")


def write_table(table: pd.DataFrame, stem: Path) -> None:
    table.to_csv(stem.with_suffix(".csv"), index=False, encoding="utf-8")
    cols = list(table.columns)
    esc = lambda s: str(s).replace("%", r"\%").replace("±", r"$\pm$").replace(">", r"$>$")
    lines = [r"\begin{tabular}{l" + "r" * (len(cols) - 1) + "}", r"\hline", " & ".join(esc(c) for c in cols) + r" \\", r"\hline"]
    lines += [" & ".join(esc(row[c]) for c in cols) + r" \\" for _, row in table.iterrows()]
    lines += [r"\hline", r"\end{tabular}"]
    stem.with_suffix(".tex").write_text("\n".join(lines) + "\n", encoding="utf-8")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("experiment_dir", type=Path)
    args = parser.parse_args()
    for stream in (sys.stdout, sys.stderr):
        stream.reconfigure(encoding="utf-8")
    out: Path = args.experiment_dir

    p = pd.read_csv(out / "perceptron.csv")
    rows = []
    for task in ("OR", "AND", "CLASSIFY", "XOR"):
        g = p[p.task == task]
        first = g[g.total_error == 0].groupby("seed").epoch.min()
        n_seeds = g.seed.nunique()
        rows.append({
            "Görev": TASK_TR[task],
            "Öğrenen seed": f"{len(first)}/{n_seeds}",
            "Sıfır hataya epoch": f"{tr(first.mean(), 1)} ± {tr(first.std(ddof=1), 1)}" if len(first) > 1 else "-",
            "En az–en çok": f"{first.min()}–{first.max()}" if len(first) else "-",
            f"{g.epoch.max()}. epoch toplam hata": tr(g[g.epoch == g.epoch.max()].total_error.mean(), 2),
        })
    ps = pd.DataFrame(rows)
    write_table(ps, out / "perceptron_summary")

    a = pd.read_csv(out / "ann_epochs.csv")
    f = pd.read_csv(out / "ann_final.csv")
    f["correct"] = (f.output > 0.5).astype(int) == f.target
    last_epoch = a.epoch.max()
    rows = []
    for (impl, task, alpha), g in a[a.epoch == last_epoch].groupby(["impl", "task", "alpha"], sort=False):
        ok = f[(f.impl == impl) & (f.task == task) & (f.alpha == alpha)].groupby("seed").correct.all()
        rows.append({
            "Uygulama": IMPL_TR[impl], "Görev": task, "Öğrenme hızı": tr(alpha, 1),
            "Son SSE medyan": tr(g.sse.median(), 3), "En az–en çok": f"{tr(g.sse.min(), 3)}–{tr(g.sse.max(), 2)}",
            "Dört örneği doğru": f"{int(ok.sum())}/{len(ok)}",
            "Dağılan (SSE > 4)": f"{int((g.sse > 4).sum())}/{len(g)}",
        })
    ans = pd.DataFrame(rows)
    write_table(ans, out / "ann_summary")

    plt.rcParams.update({"font.family": "DejaVu Sans"})
    fig, axes = plt.subplots(1, 3, figsize=(11, 3.4))
    ax = axes[0]
    style_axes(ax)
    for task, colour in TASK_COLOURS.items():
        m = p[(p.task == task) & (p.epoch <= 30)].groupby("epoch").total_error.mean()
        ax.plot(m.index, m.values, color=colour, linewidth=2, label=TASK_TR[task])
    ax.set_title("Perceptron: toplam hata (10 seed ortalaması)", fontsize=10, color=INK)
    ax.set_xlabel("Epoch", fontsize=9, color=INK_MUTED)
    ax.legend(frameon=False, fontsize=8)
    for ax, task in zip(axes[1:], ("XOR", "XNOR")):
        style_axes(ax)
        for impl, colour in IMPL_COLOURS.items():
            g = a[(a.impl == impl) & (a.task == task) & (a.alpha == 0.8)].groupby("epoch").sse
            med, lo, hi = g.median(), g.quantile(0.25), g.quantile(0.75)
            ax.fill_between(med.index, lo, hi, color=colour, alpha=0.15, linewidth=0)
            ax.plot(med.index, med.values, color=colour, linewidth=2, label=IMPL_TR[impl])
        ax.set_title(f"YSA {task}: SSE (öğrenme hızı 0,8)", fontsize=10, color=INK)
        ax.set_xlabel("Epoch", fontsize=9, color=INK_MUTED)
        ax.set_yscale("log")
    handles, labels = axes[1].get_legend_handles_labels()
    fig.legend(handles, labels, loc="upper center", ncol=len(labels), frameon=False, fontsize=9, bbox_to_anchor=(0.62, 1.02))
    fig.tight_layout(rect=(0, 0, 1, 0.9))
    (out / "figures").mkdir(exist_ok=True)
    for ext in ("png", "pdf"):
        fig.savefig(out / "figures" / f"neurallab.{ext}", dpi=200)
    print(ps.to_string(index=False))
    print(ans.to_string(index=False))


if __name__ == "__main__":
    main()
