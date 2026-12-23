"""Loads the trained model once, warms it up, and serves thread-safe predictions."""
from __future__ import annotations

import json
import logging
import threading
import time
from dataclasses import dataclass

import cv2
import keras
import numpy as np

from .explain import GradCAM, overlay_heatmap, prepare_display, to_base64_jpeg
from .settings import Settings

log = logging.getLogger("nafas.model")


@dataclass
class Prediction:
    label: str
    confidence: float            # probability of the PREDICTED class (raw model output)
    probability_pneumonia: float
    threshold: float
    borderline: bool
    heatmap_base64: str
    inference_ms: float          # model forward + Grad-CAM only
    positive: bool = False       # explicit classifier decision (p >= threshold); never derived from the label text


class ModelStore:
    def __init__(self, settings: Settings):
        self.s = settings
        self.model: keras.Model | None = None
        self.meta: dict = {}
        self.cam: GradCAM | None = None
        self.error: str | None = None
        self._lock = threading.Lock()   # one inference at a time: predictable latency, thread-safe tape
        self.input_size = 224
        self.threshold = 0.5

    @property
    def ready(self) -> bool:
        return self.model is not None and self.cam is not None

    @property
    def version(self) -> str:
        return str(self.meta.get("version", "unknown"))

    def load(self) -> None:
        model_path = self.s.models_path / self.s.model_filename
        meta_path = self.s.models_path / self.s.meta_filename
        try:
            if not model_path.exists() or not meta_path.exists():
                raise FileNotFoundError(f"Missing {model_path.name} / {meta_path.name} in {self.s.models_path}")
            self.meta = json.loads(meta_path.read_text(encoding="utf-8"))
            self.model = keras.models.load_model(model_path, compile=False)
            self.input_size = int(self.model.input_shape[1])
            self.threshold = float(self.meta.get("threshold", 0.5))
            self.cam = GradCAM(self.model, self.meta.get("gradcam_layer", "conv5_block16_concat"))
            self.cam(np.zeros((self.input_size, self.input_size, 3), np.uint8))   # warm-up: builds graphs
            self.error = None
            log.info("Model ready: v%s, input=%d, threshold=%.3f", self.version, self.input_size, self.threshold)
        except Exception as e:  # noqa: BLE001 - service must still start and report 'degraded'
            self.model, self.cam = None, None
            self.error = f"{type(e).__name__}: {e}"
            log.error("Model failed to load: %s", self.error)

    def predict(self, rgb_full: np.ndarray) -> Prediction:
        assert self.cam is not None
        x = cv2.resize(rgb_full, (self.input_size, self.input_size), interpolation=cv2.INTER_LINEAR)
        t0 = time.perf_counter()
        with self._lock:
            p, cam = self.cam(x)
        ms = (time.perf_counter() - t0) * 1000

        is_pneumonia = p >= self.threshold
        overlay = overlay_heatmap(prepare_display(rgb_full, self.s.heatmap_max_side), cam)
        return Prediction(
            label="PNEUMONIA" if is_pneumonia else "NORMAL",
            confidence=round(p if is_pneumonia else 1 - p, 4),
            probability_pneumonia=round(p, 4),
            threshold=round(self.threshold, 4),
            borderline=abs(p - self.threshold) < self.s.borderline_margin,
            heatmap_base64=to_base64_jpeg(overlay, self.s.heatmap_jpeg_quality),
            inference_ms=round(ms, 1),
            positive=bool(is_pneumonia),
        )
