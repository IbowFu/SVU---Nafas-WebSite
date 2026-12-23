"""Runs anywhere:  cd ml && python -m pytest -q      (or  ..\run-tests.ps1  from the repo root).

Covers the parts of the detector pipeline that do not need a GPU or Ultralytics:
  * RSNA -> YOLO dataset preparation (patient-disjoint split, label geometry, no DICOM header leakage)
  * the contract between publish_models.py (what is uploaded / which env vars are printed) and the
    AI service's model_downloader (which env vars it reads)
"""
import ast
import csv
from pathlib import Path

import numpy as np
import pytest

pydicom = pytest.importorskip("pydicom")
pytest.importorskip("yaml")
cv2 = pytest.importorskip("cv2")

from nafas_ml import rsna_detection_data as rsna  # noqa: E402


# ----------------------------------------------------------------------------- helpers
def _write_dicom(path: Path, pixels: np.ndarray, photometric: str = "MONOCHROME2") -> None:
    from pydicom.dataset import FileDataset, FileMetaDataset
    from pydicom.uid import ExplicitVRLittleEndian, generate_uid

    meta = FileMetaDataset()
    meta.TransferSyntaxUID = ExplicitVRLittleEndian
    meta.MediaStorageSOPClassUID = "1.2.840.10008.5.1.4.1.1.7"
    meta.MediaStorageSOPInstanceUID = generate_uid()
    ds = FileDataset(str(path), {}, file_meta=meta, preamble=b"\0" * 128)
    ds.PatientName = "SHOULD^NOT^LEAK"
    ds.Rows, ds.Columns = pixels.shape
    ds.SamplesPerPixel = 1
    ds.PhotometricInterpretation = photometric
    ds.BitsAllocated = ds.BitsStored = 16
    ds.HighBit = 15
    ds.PixelRepresentation = 0
    ds.PixelData = pixels.astype(np.uint16).tobytes()
    try:
        ds.save_as(str(path), enforce_file_format=True)          # pydicom >= 3
    except TypeError:
        ds.save_as(str(path), write_like_original=False)         # pydicom 2.x


def _make_source(root: Path, positives: int, normals: int) -> tuple[list[str], list[str]]:
    images = root / "stage_2_train_images"
    images.mkdir(parents=True)
    rng = np.random.default_rng(7)
    pos_ids = [f"pos{i:03d}" for i in range(positives)]
    neg_ids = [f"neg{i:03d}" for i in range(normals)]
    for pid in pos_ids + neg_ids:
        _write_dicom(images / f"{pid}.dcm", rng.integers(0, 4000, (96, 128)))
    with (root / "stage_2_train_labels.csv").open("w", newline="") as fh:
        w = csv.writer(fh)
        w.writerow(["patientId", "x", "y", "width", "height", "Target"])
        for pid in pos_ids:               # two boxes for the first patient exercises multi-box labels
            w.writerow([pid, 10, 20, 40, 30, 1])
        w.writerow([pos_ids[0], 70, 40, 30, 30, 1])
        for pid in neg_ids:
            w.writerow([pid, "", "", "", "", 0])
    with (root / "stage_2_detailed_class_info.csv").open("w", newline="") as fh:
        w = csv.writer(fh)
        w.writerow(["patientId", "class"])
        for pid in pos_ids:
            w.writerow([pid, "Lung Opacity"])
        for pid in neg_ids:
            w.writerow([pid, "Normal"])
    return pos_ids, neg_ids


# ----------------------------------------------------------------------------- label / normalize
def test_label_is_normalised_and_clipped_to_the_image():
    line = rsna.label((10, 20, 40, 30), 100, 200)
    cls, cx, cy, w, h = line.split()
    assert cls == "0"
    assert (float(cx), float(cy), float(w), float(h)) == pytest.approx((0.30, 0.175, 0.40, 0.15))
    # a box hanging over the right edge is clipped, not rejected
    clipped = rsna.label((90, 0, 40, 40), 100, 100).split()
    assert float(clipped[3]) == pytest.approx(0.10)


@pytest.mark.parametrize("box", [(0, 0, 0, 10), (500, 500, 10, 10), (float("nan"), 0, 5, 5)])
def test_label_rejects_degenerate_boxes(box):
    with pytest.raises(ValueError):
        rsna.label(box, 100, 100)


