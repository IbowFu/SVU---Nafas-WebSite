"""Lesion localization (YOLO, ONNX Runtime only) + classifier/detector fusion.

Design rules (see nafas_upgrade_pack/INTEGRATION_GUIDE.md):
  * additive only - the classifier verdict, threshold, Grad-CAM and error contract are never touched;
  * a missing / broken detector never stops the service: localization.status == "detector_unavailable";
  * no PyTorch: the detector is an exported .onnx file executed with onnxruntime.
"""
from __future__ import annotations

import json
import logging
from dataclasses import dataclass

import cv2
import numpy as np

from ai_modules.fusion import fuse_classifier_and_detector
from ai_modules.schemas import DetectorHealthInfo, LocalizationPayload

from .explain import prepare_display
from .schemas import DetectorModelInfo
from .settings import Settings

try:  # onnxruntime / requests may be missing on an old dev machine: degrade instead of crashing the service
    from ai_modules.detector import PneumoniaDetector, render_localized_image_base64
    _IMPORT_ERROR: str | None = None
except Exception as e:  # noqa: BLE001
    PneumoniaDetector = None            # type: ignore[assignment,misc]
    render_localized_image_base64 = None  # type: ignore[assignment]
    _IMPORT_ERROR = f"{type(e).__name__}: {e}"

log = logging.getLogger("nafas.localization")


@dataclass
class LocalizationResult:
    payload: dict                       # LocalizationPayload.model_dump()
    image_base64: str | None = None     # JPEG with the boxes drawn (no data: prefix), only when boxes exist


class LocalizationService:
    def __init__(self, settings: Settings):
        self.s = settings
        self.detector = None
        self.info: DetectorModelInfo = DetectorModelInfo(is_available=False)
        self.error: str | None = None

    @property
    def available(self) -> bool:
        return bool(self.detector is not None and self.detector.is_available)

    # ------------------------------------------------------------------ load
    def load(self) -> None:
        folder = self.s.models_path
        meta: dict = {}
        meta_path = folder / self.s.detector_meta_filename
        try:
            if meta_path.is_file():
                loaded = json.loads(meta_path.read_bytes())
                meta = loaded if isinstance(loaded, dict) else {}
        except (OSError, ValueError):
            log.warning("detector_meta.json is unreadable; using defaults")
        try:
            self.info = DetectorModelInfo.model_validate({**meta, "is_available": False})
        except (ValueError, TypeError):
            self.info = DetectorModelInfo(is_available=False)

        self.detector = None
        if not self.s.localization_enabled:
            self.error = "disabled by NAFAS_LOCALIZATION_ENABLED"
            return
        if PneumoniaDetector is None:
            self.error = _IMPORT_ERROR
            log.warning("Detector runtime unavailable (%s); localization disabled", _IMPORT_ERROR)
            return

        onnx_path = folder / self.s.detector_filename
        detector = PneumoniaDetector(onnx_path, self.info.conf_threshold, self.info.iou_threshold)
        if detector.is_available:
            try:   # warm-up + output-contract check on a blank frame: a wrong export degrades now, not per request
                detector.detect(np.zeros((640, 640, 3), np.uint8))
            except Exception as e:  # noqa: BLE001
                detector.is_available = False
                self.error = f"{type(e).__name__}: {e}"
                log.error("Detector failed its warm-up check: %s", self.error)
        else:
            self.error = f"{self.s.detector_filename} not found or not loadable in {folder}"
        self.detector = detector
        self.info.is_available = detector.is_available
        log.info("Detector %s (%s)", "ready" if detector.is_available else "unavailable", self.info.architecture or "n/a")

    # --------------------------------------------------------------- predict
    def localize(self, classifier_positive: bool, rgb_full: np.ndarray) -> LocalizationResult:
        """rgb_full: the decoded upload at original resolution, the same pixels the C# app stores and displays."""
        try:
            bgr = np.ascontiguousarray(cv2.cvtColor(rgb_full, cv2.COLOR_RGB2BGR))
            result = fuse_classifier_and_detector(
                classifier_positive, bgr, self.detector,
                secondary_threshold=self.s.localization_secondary_threshold)
            payload = LocalizationPayload.model_validate(result)
            image_b64 = None
            if payload.status == "localized" and payload.detections and render_localized_image_base64 is not None:
                try:
                    shown = prepare_display(bgr, self.s.heatmap_max_side)   # boxes are ratios, so any size works
                    image_b64 = render_localized_image_base64(shown, result["detections"])
                except Exception:  # noqa: BLE001
                    log.warning("Could not render the localized image; boxes are still returned")
            return LocalizationResult(payload.model_dump(), image_b64)
        except Exception:  # noqa: BLE001 - never alter the classifier result because of localization
            log.exception("localization failed; preserving classifier result")
            fallback = LocalizationPayload(status="detector_unavailable", classifier_positive=bool(classifier_positive))
            return LocalizationResult(fallback.model_dump(), None)

    def health_info(self) -> DetectorHealthInfo:
        return DetectorHealthInfo.model_validate(
            {**self.info.model_dump(include=set(DetectorHealthInfo.model_fields)), "is_available": self.available})

    def model_info(self) -> DetectorModelInfo:
        return self.info.model_copy(update={"is_available": self.available})
