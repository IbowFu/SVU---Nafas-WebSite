# Nafas - AI service (FastAPI)

Serves the model trained in `../ml`. The C# app is its only intended client.

## Run (Windows, PowerShell)
    cd ai-service
    .\run_dev.ps1            # creates .venv, installs, starts http://127.0.0.1:8000
Interactive docs: http://127.0.0.1:8000/docs  |  Tests: `pip install -r requirements-dev.txt; pytest`

Model files are read from `NAFAS_ARTIFACTS_DIR` (default `../ml/artifacts`): `nafas_model.keras` + `model_meta.json`.
If they are missing the service still starts and reports `degraded` (`/health` -> 503, `/predict` -> 503).

> Use the same TensorFlow/Keras major version as training (`model_meta.json > versions`); a model saved by a
> newer Keras may not load in an older one.

## Endpoints
| Method | Path | Purpose |
|---|---|---|
| POST | `/predict` | multipart field `file` (JPEG/PNG) -> `label`, `confidence`, `heatmap_base64`, `inference_ms` (+ extras) |
| GET | `/health` | readiness; 200 `ok` or 503 `degraded` |
| GET | `/model-info` | architecture, threshold, test metrics, limitations, framework versions |

    curl.exe -F "file=@xray.jpg" http://127.0.0.1:8000/predict

### /predict response
`label` (`PNEUMONIA`|`NORMAL`), `confidence`, `probability_pneumonia`, `threshold`, `borderline`,
`heatmap_base64` + `heatmap_media_type` (`image/jpeg`, no `data:` prefix), `inference_ms`, `total_ms`,
`model_version`, `request_id`, `disclaimer`.

- `confidence` = raw model probability of the **predicted** class. It is not a calibrated probability.
- The threshold comes from validation (recall-first), so it can differ from 0.5. When the score is within
  `NAFAS_BORDERLINE_MARGIN` (0.10) of it, `borderline=true`: the UI should show a "review carefully" note.
- The heatmap always explains the **pneumonia** score, drawn on the original aspect ratio (long side <= 768px).

#### Additive fields (lesion localization; every field above is unchanged)
`localization` = `{status, classifier_positive, detections[], secondary_attempted, review_required, warning}`, where `status` is
`localized` | `diffuse_no_box` | `negative` | `detector_unavailable`, and each detection is
`{x, y, width, height, confidence, region_ar, region_en}` with **x/y/width/height as fractions (0..1) of the original image**.
Also `localized_image_base64` + `localized_media_type` (JPEG with the boxes, only when boxes exist) and `detector_version`.
The classifier verdict is never flipped by the detector; a conflict only sets `review_required`.
`/health` and `/model-info` gain a `detector` block (`is_available`, `runtime`, `version`, `architecture`, thresholds, and in
`/model-info` also `metrics`, `dataset`, `limitations`). A missing detector never makes `/health` degraded.

### Models: location and automatic download
Models are read from `NAFAS_MODEL_DIR` (default: `NAFAS_ARTIFACTS_DIR`). If `NAFAS_MODEL_URL` / `NAFAS_MODEL_META_URL` /
`NAFAS_DETECTOR_URL` / `NAFAS_DETECTOR_META_URL` are set (HTTPS only; `HF_TOKEN` for private Hugging Face repos) the missing files are
fetched at start-up (`ai_modules/model_downloader.py`). A failed download is logged and the service starts `degraded` instead of
crashing. The detector runs with `onnxruntime` only (no PyTorch); training lives in `ml/`.
Docker/Railway: `deploy/Dockerfile.ai-service`, `deploy/railway.ai.json`, `deploy/requirements-ai-railway.txt` (see `../RAILWAY_DEPLOY.md`).

### Errors (all JSON: `{"error": {"code","message"}, "request_id"}`; map `code` to AR/EN text in C#)
| HTTP | code | when |
|---|---|---|
| 400 | `empty_file` | zero bytes |
| 401 | `unauthorized` | `NAFAS_API_KEY` set and header `X-API-Key` missing/wrong |
| 413 | `file_too_large` | above `NAFAS_MAX_UPLOAD_MB` (10) |
| 415 | `unsupported_media_type` | bytes are not JPEG/PNG (extension and Content-Type are ignored) |
| 422 | `image_too_small` / `image_dimensions_too_large` / `invalid_image` / `not_grayscale` / `invalid_request` | validation |
| 500 | `inference_failed` | unexpected error (details only in the server log) |
| 503 | `model_unavailable` | model not loaded |

## Notes
- Preprocessing lives **inside** the model (raw 0-255 RGB in). The service only resizes to 224x224 with OpenCV
  bilinear, matching `tf.image.resize` used in training (differences are negligible).
- `not_grayscale` is a cheap heuristic against colour photos, not a modality classifier. Disable with
  `NAFAS_GRAYSCALE_CHECK=false`. Out-of-distribution X-rays (adults, other devices) are NOT detected.
- One inference at a time (lock) for predictable latency; run several workers for more throughput.
- No images are written to disk or logged; the C# app owns storage.
- `app/explain.py` mirrors `ml/nafas_ml/gradcam.py`; keep them in sync if you change the algorithm.


## الإصدار 6.1.0

يعمل DenseNet121 مصنِّفاً مع Grad-CAM للتفسير، وكاشف YOLO11s (ONNX Runtime) لتحديد مواضع الالتهاب المحتملة.