def test_normalize_inverts_monochrome1(tmp_path):
    arr = np.tile(np.arange(64, dtype=np.uint16) * 60, (64, 1))
    p1, p2 = tmp_path / "a.dcm", tmp_path / "b.dcm"
    _write_dicom(p1, arr, "MONOCHROME2")
    _write_dicom(p2, arr, "MONOCHROME1")
    a = rsna.normalize(pydicom.dcmread(p1))
    b = rsna.normalize(pydicom.dcmread(p2))
    assert a.dtype == np.uint8 and a.min() == 0 and a.max() == 255
    assert int(a[0, 0]) == 0 and int(b[0, 0]) == 255          # MONOCHROME1 is flipped


# ----------------------------------------------------------------------------- prepare()
def test_prepare_builds_patient_disjoint_yolo_dataset(tmp_path):
    import yaml

    pos_ids, _ = _make_source(tmp_path / "src", positives=10, normals=14)
    spec_path = rsna.prepare(tmp_path / "src", tmp_path / "ds")
    spec = yaml.safe_load(spec_path.read_text())
    assert spec["names"] == {0: "pneumonia_opacity"}

    seen: dict[str, set[str]] = {}
    for split in ("train", "val", "test"):
        imgs = {p.stem for p in (tmp_path / "ds" / "images" / split).glob("*.jpg")}
        labels = {p.stem for p in (tmp_path / "ds" / "labels" / split).glob("*.txt")}
        assert imgs == labels and imgs, split
        seen[split] = imgs
    assert not (seen["train"] & seen["val"]) and not (seen["train"] & seen["test"]) and not (seen["val"] & seen["test"])
    assert len(seen["train"] | seen["val"] | seen["test"]) == 20      # balanced: 10 positives + 10 sampled normals

    some_pos = next(pid for s in seen.values() for pid in s if pid.startswith("pos"))
    lbl = (tmp_path / "ds" / "labels" / next(k for k, v in seen.items() if some_pos in v) / f"{some_pos}.txt").read_text()
    assert lbl.strip() and all(line.startswith("0 ") for line in lbl.strip().splitlines())
    some_neg = next(pid for s in seen.values() for pid in s if pid.startswith("neg"))
    neg_lbl = (tmp_path / "ds" / "labels" / next(k for k, v in seen.items() if some_neg in v) / f"{some_neg}.txt").read_text()
    assert neg_lbl == ""                                             # normals are explicit background images

    sample = cv2.imread(str(next((tmp_path / "ds" / "images" / "train").glob("*.jpg"))))
    assert sample.shape[:2] == (640, 640)
    raw = next((tmp_path / "ds" / "images" / "train").glob("*.jpg")).read_bytes()
    assert b"SHOULD" not in raw                                      # no DICOM header content copied


def test_prepare_refuses_too_few_patients_and_existing_output(tmp_path):
    _make_source(tmp_path / "small", positives=3, normals=5)
    with pytest.raises(ValueError):
        rsna.prepare(tmp_path / "small", tmp_path / "ds_small")
    _make_source(tmp_path / "ok", positives=8, normals=9)
    (tmp_path / "taken").mkdir()
    with pytest.raises(FileExistsError):
        rsna.prepare(tmp_path / "ok", tmp_path / "taken")           # never overwrite a previous preparation


# ----------------------------------------------------------------------------- deployment contract
def _literal_files_dict(py_file: Path) -> dict:
    tree = ast.parse(py_file.read_text(encoding="utf-8"))
    for node in tree.body:
        if isinstance(node, ast.Assign) and any(getattr(t, "id", None) == "FILES" for t in node.targets):
            return ast.literal_eval(node.value)
    raise AssertionError(f"FILES not found in {py_file}")


def test_publish_models_matches_the_service_downloader():
    """publish_models.py prints NAFAS_*_URL=...; the service's model_downloader must read exactly those names."""
    repo = Path(__file__).resolve().parents[2]
    published = _literal_files_dict(repo / "ml" / "publish_models.py")           # {ENV: filename}
    downloader_src = repo / "ai-service" / "ai_modules" / "model_downloader.py"
    if not downloader_src.exists():
        pytest.skip("ai-service/ai_modules not present")
    tree = ast.parse(downloader_src.read_text(encoding="utf-8"))
    files = next(ast.literal_eval(n.value) for n in tree.body
                 if isinstance(n, ast.Assign) and getattr(n.targets[0], "id", None) == "FILES")
    consumed = {env: name for name, env, _required in files}
    assert published == consumed
