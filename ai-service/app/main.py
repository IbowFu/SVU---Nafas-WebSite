"""Nafas AI service.   Run:  uvicorn app.main:app --host 127.0.0.1 --port 8000"""
from __future__ import annotations

import logging
import os
import time
import uuid
from contextlib import asynccontextmanager

from fastapi import FastAPI, Request
from fastapi.concurrency import run_in_threadpool
from fastapi.exceptions import RequestValidationError
from fastapi.middleware.cors import CORSMiddleware
from fastapi.responses import JSONResponse

from . import errors as E
from .errors import AppError
from .localization import LocalizationService
from .model_store import ModelStore
from .routes import router
from .settings import SERVICE_VERSION, Settings, get_settings

log = logging.getLogger("nafas")


def _error(request: Request, status: int, code: str, message: str) -> JSONResponse:
    rid = getattr(request.state, "request_id", None)
    return JSONResponse({"error": {"code": code, "message": message}, "request_id": rid}, status_code=status,
                        headers={"X-Request-ID": rid} if rid else None)


def _bootstrap_models(settings: Settings) -> None:
    """Pull missing model files at start-up when NAFAS_*_URL are configured (HTTPS only). Never raises:
    if a required file cannot be obtained the service still starts and /health reports 'degraded'."""
    for key, value in settings.download_env.items():     # values coming from a local .env file
        os.environ.setdefault(key, value)
    wanted = ("NAFAS_MODEL_URL", "NAFAS_MODEL_META_URL", "NAFAS_DETECTOR_URL", "NAFAS_DETECTOR_META_URL")
    if not any(os.environ.get(k) for k in wanted) and os.environ.get("NAFAS_FORCE_MODEL_DOWNLOAD", "").lower() != "true":
        return
    try:
        from ai_modules.model_downloader import ensure_models_ready
        ready = ensure_models_ready(settings.models_path)
        log.info("Model files ready in %s: %s", settings.models_path, ", ".join(sorted(ready)) or "none")
    except Exception as e:  # noqa: BLE001 - messages from the downloader never contain URLs or tokens
        log.error("Model bootstrap failed: %s", e)


def create_app(settings: Settings | None = None) -> FastAPI:
    settings = settings or get_settings()
    logging.basicConfig(level=settings.log_level.upper(), format="%(asctime)s %(levelname)s %(name)s: %(message)s")

    @asynccontextmanager
    async def lifespan(app: FastAPI):
        await run_in_threadpool(_bootstrap_models, settings)
        store = ModelStore(settings)
        await run_in_threadpool(store.load)       # never crashes: failure => /health says 'degraded'
        localizer = LocalizationService(settings)
        await run_in_threadpool(localizer.load)   # never crashes: failure => localization 'detector_unavailable'
        app.state.store = store
        app.state.localizer = localizer
        app.state.started = time.time()
        yield

    app = FastAPI(title="Nafas AI Service", version=SERVICE_VERSION, lifespan=lifespan,
                  description="Pneumonia decision-support from chest X-rays. Not a medical diagnosis.")
    app.state.settings = settings

    app.add_middleware(
        CORSMiddleware, allow_origins=settings.cors_list, allow_methods=["GET", "POST"],
        allow_headers=["X-API-Key", "X-Request-ID", "Content-Type"], expose_headers=["X-Request-ID"],
    )

    @app.middleware("http")
    async def request_id_mw(request: Request, call_next):
        request.state.request_id = request.headers.get("x-request-id") or uuid.uuid4().hex[:12]
        response = await call_next(request)
        response.headers["X-Request-ID"] = request.state.request_id
        return response

    @app.exception_handler(AppError)
    async def app_error_handler(request: Request, exc: AppError):
        return _error(request, exc.status, exc.code, exc.message)

    @app.exception_handler(RequestValidationError)
    async def validation_handler(request: Request, exc: RequestValidationError):
        return _error(request, 422, E.INVALID_REQUEST, "Send multipart/form-data with a 'file' field.")

    @app.exception_handler(Exception)
    async def unhandled_handler(request: Request, exc: Exception):
        log.exception("unhandled error (request %s)", getattr(request.state, "request_id", "-"))
        return _error(request, 500, E.INFERENCE_FAILED, "Internal error.")

    app.include_router(router)
    return app


app = create_app()
