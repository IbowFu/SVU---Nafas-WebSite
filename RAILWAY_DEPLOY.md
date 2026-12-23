# نشر نَفَس على Railway

الخدمات الثلاث: **ai-service** (FastAPI + TensorFlow + ONNX Runtime)، و**web** (ASP.NET Core 8)، و**PostgreSQL** (اختياري لكنه موصى به). لا تُرفع صور أشعة حقيقية للمرضى أو مفاتيح الوصول إلى Git أو Hugging Face. جرّب أولاً بصور اصطناعية أو مصرّح بها، وتحقّق من ترخيص البيانات والأوزان وسياسة الاستضافة قبل أي استخدام فعلي. النظام أداة دعم قرار وليس تشخيصاً طبياً.

الهيكل الفعلي للمستودع بعد الدمج:

```
ai-service/   app/ + ai_modules/ + deploy/{Dockerfile.ai-service, railway.ai.json, requirements-ai-railway.txt} + .dockerignore
web-app/      Nafas.sln + Dockerfile + railway.web.json            (سياق بناء الويب = جذر المستودع)
ml/           التدريب والنشر: train.py (المصنّف) و train_detector.py + publish_models.py (الكاشف)
.dockerignore (لصورة الويب)   RAILWAY_DEPLOY.md   run-all.ps1  run-ai.ps1  run-web.ps1  run-tests.ps1
```

## 1. تجهيز الأوزان ونشرها

1. درّب المصنّف (`ml/train.py` أو `Nafas_Training_Colab.ipynb`) والكاشف (`ml/Nafas_Detector_Colab.ipynb` أو `ml/train_detector.py`). ضع الناتج في `ml/artifacts/`:
   `nafas_model.keras` و`model_meta.json` و`nafas_detector.onnx` و`detector_meta.json`. الكاشف اختياري: بدونه تعمل الخدمة وتعيد `localization.status = "detector_unavailable"` دون تغيير نتيجة المصنّف.
2. أنشئ على Hugging Face مستودع Model **خاصاً** ومفتاح كتابة محدوداً بالمستودع، ثم من جذر المستودع في Bash:

```bash
python -m pip install -U huggingface_hub
export HF_REPO_ID='your-account/nafas'
read -rs -p 'Write token: ' HF_TOKEN; export HF_TOKEN
python ml/publish_models.py ml/artifacts
unset HF_TOKEN
```

   يطبع السكربت أربعة أسطر `NAFAS_*_URL=...` مثبّتة على معرّف الإصدار (commit). احتفظ بها. أنشئ **مفتاح قراءة منفصلاً** للخدمة. السكربت لا يغيّر خصوصية مستودع موجود، فتأكد منها.
3. بديل للأوزان المسموح بنشرها: GitHub Releases. ارفع الملفات الأربعة كأصول واستعمل روابط `https://github.com/OWNER/REPO/releases/download/TAG/FILENAME` من إصدار **عام**. لا تستخدم صفحات blob ولا تضع رمز وصول في الرابط؛ المنزّل لا يصادق GitHub الخاص ويقبل HTTPS فقط.

## 2. الكود وGitHub

- راجع `git status` و`git diff --cached --stat` قبل الـcommit، ولا تضف `*.keras` أو `*.onnx` أو `.env*` (مستثناة في `.gitignore`).
- اختبر الصورتين محلياً قبل الدفع (الأمران من جذر المستودع):

```bash
# صورة الذكاء: سياقها مجلد ai-service
docker build -f ai-service/deploy/Dockerfile.ai-service -t nafas-ai ai-service
docker run --rm -e BIND_HOST=0.0.0.0 -p 8000:8000 -v "$PWD/ml/artifacts:/data/models/v1:ro" nafas-ai
curl -f http://localhost:8000/health

# صورة الويب: سياقها جذر المستودع
docker build -f web-app/Dockerfile -t nafas-web .
docker run --rm -e PORT=8080 -e AI_SERVICE_URL=http://host.docker.internal:8000 -p 8080:8080 nafas-web
curl -f http://localhost:8080/healthz
```

## 3. إنشاء المشروع على Railway

