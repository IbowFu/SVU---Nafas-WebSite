# Nafas - ML (training + evaluation)

Same code runs on **Google Colab** and on a **local GPU**. Pick at run time:

| Where | How |
|---|---|
| Colab | open `Nafas_Training_Colab.ipynb` (T4 GPU runtime) |
| Local GPU | `python train.py --env local` (see WSL2 note) |
| Auto | `python train.py` (detects the environment) |

## Local GPU on Windows: use WSL2
TensorFlow dropped native-Windows GPU support after 2.10 (which needs Python <= 3.10).
For Python 3.11 + GPU, train inside **WSL2 (Ubuntu)** with the NVIDIA Windows driver installed:

    python3.11 -m venv .venv && source .venv/bin/activate
    pip install "tensorflow[and-cuda]>=2.16" -r requirements.txt
    python train.py --env local --batch-size 16

The FastAPI inference service can still run on plain Windows (CPU is enough for one image).

## Outputs (`artifacts/` locally, `MyDrive/nafas/artifacts` on Colab)
`nafas_model.keras`, `model_meta.json`, `splits.csv`, `training_curves.png`,
`confusion_matrix.png`, `roc_curve.png`, `pr_curve.png`, `gradcam_samples/`.

## Method in one paragraph
All Kaggle images are pooled and re-split ~70/15/15, stratified by class and **grouped by patient**
(no patient appears in two splits). Two-stage transfer learning (head, then last block, BatchNorm frozen),
class weights, EarlyStopping on val AUC, ReduceLROnPlateau. The decision threshold is chosen on the
**validation** set (max specificity with recall >= target, default 0.97); all reported numbers come from the
untouched **test** set.

## Useful flags
`--backbone mobilenetv2` | `--batch-size 16` | `--target-recall 0.98` | `--data-dir <chest_xray>` | `--limit-per-class 50` (debug)

## Lesion detector (YOLO, RSNA Pneumonia Detection) - additive
- `Nafas_Detector_Colab.ipynb` (Colab GPU, same `MyDrive/nafas/ml` layout as the classifier notebook) or `train_detector.py` locally.
- `nafas_ml/rsna_detection_data.py` builds a patient-disjoint YOLO dataset (no DICOM header content is copied).
- Outputs `nafas_detector.onnx` + `detector_meta.json` next to `nafas_model.keras` in `artifacts/`; the AI service runs the ONNX with `onnxruntime`.
- `publish_models.py <artifacts>` uploads the four files to a private Hugging Face repo and prints the `NAFAS_*_URL` values used by Railway.
- Training-only dependencies: `requirements-detector.txt` (Ultralytics/PyTorch stay out of `ai-service`).
- Local tests without Colab/GPU: `cd ml && python -m pytest -q`, or `..\run-tests.ps1` for everything.



## الإصدار 6.1.0

يعمل DenseNet121 مصنِّفاً مع Grad-CAM للتفسير، وكاشف YOLO11s (ONNX Runtime) لتحديد مواضع الالتهاب المحتملة.
