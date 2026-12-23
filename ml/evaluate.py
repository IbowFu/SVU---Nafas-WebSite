"""Re-run evaluation on a saved model using the saved split (splits.csv).

    python evaluate.py --out artifacts --target-recall 0.98
"""
from __future__ import annotations

import argparse
import json
from pathlib import Path

import pandas as pd

from nafas_ml.config import setup_environment


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--env", choices=["auto", "colab", "local"], default="auto")
    ap.add_argument("--out", default=None, help="Folder containing nafas_model.keras + splits.csv")
    ap.add_argument("--target-recall", type=float, default=0.97)
    ap.add_argument("--batch-size", type=int, default=32)
    a = ap.parse_args()

    env = setup_environment(a.env, a.out)
    import keras
    from nafas_ml.evaluation import evaluate_and_report

    out = env.out_dir
    meta_path = out / "model_meta.json"
    meta = json.loads(meta_path.read_text(encoding="utf-8")) if meta_path.exists() else {}
    cam_layer = meta.get("gradcam_layer", "conv5_block16_concat")

    model = keras.models.load_model(out / "nafas_model.keras")
    df = pd.read_csv(out / "splits.csv")
    res = evaluate_and_report(model, df, out, cam_layer, a.target_recall, a.batch_size)

    meta.update({"threshold": res["threshold"], "threshold_policy": res["threshold_policy"],
                 "metrics": {"validation": res["validation"], "test": res["test"]}})
    meta_path.write_text(json.dumps(meta, indent=2), encoding="utf-8")
    print(f"[nafas] updated {Path(meta_path).name}")


if __name__ == "__main__":
    main()
