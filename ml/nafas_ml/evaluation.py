"""Evaluation: threshold chosen on VALIDATION (recall-first), metrics reported on TEST."""
from __future__ import annotations

from pathlib import Path

import cv2
import matplotlib

matplotlib.use("Agg")
import matplotlib.pyplot as plt  # noqa: E402
import numpy as np  # noqa: E402
from sklearn.metrics import (  # noqa: E402
    average_precision_score, confusion_matrix, f1_score, precision_recall_curve,
    precision_score, recall_score, roc_auc_score, roc_curve,
)

from .config import CLASS_NAMES  # noqa: E402
from .data import make_dataset  # noqa: E402
from .gradcam import GradCAM, load_rgb, overlay_heatmap  # noqa: E402


def predict_probs(model, df, batch_size=32) -> np.ndarray:
    ds = make_dataset(df.path.values, df.label.values, batch_size, training=False)
    return model.predict(ds, verbose=0).ravel()


def pick_threshold(y, p, target_recall: float = 0.97) -> tuple[float, str]:
    """Highest specificity subject to recall >= target (fallback: Youden's J)."""
    fpr, tpr, thr = roc_curve(y, p)
    ok = np.where(tpr >= target_recall)[0]
    if len(ok):
        i = ok[0]  # fpr is non-decreasing, so the first index has the lowest fpr
        policy = f"max specificity on validation subject to recall >= {target_recall:.2f}"
    else:
        i = int(np.argmax(tpr - fpr))
        policy = f"Youden's J on validation (recall target {target_recall:.2f} not reachable)"
    return float(min(thr[i], 1.0)), policy


def metrics_at(y, p, thr: float) -> dict:
    pred = (p >= thr).astype(int)
    tn, fp, fn, tp = confusion_matrix(y, pred, labels=[0, 1]).ravel()
    return {
        "threshold": round(float(thr), 4),
        "accuracy": float((tp + tn) / len(y)),
        "precision": float(precision_score(y, pred, zero_division=0)),
        "recall": float(recall_score(y, pred, zero_division=0)),
        "specificity": float(tn / (tn + fp)) if (tn + fp) else 0.0,
        "f1": float(f1_score(y, pred, zero_division=0)),
        "confusion_matrix": [[int(tn), int(fp)], [int(fn), int(tp)]],
    }


def full_metrics(y, p, thr: float) -> dict:
    return {
        "roc_auc": float(roc_auc_score(y, p)),
        "pr_auc": float(average_precision_score(y, p)),
        "at_selected_threshold": metrics_at(y, p, thr),
        "at_0.5": metrics_at(y, p, 0.5),
        "n": int(len(y)),
    }


# ------------------------------------------------------------------ plots --
def plot_confusion(cm, path: Path, title: str) -> None:
    cm = np.array(cm)
    fig, ax = plt.subplots(figsize=(4.6, 4.2), dpi=160)
    ax.imshow(cm, cmap="GnBu")
    ax.set_xticks([0, 1], CLASS_NAMES)
    ax.set_yticks([0, 1], CLASS_NAMES)
    ax.set_xlabel("Predicted")
    ax.set_ylabel("Actual")
    ax.set_title(title)
    for i in range(2):
        for j in range(2):
            ax.text(j, i, f"{cm[i, j]}", ha="center", va="center", fontsize=14,
                    color="white" if cm[i, j] > cm.max() / 2 else "black")
    fig.tight_layout()
    fig.savefig(path)
    plt.close(fig)


def plot_roc(y, p, m: dict, path: Path) -> None:
    fpr, tpr, _ = roc_curve(y, p)
    fig, ax = plt.subplots(figsize=(4.8, 4.4), dpi=160)
    ax.plot(fpr, tpr, color="#0F9D8A", lw=2, label=f"ROC (AUC = {roc_auc_score(y, p):.3f})")
    ax.plot([0, 1], [0, 1], "--", color="gray", lw=1)
    op = m["at_selected_threshold"]
    ax.scatter([1 - op["specificity"]], [op["recall"]], color="#E5484D", zorder=3,
               label=f"Operating point (thr={op['threshold']:.2f})")
    ax.set(xlabel="False positive rate", ylabel="True positive rate (recall)", title="ROC curve - test set")
    ax.legend(loc="lower right")
    ax.grid(alpha=0.25)
    fig.tight_layout()
    fig.savefig(path)
    plt.close(fig)


