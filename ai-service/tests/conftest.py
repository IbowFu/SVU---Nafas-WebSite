import json

import cv2
import keras
import numpy as np
import pytest
from fastapi.testclient import TestClient
from keras import layers

from app.main import create_app
from app.settings import Settings


def _tiny_model():
    """Same contract as the real model (raw 0-255 input, conv layer named like DenseNet's, sigmoid head)."""
    inp = keras.Input((224, 224, 3), name="image")
    x = layers.Rescaling(1 / 255.0)(inp)
    x = layers.Conv2D(8, 3, strides=8, activation="relu", name="conv5_block16_concat")(x)
    x = layers.GlobalAveragePooling2D(name="gap")(x)
    out = layers.Dense(1, activation="sigmoid", name="pneumonia_prob")(x)
    return keras.Model(inp, out)


@pytest.fixture(scope="session")
def artifacts(tmp_path_factory):
    d = tmp_path_factory.mktemp("artifacts")
    _tiny_model().save(d / "nafas_model.keras")
    (d / "model_meta.json").write_text(json.dumps({
        "name": "Nafas", "version": "0.0-test", "backbone": "tiny-test", "threshold": 0.5,
        "threshold_policy": "test", "gradcam_layer": "conv5_block16_concat",
        "metrics": {"test": {"roc_auc": 0.99}}, "split": {"train": 1, "val": 1, "test": 1},
        "limitations": ["test"], "versions": {"tensorflow": "x"},
    }), encoding="utf-8")
    return d


def make_client(artifacts, **kw):
    s = Settings(artifacts_dir=artifacts, _env_file=None, **kw)
    return TestClient(create_app(s))


@pytest.fixture(scope="module")
def client(artifacts):
    with make_client(artifacts) as c:
        yield c


def xray_bytes(w=400, h=300, ext=".png", color=False):
    rng = np.random.default_rng(1)
    g = np.clip(rng.normal(120, 40, (h, w)), 0, 255).astype("uint8")
    img = np.stack([g, g, g], -1)
    if color:
        img[..., 0] = 255
        img[..., 2] = 0
    ok, buf = cv2.imencode(ext, img)
    assert ok
    return buf.tobytes()
