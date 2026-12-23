from __future__ import annotations

from typing import Any, Literal

from pydantic import BaseModel, Field

from ai_modules.schemas import DetectorHealthInfo, LocalizationPayload


class PredictResponse(BaseModel):
    label: Literal["PNEUMONIA", "NORMAL"]
    confidence: float = Field(ge=0, le=1, description="Probability of the predicted class (raw model output, not calibrated).")
    probability_pneumonia: float = Field(ge=0, le=1)
    threshold: float = Field(description="Operating threshold chosen on the validation set.")
    borderline: bool = Field(description="True when the score is close to the threshold: advise extra caution.")
    heatmap_base64: str = Field(description="Grad-CAM overlay, base64 (no data: prefix).")
    heatmap_media_type: str = "image/jpeg"
    inference_ms: float = Field(description="Model forward pass + Grad-CAM only.")
    total_ms: float = Field(description="Decode + inference + rendering, excluding upload time.")
    model_version: str
    request_id: str
    disclaimer: str
    # ---- additive fields (upgrade pack). Older clients simply ignore them. ----
    localization: LocalizationPayload | None = Field(
        default=None, description="Lesion boxes from the YOLO detector; boxes are fractions of the original image.")
    localized_image_base64: str | None = Field(
        default=None, description="JPEG with the boxes drawn (no data: prefix); present only when boxes were found.")
    localized_media_type: str | None = None
    detector_version: str | None = None


class DetectorModelInfo(DetectorHealthInfo):
    """Detector card for /model-info: the health fields plus what detector_meta.json documents."""
    metrics: dict[str, float] | None = None
    dataset: str | None = None
    limitations: list[str] = []
    trained_at: str | None = None


class HealthResponse(BaseModel):
    status: Literal["ok", "degraded"]
    model_loaded: bool
    model_version: str | None = None
    service_version: str
    uptime_seconds: float
    detail: str | None = None
    detector: DetectorHealthInfo | None = None      # additive; a missing detector never changes `status`


class ModelInfoResponse(BaseModel):
    name: str
    version: str
    service_version: str
    architecture: dict[str, Any]
    threshold: float
    threshold_policy: str | None = None
    metrics: dict[str, Any]
    split: dict[str, int] | None = None
    trained_at: str | None = None
    dataset: str | None = None
    intended_population: str | None = None
    limitations: list[str] = []
    frameworks: dict[str, str] = {}
    detector: DetectorModelInfo | None = None       # additive


class ErrorBody(BaseModel):
    code: str
    message: str


class ErrorResponse(BaseModel):
    error: ErrorBody
    request_id: str | None = None
