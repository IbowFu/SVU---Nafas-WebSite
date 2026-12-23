from typing import Annotated, Literal
from pydantic import BaseModel, Field, model_validator

Ratio = Annotated[float, Field(ge=0,le=1,allow_inf_nan=False)]


class DetectionBox(BaseModel):
    x: Ratio
    y: Ratio
    width: Annotated[Ratio, Field(gt=0)]
    height: Annotated[Ratio, Field(gt=0)]
    confidence: Ratio
    region_ar: str
    region_en: str

    @model_validator(mode='after')
    def bounds(self):
        if self.x+self.width > 1.0000001 or self.y+self.height > 1.0000001:
            raise ValueError('Box exceeds image')
        return self


class LocalizationPayload(BaseModel):
    status: Literal['detector_unavailable','localized','diffuse_no_box','negative']
    classifier_positive: bool
    detections: list[DetectionBox] = Field(default_factory=list)
    secondary_attempted: bool = False
    review_required: bool = False
    warning: str | None = None


class DetectorHealthInfo(BaseModel):
    is_available: bool
    runtime: Literal['onnxruntime-cpu'] = 'onnxruntime-cpu'
    version: str | None = None
    architecture: str | None = None
    img_size: Literal[640] = 640
    conf_threshold: Ratio = .35
    iou_threshold: Ratio = .45
