import logging
from .schemas import LocalizationPayload


def fuse_classifier_and_detector(classifier_positive: bool, image_bgr, detector, secondary_threshold=.20):
    if type(classifier_positive) is not bool:
        raise TypeError('Pass the existing classifier decision as a bool')
    result = LocalizationPayload(status='detector_unavailable', classifier_positive=classifier_positive)
    if not detector or not detector.is_available:
        return result.model_dump()
    try:
        threshold = detector.conf_threshold
        if not classifier_positive:
            boxes = detector.detect(image_bgr,conf_threshold=min(threshold,.65))
            result.status = 'negative'
            if any(box['confidence'] >= .65 for box in boxes):
                result.review_required = True
                result.warning = 'تعارض بين المصنّف والكاشف؛ يلزم مراجعة طبية. Medical review required.'
        else:
            boxes = detector.detect(image_bgr,conf_threshold=threshold)
            if not boxes and 0 < secondary_threshold < threshold:
                result.secondary_attempted = True
                boxes = detector.detect(image_bgr,conf_threshold=secondary_threshold)
            result.status = 'localized' if boxes else 'diffuse_no_box'
            result.detections = boxes
        return LocalizationPayload.model_validate(dict(result)).model_dump()
    except Exception:
        logging.warning('Localization failed; preserving classifier result')
        return LocalizationPayload(status='detector_unavailable',classifier_positive=classifier_positive).model_dump()
