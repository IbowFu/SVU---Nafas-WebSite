"""Grad-CAM + heatmap rendering.

GradCAM is the same algorithm as ml/nafas_ml/gradcam.py (kept in sync on purpose so the service
does not depend on the training package). The overlay is drawn on the image at its ORIGINAL aspect
ratio (long side capped), because the model's 224x224 input is a linear stretch of the original and
the CAM maps back onto it exactly.
"""
from __future__ import annotations

import base64

import cv2
import keras
import numpy as np
import tensorflow as tf


class GradCAM:
    def __init__(self, model: keras.Model, layer_name: str):
        self.grad_model = keras.Model(model.inputs, [model.get_layer(layer_name).output, model.output])

    def __call__(self, rgb224: np.ndarray) -> tuple[float, np.ndarray]:
        """rgb224: uint8 HxWx3 already resized to the model input. Returns (P(PNEUMONIA), cam in [0,1])."""
        x = tf.convert_to_tensor(rgb224[None].astype("float32"))
        with tf.GradientTape() as tape:
            conv, preds = self.grad_model(x, training=False)
            score = preds[:, 0]
        grads = tape.gradient(score, conv)
        weights = tf.reduce_mean(grads, axis=(1, 2), keepdims=True)
        cam = tf.nn.relu(tf.reduce_sum(conv * weights, axis=-1))[0].numpy()
        cam = cam / (cam.max() + 1e-8)
        return float(preds[0, 0]), cam


def prepare_display(rgb: np.ndarray, max_side: int) -> np.ndarray:
    h, w = rgb.shape[:2]
    scale = max_side / max(h, w)
    if scale >= 1:
        return rgb
    return cv2.resize(rgb, (round(w * scale), round(h * scale)), interpolation=cv2.INTER_AREA)


def overlay_heatmap(rgb: np.ndarray, cam: np.ndarray, alpha: float = 0.45) -> np.ndarray:
    h, w = rgb.shape[:2]
    cam = np.clip(cv2.resize(cam, (w, h), interpolation=cv2.INTER_CUBIC), 0, 1)
    colored = cv2.cvtColor(cv2.applyColorMap((cam * 255).astype(np.uint8), cv2.COLORMAP_JET), cv2.COLOR_BGR2RGB)
    return cv2.addWeighted(rgb, 1 - alpha, colored, alpha, 0)


def to_base64_jpeg(rgb: np.ndarray, quality: int = 88) -> str:
    ok, buf = cv2.imencode(".jpg", cv2.cvtColor(rgb, cv2.COLOR_RGB2BGR), [cv2.IMWRITE_JPEG_QUALITY, quality])
    if not ok:
        raise RuntimeError("JPEG encoding failed")
    return base64.b64encode(buf).decode("ascii")