1. **New Project → Empty Project**.
2. **قاعدة البيانات:** أضف **PostgreSQL**. في خدمة الويب أنشئ المتغير `DATABASE_URL` بقيمة مرجع `${{Postgres.DATABASE_URL}}` (طابِق اسم خدمة قاعدة البيانات). بوجود `DATABASE_URL` يختار التطبيق PostgreSQL تلقائياً وينشئ الجداول عند أول إقلاع. بدونه يستعمل SQLite كما محلياً. فعّل النسخ الاحتياطي للقاعدة. المشروع يستخدم `EnsureCreated` (لا ترحيلات EF) مع مُرقٍّ تلقائي يضيف الأعمدة الجديدة Nullable إلى جدول `Analyses` في القواعد القديمة دون المساس بالسجلات.
3. **خدمة ai-service** (من GitHub):
   - Settings → **Root Directory** = `/ai-service`.
   - **Config as Code** → `/ai-service/deploy/railway.ai.json` (يستعمل `deploy/Dockerfile.ai-service` ويفحص `/health` بمهلة 600 ثانية). اترك Start Command فارغاً. **لا تولّد نطاقاً عاماً.**
   - أضف **Volume** عند `/data` لتخزين الأوزان بين التشغيلات (بدونه يُعاد التنزيل عند كل حاوية جديدة). لا تخزّن فيه صور المرضى.
   - الذاكرة: ابدأ بـ 4GB أو أكثر وعاملاً واحداً (هذه القيمة تجريبية). إذا ظهر خروج 137 افحص المقاييس قبل زيادة الموارد.
4. **خدمة web** (من GitHub، المستودع نفسه):
   - **Root Directory** = `/` (جذر المستودع، حتى يعمل `.dockerignore` الجذري).
   - **Config as Code** → `/web-app/railway.web.json` (يبني `web-app/Dockerfile` ويفحص `/healthz`).
   - أضف **Volume** عند `/data`: يحتفظ بصور الأشعة المرفوعة (`/data/storage`) ومفاتيح تسجيل الدخول (`/data/keys`)، وبملف SQLite (`/data/nafas.db`) إذا لم تستخدم PostgreSQL. يُكتشف المسار تلقائياً من `RAILWAY_VOLUME_MOUNT_PATH`. **بدون Volume تضيع الصور المرفوعة عند كل نشر.**
   - ولّد **نطاق HTTPS** لخدمة الويب فقط. الويب يتصل بالذكاء عبر `http://ai-service.railway.internal:8000` من الخادم وليس من المتصفح، ولا أثناء البناء. اسم خدمة الذكاء يجب أن يكون `ai-service` فعلاً.

## 4. المتغيرات

| المتغيّر | الخدمة | القيمة |
| --- | --- | --- |
| `PORT` | web / ai | تحقنه Railway. الويب يستمع على `0.0.0.0:$PORT`؛ الذكاء يستعمله أو 8000. إن غيّرت منفذ الذكاء غيّر `AI_SERVICE_URL` معه |
| `AI_SERVICE_URL` | web | `http://ai-service.railway.internal:8000` (القيمة الافتراضية في صورة الويب). محلياً يبقى `http://127.0.0.1:8000` من `appsettings.json` |
| `DATABASE_URL` | web | `${{Postgres.DATABASE_URL}}` (اختياري) |
| `Seed__Admin__Email` / `Seed__Admin__Password` / `Seed__Admin__DisplayName` | web | **ضروريان لإنشاء أول مدير في الإنتاج** (حساب التطوير `admin@nafas.local` غير مفعّل خارج Development). استعمل كلمة مرور قوية، ثم احذف المتغيرين بعد أول إقلاع |
| `AiService__ApiKey` و `NAFAS_API_KEY` | web / ai | قيمة سرية واحدة في الاثنين تُلزم `/predict` بالترويسة `X-API-Key` (موصى به) |
| `AiService__AttemptTimeoutSeconds` / `AiService__TotalTimeoutSeconds` | web | 120 / 125 (مضبوطان في الصورة) لأن أول استدلال قد يبطؤ أثناء إحماء TensorFlow |
| `Upload__MaxFileMb` | web | 10 (الحد الأقصى المدعوم؛ Kestrel والنماذج تقبل حتى 12MB شاملة ترويسات multipart) |
| `Cors__AllowedOrigins` | web | اختياري، أصول مفصولة بفواصل. الموقع same-origin فلا حاجة له افتراضياً |
| `ForwardedHeaders__Enabled` | web | `true` (مضبوط في الصورة) ليتعرّف التطبيق على HTTPS والعميل خلف وكيل Railway |
| `Storage__RootPath` / `DataProtection__KeysPath` | web | اختياريان لتجاوز المسارات المشتقة من Volume |
| `NAFAS_MODEL_DIR` | ai | `/data/models/v1` (القيمة الافتراضية في الصورة). **استعمل مجلداً جديداً لكل إصدار أوزان** (`v2`…) |
| `NAFAS_MODEL_URL` / `NAFAS_MODEL_META_URL` | ai | رابطا المصنّف (`.keras`) وبياناته. يُسحبان عند الإقلاع إن غابا من المجلد |
| `NAFAS_DETECTOR_URL` / `NAFAS_DETECTOR_META_URL` | ai | رابطا الكاشف (`.onnx`) وبياناته (اختياريان) |
| `HF_TOKEN` | ai | مفتاح **قراءة** لمستودع Hugging Face الخاص فقط. لا يُرسل إلى أي مضيف آخر |
| `NAFAS_FORCE_MODEL_DOWNLOAD` | ai | `false`، أو `true` مؤقتاً لإعادة الجلب عند الإقلاع |
| `NAFAS_ASGI_APP` | ai | `app.main:app` (القيمة الافتراضية في الصورة) |
| `BIND_HOST` | ai | `::` للشبكة الداخلية وIPv6 (الافتراضي)، أو `0.0.0.0` لبيئة IPv4 فقط |
| `NAFAS_LOCALIZATION_ENABLED` | ai | `false` لإيقاف تحديد المواضع حتى مع وجود الكاشف |