def plot_pr(y, p, path: Path) -> None:
    pr, rc, _ = precision_recall_curve(y, p)
    fig, ax = plt.subplots(figsize=(4.8, 4.4), dpi=160)
    ax.plot(rc, pr, color="#C98A1B", lw=2, label=f"AP = {average_precision_score(y, p):.3f}")
    ax.set(xlabel="Recall", ylabel="Precision", title="Precision-Recall - test set", ylim=(0, 1.02))
    ax.legend(loc="lower left")
    ax.grid(alpha=0.25)
    fig.tight_layout()
    fig.savefig(path)
    plt.close(fig)


def plot_history(hist: dict, switch_epoch: int | None, path: Path) -> None:
    keys = [("loss", "Loss"), ("auc", "AUC"), ("recall", "Recall")]
    fig, axes = plt.subplots(1, 3, figsize=(13, 3.6), dpi=140)
    for ax, (k, title) in zip(axes, keys):
        ax.plot(hist[k], label="train")
        ax.plot(hist[f"val_{k}"], label="val")
        if switch_epoch:
            ax.axvline(switch_epoch - 0.5, color="gray", ls=":", label="fine-tune starts")
        ax.set(title=title, xlabel="epoch")
        ax.grid(alpha=0.25)
    axes[0].legend()
    fig.tight_layout()
    fig.savefig(path)
    plt.close(fig)


def save_gradcam_gallery(model, df_test, probs, thr, layer_name, out_dir: Path, per_group=2, img_size=224) -> None:
    out_dir.mkdir(parents=True, exist_ok=True)
    cam = GradCAM(model, layer_name)
    y, pred = df_test.label.to_numpy(), (probs >= thr).astype(int)
    groups = {"TP": (y == 1) & (pred == 1), "TN": (y == 0) & (pred == 0),
              "FP": (y == 0) & (pred == 1), "FN": (y == 1) & (pred == 0)}
    for name, mask in groups.items():
        for k, i in enumerate(np.where(mask)[0][:per_group]):
            rgb = load_rgb(df_test.path.iloc[i], img_size)
            prob, heat = cam(rgb)
            panel = np.hstack([rgb, overlay_heatmap(rgb, heat)])
            cv2.putText(panel, f"{name}  P(pneumonia)={prob:.2f}", (8, 20),
                        cv2.FONT_HERSHEY_SIMPLEX, 0.55, (255, 255, 255), 2, cv2.LINE_AA)
            cv2.imwrite(str(out_dir / f"{name}_{k}.png"), cv2.cvtColor(panel, cv2.COLOR_RGB2BGR))


# ------------------------------------------------------------ orchestrator --
def evaluate_and_report(model, df, out_dir: Path, cam_layer: str, target_recall=0.97, batch_size=32) -> dict:
    val, test = df[df.split == "val"], df[df.split == "test"]
    p_val, p_test = predict_probs(model, val, batch_size), predict_probs(model, test, batch_size)
    y_val, y_test = val.label.to_numpy(), test.label.to_numpy()

    thr, policy = pick_threshold(y_val, p_val, target_recall)
    result = {
        "threshold": thr,
        "threshold_policy": policy,
        "validation": full_metrics(y_val, p_val, thr),
        "test": full_metrics(y_test, p_test, thr),
    }

    t = result["test"]
    plot_confusion(t["at_selected_threshold"]["confusion_matrix"], out_dir / "confusion_matrix.png",
                   f"Confusion matrix - test (thr={thr:.2f})")
    plot_roc(y_test, p_test, t, out_dir / "roc_curve.png")
    plot_pr(y_test, p_test, out_dir / "pr_curve.png")
    save_gradcam_gallery(model, test.reset_index(drop=True), p_test, thr, cam_layer, out_dir / "gradcam_samples")

    s = t["at_selected_threshold"]
    print("\n[nafas] TEST results @ threshold %.3f (%s)" % (thr, policy))
    print(f"        accuracy {s['accuracy']:.3f} | precision {s['precision']:.3f} | recall {s['recall']:.3f} "
          f"| specificity {s['specificity']:.3f} | F1 {s['f1']:.3f} | ROC-AUC {t['roc_auc']:.3f}")
    return result
