# نَفَس · Nafas

> **أداة دعم قرار، وليست تشخيصاً طبياً.**

نظام ويب يكشف **مؤشرات الالتهاب الرئوي في صور أشعة الصدر**، ويشرح نتيجته بخريطة حرارية (Grad-CAM) بدل أن يكتفي بإصدارها. مشروع تخرّج بواجهة عربية أولاً (RTL) مع إنجليزية كاملة (LTR).

| | |
|---|---|
| ![الرئيسية](docs/screenshots/home_ar_dark_hero.jpg) | ![English](docs/screenshots/home_en_light_hero.jpg) |
| ![النتيجة](docs/screenshots/result_ar_dark.jpg) | ![المسح](docs/screenshots/analyze_ar_scanning.jpg) |

> لقطات الشاشة من بيئة اختبار بصور **اصطناعية** ونموذج تجريبي، وأرقامها ليست أداءً حقيقياً. أرقامك الحقيقية تظهر بعد تدريب النموذج على بيانات Kaggle.

---

## 1. المعمارية

```mermaid
flowchart LR
    B["المتصفح<br/>HTML · CSS · ES Modules<br/>GSAP · Lenis · Three.js"] -- HTTPS --> W
    subgraph W["Nafas.Web  (ASP.NET Core 8 · Razor Pages)"]
        direction TB
        P["Pages + Localization (ar/en)"] --> S["Application: AnalysisService"]
        S --> I["Infrastructure"]
    end
    I -- "typed HttpClient<br/>timeout + retry" --> A
    I --> D[("SQLite / SQL Server<br/>EF Core · Identity")]
    I --> F[("مجلد الصور<br/>App_Data/storage")]
    subgraph A["ai-service  (FastAPI · Python 3.11)"]
        direction TB
        V["تحقق من الملف"] --> M["DenseNet121 + Grad-CAM + YOLO11s"]
    end
    M -. "model_meta.json + nafas_model.keras" .- T["ml/ (التدريب والتقييم)"]
```

```
 المتصفح ──HTTPS──► Nafas.Web (Razor Pages, Identity, EF Core, QuestPDF)
                        │   ├──► SQLite / SQL Server        (السجل والمستخدمون)
                        │   ├──► App_Data/storage           (الصورة الأصلية + الخريطة، بلا EXIF)
                        │   └──► typed HttpClient (timeout + retry)
                        ▼
                  ai-service (FastAPI)  ── POST /predict · GET /health · GET /model-info
                        ▼
                  DenseNet121 + Grad-CAM + YOLO11s  ◄── ml/artifacts  (نتاج التدريب)
```

**مسار رفع الصورة:** التحقق في C# (النوع الفعلي لا الامتداد، الأبعاد، فك الترميز) ← إعادة ترميز PNG بلا بيانات وصفية ← خدمة Python ← استلام `label` و`confidence` و`heatmap` ← حفظ الملفين على القرص والسجل في القاعدة ← صفحة النتيجة.

تفاصيل أوفى: [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md).

## 2. هيكل المجلدات

```
nafas/
├─ ml/               التدريب والتقييم (سكربتات + دفتر Colab)            → ml/README.md
├─ ai-service/       خدمة FastAPI + اختباراتها (13 اختباراً)            → ai-service/README.md
├─ web-app/
│  ├─ Nafas.Domain/          الكيانات والثوابت (بلا اعتماديات)
│  ├─ Nafas.Application/     الواجهات، الخدمات، النماذج، ViewModels
│  ├─ Nafas.Infrastructure/  EF Core، المستودعات، عميل الذكاء الاصطناعي، PDF، التخزين
│  └─ Nafas.Web/             Razor Pages، الترجمات (.resx)، wwwroot (CSS/JS/خطوط)
├─ docs/             المعمارية · سيناريو المناقشة · حالة التحقق · brand/ (الشعار) · diagrams/ · screenshots/
├─ setup.ps1  run-ai.ps1  run-web.ps1  run-all.ps1      (Windows)
```

## 3. التشغيل على Windows

