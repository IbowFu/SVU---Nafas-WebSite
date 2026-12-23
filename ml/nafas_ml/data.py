"""Dataset discovery, leakage-aware 70/15/15 split, and tf.data pipelines."""
from __future__ import annotations

import re
from pathlib import Path

import numpy as np
import pandas as pd
import tensorflow as tf
from sklearn.model_selection import StratifiedGroupKFold
from sklearn.utils.class_weight import compute_class_weight

from .config import CLASS_NAMES, IMG_SIZE, SEED

IMG_EXT = {".jpg", ".jpeg", ".png"}
KAGGLE_HANDLE = "paultimothymooney/chest-xray-pneumonia"

_PNEUMONIA_RE = re.compile(r"^(person\d+)_", re.I)           # person12_bacteria_45.jpeg
_NORMAL_RE = re.compile(r"^(?:(NORMAL\d*)-)?IM-(\d+)", re.I)  # IM-0115-0001.jpeg / NORMAL2-IM-1427-0001.jpeg


# --------------------------------------------------------------------------- #
# Discovery
# --------------------------------------------------------------------------- #
def locate_dataset(data_dir: str | None = None) -> Path:
    """Use --data-dir if given, otherwise download via kagglehub (cached)."""
    if data_dir:
        p = Path(data_dir)
        if not p.exists():
            raise FileNotFoundError(f"--data-dir not found: {p}")
        return p
    try:
        import kagglehub

        return Path(kagglehub.dataset_download(KAGGLE_HANDLE))
    except Exception as e:  # noqa: BLE001
        raise RuntimeError(
            "Could not download the dataset automatically.\n"
            f"  Reason: {e}\n"
            "  Fix: run `kagglehub.login()` (or set KAGGLE_USERNAME/KAGGLE_KEY), or download\n"
            f"  https://www.kaggle.com/datasets/{KAGGLE_HANDLE} manually and pass --data-dir."
        ) from e


def patient_group(filename: str, label: int, fallback: str) -> str:
    """Best-effort patient id from the Kaggle file name (used to avoid leakage).

    PNEUMONIA files carry an explicit patient number (personNNN_...). NORMAL files only
    carry an IM-XXXX id, which we treat as the patient id (heuristic - documented limit).
    """
    stem = Path(filename).stem
    if label == 1:
        m = _PNEUMONIA_RE.match(stem)
        if m:
            return m.group(1).lower()
    else:
        m = _NORMAL_RE.match(stem)
        if m:
            return f"{(m.group(1) or 'n').lower()}-im-{m.group(2)}"
    return f"file::{fallback}"


def collect_images(root: Path) -> pd.DataFrame:
    """Pool ALL images (the original train/val/test folders are ignored for splitting)."""
    rows = []
    for p in sorted(root.rglob("*")):
        if p.suffix.lower() not in IMG_EXT or p.name.startswith("._") or "__MACOSX" in p.parts:
            continue
        cls = p.parent.name.upper()
        if cls not in CLASS_NAMES:
            continue
        label = CLASS_NAMES.index(cls)
        rows.append((str(p), label, patient_group(p.name, label, str(p.relative_to(root))), p.parent.parent.name))
    df = pd.DataFrame(rows, columns=["path", "label", "group", "orig_split"])
    if df.empty:
        raise RuntimeError(f"No NORMAL/PNEUMONIA images found under {root}")
    return df


# --------------------------------------------------------------------------- #
# Split
# --------------------------------------------------------------------------- #
def make_splits(df: pd.DataFrame, seed: int = SEED) -> pd.DataFrame:
    """~70/15/15, stratified by class AND grouped by patient (no patient in two splits)."""
    df = df.reset_index(drop=True).copy()
    y, g = df["label"].to_numpy(), df["group"].to_numpy()

    outer = StratifiedGroupKFold(n_splits=7, shuffle=True, random_state=seed)   # 1/7  = ~14.3% test
    trainval_idx, test_idx = next(outer.split(df, y, g))
    inner = StratifiedGroupKFold(n_splits=6, shuffle=True, random_state=seed)   # 1/6 of 85.7% = ~14.3% val
    _, val_rel = next(inner.split(trainval_idx, y[trainval_idx], g[trainval_idx]))

    df["split"] = "train"
    df.loc[test_idx, "split"] = "test"
    df.loc[trainval_idx[val_rel], "split"] = "val"

    groups = {s: set(df.loc[df.split == s, "group"]) for s in ("train", "val", "test")}
    assert not (groups["train"] & groups["val"] or groups["train"] & groups["test"] or groups["val"] & groups["test"]), \
        "patient leakage between splits"

    print("[nafas] split summary (rows | PNEUMONIA share):")
    for s in ("train", "val", "test"):
        d = df[df.split == s]
        print(f"        {s:5s} {len(d):5d} ({len(d) / len(df):5.1%}) | {d.label.mean():5.1%}")
    return df


def class_weights(labels: np.ndarray) -> dict[int, float]:
    w = compute_class_weight("balanced", classes=np.array([0, 1]), y=labels)
    return {0: float(w[0]), 1: float(w[1])}


# --------------------------------------------------------------------------- #
# tf.data
# --------------------------------------------------------------------------- #
def _augmenter() -> tf.keras.Sequential:
    # Light, anatomy-preserving. No horizontal flip (it would mirror heart position).
    from keras import layers

    return tf.keras.Sequential(
        [
            layers.RandomRotation(0.03, fill_mode="constant"),          # about +/-11 deg
            layers.RandomTranslation(0.05, 0.05, fill_mode="constant"),
            layers.RandomZoom(0.10, fill_mode="constant"),
            layers.RandomContrast(0.10),
            layers.RandomBrightness(0.10, value_range=(0, 255)),
        ],
        name="augment",
    )


def _load(path, label, img_size):
    img = tf.io.read_file(path)
    img = tf.io.decode_image(img, channels=3, expand_animations=False)
    img = tf.image.resize(img, (img_size, img_size), method="bilinear")
    return tf.cast(img, tf.float32), tf.cast(label, tf.float32)   # raw 0-255; normalisation lives in the model


def make_dataset(paths, labels, batch_size=32, training=False, img_size=IMG_SIZE) -> tf.data.Dataset:
    auto = tf.data.AUTOTUNE
    ds = tf.data.Dataset.from_tensor_slices((np.asarray(paths).astype(str), np.asarray(labels).astype("float32")))
    if training:
        ds = ds.shuffle(len(paths), seed=SEED, reshuffle_each_iteration=True)
    ds = ds.map(lambda p, l: _load(p, l, img_size), num_parallel_calls=auto).batch(batch_size)
    if training:
        aug = _augmenter()
        ds = ds.map(lambda x, y: (aug(x, training=True), y), num_parallel_calls=auto)
    return ds.prefetch(auto)
