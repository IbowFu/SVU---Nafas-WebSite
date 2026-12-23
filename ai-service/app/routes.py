from __future__ import annotations

import logging
import time

from fastapi import APIRouter, Depends, File, Request, UploadFile
from fastapi.concurrency import run_in_threadpool
from fastapi.responses import JSONResponse

from . import errors as E
from .errors import AppError
from .imaging import decode_xray, read_limited
from .schemas import ErrorResponse, HealthResponse, ModelInfoResponse, PredictResponse
from .settings import DISCLAIMER, SERVICE_VERSION

log = logging.getLogger("nafas.api")
router = APIRouter()

_ERRORS = {
    400: {"model": ErrorResponse}, 401: {"model": ErrorResponse}, 413: {"model": ErrorResponse},
    415: {"model": ErrorResponse}, 422: {"model": ErrorResponse}, 500: {"model": ErrorResponse},
    503: {"model": ErrorResponse},
}


def require_api_key(request: Request) -> None:
    expected = request.app.state.settings.api_key
    if expected and request.headers.get("x-api-key") != expected:
        raise AppError(401, E.UNAUTHORIZED, "Missing or invalid API key.")


def _detector_health(request: Request):
    localizer = getattr(request.app.state, "localizer", None)
    return localizer.health_info() if localizer is not None else None


def _detector_model_info(request: Request):
    localizer = getattr(request.app.state, "localizer", None)
    return localizer.model_info() if localizer is not None else None


@router.post("/predict", response_model=PredictResponse, responses=_ERRORS, tags=["inference"],
             dependencies=[Depends(require_api_key)])
async def predict(request: Request, file: UploadFile = File(..., description="Chest X-ray, JPEG or PNG")):
    t_start = time.perf_counter()
    store, s = request.app.state.store, request.app.state.settings
    if not store.ready:
        raise AppError(503, E.MODEL_UNAVAILABLE, "The model is not loaded.")

    declared = request.headers.get("content-length")
    if declared and declared.isdigit() and int(declared) > s.max_upload_bytes + 1024 * 1024:
        raise AppError(413, E.FILE_TOO_LARGE, f"File exceeds the {s.max_upload_mb:g} MB limit.")

    data = await read_limited(file, s.max_upload_bytes)
    rgb = await run_in_threadpool(decode_xray, data, s)
    try:
        pred = await run_in_threadpool(store.predict, rgb)
    except Exception:  # noqa: BLE001
        log.exception("inference failed (request %s)", request.state.request_id)
        raise AppError(500, E.INFERENCE_FAILED, "Inference failed.") from None

    # Additive: lesion localization. It can never change or fail the classifier result.
    localizer = getattr(request.app.state, "localizer", None)
    loc = await run_in_threadpool(localizer.localize, pred.positive, rgb) if localizer is not None else None

    total_ms = round((time.perf_counter() - t_start) * 1000, 1)
    log.info("predict %s p=%.3f borderline=%s loc=%s infer=%.0fms total=%.0fms req=%s", pred.label,
             pred.probability_pneumonia, pred.borderline, loc.payload["status"] if loc else "off",
             pred.inference_ms, total_ms, request.state.request_id)
    return PredictResponse(
        label=pred.label, confidence=pred.confidence, probability_pneumonia=pred.probability_pneumonia,
        threshold=pred.threshold, borderline=pred.borderline, heatmap_base64=pred.heatmap_base64,
        inference_ms=pred.inference_ms, total_ms=total_ms, model_version=store.version,
        request_id=request.state.request_id, disclaimer=DISCLAIMER,
        localization=loc.payload if loc else None,
        localized_image_base64=loc.image_base64 if loc else None,
        localized_media_type="image/jpeg" if loc and loc.image_base64 else None,
        detector_version=localizer.info.version if localizer is not None and localizer.available else None,
    )


@router.get("/health", response_model=HealthResponse, tags=["ops"])
async def health(request: Request):
    store = request.app.state.store
    body = HealthResponse(
        status="ok" if store.ready else "degraded", model_loaded=store.ready,
        model_version=store.version if store.ready else None, service_version=SERVICE_VERSION,
        uptime_seconds=round(time.time() - request.app.state.started, 1),
        detail=None if store.ready else "model not loaded",   # details stay in the server log
        detector=_detector_health(request),
    )
    return JSONResponse(body.model_dump(), status_code=200 if store.ready else 503)


@router.get("/model-info", response_model=ModelInfoResponse, responses=_ERRORS, tags=["ops"])
async def model_info(request: Request):
    store = request.app.state.store
    if not store.ready:
        raise AppError(503, E.MODEL_UNAVAILABLE, "The model is not loaded.")
    m = store.meta
    return ModelInfoResponse(
        name=m.get("name", "Nafas"), version=store.version, service_version=SERVICE_VERSION,
        architecture={
            "backbone": m.get("backbone"), "input_shape": list(store.model.input_shape[1:]),
            "parameters": int(store.model.count_params()), "gradcam_layer": m.get("gradcam_layer"),
            "output": "sigmoid P(PNEUMONIA)",
        },
        threshold=store.threshold, threshold_policy=m.get("threshold_policy"),
        metrics=m.get("metrics", {}), split=m.get("split"), trained_at=m.get("trained_at"),
        dataset=m.get("dataset"), intended_population=m.get("intended_population"),
        limitations=m.get("limitations", []), frameworks=m.get("versions", {}),
        detector=_detector_model_info(request),
    )
