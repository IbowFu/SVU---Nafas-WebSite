"""Grad-CAM for the sigmoid P(PNEUMONIA) output.

The heatmap always explains the PNEUMONIA score: warm regions = areas that pushed the
score up. For a NORMAL prediction it therefore shows where the model looked for evidence
and did not find enough. This module is reused as-is by the FastAPI service.
"""
from __future__ import annotations

import base64

import cv2
import keras
import numpy as np
import tensorflow as tf


def load_rgb(src, size: int = 224) -> np.ndarray:
    """Path or raw bytes -> RGB uint8 (size x size)."""
    if isinstance(src, (bytes, bytearray)):
        arr = cv2.imdecode(np.frombuffer(src, np.uint8), cv2.IMREAD_COLOR)
    else:
        arr = cv2.imread(str(src), cv2.IMREAD_COLOR)
    if arr is None:
        raise ValueError("Could not decode image")
    arr = cv2.cvtColor(arr, cv2.COLOR_BGR2RGB)
    return cv2.resize(arr, (size, size), interpolation=cv2.INTER_LINEAR)


class GradCAM:
    def __init__(self, model: keras.Model, layer_name: str):
        self.model = model
        self.grad_model = keras.Model(model.inputs, [model.get_layer(layer_name).output, model.output])

    def __call__(self, rgb: np.ndarray) -> tuple[float, np.ndarray]:
        """rgb: uint8 HxWx3. Returns (P(PNEUMONIA), cam in [0,1] at feature-map resolution)."""
        x = tf.convert_to_tensor(rgb[None].astype("float32"))
        with tf.GradientTape() as tape:
            conv, preds = self.grad_model(x, training=False)
            score = preds[:, 0]
        grads = tape.gradient(score, conv)
        weights = tf.reduce_mean(grads, axis=(1, 2), keepdims=True)
        cam = tf.nn.relu(tf.reduce_sum(conv * weights, axis=-1))[0].numpy()
        cam = cam / (cam.max() + 1e-8)
        return float(preds[0, 0]), cam


def overlay_heatmap(rgb: np.ndarray, cam: np.ndarray, alpha: float = 0.45) -> np.ndarray:
    h, w = rgb.shape[:2]
    cam = np.clip(cv2.resize(cam, (w, h), interpolation=cv2.INTER_CUBIC), 0, 1)
    colored = cv2.cvtColor(cv2.applyColorMap((cam * 255).astype(np.uint8), cv2.COLORMAP_JET), cv2.COLOR_BGR2RGB)
    return cv2.addWeighted(rgb, 1 - alpha, colored, alpha, 0)


def to_base64_png(rgb: np.ndarray) -> str:
    ok, buf = cv2.imencode(".png", cv2.cvtColor(rgb, cv2.COLOR_RGB2BGR))
    if not ok:
        raise RuntimeError("PNG encoding failed")
    return base64.b64encode(buf).decode("ascii")
