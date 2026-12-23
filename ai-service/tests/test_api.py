import base64

import cv2
import numpy as np

from tests.conftest import make_client, xray_bytes


def post(client, data, name="x.png", ctype="image/png", **kw):
    return client.post("/predict", files={"file": (name, data, ctype)}, **kw)


def test_health_ok(client):
    r = client.get("/health")
    assert r.status_code == 200 and r.json()["status"] == "ok" and r.json()["model_loaded"] is True


def test_model_info(client):
    j = client.get("/model-info").json()
    assert j["version"] == "0.0-test" and j["architecture"]["input_shape"] == [224, 224, 3]
    assert j["architecture"]["parameters"] > 0 and j["metrics"]["test"]["roc_auc"] == 0.99


def test_predict_png_and_jpeg(client):
    for ext, ctype in ((".png", "image/png"), (".jpg", "image/jpeg")):
        r = post(client, xray_bytes(ext=ext), "scan" + ext, ctype)
        assert r.status_code == 200, r.text
        j = r.json()
        assert j["label"] in ("PNEUMONIA", "NORMAL") and 0 <= j["confidence"] <= 1
        assert j["inference_ms"] > 0 and j["disclaimer"] and j["request_id"]
        heat = cv2.imdecode(np.frombuffer(base64.b64decode(j["heatmap_base64"]), np.uint8), cv2.IMREAD_COLOR)
        assert heat.shape[:2] == (300, 400)                      # original aspect ratio preserved


def test_extension_is_ignored_real_format_wins(client):
    assert post(client, xray_bytes(), "evil.exe", "application/octet-stream").status_code == 200


def test_rejects_non_image(client):
    r = post(client, b"hello world, not an image", "a.png", "image/png")
    assert r.status_code == 415 and r.json()["error"]["code"] == "unsupported_media_type"


def test_rejects_empty(client):
    r = post(client, b"")
    assert r.status_code == 400 and r.json()["error"]["code"] == "empty_file"


def test_rejects_too_small(client):
    r = post(client, xray_bytes(64, 64))
    assert r.status_code == 422 and r.json()["error"]["code"] == "image_too_small"


def test_rejects_colour_photo(client):
    r = post(client, xray_bytes(color=True))
    assert r.status_code == 422 and r.json()["error"]["code"] == "not_grayscale"


def test_rejects_too_large(artifacts):
    with make_client(artifacts, max_upload_mb=0.01) as c:
        r = post(c, xray_bytes(800, 800))
        assert r.status_code == 413 and r.json()["error"]["code"] == "file_too_large"


def test_missing_file_field(client):
    r = client.post("/predict")
    assert r.status_code == 422 and r.json()["error"]["code"] == "invalid_request"


def test_api_key(artifacts):
    with make_client(artifacts, api_key="secret") as c:
        assert post(c, xray_bytes()).status_code == 401
        assert post(c, xray_bytes(), headers={"X-API-Key": "secret"}).status_code == 200
        assert c.get("/health").status_code == 200            # health stays open for monitoring


def test_degraded_when_model_missing(tmp_path):
    with make_client(tmp_path) as c:
        assert c.get("/health").status_code == 503 and c.get("/health").json()["status"] == "degraded"
        r = post(c, xray_bytes())
        assert r.status_code == 503 and r.json()["error"]["code"] == "model_unavailable"


def test_request_id_and_cors(client):
    r = client.get("/health", headers={"X-Request-ID": "abc123", "Origin": "http://localhost:5000"})
    assert r.headers["x-request-id"] == "abc123"
    assert r.headers["access-control-allow-origin"] == "http://localhost:5000"
