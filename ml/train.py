"""Train Nafas. Works on Colab and on a local machine.

    python train.py                       # auto-detect environment, DenseNet121
    python train.py --env colab           # artifacts go to Drive if mounted
    python train.py --backbone mobilenetv2
    python train.py --batch-size 16       # smaller local GPU
"""
from __future__ import annotations

import argparse
import json
from datetime import datetime, timezone

from nafas_ml.config import CLASS_NAMES, IMG_SIZE, SEED, setup_environment


def parse_args():
    ap = argparse.ArgumentParser(description="Train Nafas pneumonia classifier")
    ap.add_argument("--env", choices=["auto", "colab", "local"], default="auto")
    ap.add_argument("--backbone", choices=["densenet121", "mobilenetv2"], default="densenet121")
    ap.add_argument("--data-dir", default=None, help="Path to chest_xray folder (skips Kaggle download)")
    ap.add_argument("--out", default=None, help="Artifacts folder (default: auto per environment)")
    ap.add_argument("--batch-size", type=int, default=32)
    ap.add_argument("--epochs-head", type=int, default=12, help="Stage 1: frozen backbone")
    ap.add_argument("--epochs-ft", type=int, default=15, help="Stage 2: fine-tuning")
    ap.add_argument("--lr-head", type=float, default=1e-3)
    ap.add_argument("--lr-ft", type=float, default=1e-5)
    ap.add_argument("--target-recall", type=float, default=0.97)
    ap.add_argument("--weights", default="imagenet", help="'imagenet' or 'none' (debug only)")
    ap.add_argument("--model-version", default="1.0.0")
    ap.add_argument("--limit-per-class", type=int, default=0, help="Debug: cap images per split/class")
    return ap.parse_args()


def run_stage(model, name, train_ds, val_ds, epochs, lr, class_weight, patience):
    import keras
    from nafas_ml.model import compile_model

    compile_model(model, lr)
    n_train = sum(int(l.trainable) for l in model.layers)
    print(f"\n[nafas] === {name}: {epochs} epochs, lr={lr:g}, trainable layers={n_train} ===")
    cbs = [
        keras.callbacks.EarlyStopping(monitor="val_auc", mode="max", patience=patience,
                                      restore_best_weights=True, verbose=1),
        keras.callbacks.ReduceLROnPlateau(monitor="val_loss", factor=0.3, patience=max(1, patience // 2),
                                          min_lr=1e-7, verbose=1),
    ]
    h = model.fit(train_ds, validation_data=val_ds, epochs=epochs, class_weight=class_weight,
                  callbacks=cbs, verbose=2, shuffle=False)
    return h.history


def main():
    a = parse_args()
    env = setup_environment(a.env, a.out)

    import keras
    import tensorflow as tf
    from nafas_ml.data import class_weights, collect_images, locate_dataset, make_dataset, make_splits
    from nafas_ml.evaluation import evaluate_and_report, plot_history
    from nafas_ml.model import BACKBONES, build_model, freeze_backbone, unfreeze_for_finetune

    out = env.out_dir
    spec = BACKBONES[a.backbone]

    # ---- data
    root = locate_dataset(a.data_dir)
    df = make_splits(collect_images(root))
    if a.limit_per_class:
        df = df.groupby(["split", "label"], group_keys=False).head(a.limit_per_class).reset_index(drop=True)
    df.to_csv(out / "splits.csv", index=False)   # reproducible split, reused by evaluate.py

    tr, va = df[df.split == "train"], df[df.split == "val"]
    train_ds = make_dataset(tr.path.values, tr.label.values, a.batch_size, training=True)
    val_ds = make_dataset(va.path.values, va.label.values, a.batch_size)
    cw = class_weights(tr.label.to_numpy())
    print(f"[nafas] class weights: {cw}")

    # ---- model + two-stage training
    weights = None if a.weights.lower() == "none" else a.weights
    model = build_model(a.backbone, IMG_SIZE, weights)

    freeze_backbone(model)
    h1 = run_stage(model, "Stage 1 (head only)", train_ds, val_ds, a.epochs_head, a.lr_head, cw, patience=4)
    unfreeze_for_finetune(model, a.backbone)
    h2 = run_stage(model, "Stage 2 (fine-tune)", train_ds, val_ds, a.epochs_ft, a.lr_ft, cw, patience=5)

    hist = {k: h1[k] + h2.get(k, []) for k in h1}
    plot_history(hist, switch_epoch=len(h1["loss"]), path=out / "training_curves.png")

    model_path = out / "nafas_model.keras"
    model.save(model_path)
    print(f"[nafas] saved model -> {model_path}")

    # ---- evaluation (threshold from VAL, numbers from TEST)
    res = evaluate_and_report(model, df, out, spec["cam_layer"], a.target_recall, a.batch_size)

    meta = {
        "name": "Nafas",
        "version": a.model_version,
        "backbone": a.backbone,
        "trained_at": datetime.now(timezone.utc).isoformat(timespec="seconds"),
        "input": {"size": [IMG_SIZE, IMG_SIZE, 3], "color": "RGB",
                  "note": "raw 0-255 pixels; normalisation is embedded in the model"},
        "classes": CLASS_NAMES,
        "positive_class": "PNEUMONIA",
        "threshold": res["threshold"],
        "threshold_policy": res["threshold_policy"],
        "gradcam_layer": spec["cam_layer"],
        "metrics": {"validation": res["validation"], "test": res["test"]},
        "split": {s: int((df.split == s).sum()) for s in ("train", "val", "test")},
        "seed": SEED,
        "dataset": "Kaggle - Chest X-Ray Images (Pneumonia), pooled and re-split by patient group (~70/15/15)",
        "intended_population": "Paediatric (about 1-5 years) chest X-rays from a single centre",
        "limitations": [
            "Not validated on adults or on images from other hospitals/devices.",
            "Patient ids for NORMAL images are inferred from file names (heuristic).",
            "Decision-support tool, not a medical diagnosis.",
        ],
        "versions": {"tensorflow": tf.__version__, "keras": keras.__version__},
    }
    (out / "model_meta.json").write_text(json.dumps(meta, indent=2), encoding="utf-8")
    print(f"[nafas] wrote model_meta.json | artifacts in {out}")


if __name__ == "__main__":
    main()
