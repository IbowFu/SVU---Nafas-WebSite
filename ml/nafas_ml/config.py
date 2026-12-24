from __future__ import annotations

import os
import platform
import sys
from dataclasses import dataclass
from pathlib import Path

SEED = 42
IMG_SIZE = 224
CLASS_NAMES = ["NORMAL", "PNEUMONIA"]


def in_colab() -> bool:
    return "google.colab" in sys.modules or "COLAB_RELEASE_TAG" in os.environ


@dataclass
class Env:
    name: str
    out_dir: Path
    gpus: list[str]


def setup_environment(env: str = "auto", out_dir: str | None = None, seed: int = SEED) -> Env:
    import keras
    import tensorflow as tf

    name = env if env != "auto" else ("colab" if in_colab() else "local")
    keras.utils.set_random_seed(seed)

    gpus = tf.config.list_physical_devices("GPU")
    for g in gpus:
        try:
            tf.config.experimental.set_memory_growth(g, True)
        except RuntimeError:
            pass

    if out_dir:
        out = Path(out_dir)
    elif name == "colab":
        drive = Path("/content/drive/MyDrive")
        out = drive / "nafas" / "artifacts" if drive.exists() else Path("/content/nafas_artifacts")
    else:
        out = Path(__file__).resolve().parents[1] / "artifacts"
    out.mkdir(parents=True, exist_ok=True)

    print(f"[nafas] environment : {name}")
    print(f"[nafas] TensorFlow  : {tf.__version__} | Keras {keras.__version__}")
    print(f"[nafas] GPUs        : {[g.name for g in gpus] or 'none (CPU only)'}")
    print(f"[nafas] output dir  : {out}")
    if not gpus:
        if name == "colab":
            print("[nafas] WARNING: no GPU. Runtime > Change runtime type > T4 GPU.")
        elif platform.system() == "Windows":
            print(
                "[nafas] WARNING: no GPU visible. Native Windows TensorFlow (>2.10) has no GPU\n"
                "        support. For local GPU training use WSL2 (see ml/README.md)."
            )
        else:
            print("[nafas] WARNING: no GPU visible; training on CPU will be very slow.")
    return Env(name=name, out_dir=out, gpus=[g.name for g in gpus])
