# معمارية نَفَس

## 1. المبدأ
ثلاثة أجزاء بمسؤوليات منفصلة، تتصل بعقود صغيرة وواضحة:

| الجزء | المسؤولية | لا يعرف شيئاً عن |
|---|---|---|
| `ml/` | التدريب والتقييم وإنتاج `nafas_model.keras` و`model_meta.json` | الويب والمستخدمين |
| `ai-service/` | استدلال + Grad-CAM خلف REST | قاعدة البيانات والمستخدمين واللغة |
| `web-app/` | الواجهة، الحسابات، التخزين، التقارير، الترجمة | تفاصيل النموذج الداخلية |

العقد بين التدريب والخدمة هو `model_meta.json` (الحد، طبقة Grad-CAM، المقاييس، حدود النموذج). العقد بين الخدمة والويب هو REST بأخطاء بشفرات ثابتة (`ai-service/README.md`).

## 2. طبقات تطبيق C#

```mermaid
flowchart TB
    Web["Nafas.Web<br/>Razor Pages · Localization · Middleware"] --> App
    Web --> Infra
    Infra["Nafas.Infrastructure<br/>EF Core · Identity · Storage · ImageSharp · QuestPDF · HttpClient"] --> App
    App["Nafas.Application<br/>واجهات · AnalysisService · Models · ViewModels"] --> Dom["Nafas.Domain<br/>AnalysisRecord · Verdict · AppRoles"]
```

* **Domain:** بلا أي اعتماديات.
* **Application:** تعرّف الواجهات (`IAiServiceClient`, `IAnalysisRepository`, `IImageStorage`, `IImageProcessor`, `IReportService`, `IUserAdminService`) وتحوي منطق رحلة الرفع (`AnalysisService`). لا تعرف EF ولا HTTP.
* **Infrastructure:** تنفّذ الواجهات. هنا فقط تظهر الحزم الخارجية.
* **Web:** نقطة التركيب (`Program.cs`) وكل ما يخص العرض والترجمة.

## 3. رحلة التحليل

```mermaid
sequenceDiagram
    participant U as المتصفح
    participant W as Nafas.Web
    participant A as AnalysisService
    participant P as ImageSharpProcessor
    participant AI as ai-service
    participant S as Storage + DB
    U->>W: POST /Analyze (multipart + antiforgery)
    W->>A: AnalyzeAsync(userId, bytes)
    A->>P: Sanitize (النوع الفعلي، الأبعاد، حذف EXIF، PNG)
    A->>AI: POST /predict  (timeout + retry)
    AI-->>A: label · confidence · heatmap · threshold · borderline
    A->>S: حفظ الأصل والخريطة ثم السجل
    Note over A,S: فشل الحفظ يحذف الملفات المكتوبة
    A-->>W: AnalysisRecord
    W-->>U: JSON { redirect } → /Result/{id}
```

## 4. نموذج البيانات

| `AnalysisRecord` | ملاحظة |
|---|---|
| `Id` (GUID)، `PublicCode` (`NF-XXXXX`، فريد) | الرمز عشوائي ومجهول؛ لا يُشتق من أي بيانات |
| `UserId` | مفتاح أجنبي إلى `AspNetUsers` |
| `Verdict`، `Confidence`، `PneumoniaProbability`، `Threshold`، `Borderline` | `Confidence` = احتمال الفئة المتوقَّعة (غير معايَر) |
| `InferenceMs`، `ModelVersion`، `CreatedAtUtc` | UTC دائماً؛ المتصفح يعرضه بالتوقيت المحلي |
| `OriginalPath`، `HeatmapPath`، `HeatmapContentType` | مسارات نسبية لجذر التخزين |

**لا توجد أي بيانات مريض.** الصور تُعاد ترميزها (يُحذف EXIF/ICC/XMP/IPTC).

## 5. قرارات تصميم مهمة

