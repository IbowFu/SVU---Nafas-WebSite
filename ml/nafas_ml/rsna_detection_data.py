"""Build a fresh patient-disjoint RSNA dataset, without copying DICOM headers."""
import argparse
import csv
import random
from collections import defaultdict
from pathlib import Path
import cv2
import numpy as np
import pydicom
import yaml


def rows(path):
    with path.open(encoding='utf-8-sig', newline='') as stream:
        yield from csv.DictReader(stream)


def normalize(ds):
    pixels = ds.pixel_array.astype(np.float32)
    if pixels.ndim != 2 or ds.PhotometricInterpretation not in ('MONOCHROME1', 'MONOCHROME2'):
        raise ValueError('Expected one monochrome frame')
    if ds.PhotometricInterpretation == 'MONOCHROME1':
        pixels = pixels.max() - pixels
    return cv2.normalize(pixels, None, 0, 255, cv2.NORM_MINMAX, dtype=cv2.CV_8U)


def label(box, w, h):
    x, y, bw, bh = box
    l, r = max(0, x), min(w, x + bw)
    t, b = max(0, y), min(h, y + bh)
    if not np.isfinite(box).all() or l >= r or t >= b:
        raise ValueError(f'Invalid box {box}')
    return f'0 {(l+r)/(2*w):.8f} {(t+b)/(2*h):.8f} {(r-l)/w:.8f} {(b-t)/h:.8f}\n'


def prepare(source, output, seed=42):
    source, output = Path(source), Path(output).resolve()
    positives = defaultdict(list)
    for row in rows(source / 'stage_2_train_labels.csv'):
        if int(row['Target']) == 1:
            positives[row['patientId']].append(tuple(float(row[k]) for k in ('x','y','width','height')))
    normal = {r['patientId'] for r in rows(source / 'stage_2_detailed_class_info.csv') if r['class'].strip() == 'Normal'}
    n = len(positives)
    if n < 7 or len(normal) < n or not normal.isdisjoint(positives):
        raise ValueError('Need disjoint groups and enough Normal patients')
    rng = random.Random(seed)
    pos, neg = sorted(positives), rng.sample(sorted(normal), n)
    rng.shuffle(pos)
    a, b = int(n*.7), int(n*.85)
    groups = {name: set(pos[i:j]+neg[i:j]) for name,i,j in [('train',0,a),('val',a,b),('test',b,n)]}
    train, val, test = groups.values()
    assert train.isdisjoint(val) and train.isdisjoint(test) and val.isdisjoint(test), 'patient leakage'
    assert len(train | val | test) == 2*n
    output.mkdir(parents=True, exist_ok=False)
    for split, ids in groups.items():
        images, labels = output/'images'/split, output/'labels'/split
        images.mkdir(parents=True)
        labels.mkdir(parents=True)
        for pid in sorted(ids):
            if not pid or Path(pid).name != pid:
                raise ValueError('Invalid patientId')
            img = normalize(pydicom.dcmread(source/'stage_2_train_images'/f'{pid}.dcm'))
            h,w = img.shape
            scaled = cv2.resize(img, (640,640), interpolation=cv2.INTER_AREA)
            if not cv2.imwrite(str(images/f'{pid}.jpg'), scaled, [cv2.IMWRITE_JPEG_QUALITY, 95]):
                raise IOError('JPEG encoding failed')
            (labels/f'{pid}.txt').write_text(''.join(label(box,w,h) for box in positives.get(pid, [])))
        print(split, len(ids))
    spec = {'path':str(output), **{s:f'images/{s}' for s in groups}, 'names':{0:'pneumonia_opacity'}}
    path = output/'dataset.yaml'
    path.write_text(yaml.safe_dump(spec, sort_keys=False))
    return path


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('source')
    parser.add_argument('output')
    args = parser.parse_args()
    print(prepare(args.source, args.output))