**المتطلبات:** [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) · [Python 3.11](https://www.python.org/downloads/) (مع `py` launcher) · اتصال بالإنترنت لأول تثبيت.

### الخطوة 1: درّب النموذج (مرة واحدة)

الخيار الأسهل **Google Colab**: افتح `ml/Nafas_Training_Colab.ipynb`، وضع مجلد `ml/` في Drive، وشغّل الخلايا (GPU من نوع T4). أو GPU محلي عبر **WSL2** (TensorFlow لا يدعم GPU على Windows الأصلي بعد 2.10)؛ الخطوات في [`ml/README.md`](ml/README.md).

بعد التدريب انسخ مجلد `artifacts` إلى **`ml/artifacts`** (يجب أن يحوي `nafas_model.keras` و`model_meta.json`).

### الخطوة 2: التثبيت والتشغيل

```powershell
powershell -ExecutionPolicy Bypass -File .\setup.ps1     # مرة واحدة
.\run-all.ps1                                            # نافذتان: الخدمة + الموقع
```

* الموقع: <http://localhost:5000> (أو `.\run-web.ps1 -Https` ثم <https://localhost:5001>)
* وثائق الـ API: <http://127.0.0.1:8000/docs>
* حساب مدير للتطوير: `admin@nafas.local` / `Nafas#Admin2026` **(غيّره قبل أي استخدام حقيقي)**

> بلا نموذج مدرَّب يعمل الموقع، لكن التحليل يعرض «خدمة التحليل غير متاحة».

## 4. الإعدادات (`web-app/Nafas.Web/appsettings.json`)

كل مفتاح يمكن تجاوزه بمتغيّر بيئة بصيغة `Section__Key` (مثل `AiService__BaseUrl`).

| المفتاح | الافتراضي | الوصف |
|---|---|---|
| `AiService:BaseUrl` | `http://127.0.0.1:8000` | عنوان خدمة Python |
| `AiService:ApiKey` | فارغ | إن حدّدته هنا فحدّد `NAFAS_API_KEY` بالقيمة نفسها في الخدمة |
| `AiService:AttemptTimeoutSeconds` / `TotalTimeoutSeconds` / `RetryCount` | 30 / 75 / 2 | مهلة المحاولة، والمهلة الكلية، وعدد إعادات المحاولة |
| `Upload:MaxFileMb` | 10 | الحد الأقصى للصورة |
| `Storage:RootPath` | `App_Data/storage` | مكان الصور (نسبي لمجلد المشروع أو مطلق) |
| `Database:Provider` | `Sqlite` | `Sqlite` أو `SqlServer` |
| `ConnectionStrings:Default` | `Data Source=App_Data/nafas.db` | سلسلة الاتصال |
| `Seed:Admin:*` | فارغ (في Development مملوء) | حساب المدير الأول |

**التحويل إلى SQL Server** (مثال بمتغيّرات البيئة):

```powershell
$env:Database__Provider = "SqlServer"
$env:ConnectionStrings__Default = "Server=(localdb)\MSSQLLocalDB;Database=Nafas;Trusted_Connection=True;TrustServerCertificate=True"
.\run-web.ps1
```

ينشأ المخطط عند أول تشغيل بـ `EnsureCreated` (يصلح للمزوّدين على قاعدة جديدة). عند تطوير المخطط لاحقاً انتقل إلى EF Migrations.

## 5. المزايا

* **الصفحات:** الرئيسية · التحليل · النتيجة · السجل · عن النموذج · عن المشروع · الدخول/التسجيل · لوحة الإدارة.
* **الأدوار:** طبيب · طالب · مدير. كل مستخدم يرى سجلّه فقط، والمدير يرى إحصاءات مجمّعة وإدارة المستخدمين **ولا يتصفح صور الآخرين**.
* **النتيجة:** شريط مقارنة بين الأصلية والخريطة الحرارية، مقياس دائري مع علامة حدّ القرار، عدّاد أرقام، شارة «قريبة من الحد»، شرح بلغة بسيطة، وتقرير **PDF بالعربية أو الإنجليزية**.
* **اللغتان:** عربية (RTL) وإنجليزية (LTR) من أساس واحد: خصائص CSS منطقية فقط، `.resx` لكل النصوص، أرقام غربية (0-9) في اللغتين.
* **الشعار:** رئتان خضراء (يمين) وحمراء (يسار) مشعتان، وسماعة طبيب، وخيط يصل آخر حرف في الاسم بالرئتين، بنسختين عربية وإنجليزية وثيمين (انظر `docs/brand`).
* **الهوية:** الألوان والخطوط المطلوبة (IBM Plex Sans Arabic · Readex Pro · Fraunces · JetBrains Mono) مستضافة محلياً بلا أي CDN، وثيم داكن/فاتح.
* **الحركة:** رئتان جسيميتان تتنفسان وتتفاعلان مع المؤشر (Three.js، تُحمَّل في الرئيسية فقط)، تمرير سلس (Lenis)، ظهور بالتدرّج (GSAP ScrollTrigger)، مؤشر مخصص وأزرار مغناطيسية على سطح المكتب فقط، انتقالات الصفحات (View Transitions)، وتُعطَّل الحركة الثقيلة مع `prefers-reduced-motion`.

### الأمان
فحص النوع الفعلي للملف لا الامتداد · إعادة ترميز الصورة لحذف EXIF/ICC/XMP · سياسة CSP صارمة بلا سكربتات أو أنماط مضمّنة · حماية CSRF (antiforgery) · تحديد معدل الطلبات · قفل الحساب بعد محاولات فاشلة · الصور لا تُخدَّم إلا لصاحبها · مفتاح اختياري بين C# والخدمة · لا تُسجَّل الصور ولا تُخزَّن في خدمة Python.

### إمكانية الوصول والأداء
تباين الألوان محسوب لمستوى WCAG AA في الثيمين، وروابط تخطّي، وحالات تركيز ظاهرة، وتنقّل بلوحة المفاتيح، و`aria-live` لحالات المسح. **Lighthouse** (مقاسة محلياً بمتصفح Chromium بلا GPU): الصفحة الرئيسية على الهاتف **أداء 98-100**، وإتاحة 100، وأفضل الممارسات 100، وSEO 100. الصفحات المحمية (التحليل والنتيجة والسجل) لم تُقَس. أعد القياس على جهازك قبل المناقشة.

## 6. الاختبارات

```powershell
cd ai-service
.\.venv\Scripts\pip install -r requirements-dev.txt
.\.venv\Scripts\python -m pytest -q          # 30 اختباراً (13 الأصلية + 17 للتوطين والتنزيل التلقائي)
```

أمر موحّد (خدمة الذكاء + اختبارات `ml/` المحلية بلا Colab + بناء تطبيق الويب إن وُجد .NET):

```powershell
powershell -ExecutionPolicy Bypass -File .\run-tests.ps1        # أضف -SkipWeb لتخطي بناء C#
```

## 7. ⚠️ حالة التحقق: اقرأها قبل المناقشة

بيئة البناء لم تتح فيها حزم NuGet، لذا **لم يُبنَ مشروع C# مقابل الحزم الحقيقية** (EF Core وQuestPDF وImageSharp وResilience). فُحصت المصادر بالترجمة مقابل واجهات بديلة، وشُغّل الموقع فعلياً مع خدمة الذكاء الاصطناعي الحقيقية. التفاصيل الدقيقة وأماكن الاحتمال الأرجح لتعديل بسيط عند أول `dotnet build` في [`docs/VERIFICATION.md`](docs/VERIFICATION.md). **لم يُدرَّب النموذج على بيانات Kaggle الحقيقية**، فلا أرقام أداء حقيقية بعد.

## 8. استكشاف الأخطاء

| العَرَض | السبب والحل |
|---|---|
| «خدمة التحليل غير متاحة» | شغّل `run-ai.ps1`، وتأكد من وجود `ml\artifacts\nafas_model.keras`، وافتح <http://127.0.0.1:8000/health> |
| صفحة «عن النموذج» فارغة | الخدمة متوقفة أو النموذج غير محمَّل (`/health` يعيد 503) |
| 401 من الخدمة | `AiService:ApiKey` لا يطابق `NAFAS_API_KEY` |
| الصورة مرفوضة «ملوّنة» | الفحص يتوقع أشعة رمادية؛ عطّله بـ `NAFAS_GRAYSCALE_CHECK=false` في `ai-service\.env` |
| فشل تحميل النموذج (Keras) | استخدم نفس إصدار TensorFlow/Keras الذي دُرّب به (مسجّل في `model_meta.json`) |
| لا تظهر الرئتان | يحتاج WebGL؛ يظهر الشعار الثابت بدلها تلقائياً |
| تحذير شهادة HTTPS | `dotnet dev-certs https --trust` |

## 9. التراخيص والمصادر

* البيانات: Kaggle *Chest X-Ray Images (Pneumonia)*، التزم بشروط استخدامها.
* QuestPDF (رخصة Community)، SixLabors ImageSharp (Split License)، GSAP (رخصة GSAP المجانية)، three.js وLenis (MIT).
* الخطوط: IBM Plex Sans Arabic · Readex Pro · Fraunces · JetBrains Mono، كلها SIL OFL 1.1.
* راجع شروط كل رخصة قبل أي استخدام تجاري.

## 10. تحديد مواضع الالتهاب (YOLO) والنشر على Railway

إضافة اختيارية وإضافية فقط: كاشف مواضع `YOLO` مُصدَّر إلى `nafas_detector.onnx` ويُشغَّل بـ `onnxruntime` (دون PyTorch) داخل `ai-service`، فتستجيب `/predict` بحقل `localization` (مربعات ككسور من الصورة الأصلية + المنطقة بالعربية والإنجليزية + الثقة) وصورة المربعات. نتيجة المصنّف (`DenseNet121`) وخريطة Grad-CAM والتقرير لا تتغير، وغياب الكاشف يعني `detector_unavailable` فقط.

- **صفحة النتيجة:** للتحليلات الجديدة شريط تبديل بثلاثة أوضاع (مواضع الإصابة افتراضياً عند وجود بؤر / Grad-CAM / الصورة الأصلية) وبطاقة «البؤر المكتشفة»، ومقارن السحب كما هو. السجلات القديمة تُعرض بلا تغيير.
- **PDF:** قسم «البؤر المكتشفة» (صورة المربعات + الجدول) يظهر عند توفرها فقط.
- **`/ModelInfo`:** بطاقة «كاشف المواضع (YOLO)» بجانب بطاقة DenseNet121.
- **قاعدة البيانات:** حقول جديدة Nullable في `Analyses` تُضاف تلقائياً للقواعد القديمة؛ و`DATABASE_URL` يفعّل PostgreSQL، وبدونه تبقى SQLite كما هي.
- **التدريب:** `ml/Nafas_Detector_Colab.ipynb` أو `ml/train_detector.py` (بيانات RSNA)، والنشر بـ `ml/publish_models.py`.
- **النشر:** [`RAILWAY_DEPLOY.md`](RAILWAY_DEPLOY.md) (الخدمات والمتغيرات والتحقق والتراجع)، و`web-app/Dockerfile` و`ai-service/deploy/`.

قيود الكاشف: ثقته درجة تجريبية وليست احتمالاً سريرياً، وأسماء المناطق مستنتجة من موضع المربع على صورة أمامية قياسية. بيانات RSNA تعطي «عتامة رئوية» وليس نوع الالتهاب، ويلزم تحقق خارجي وإشراف طبي.


## الإصدار 6.1.0

- التصنيف: DenseNet121، والتفسير: Grad-CAM، وتحديد المواضع: YOLO11s عبر ONNX Runtime.
- الواجهة: عرض صور النتيجة جنباً إلى جنب، وتصميم جديد لصفحة «عن المشروع»، وتحسين عرض الموبايل.

## صاحب المشروع

| البند | القيمة |
|---|---|
| الاسم | ابراهيم محمد اليازجي (Ibrahem Mohammed Al-Yazji) |
| الجامعة | SVU - Syrian Virtual University |
| الفرع | TIC |
| المعرف الجامعي | Ibrahem_204215 |
| الصف | C5 |
| المقرر | TIC-SIS Final Project - IPI201 (مشروع تخرج) |
| الدكتور المشرف | زهير علي احمد (Zuheir Ali Ahmad) |