1. **الحد قبل الدقة:** حد القرار يُختار على *validation* لأعلى نوعية بشرط استدعاء ≥ هدف، وتُعلَن الأرقام من *test* التي لا تدخل في أي قرار.
2. **عدم تسرّب المرضى:** التقسيم 70/15/15 طبقي ومجمَّع حسب المريض (`StratifiedGroupKFold`).
3. **`borderline` بدل ادّعاء اليقين:** الاحتمال الخام ليس معايَراً؛ عند القرب من الحد تُعرض شارة «راجعها بعناية».
4. **خدمة منفصلة بالـ HTTP:** تتيح تبديل النموذج أو نشره على جهاز آخر دون لمس الويب، وتختبر باستقلال.
5. **المسؤول لا يرى الصور:** قرار خصوصية؛ نقطة `/files/{kind}/{id}` تقيّد بالمالك فقط.
6. **ترميز الصورة المخزَّنة PNG وبحد 1600 بكسل:** بلا ضغط خسارة مزدوج، ويطابق ما حلّله النموذج.

## 6. اللغة والاتجاه (AR/EN · RTL/LTR)

* `<html lang dir>` من ثقافة الطلب (كوكي `Culture`؛ العربية افتراضية حتى لو أرسل المتصفح `Accept-Language: en`).
* النصوص كلها في `Resources/SharedResource.{ar,en}.resx`؛ نصوص السكربتات بمفاتيح `js_*` تُحقن JSON في الصفحة.
* **CSS:** خصائص منطقية فقط (`inline-start`، `margin-inline`…). ما يتبع الاتجاه فعلاً (شريط المقارنة، المخططات الزمنية، موضع الرئتين) يُحسب من `dir` صراحةً.
* **حركة الكلمات:** تُقسَّم النصوص العربية **إلى كلمات فقط** لا حروف، حفاظاً على وصل الحروف.
* **أرقام وتواريخ:** غربية (0-9) وصيغة `yyyy-MM-dd HH:mm` بالتوقيت المحلي، لتجنب اضطراب الاتجاه الثنائي (bidi).
* **PDF:** يُولَّد بلغة الواجهة الحالية مع خيار اللغة الأخرى؛ الخط مضمَّن في المجمّع.

## 7. الأمان

| التهديد | الإجراء |
|---|---|
| ملف خبيث بامتداد صوري | تحديد النوع من البايتات، وإعادة ترميز كاملة |
| قنبلة فك ضغط | فحص الأبعاد من الترويسة قبل الفك، وسقف للحجم والأبعاد |
| CSRF | antiforgery لكل POST بما فيها fetch |
| XSS | CSP صارمة (`script-src 'self'`، بلا inline)، وبناء DOM بـ `textContent` |
| الوصول لصور الغير | استعلام دائماً بـ `UserId`، ومسارات الملفات تُتحقق من الخروج عن الجذر |
| تخمين كلمات المرور | قفل الحساب 5 محاولات / 10 دقائق، وتحديد معدل لصفحات الدخول |
| إغراق خدمة الذكاء الاصطناعي | تحديد معدل لصفحة التحليل، وقفل واحد للاستدلال داخل الخدمة |
| تحويل مفتوح | `SafeLocalUrl` يقبل مسارات نسبية محلية فقط |
| كشف أخطاء داخلية | رسائل عامة للعميل، والتفاصيل في السجل فقط |

## 8. الأداء وإمكانية الوصول
* three.js (≈136 KB مضغوطاً) يُحمَّل بعد أول رسم وفي الرئيسية فقط، وبلا CDN. عند غياب WebGL أو `saveData` يظهر شعار ثابت.
* حركة الرئيسية الأولى (العنوان والمقدمة والأزرار) CSS صرف ومُجزّأة على الخادم، فلا يتأخر LCP بانتظار JavaScript.
* خطوط مستضافة محلياً بمجموعات فرعية (عربي/لاتيني)، مع `preload` للمستعمَل أولاً.
* `prefers-reduced-motion`: بلا تمرير سلس ولا جسيمات متحركة ولا حركات كشف.
* تباين AA محسوب للثيمين؛ ألوان النص في الفاتح أغمق من ألوان الإضاءة.

## 9. التشغيل المتعدد البيئات
SQLite افتراضي، وSQL Server بتغيير `Database:Provider`. الاستدلال داخل الخدمة يمرّ بقفل واحد (زمن متوقَّع)؛ لرفع الإنتاجية شغّل عدة عمّال أو حاويات خلف موزّع حمل.


## الإصدار 6.1.0

يعمل DenseNet121 مصنِّفاً مع Grad-CAM للتفسير، وكاشف YOLO11s (ONNX Runtime) لتحديد مواضع الالتهاب المحتملة.
