"""Only for archived traces through 0.11.2 with chapter 4 bounded at ±6 N.

Render full-rate C# model traces; never infer extrema from GUI downsampling.

Developer-only dependencies: matplotlib. The application does not depend on it.
Run after the PID dynamics audit has exported source-model-samples.csv.
"""
import argparse
import csv
from pathlib import Path

import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
from matplotlib.font_manager import FontProperties


def main():
    root = Path(__file__).resolve().parents[1]
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--input", type=Path, default=root / "Logs/Verification/pid-dynamics-audit/source-model-samples.csv")
    parser.add_argument("--output", type=Path, default=root / "Documentation/pid-gain-comparison.png")
    args = parser.parse_args()
    names = {"p-4", "p-30", "p-200", "default-pid", "pi-4-30", "pid-4-2-1"}
    traces = {name: [] for name in names}
    with args.input.open(encoding="utf-8-sig", newline="") as stream:
        for row in csv.DictReader(stream):
            if row["case"] in traces:
                traces[row["case"]].append((float(row["time"]), float(row["velocity"])))
    if any(not values for values in traces.values()):
        raise ValueError("One or more required audit cases are absent")
    font_path = Path("C:/Windows/Fonts/msyh.ttc")
    font = FontProperties(fname=str(font_path)) if font_path.exists() else FontProperties(family="sans-serif")
    plt.rcParams.update({"font.family": font.get_name(), "axes.unicode_minus": False,
                         "font.size": 12, "axes.titlesize": 15, "axes.labelsize": 12,
                         "svg.fonttype": "path"})
    fig, axes = plt.subplots(2, 2, figsize=(14, 8.3), layout="constrained")
    fig.set_facecolor("#f7f9fc")
    fig.suptitle("第四章 PID 响应核验 · 同一个模型，不同参数", fontsize=22, fontweight="bold")
    blue, purple, orange, green = "#0066cc", "#7551bd", "#d86c16", "#159778"

    def panel(ax, title, cases, xlim, ylim):
        ax.set_title(title, loc="left", pad=15)
        ax.set_facecolor("white")
        ax.axhline(1, color="#8892a0", linestyle="--", linewidth=1.2, label="目标 1 m/s")
        for name, label, color in cases:
            points = [(t, v) for t, v in traces[name] if xlim[0] - .021 <= t <= xlim[1] + .021]
            if xlim[0] == 0:
                points.insert(0, (0., 0.))
            times, values = zip(*points)
            ax.plot(times, values, color=color, linewidth=1.8, label=label,
                    marker="o" if xlim[0] > 0 else None, markersize=3)
        ax.set(xlim=xlim, ylim=ylim, xlabel="模拟时间（s）", ylabel="实际速度（m/s）")
        ax.grid(color="#e7ecf3", linewidth=.8)
        ax.spines[["top", "right"]].set_visible(False)
        ax.spines[["left", "bottom"]].set_color("#c9d2df")
        ax.legend(loc="best", frameon=True, framealpha=.94, edgecolor="#e5eaf0", fontsize=10)

    panel(axes[0, 0], "① 纯 P：kp=30 单调趋近 0.974", [
        ("p-4", "kp=4，ki=kd=0", purple),
        ("p-30", "kp=30，ki=kd=0", blue)], (0, 2), (0, 1.10))
    panel(axes[0, 1], "② 局部放大：kp=200 确实持续抖动", [
        ("p-30", "kp=30，ki=kd=0", blue),
        ("p-200", "kp=200，ki=kd=0", orange)], (25, 25.4), (.85, 1.13))
    panel(axes[1, 0], "③ 积分过大：先超过目标，再衰减", [
        ("default-pid", "默认 PID：4 / 2 / 0.1", green),
        ("pi-4-30", "较强积分：4 / 30 / 0", orange)], (0, 5), (0, 1.45))
    panel(axes[1, 1], "④ 微分也不是越大越好", [
        ("default-pid", "默认 PID：4 / 2 / 0.1", green),
        ("pid-4-2-1", "较强微分：4 / 2 / 1", purple)], (25, 25.4), (.85, 1.05))
    fig.supxlabel("数据来自实际 C# 模型逐步输出；采样周期 20 ms，推力限幅 ±6 N。右侧两图均放大 0.4 秒。", fontsize=11, color="#566172")
    args.output.parent.mkdir(parents=True, exist_ok=True)
    fig.savefig(args.output, dpi=150)
    fig.savefig(args.output.with_suffix(".svg"))
    plt.close(fig)
    print(args.output)


if __name__ == "__main__":
    main()
