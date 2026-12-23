"""Single class YOLO11/8 raw export: [1,5,N], RGB float32, xywh pixels."""
import base64
import logging
from pathlib import Path
import cv2
import numpy as np
import onnxruntime as ort


def letterbox(image_bgr, size=640):
    if image_bgr.ndim != 3 or image_bgr.shape[2] != 3 or image_bgr.dtype != np.uint8:
        raise ValueError('Expected uint8 BGR')
    h,w = image_bgr.shape[:2]
    if min(h,w) < 1:
        raise ValueError('Empty image')
    scale = size / max(h,w)
    nw,nh = max(1,round(w*scale)),max(1,round(h*scale))
    x,y = (size-nw)//2,(size-nh)//2
    canvas = np.full((size,size,3),114,np.uint8)
    canvas[y:y+nh,x:x+nw] = cv2.resize(image_bgr,(nw,nh))
    return canvas, (x,y,nw,nh)


def region(cx,cy):
    # Standard frontal view only. No DICOM laterality inference.
    ar,en = ('الرئة اليمنى','Right Lung') if cx < .5 else ('الرئة اليسرى','Left Lung')
    zone,zone_en = [('الجزء العلوي','Upper'),('الجزء الأوسط','Middle'),('الجزء السفلي','Lower')][min(2,int(cy*3))]
    return f'{ar} — {zone}', f'{en} — {zone_en}'


def decode(output, transform, conf=.35, iou=.45):
    if not (0 < conf <= 1 and 0 <= iou <= 1):
        raise ValueError('Invalid thresholds')
    rows = np.asarray(output)
    if rows.ndim != 3 or rows.shape[0] != 1 or 5 not in rows.shape[1:]:
        raise ValueError('Expected raw single-class YOLO output')
    rows = rows[0].T if rows.shape[1] == 5 else rows[0]
    if not np.isfinite(rows).all() or np.any((rows[:,4]<0)|(rows[:,4]>1)):
        raise ValueError('Invalid detector scores')
    px,py,nw,nh = transform
    boxes,scores = [],[]
    for cx,cy,w,h,score in rows[rows[:,4] >= conf].astype(float).tolist():
        x1,y1 = max(0,(cx-w/2-px)/nw),max(0,(cy-h/2-py)/nh)
        x2,y2 = min(1,(cx+w/2-px)/nw),min(1,(cy+h/2-py)/nh)
        if x2 > x1 and y2 > y1:
            boxes.append([x1,y1,x2-x1,y2-y1])
            scores.append(score)
    if not boxes:
        return []
    indices = cv2.dnn.NMSBoxes(boxes,scores,0.0,iou)
    results = []
    for i in np.asarray(indices).flatten():
        x,y,w,h = boxes[i]
        ar,en = region(x+w/2,y+h/2)
        results.append(dict(x=x,y=y,width=w,height=h,confidence=round(scores[i],6),region_ar=ar,region_en=en))
    return results


class PneumoniaDetector:
    def __init__(self, model_path=None, conf_threshold=.35, iou_threshold=.45):
        self.conf_threshold = conf_threshold
        self.iou_threshold = iou_threshold
        self.is_available = False
        if not model_path or not Path(model_path).is_file():
            return
        try:
            options = ort.SessionOptions()
            options.intra_op_num_threads = 2
            self.session = ort.InferenceSession(str(model_path), sess_options=options, providers=['CPUExecutionProvider'])
            self.input_name = self.session.get_inputs()[0].name
            self.is_available = True
        except Exception:
            logging.warning('Could not initialize ONNX detector')

    def detect(self, image_bgr, conf_threshold=None):
        if not self.is_available:
            return []
        img,transform = letterbox(image_bgr)
        tensor = np.ascontiguousarray(img[:,:,::-1].transpose(2,0,1)[None],dtype=np.float32)/255.0
        output = self.session.run(None,{self.input_name:tensor})[0]
        threshold = self.conf_threshold if conf_threshold is None else conf_threshold
        return decode(output,transform,threshold,self.iou_threshold)


def render_localized_image_base64(image_bgr, detections):
    image = image_bgr.copy()
    h,w = image.shape[:2]
    for d in detections:
        x,y = int(d['x']*w),int(d['y']*h)
        end = min(w-1,round((d['x']+d['width'])*w)),min(h-1,round((d['y']+d['height'])*h))
        cv2.rectangle(image,(x,y),end,(0,200,255),2)
        cv2.putText(image,f"{d['confidence']:.0%}",(x,max(18,y-4)),cv2.FONT_HERSHEY_SIMPLEX,.55,(0,200,255),2)
    ok,data = cv2.imencode('.jpg',image)
    if not ok:
        raise ValueError('Encoding failed')
    return base64.b64encode(data).decode('ascii')
