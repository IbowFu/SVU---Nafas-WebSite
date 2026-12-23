"""Training environment only. Run from ml/."""
import argparse
import json
import shutil
from pathlib import Path
from ultralytics import YOLO
from nafas_ml.rsna_detection_data import prepare


def main():
    parser = argparse.ArgumentParser()
    data = parser.add_mutually_exclusive_group(required=True)
    data.add_argument('--source', type=Path)
    data.add_argument('--data', type=Path, help='Existing dataset.yaml')
    parser.add_argument('--dataset-dir', default='dataset')
    parser.add_argument('--architecture', choices=['yolo11s','yolov8s'], default='yolo11s')
    parser.add_argument('--epochs', type=int, default=50)
    parser.add_argument('--batch', type=int, default=8)
    parser.add_argument('--device', default='0')
    parser.add_argument('--out', type=Path, default=Path('artifacts'))
    args = parser.parse_args()
    spec = args.data or prepare(args.source, args.dataset_dir)
    opts = dict(data=str(spec.resolve()), imgsz=640, batch=args.batch, device=args.device, workers=2)
    model = YOLO(args.architecture + '.pt')
    model.train(**opts, epochs=args.epochs, seed=42, fliplr=0.0, flipud=0.0, mosaic=0.0, mixup=0.0)
    best = YOLO(str(model.trainer.best))
    if best.names != {0:'pneumonia_opacity'}:
        raise ValueError('Expected single opacity class')
    box = best.val(**opts, split='test').box
    metrics = dict(zip(['mAP50','mAP50_95','precision','recall'], map(float,[box.map50,box.map,box.mp,box.mr])))
    exported = best.export(format='onnx', imgsz=640, nms=False, dynamic=False, simplify=False, opset=17, device='cpu')
    args.out.mkdir(parents=True, exist_ok=True)
    shutil.copy2(exported, args.out/'nafas_detector.onnx')
    meta = dict(version='1.0.0', architecture=args.architecture, img_size=640, conf_threshold=.35,
                iou_threshold=.45, metrics=metrics, dataset='RSNA Pneumonia Detection Challenge stage 2; balanced split; test (best checkpoint before export)',
                limitations=['Research only; opacity is not diagnostic of pneumonia.', 'Normal-only controls; other abnormalities excluded.', 'Uncalibrated thresholds; external validation required.'])
    (args.out/'detector_meta.json').write_text(json.dumps(meta, indent=2, allow_nan=False))


if __name__ == '__main__':
    main()
