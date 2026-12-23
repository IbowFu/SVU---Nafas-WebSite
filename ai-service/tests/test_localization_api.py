"""Localization is ADDITIVE: every pre-existing field keeps its name/meaning, and a missing or broken detector never
changes the classifier result. These tests run the real ONNX Runtime on a tiny hand-made detector (no weights needed)."""
import base64
import json
import os
import shutil

import cv2
import numpy as np
import pytest

from tests.conftest import make_client, xray_bytes
from tests.test_api import post

onnx = pytest.importorskip("onnx")
from onnx import TensorProto, helper, numpy_helper  # noqa: E402

OLD_PREDICT_FIELDS = {"label", "confidence", "probability_pneumonia", "threshold", "borderline", "heatmap_base64",
                      "heatmap_media_type", "inference_ms", "total_ms", "model_version", "request_id", "disclaimer"}


@pytest.fixture(autouse=True)
def _restore_env():
    before = dict(os.environ)
    yield
    os.environ.clear()
    os.environ.update(before)


def _toy_detector(path):
    """Raw single-class YOLO export contract: images [1,3,640,640] -> output0 [1,5,N] = cx,cy,w,h,score (pixels)."""
    out = np.zeros((1, 5, 2), np.float32)
    out[0, :, 0] = [160, 200, 160, 160, 0.90]      # a clear box
    out[0, :, 1] = [480, 200, 10, 10, 0.10]        # below every threshold
    graph = helper.make_graph(
        [helper.make_node("Constant", [], ["c"], value=numpy_helper.from_array(out)),
         helper.make_node("Identity", ["c"], ["output0"])],
        "toy_detector",
        [helper.make_tensor_value_info("images", TensorProto.FLOAT, [1, 3, 640, 640])],
        [helper.make_tensor_value_info("output0", TensorProto.FLOAT, [1, 5, 2])])
    model = helper.make_model(graph, opset_imports=[helper.make_opsetid("", 17)])
    model.ir_version = 8
    onnx.save(model, str(path))


def _dir(tmp_path, artifacts, *, threshold=0.0, detector=True, broken=False):
    d = tmp_path / "models"
    d.mkdir()
    shutil.copy(artifacts / "nafas_model.keras", d / "nafas_model.keras")
    meta = json.loads((artifacts / "model_meta.json").read_text(encoding="utf-8"))
    meta["threshold"] = threshold                 # 0.0 => always positive, 1.1 => always negative
    (d / "model_meta.json").write_text(json.dumps(meta), encoding="utf-8")
    if detector:
        if broken:
            (d / "nafas_detector.onnx").write_bytes(b"this is not an onnx file")
        else:
            _toy_detector(d / "nafas_detector.onnx")
        (d / "detector_meta.json").write_text(json.dumps({
            "version": "1.0.0", "architecture": "yolo11s", "img_size": 640, "conf_threshold": 0.35,
            "iou_threshold": 0.45, "metrics": {"mAP50": 0.31, "recall": 0.5},
            "dataset": "synthetic test", "limitations": ["test only"]}), encoding="utf-8")
    return d


def test_positive_case_returns_boxes_and_keeps_every_old_field(artifacts, tmp_path):
    with make_client(_dir(tmp_path, artifacts, threshold=0.0)) as c:
        r = post(c, xray_bytes(400, 300))
        assert r.status_code == 200, r.text
        j = r.json()
        assert OLD_PREDICT_FIELDS <= set(j)
        assert j["label"] == "PNEUMONIA" and j["threshold"] == 0.0
        loc = j["localization"]
        assert loc["status"] == "localized" and loc["classifier_positive"] is True and not loc["secondary_attempted"]
        (box,) = loc["detections"]
        assert (box["x"], box["y"], box["width"]) == pytest.approx((0.125, 0.0833, 0.25), abs=1e-3)
        assert box["region_en"] == "Right Lung — Upper" and box["region_ar"].startswith("الرئة اليمنى")
        assert box["confidence"] == pytest.approx(0.9)
        img = cv2.imdecode(np.frombuffer(base64.b64decode(j["localized_image_base64"]), np.uint8), cv2.IMREAD_COLOR)
        assert img.shape[:2] == (300, 400) and j["localized_media_type"] == "image/jpeg"
        assert j["detector_version"] == "1.0.0"


