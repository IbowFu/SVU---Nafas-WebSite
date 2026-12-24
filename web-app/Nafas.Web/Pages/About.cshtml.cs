using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Nafas.Web.Pages;

public class AboutModel : PageModel
{
    public void OnGet() { }

    public (string Label, string Value)[] Profile(bool ar) =>
    [
        (ar ? "الجامعة" : "University", "SVU - Syrian Virtual University"),
        (ar ? "الفرع" : "Program", "TIC"),
        (ar ? "المعرف الجامعي" : "Student ID", "Ibrahem_204215"),
        (ar ? "الصف" : "Class", "C5"),
        (ar ? "المقرر (مشروع تخرج)" : "Course (graduation project)", "TIC-SIS Final Project - IPI201"),
        (ar ? "الدكتور المشرف" : "Supervisor", ar ? "زهير علي احمد" : "Zuheir Ali Ahmad")
    ];

    public (string Title, string Code)[] Snippets { get; } =
    [
        ("Grad-CAM (Python)", """"
class GradCAM:
    def __init__(self, model: keras.Model, layer_name: str):
        self.grad_model = keras.Model(model.inputs, [model.get_layer(layer_name).output, model.output])

    def __call__(self, rgb224: np.ndarray) -> tuple[float, np.ndarray]:
        x = tf.convert_to_tensor(rgb224[None].astype("float32"))
        with tf.GradientTape() as tape:
            conv, preds = self.grad_model(x, training=False)
            score = preds[:, 0]
        grads = tape.gradient(score, conv)
        weights = tf.reduce_mean(grads, axis=(1, 2), keepdims=True)
        cam = tf.nn.relu(tf.reduce_sum(conv * weights, axis=-1))[0].numpy()
        cam = cam / (cam.max() + 1e-8)
        return float(preds[0, 0]), cam
""""),
        ("YOLO decode + NMS (Python)", """"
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
""""),
        ("Classifier + detector fusion (Python)", """"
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
""""),
        ("Analysis service (C#)", """"
public async Task<AnalysisRecord> AnalyzeAsync(string userId, byte[] upload, CancellationToken ct = default)
{
    if (upload.Length == 0)
        throw new AnalysisException(AnalysisErrorCodes.EmptyFile);
    if (upload.Length > _upload.MaxFileBytes)
        throw new AnalysisException(AnalysisErrorCodes.FileTooLarge);

    var processed = _processor.Sanitize(upload);

    var ai = await _ai.PredictAsync(processed.Bytes, "xray.png", ct);

    var verdict = ai.Label.ToUpperInvariant() switch
    {
        "PNEUMONIA" => Verdict.Pneumonia,
        "NORMAL" => Verdict.Normal,
        _ => throw new AnalysisException(AnalysisErrorCodes.AiBadResponse, $"Unknown label '{ai.Label}'.")
    };

    byte[] heatmap;
    try
    {
        heatmap = Convert.FromBase64String(ai.HeatmapBase64);
    }
    catch (FormatException ex)
    {
        throw new AnalysisException(AnalysisErrorCodes.AiBadResponse, "Heatmap is not valid base64.", ex);
    }

            byte[]? localized = null;
    if (!string.IsNullOrEmpty(ai.LocalizedImageBase64))
    {
        try { localized = Convert.FromBase64String(ai.LocalizedImageBase64); }
        catch (FormatException) { _log.LogWarning("Ignoring an invalid localized image from the AI service."); }
    }

    var heatExt = ai.HeatmapMediaType.Contains("png", StringComparison.OrdinalIgnoreCase) ? ".png" : ".jpg";

    string? originalPath = null;
    string? heatmapPath = null;
    string? localizedPath = null;
    try
    {
        originalPath = await _storage.SaveAsync(userId, "original", processed.Bytes, ".png", ct);
        heatmapPath = await _storage.SaveAsync(userId, "heatmap", heatmap, heatExt, ct);
        if (localized is { Length: > 0 })
            localizedPath = await _storage.SaveAsync(userId, "localized", localized, ".jpg", ct);

        var record = new AnalysisRecord
        {
            PublicCode = await NewUniqueCodeAsync(ct),
            UserId = userId,
            CreatedAtUtc = DateTime.UtcNow,
            Verdict = verdict,
            Confidence = ai.Confidence,
            PneumoniaProbability = ai.ProbabilityPneumonia,
            Threshold = ai.Threshold,
            Borderline = ai.Borderline,
            InferenceMs = (int)Math.Round(ai.InferenceMs),
            ModelVersion = ai.ModelVersion,
            OriginalPath = originalPath,
            HeatmapPath = heatmapPath,
            HeatmapContentType = heatExt == ".png" ? "image/png" : "image/jpeg",
            LocalizationStatus = ai.Localization?.Status,
            LocalizationJson = ai.Localization is null ? null : LocalizationJson.Serialize(ai.Localization),
            LocalizedPath = localizedPath,
            DetectorVersion = ai.Localization is { Status: not LocalizationStatuses.DetectorUnavailable } ? ai.DetectorVersion : null
        };
        await _repo.AddAsync(record, ct);
        return record;
    }
    catch
    {
        if (originalPath is not null) await SafeDeleteAsync(originalPath);
        if (heatmapPath is not null) await SafeDeleteAsync(heatmapPath);
        if (localizedPath is not null) await SafeDeleteAsync(localizedPath);
        throw;
    }
}
"""")
    ];
}