## 5. التحقق بعد النشر

- من طرفية **خدمة الويب**:
  `curl -fsS http://ai-service.railway.internal:8000/health` ثم `/model-info`. تحقّق من إصدار المصنّف و`detector.is_available`. غياب الكاشف لا يجعل الحالة `degraded`؛ فشل تحميل المصنّف يجعلها كذلك.
- افتح نطاق الويب: `/healthz` يعيد `ok`، ثم سجّل الدخول وحلّل صورة اصطناعية. افتح `/ModelInfo` وتأكد من بطاقتي DenseNet121 وكاشف YOLO. إن لم يكن الكاشف موجوداً فاختبر في بيئة مرحلية أن التصنيف يعمل بدونه.
- أعد تشغيل خدمتي الذكاء والويب وتأكد من بقاء الصور القديمة (Volume) ومن عدم إعادة تنزيل الأوزان.
- لا تسجّل الصور ولا محتوى الطلبات. يلزم الإبقاء على المصادقة وحدود الحجم والمهلة ومعدل الطلبات على الخادم (مفعّلة في التطبيق).

## 6. تحديث الأوزان خلال دقيقة

انشر إصداراً جديداً (`publish_models.py`)، ثم في خدمة الذكاء غيّر الروابط الأربعة معاً و`NAFAS_MODEL_DIR` إلى `/data/models/v2`، ثم Deploy. تغيير الرابط وحده لا يتخطى الملفات المحلية. عند إعادة استخدام المجلد اضبط `NAFAS_FORCE_MODEL_DOWNLOAD=true` مؤقتاً ثم أعده `false`. الاستبدال ذري لكل ملف لا للمجموعة، لذلك يُفضّل مجلد إصدار جديد. للرجوع أعد الروابط والمجلد السابقين.

## 7. بديل Hugging Face Spaces (للذكاء فقط)

أنشئ Docker Space بخيار CPU Basic. انسخ محتوى `ai-service/` إلى جذر الـSpace مع `deploy/Dockerfile.ai-service` كـ`Dockerfile` في الجذر، واضبط `app_port: 7860` في ترويسة README و`PORT=7860` و`BIND_HOST=0.0.0.0` و`NAFAS_MODEL_DIR=/tmp/models/v1` (بلا تخزين دائم) والأسرار من Settings → Secrets. قد تنام الخدمة وتعيد التنزيل. لا يملك Space اتصال Railway الداخلي، فاستعمل نطاق HTTPS مع `NAFAS_API_KEY`. لا تستخدم مساحة عامة لبيانات مرضى.