def test_negative_case_never_shows_boxes_but_asks_for_review_on_conflict(artifacts, tmp_path):
    with make_client(_dir(tmp_path, artifacts, threshold=1.1)) as c:
        j = post(c, xray_bytes()).json()
        assert j["label"] == "NORMAL"                                   # classifier verdict is NOT flipped
        loc = j["localization"]
        assert loc["status"] == "negative" and loc["detections"] == []
        assert loc["review_required"] is True and loc["warning"]       # 0.90 >= 0.65 detector/classifier conflict
        assert j["localized_image_base64"] is None


def test_missing_detector_degrades_safely(artifacts, tmp_path):
    with make_client(_dir(tmp_path, artifacts, detector=False)) as c:
        h = c.get("/health")
        assert h.status_code == 200 and h.json()["status"] == "ok" and h.json()["detector"]["is_available"] is False
        j = post(c, xray_bytes()).json()
        assert OLD_PREDICT_FIELDS <= set(j) and j["label"] in ("PNEUMONIA", "NORMAL")
        assert j["localization"]["status"] == "detector_unavailable" and j["localization"]["detections"] == []
        assert j["localized_image_base64"] is None and j["detector_version"] is None


def test_broken_detector_file_does_not_stop_the_service(artifacts, tmp_path):
    with make_client(_dir(tmp_path, artifacts, broken=True)) as c:
        assert c.get("/health").json()["status"] == "ok"
        assert post(c, xray_bytes()).json()["localization"]["status"] == "detector_unavailable"


def test_health_and_model_info_gain_a_detector_block(artifacts, tmp_path):
    with make_client(_dir(tmp_path, artifacts)) as c:
        h = c.get("/health").json()
        assert h["status"] == "ok" and h["model_loaded"] is True
        assert h["detector"] == {"is_available": True, "runtime": "onnxruntime-cpu", "version": "1.0.0",
                                 "architecture": "yolo11s", "img_size": 640, "conf_threshold": 0.35, "iou_threshold": 0.45}
        m = c.get("/model-info").json()
        assert m["version"] == "0.0-test" and m["architecture"]["input_shape"] == [224, 224, 3]   # old fields untouched
        assert m["detector"]["is_available"] is True and m["detector"]["metrics"]["mAP50"] == 0.31
        assert m["detector"]["limitations"] == ["test only"] and m["detector"]["dataset"] == "synthetic test"


def test_localization_can_be_switched_off(artifacts, tmp_path):
    with make_client(_dir(tmp_path, artifacts), localization_enabled=False) as c:
        assert c.get("/health").json()["detector"]["is_available"] is False
        assert post(c, xray_bytes()).json()["localization"]["status"] == "detector_unavailable"


# ------------------------------------------------------------------ start-up model bootstrap
def test_bootstrap_downloads_into_the_configured_model_dir(artifacts, tmp_path, monkeypatch):
    calls = []

    def fake_ensure(folder):
        calls.append(str(folder))
        for name in ("nafas_model.keras", "model_meta.json"):
            shutil.copy(artifacts / name, os.path.join(folder, name))
        return {}

    monkeypatch.setattr("ai_modules.model_downloader.ensure_models_ready", fake_ensure)
    target = tmp_path / "volume" / "v1"
    target.mkdir(parents=True)
    with make_client(tmp_path / "unused", model_dir=target, model_url="https://example.org/m.keras",
                     model_meta_url="https://example.org/m.json") as c:
        assert calls == [str(target)]
        assert os.environ["NAFAS_MODEL_URL"] == "https://example.org/m.keras"
        assert c.get("/health").json()["status"] == "ok"           # model loaded from NAFAS_MODEL_DIR


def test_bootstrap_failure_leaves_the_service_degraded_not_crashed(tmp_path, monkeypatch):
    def boom(folder):
        raise RuntimeError("Could not fetch nafas_model.keras")

    monkeypatch.setattr("ai_modules.model_downloader.ensure_models_ready", boom)
    with make_client(tmp_path, model_url="https://example.org/m.keras") as c:
        assert c.get("/health").status_code == 503
        assert post(c, xray_bytes()).json()["error"]["code"] == "model_unavailable"


def test_no_download_is_attempted_without_configured_urls(artifacts, monkeypatch):
    for key in ("NAFAS_MODEL_URL", "NAFAS_MODEL_META_URL", "NAFAS_DETECTOR_URL", "NAFAS_DETECTOR_META_URL",
                "NAFAS_FORCE_MODEL_DOWNLOAD"):
        monkeypatch.delenv(key, raising=False)
    monkeypatch.setattr("ai_modules.model_downloader.ensure_models_ready",
                        lambda folder: pytest.fail("must not run without NAFAS_*_URL"))
    with make_client(artifacts) as c:
        assert c.get("/health").status_code == 200
