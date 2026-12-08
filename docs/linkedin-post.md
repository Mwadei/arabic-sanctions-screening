# LinkedIn post draft

Two versions of the same post — write in whichever language fits the
audience, or post both as one bilingual update. Both are first drafts;
adjust the tone/length before posting, and swap in the real GitHub link once
the repository is public.

---

## English version

I spent my evenings over the last few weeks building something I'd wanted to
exist for a while: an open-source sanctions name-screening engine that
actually takes Arabic names seriously.

Here's the problem, in one example. A name like محمد الرشيدي gets
transliterated into Latin script as Mohammed Al-Rashidi, Muhammad
Al-Rashidi, Mohamed Al-Rashidi, or Mohammad Al Rashidi — four spellings,
every one of them correct, because Arabic short vowels simply don't have a
single fixed Latin spelling. Most screening tools I've worked with or read
the source of treat these as "somewhat similar" strings rather than the same
name, because they're built on generic fuzzy-matching libraries tuned for
English-style names. In a compliance context that's not a small gap — miss
the match and a sanctioned person opens an account under a slightly
different spelling of their own name.

So I built SanctionScreen: a hand-written normalization, transliteration,
and matching pipeline — no off-the-shelf fuzzy-matching library anywhere in
it — on top of the real public OFAC SDN sanctions list, with a full ASP.NET
Core API, SQL Server backend, and a small demo page to try it live.

The most interesting bug I hit wasn't in the matching logic at all — it was
in how candidates get selected before scoring even starts. The screening
pipeline narrows a large list down with a phonetic key before running the
expensive similarity comparison on each candidate, which is normal and
necessary at scale. But I found that a single common phonetic bucket (the
"Mohamed"-pattern one, unsurprisingly) could fill up entirely with
unrelated noise before the one candidate I actually wanted to find ever got
considered — the real match was in the list, just never reached. The fix
was capping the candidate pool per phonetic key instead of globally, so a
rare, specific key always gets its own budget regardless of how swamped a
common one is. It's the kind of bug that only shows up once you test against
a realistically sized list (I ended up importing the real ~19,500-entity
OFAC list alongside my own synthetic test data to catch it) — and a good
reminder that a matching algorithm can be perfectly correct while the
pipeline around it quietly starves it of the right candidates.

The other decision I'm genuinely proud of: tuning the hand-written
Jaro-Winkler similarity to treat a small set of vowel pairs (a/e, e/i, o/u)
as equal when comparing characters, rather than only exact matches. Arabic
short vowels don't survive transliteration consistently, so "Mohamed" and
"Muhammad" should score as the same name — and a stock Jaro-Winkler simply
doesn't get you there.

Repo, write-up of the algorithm, and a live demo page are linked below.
Feedback from anyone who's worked on name screening, Arabic NLP, or just
fuzzy matching in general is genuinely welcome.

#OpenSource #DotNet #AML #SanctionsScreening #ArabicNLP

---

## Arabic version (النسخة العربية)

قضيت أمسيات الأسابيع الماضية في بناء شيء كنت أتمنى لو وُجد منذ فترة: محرك
فحص أسماء مفتوح المصدر مقابل قوائم العقوبات، يتعامل مع الأسماء العربية
بجدية حقيقية لا كتفصيل ثانوي.

المشكلة ببساطة، بمثال واحد: اسم مثل محمد الرشيدي يُكتب بالحروف اللاتينية
بعدة صيغ — Mohammed Al-Rashidi أو Muhammad Al-Rashidi أو Mohamed
Al-Rashidi أو Mohammad Al Rashidi — أربع صيغ مختلفة، كلها صحيحة، لأن
الحركات القصيرة في العربية (الفتحة والضمة والكسرة) ليس لها شكل لاتيني
ثابت. معظم أدوات الفحص التي اطّلعت عليها تتعامل مع هذه الصيغ على أنها
"متشابهة إلى حد ما" فقط، لا كالاسم نفسه، لأنها مبنية على مكتبات مطابقة
نصوص عامة مُصممة لأسماء إنجليزية الطابع. في سياق الامتثال هذه ليست فجوة
بسيطة — فوات التطابق يعني أن شخصًا مدرجًا على قائمة عقوبات قد يفتح حسابًا
بصيغة مختلفة قليلًا لاسمه هو نفسه.

لذلك بنيت SanctionScreen: خط معالجة كامل للتطبيع والتحويل الحرفي والمطابقة،
مكتوب يدويًا بالكامل بدون أي مكتبة جاهزة لمطابقة النصوص، فوق قائمة OFAC
الرسمية والعامة، مع واجهة برمجية (API) كاملة ببيئة ASP.NET Core، وقاعدة
بيانات SQL Server، وصفحة عرض بسيطة لتجربته مباشرة.

أكثر خلل واجهته إثارة للاهتمام لم يكن في منطق المطابقة نفسه، بل في طريقة
اختيار المرشحين قبل أن يبدأ التقييم أصلًا. خط المعالجة يُضيّق قائمة طويلة
باستخدام مفتاح صوتي قبل تشغيل المقارنة الدقيقة والمكلفة على كل مرشح، وهذا
أمر طبيعي وضروري عند التعامل مع قوائم كبيرة. لكنني اكتشفت أن مجموعة صوتية
شائعة واحدة (مجموعة "محمد" تحديدًا، بلا مفاجأة) قد تمتلئ بالكامل بنتائج
غير ذات صلة قبل أن يصل الدور إلى المرشح الذي كنت أبحث عنه فعلًا — التطابق
الصحيح كان موجودًا في القائمة، لكنه لم يُؤخذ بعين الاعتبار إطلاقًا. الحل
كان تحديد سقف لكل مفتاح صوتي على حدة بدلاً من سقف عام للنتائج كلها، بحيث
يحصل أي مفتاح نادر ومحدد على حصته الخاصة من المرشحين بغض النظر عن ازدحام
مفتاح شائع آخر. هذا النوع من الأخطاء لا يظهر إلا عند الاختبار على قائمة
بحجم واقعي (استوردت قائمة OFAC الحقيقية التي تضم نحو 19,500 سجل بجانب
بيانات الاختبار الخاصة بي لأكتشفه) — وتذكير جيد بأن خوارزمية المطابقة قد
تكون صحيحة تمامًا بينما يحرمها ما حولها بهدوء من المرشحين الصحيحين.

القرار الآخر الذي أعتز به فعلًا: تعديل خوارزمية Jaro-Winkler المكتوبة
يدويًا لتعامل مجموعة صغيرة من أزواج الحركات (a/e، e/i، o/u) كمتطابقة عند
مقارنة الأحرف، بدلاً من الاكتفاء بالتطابق الحرفي فقط. الحركات القصيرة في
العربية لا تنجو من عملية التحويل الحرفي بشكل ثابت، لذا يجب أن يُحسب
"Mohamed" و"Muhammad" كالاسم نفسه — وهو ما لا توفره نسخة Jaro-Winkler
القياسية من تلقاء نفسها.

رابط المستودع، وشرح الخوارزمية، وصفحة عرض مباشرة، في الأسفل. أرحب فعلًا
بأي ملاحظات ممن عمل في فحص الأسماء أو معالجة اللغة العربية أو مطابقة
النصوص بشكل عام.

#مصدر_مفتوح #الامتثال #العقوبات #معالجة_اللغة_العربية
