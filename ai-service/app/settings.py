from __future__ import annotations

from functools import lru_cache
from pathlib import Path

from pydantic import Field
from pydantic_settings import BaseSettings, SettingsConfigDict

SERVICE_VERSION = "6.1.0"
DISCLAIMER = "Decision-support tool, not a medical diagnosis."


class Settings(BaseSettings):
    model_config = SettingsConfigDict(env_prefix="NAFAS_", env_file=".env", extra="ignore")

    artifacts_dir: Path = Path(__file__).resolve().parents[2] / "ml" / "artifacts"
    model_filename: str = "nafas_model.keras"
    meta_filename: str = "model_meta.json"

    model_dir: Path | None = None
    detector_filename: str = "nafas_detector.onnx"
    detector_meta_filename: str = "detector_meta.json"
    localization_enabled: bool = True
    localization_secondary_threshold: float = 0.20

    model_url: str | None = None
    model_meta_url: str | None = None
    detector_url: str | None = None
    detector_meta_url: str | None = None
    force_model_download: str | None = None
    hf_token: str | None = Field(default=None, validation_alias="HF_TOKEN")

    max_upload_mb: float = 10.0
    min_side_px: int = 128
    max_side_px: int = 8000
    max_pixels: int = 40_000_000
    grayscale_check: bool = True
    grayscale_tolerance: float = 20.0

    heatmap_max_side: int = 768
    heatmap_jpeg_quality: int = 88
    borderline_margin: float = 0.10

    cors_origins: str = "http://localhost:5000,https://localhost:5001"
    api_key: str | None = None
    log_level: str = "INFO"

    @property
    def models_path(self) -> Path:
        return self.model_dir or self.artifacts_dir

    @property
    def download_env(self) -> dict[str, str]:
        pairs = {
            "NAFAS_MODEL_URL": self.model_url, "NAFAS_MODEL_META_URL": self.model_meta_url,
            "NAFAS_DETECTOR_URL": self.detector_url, "NAFAS_DETECTOR_META_URL": self.detector_meta_url,
            "NAFAS_FORCE_MODEL_DOWNLOAD": self.force_model_download, "HF_TOKEN": self.hf_token,
        }
        return {k: v for k, v in pairs.items() if v}

    @property
    def cors_list(self) -> list[str]:
        return [o.strip() for o in self.cors_origins.split(",") if o.strip()]

    @property
    def max_upload_bytes(self) -> int:
        return int(self.max_upload_mb * 1024 * 1024)


@lru_cache
def get_settings() -> Settings:
    return Settings()
