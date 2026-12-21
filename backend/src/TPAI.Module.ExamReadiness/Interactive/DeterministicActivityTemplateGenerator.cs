using System.Text.Json;

namespace TPAI.Module.ExamReadiness.Interactive;

/// <summary>
/// Safe, deterministic pedagogical template builder for all 8 school subjects.
/// Grounded in the immutable CanonicalLessonSnapshot; always creates DRAFT requiring Academic review.
/// </summary>
public static class DeterministicActivityTemplateGenerator
{
    public static InteractiveActivitySpec BuildTemplateSpec(
        CanonicalLessonSnapshot snapshot,
        ActivityPlanDecision plan,
        string generatorVersion,
        string providerName = "deterministic-template-fallback",
        bool usedFallback = true)
    {
        var activityType = plan.ActivityType
            ?? throw new InteractiveDomainException("Không thể sinh mẫu khi planner trả về không hỗ trợ.", "UNSUPPORTED_ACTIVITY");

        var citations = snapshot.Citations.Count > 0
            ? snapshot.Citations
            : [new CanonicalCitationRef($"Bài học SQL #{snapshot.LessonContentId:N} (v{snapshot.LessonVersion})", "UNVERIFIED", null)];

        var (config, instructions, assessment, feedback, accessibility, assets) = activityType switch
        {
            ActivityTypeCatalog.QuadraticExplorer => BuildMathQuadratic(snapshot),
            ActivityTypeCatalog.SentenceBuilder => BuildEnglishSentenceBuilder(snapshot),
            ActivityTypeCatalog.TextAnnotation => BuildLiteratureTextAnnotation(snapshot),
            ActivityTypeCatalog.MotionExplorer => BuildPhysicsMotionExplorer(snapshot),
            ActivityTypeCatalog.EquationBalancer => BuildChemistryEquationBalancer(snapshot),
            ActivityTypeCatalog.AnatomyLabeler => BuildBiologyAnatomyLabeler(snapshot),
            ActivityTypeCatalog.TimelineReconstruction => BuildHistoryTimeline(snapshot, citations),
            ActivityTypeCatalog.MapRegionExplorer => BuildGeographyMapExplorer(snapshot),
            _ => throw new InteractiveDomainException($"Loại hoạt động '{activityType}' chưa được hỗ trợ.", "UNSUPPORTED_ACTIVITY")
        };

        return new InteractiveActivitySpec(
            SchemaVersion: ActivityTypeCatalog.SchemaVersionV1,
            ActivityType: activityType,
            SubjectId: snapshot.SubjectId,
            SubjectCode: snapshot.SubjectCode,
            Grade: snapshot.Grade,
            Locale: snapshot.Locale,
            SourceSnapshotId: snapshot.SnapshotId,
            CurriculumVersionId: snapshot.CurriculumVersionId,
            LessonContentId: snapshot.LessonContentId,
            LessonVersion: snapshot.LessonVersion,
            LessonHash: snapshot.LessonContentHash,
            SkillIds: snapshot.Skills.Select(s => s.SkillId).ToArray(),
            TaxonomyConfidence: snapshot.TaxonomyConfidence,
            LearningObjectives: snapshot.LearningObjectives,
            ClaimsAndCitations: citations,
            Instructions: instructions,
            Configuration: config,
            Assessment: assessment,
            Feedback: feedback,
            Accessibility: accessibility,
            Assets: assets,
            GenerationMetadata: new ActivityGenerationMetadata(
                GeneratorVersion: generatorVersion,
                Provider: providerName,
                UsedFallbackTemplate: usedFallback,
                PromptTokens: 0,
                CompletionTokens: 0,
                EstimatedCostUsd: 0m,
                GeneratedAtUtc: DateTime.UtcNow),
            State: "DRAFT");
    }

    private static (JsonElement, ActivityInstructions, ActivityAssessmentSpec, ActivityFeedbackSpec, ActivityAccessibilitySpec, ActivityAssetRef[])
        BuildMathQuadratic(CanonicalLessonSnapshot s)
    {
        // y = x^2 - 2x - 3 -> đỉnh I(1; -4), mở lên trên, f(3) = 0; nằm gọn trong x ∈ [-5, 5], y ∈ [-6, 8]
        var config = JsonSerializer.SerializeToElement(new
        {
            aRange = new { min = -3.0, max = 3.0, step = 0.5 },
            bRange = new { min = -6.0, max = 6.0, step = 1.0 },
            cRange = new { min = -6.0, max = 6.0, step = 1.0 },
            initial = new { a = 1.0, b = -2.0, c = -3.0 },
            xDomain = new { min = -5.0, max = 5.0 },
            yDomain = new { min = -6.0, max = 8.0 },
            targetPrompt = "Khảo sát đồ thị hàm số y = x² - 2x - 3: điều chỉnh các hệ số a, b, c khớp mục tiêu, sau đó dự đoán tọa độ đỉnh I(x_I; y_I), chiều bề lõm và giá trị f(3).",
            predictionTask = new
            {
                targetA = 1.0,
                targetB = -2.0,
                targetC = -3.0,
                sampleX = 3.0,
                question = "Với y = x² - 2x - 3, hãy xác định hoành độ đỉnh x_I, tung độ đỉnh y_I, chiều bề lõm và giá trị f(3)."
            },
            answerKey = new
            {
                vertexX = 1.0,
                vertexY = -4.0,
                opensUp = true,
                sampleX = 3.0,
                sampleY = 0.0,
                tolerance = 0.05
            }
        });

        return (
            config,
            new ActivityInstructions(
                Title: $"Khám phá đồ thị bậc hai — {s.LessonTitle}",
                Goal: s.LearningObjectives.FirstOrDefault() ?? "Xác định ảnh hưởng của hệ số a, b, c đến đỉnh và bề lõm parabol.",
                Steps: [
                    "Dùng thanh trượt hoặc ô nhập bàn phím để thay đổi a, b, c và quan sát parabol biến thiên.",
                    "Đưa các hệ số về hàm số mục tiêu y = x² - 2x - 3.",
                    "Nhập dự đoán tọa độ đỉnh I(x_I; y_I), chọn chiều bề lõm và tính f(3), sau đó nộp bài."
                ],
                Hints: [
                    "Hoành độ đỉnh parabol tính bằng công thức x_I = -b / (2a).",
                    "Khi a > 0 bề lõm hướng lên trên; khi a < 0 bề lõm hướng xuống dưới."
                ]),
            new ActivityAssessmentSpec(100m, 70m, "DETERMINISTIC", 5),
            new ActivityFeedbackSpec(
                OnPass: "Chính xác! Bạn đã xác định đúng đỉnh, chiều bề lõm và giá trị hàm số bậc hai.",
                OnRetry: "Kiểm tra lại công thức x_I = -b/(2a), y_I = f(x_I) và dấu của hệ số a.",
                RubricNotes: ["Tọa độ đỉnh I(x_I; y_I): 50%", "Chiều bề lõm theo dấu a: 25%", "Giá trị f(3): 25%"]),
            new ActivityAccessibilitySpec(
                AriaLabel: "Trình khám phá tương tác đồ thị hàm số bậc hai",
                KeyboardMode: "Dùng Tab để di chuyển giữa thanh trượt/ô nhập số và phím mũi tên để tinh chỉnh a, b, c.",
                ReducedMotionSafe: true,
                ScreenReaderSummary: "Đồ thị parabol y = ax^2 + bx + c cập nhật tức thời kèm bảng tọa độ đỉnh và giá trị điểm kiểm tra."),
            [new ActivityAssetRef("math-svg-grid", "SVG_INLINE_DATA", "CC0-1.0-TalentPrep-Vector", "TalentPrep AI", "asset://tpai/math/coordinate-grid")]
        );
    }

    private static (JsonElement, ActivityInstructions, ActivityAssessmentSpec, ActivityFeedbackSpec, ActivityAccessibilitySpec, ActivityAssetRef[])
        BuildEnglishSentenceBuilder(CanonicalLessonSnapshot s)
    {
        var config = JsonSerializer.SerializeToElement(new
        {
            prompt = "Arrange the words to build a grammatically correct Type 1 conditional sentence in context.",
            contextDialogue = "Teacher: What will happen if students review lessons consistently? — Student: Build the best reply below.",
            grammarFocus = "First Conditional (If + Present Simple, will + Base Verb)",
            tokens = new[]
            {
                new { id = "t1", text = "If" },
                new { id = "t2", text = "students" },
                new { id = "t3", text = "practice" },
                new { id = "t4", text = "every day," },
                new { id = "t5", text = "they" },
                new { id = "t6", text = "will" },
                new { id = "t7", text = "improve" },
                new { id = "t8", text = "their" },
                new { id = "t9", text = "scores." }
            },
            distractorTokens = new[]
            {
                new { id = "d1", text = "will practice" },
                new { id = "d2", text = "improved" }
            },
            answerKey = new
            {
                acceptedSentences = new[]
                {
                    "If students practice every day, they will improve their scores."
                },
                orderedTokenIds = new[] { "t1", "t2", "t3", "t4", "t5", "t6", "t7", "t8", "t9" },
                grammarExplanation = "In a First Conditional sentence, the 'if' clause uses Present Simple ('practice', not 'will practice') and the main clause uses 'will + base verb' ('will improve')."
            }
        });

        return (
            config,
            new ActivityInstructions(
                Title: $"Sentence Builder — {s.LessonTitle}",
                Goal: s.LearningObjectives.FirstOrDefault() ?? "Construct accurate English conditional sentences with correct tense agreement.",
                Steps: [
                    "Read the dialogue prompt and grammar focus carefully.",
                    "Select tokens from the word bank (or reorder them with Up/Down buttons) to assemble the complete sentence.",
                    "Avoid distractor verb forms and submit to check grammar feedback."
                ],
                Hints: [
                    "Do not put 'will' inside the 'If' clause.",
                    "Place 'will' right before the base verb in the result clause."
                ]),
            new ActivityAssessmentSpec(100m, 70m, "DETERMINISTIC", 5),
            new ActivityFeedbackSpec(
                OnPass: "Well done! Your sentence follows First Conditional tense and word-order rules.",
                OnRetry: "Review the verb form in the 'If' clause (Present Simple) and the main clause ('will' + base verb).",
                RubricNotes: ["Correct clause order: 40%", "Correct tense selection without distractors: 60%"]),
            new ActivityAccessibilitySpec(
                AriaLabel: "English interactive sentence builder",
                KeyboardMode: "Use Enter/Space to add or remove word tokens and Move Left/Right buttons to reorder without dragging.",
                ReducedMotionSafe: true,
                ScreenReaderSummary: "Interactive word bank with 9 required tokens and 2 grammar distractors."),
            [new ActivityAssetRef("en-text-cards", "SVG_INLINE_DATA", "CC0-1.0-TalentPrep-Vector", "TalentPrep AI", "asset://tpai/english/sentence-cards")]
        );
    }

    private static (JsonElement, ActivityInstructions, ActivityAssessmentSpec, ActivityFeedbackSpec, ActivityAccessibilitySpec, ActivityAssetRef[])
        BuildLiteratureTextAnnotation(CanonicalLessonSnapshot s)
    {
        var citationText = s.Citations.FirstOrDefault()?.Text ?? "Ngữ liệu đọc hiểu theo chương trình Ngữ văn THCS";
        var config = JsonSerializer.SerializeToElement(new
        {
            passageTitle = $"Ngữ liệu thực hành — {s.TopicName}",
            author = "Ngữ liệu minh họa sư phạm (đối chiếu SGK khi duyệt)",
            sourceCitation = citationText,
            segments = new[]
            {
                new { id = "seg-1", text = "Mặt trời xuống biển như hòn lửa," },
                new { id = "seg-2", text = "Sóng đã cài then, đêm sập cửa." },
                new { id = "seg-3", text = "Đoàn thuyền đánh cá lại ra khơi," },
                new { id = "seg-4", text = "Câu hát căng buồm cùng gió khơi." }
            },
            literaryDevices = new[]
            {
                new { id = "so_sanh", label = "So sánh" },
                new { id = "nhan_hoa", label = "Nhân hóa" },
                new { id = "an_du", label = "Ẩn dụ / Hoán dụ" },
                new { id = "diep_ngu", label = "Điệp ngữ" }
            },
            rubricCriteria = new[]
            {
                "Chỉ đúng câu thơ/cụm từ chứa biện pháp tu từ từ văn bản nguồn.",
                "Gọi đúng tên biện pháp tu từ tương ứng với dẫn chứng đã chọn.",
                "Nêu được hiệu quả nghệ thuật gợi hình, gợi cảm trong lời nhận xét (tự đối chiếu cùng giáo viên/rubric, không chấm điểm bài luận mở bằng một khẳng định AI duy nhất)."
            },
            allowOpenReflection = true,
            answerKey = new
            {
                expectedAnnotations = new[]
                {
                    new { segmentId = "seg-1", deviceId = "so_sanh", rationale = "Từ so sánh 'như' đối chiếu mặt trời lặn với 'hòn lửa' rực rỡ." },
                    new { segmentId = "seg-2", deviceId = "nhan_hoa", rationale = "Động từ 'cài then', 'sập cửa' nhân hóa sóng biển và màn đêm như ngôi nhà vũ trụ." }
                }
            }
        });

        return (
            config,
            new ActivityInstructions(
                Title: $"Phân tích & chú giải văn bản — {s.LessonTitle}",
                Goal: s.LearningObjectives.FirstOrDefault() ?? "Nhận diện biện pháp tu từ, trích đúng dẫn chứng và trình bày tác dụng nghệ thuật theo rubric.",
                Steps: [
                    "Đọc kỹ từng câu/đoạn trong ngữ liệu được đánh số.",
                    "Chọn đoạn chứa biện pháp tu từ tiêu biểu và ghép với đúng tên biện pháp tu từ.",
                    "Viết 1–2 câu nhận xét về hiệu quả nghệ thuật, sau đó đối chiếu với phản hồi và tiêu chí rubric."
                ],
                Hints: [
                    "Chú ý từ ngữ so sánh trực tiếp ('như') ở câu 1.",
                    "Chú ý hành động của con người ('cài then', 'sập cửa') gắn cho sự vật thiên nhiên ở câu 2."
                ]),
            new ActivityAssessmentSpec(100m, 70m, "RUBRIC_GUIDED", 5),
            new ActivityFeedbackSpec(
                OnPass: "Tốt lắm! Bạn đã nhận diện đúng dẫn chứng và biện pháp tu từ. Hãy đối chiếu phần nhận xét tự luận với 3 tiêu chí rubric.",
                OnRetry: "Hãy đọc lại từng dòng ngữ liệu, kiểm tra dấu hiệu so sánh và nhân hóa rồi gắn đúng dẫn chứng.",
                RubricNotes: [
                    "Phần nhận diện dẫn chứng & biện pháp tu từ được chấm xác định (70% trọng số mục tiêu).",
                    "Phần nhận xét nghệ thuật mở chỉ đưa phản hồi hướng dẫn theo rubric, không dùng AI đơn lẻ chấm điểm tuyệt đối."
                ]),
            new ActivityAccessibilitySpec(
                AriaLabel: "Hoạt động chú giải văn bản và biện pháp tu từ Ngữ văn",
                KeyboardMode: "Chọn từng câu bằng nút bấm bàn phím và chọn biện pháp tu từ trong danh sách thả xuống.",
                ReducedMotionSafe: true,
                ScreenReaderSummary: "Văn bản gồm 4 đoạn đánh số kèm danh sách biện pháp tu từ và khung nhận xét theo rubric."),
            [new ActivityAssetRef("lit-passage-card", "SVG_INLINE_DATA", "CC0-1.0-TalentPrep-Vector", "TalentPrep AI", "asset://tpai/literature/annotation-card")]
        );
    }

    private static (JsonElement, ActivityInstructions, ActivityAssessmentSpec, ActivityFeedbackSpec, ActivityAccessibilitySpec, ActivityAssetRef[])
        BuildPhysicsMotionExplorer(CanonicalLessonSnapshot s)
    {
        // m = 4 kg, F = 12 N, t = 5 s, v0 = 0 -> a = 3 m/s^2, v = 15 m/s, s = 37.5 m
        var config = JsonSerializer.SerializeToElement(new
        {
            scenario = "Một xe lăn có khối lượng m đặt trên mặt phẳng ngang không ma sát chịu tác dụng lực kéo không đổi F trong thời gian t (vận tốc ban đầu v₀ = 0 m/s).",
            massRangeKg = new { min = 1.0, max = 20.0, step = 1.0, initial = 4.0 },
            forceRangeN = new { min = 0.0, max = 40.0, step = 2.0, initial = 12.0 },
            timeRangeS = new { min = 1.0, max = 10.0, step = 1.0, initial = 5.0 },
            initialVelocityMs = 0.0,
            units = new { mass = "kg", force = "N", time = "s", acceleration = "m/s^2", velocity = "m/s", distance = "m" },
            predictionPrompt = "Với m = 4 kg, F = 12 N, t = 5 s (v₀ = 0), hãy tính gia tốc a (m/s²), vận tốc cuối v (m/s) và quãng đường đi được s (m).",
            answerKey = new
            {
                targetMassKg = 4.0,
                targetForceN = 12.0,
                targetTimeS = 5.0,
                acceleration = 3.0,
                finalVelocity = 15.0,
                distance = 37.5,
                tolerance = 0.1
            }
        });

        return (
            config,
            new ActivityInstructions(
                Title: $"Thí nghiệm chuyển động Newton — {s.LessonTitle}",
                Goal: s.LearningObjectives.FirstOrDefault() ?? "Khảo sát mối liên hệ a = F/m, v = v₀ + a·t và s = v₀·t + ½·a·t² với đúng đơn vị SI.",
                Steps: [
                    "Điều chỉnh khối lượng m (kg), lực F (N) và thời gian t (s) để quan sát sự thay đổi của gia tốc và đồ thị vận tốc.",
                    "Đặt thông số mục tiêu m = 4 kg, F = 12 N, t = 5 s.",
                    "Nhập kết quả dự đoán cho a, v và s rồi nộp bài để kiểm tra."
                ],
                Hints: [
                    "Định luật II Newton: a = F / m (đơn vị m/s²).",
                    "Quãng đường khi v₀ = 0: s = 0,5 · a · t² (đơn vị m)."
                ]),
            new ActivityAssessmentSpec(100m, 70m, "DETERMINISTIC", 5),
            new ActivityFeedbackSpec(
                OnPass: "Chính xác! Các đại lượng gia tốc, vận tốc và quãng đường đều khớp định luật II Newton và đơn vị SI.",
                OnRetry: "Kiểm tra lại công thức a = F/m, v = a·t và s = 0,5·a·t² cùng đơn vị đo.",
                RubricNotes: ["Gia tốc a: 34%", "Vận tốc cuối v: 33%", "Quãng đường s: 33%"]),
            new ActivityAccessibilitySpec(
                AriaLabel: "Mô phỏng tương tác định luật II Newton và chuyển động thẳng biến đổi đều",
                KeyboardMode: "Dùng Tab và phím mũi tên để điều chỉnh thanh trượt khối lượng, lực kéo, thời gian và nhập dự đoán.",
                ReducedMotionSafe: true,
                ScreenReaderSummary: "Mô phỏng lực và chuyển động kèm đồ thị vận tốc theo thời gian v(t) và bảng đơn vị SI."),
            [new ActivityAssetRef("phys-motion-svg", "SVG_INLINE_DATA", "CC0-1.0-TalentPrep-Vector", "TalentPrep AI", "asset://tpai/physics/newton-track")]
        );
    }

    private static (JsonElement, ActivityInstructions, ActivityAssessmentSpec, ActivityFeedbackSpec, ActivityAccessibilitySpec, ActivityAssetRef[])
        BuildChemistryEquationBalancer(CanonicalLessonSnapshot s)
    {
        // 3Fe + 2O2 -> 1Fe3O4
        var config = JsonSerializer.SerializeToElement(new
        {
            equationDisplay = "Fe + O₂ → Fe₃O₄",
            reactants = new[]
            {
                new { formula = "Fe", label = "Sắt" },
                new { formula = "O2", label = "Khí Oxi" }
            },
            products = new[]
            {
                new { formula = "Fe3O4", label = "Oxit sắt từ" }
            },
            maxCoefficient = 12,
            answerKey = new
            {
                coefficients = new[] { 3, 2, 1 }
            }
        });

        return (
            config,
            new ActivityInstructions(
                Title: $"Cân bằng phương trình hóa học — {s.LessonTitle}",
                Goal: s.LearningObjectives.FirstOrDefault() ?? "Cân bằng hệ số nguyên dương tối giản bảo toàn số nguyên tử từng nguyên tố.",
                Steps: [
                    "Điều chỉnh hệ số nguyên dương (1..12) trước mỗi chất tham gia và sản phẩm.",
                    "Theo dõi bảng đếm số nguyên tử từng nguyên tố ở hai vế cập nhật theo thời gian thực.",
                    "Đảm bảo các hệ số đạt tỷ lệ nguyên dương tối giản rồi bấm kiểm tra."
                ],
                Hints: [
                    "Bắt đầu từ phân tử phức tạp nhất Fe₃O₄ có 3 nguyên tử Fe và 4 nguyên tử O.",
                    "Để có 4 nguyên tử O từ O₂, cần hệ số 2 trước O₂."
                ]),
            new ActivityAssessmentSpec(100m, 100m, "DETERMINISTIC", 6),
            new ActivityFeedbackSpec(
                OnPass: "Xuất sắc! Phương trình 3Fe + 2O₂ → Fe₃O₄ đã bảo toàn nguyên tử và tối giản.",
                OnRetry: "Số nguyên tử hai vế chưa bằng nhau hoặc hệ số chưa tối giản. Kiểm tra lại bảng đối chiếu Fe và O.",
                RubricNotes: ["Bảo toàn nguyên tử tất cả nguyên tố: bắt buộc 100%", "Hệ số nguyên dương tối giản (ƯCLN = 1)"]),
            new ActivityAccessibilitySpec(
                AriaLabel: "Trình cân bằng phương trình hóa học theo bảo toàn nguyên tử",
                KeyboardMode: "Dùng nút tăng/giảm (+/-) hoặc nhập trực tiếp số nguyên dương cho từng hệ số.",
                ReducedMotionSafe: true,
                ScreenReaderSummary: "Phương trình gồm 2 chất tham gia (Fe, O2) và 1 sản phẩm (Fe3O4) kèm bảng đếm nguyên tử."),
            [new ActivityAssetRef("chem-balance-svg", "SVG_INLINE_DATA", "CC0-1.0-TalentPrep-Vector", "TalentPrep AI", "asset://tpai/chemistry/balance-scale")]
        );
    }

    private static (JsonElement, ActivityInstructions, ActivityAssessmentSpec, ActivityFeedbackSpec, ActivityAccessibilitySpec, ActivityAssetRef[])
        BuildBiologyAnatomyLabeler(CanonicalLessonSnapshot s)
    {
        var config = JsonSerializer.SerializeToElement(new
        {
            diagramKind = "plant_cell",
            diagramTitle = "Sơ đồ cấu tạo tế bào thực vật chuẩn",
            mode = "LABEL_HOTSPOTS",
            hotspots = new[]
            {
                new { id = "h1", labelNumber = 1, x = 50, y = 48, hint = "Trung tâm điều khiển hoạt động di truyền của tế bào." },
                new { id = "h2", labelNumber = 2, x = 25, y = 32, hint = "Bào quan chứa diệp lục thực hiện quang hợp." },
                new { id = "h3", labelNumber = 3, x = 72, y = 55, hint = "Túi dịch lớn duy trì sức trương của tế bào thực vật." },
                new { id = "h4", labelNumber = 4, x = 12, y = 50, hint = "Lớp vỏ xenlulozơ cứng bao ngoài quy định hình dạng tế bào." }
            },
            labelBank = new[]
            {
                new { id = "nucleus", name = "Nhân tế bào", functionSummary = "Chứa vật chất di truyền ADN, điều khiển mọi hoạt động sống." },
                new { id = "chloroplast", name = "Lục lạp", functionSummary = "Hấp thụ ánh sáng để tổng hợp chất hữu cơ qua quang hợp." },
                new { id = "vacuole", name = "Không bào trung tâm", functionSummary = "Dự trữ nước, muối khoáng và tạo sức trương tế bào." },
                new { id = "cell_wall", name = "Thành tế bào", functionSummary = "Bảo vệ và cố định hình dạng tế bào thực vật." }
            },
            answerKey = new
            {
                mapping = new Dictionary<string, string>
                {
                    ["h1"] = "nucleus",
                    ["h2"] = "chloroplast",
                    ["h3"] = "vacuole",
                    ["h4"] = "cell_wall"
                }
            }
        });

        return (
            config,
            new ActivityInstructions(
                Title: $"Gán nhãn cấu trúc sinh học — {s.LessonTitle}",
                Goal: s.LearningObjectives.FirstOrDefault() ?? "Xác định chính xác vị trí và chức năng các bào quan chính trong tế bào thực vật.",
                Steps: [
                    "Quan sát sơ đồ tế bào thực vật với 4 điểm đánh số (1 đến 4).",
                    "Chọn từng điểm trên sơ đồ hoặc dùng danh sách chọn bàn phím để gán đúng tên bào quan.",
                    "Nộp bài để xem phản hồi và giải thích chức năng từng cấu trúc."
                ],
                Hints: [
                    "Lục lạp có màu xanh lục nằm trong tế bào chất.",
                    "Thành tế bào là lớp khung ngoài cùng bao quanh tế bào thực vật."
                ]),
            new ActivityAssessmentSpec(100m, 75m, "DETERMINISTIC", 5),
            new ActivityFeedbackSpec(
                OnPass: "Chính xác! Bạn đã gán đúng vị trí các bào quan cơ bản của tế bào thực vật.",
                OnRetry: "Một số bào quan chưa khớp vị trí. Hãy xem gợi ý chức năng ở từng số thứ tự rồi thử lại.",
                RubricNotes: ["Mỗi vị trí gán đúng đạt 25% điểm số"]),
            new ActivityAccessibilitySpec(
                AriaLabel: "Sơ đồ gán nhãn cấu tạo tế bào thực vật",
                KeyboardMode: "Chọn từng vị trí đánh số 1–4 bằng menu thả xuống tương ứng, không bắt buộc kéo thả.",
                ReducedMotionSafe: true,
                ScreenReaderSummary: "Sơ đồ SVG tế bào thực vật có 4 điểm neo (Nhân, Lục lạp, Không bào, Thành tế bào)."),
            [new ActivityAssetRef("bio-plant-cell-svg", "SVG_INLINE_DATA", "CC0-1.0-TalentPrep-Vector", "TalentPrep AI", "asset://tpai/biology/plant-cell-v1")]
        );
    }

    private static (JsonElement, ActivityInstructions, ActivityAssessmentSpec, ActivityFeedbackSpec, ActivityAccessibilitySpec, ActivityAssetRef[])
        BuildHistoryTimeline(CanonicalLessonSnapshot s, IReadOnlyList<CanonicalCitationRef> citations)
    {
        var baseCitation = citations.FirstOrDefault()?.Text ?? "SGK Lịch sử Việt Nam (đối chiếu nguồn chuẩn)";
        var config = JsonSerializer.SerializeToElement(new
        {
            eraTitle = $"Dòng thời gian sự kiện — {s.TopicName}",
            events = new[]
            {
                new { id = "ev-1930", year = 1930, displayDate = "02/1930", title = "Thành lập Đảng Cộng sản Việt Nam", summary = "Hội nghị hợp nhất các tổ chức cộng sản tại Cửu Long (Hương Cảng).", citation = $"{baseCitation} · Mốc 1930" },
                new { id = "ev-1941", year = 1941, displayDate = "05/1941", title = "Thành lập Mặt trận Việt Minh", summary = "Hội nghị Trung ương 8 tại Pác Bó đặt nhiệm vụ giải phóng dân tộc lên hàng đầu.", citation = $"{baseCitation} · Mốc 1941" },
                new { id = "ev-1945-08", year = 1945, displayDate = "08/1945", title = "Tổng khởi nghĩa Cách mạng tháng Tám", summary = "Nhân dân cả nước đứng lên giành chính quyền từ tay phát xít Nhật.", citation = $"{baseCitation} · Mốc 08/1945" },
                new { id = "ev-1945-09", year = 1945, displayDate = "02/09/1945", title = "Tuyên ngôn Độc lập tại Quảng trường Ba Đình", summary = "Chủ tịch Hồ Chí Minh đọc Tuyên ngôn Độc lập, khai sinh nước Việt Nam Dân chủ Cộng hòa.", citation = $"{baseCitation} · Mốc 02/09/1945" }
            },
            initialShuffledIds = new[] { "ev-1945-08", "ev-1930", "ev-1945-09", "ev-1941" },
            causalPrompt = "Vì sao việc thành lập Mặt trận Việt Minh (5/1941) tạo tiền đề trực tiếp cho thắng lợi Cách mạng tháng Tám (8/1945)?",
            causalOptions = new[]
            {
                new { id = "cause-a", label = "Tập hợp khối đại đoàn kết toàn dân và chuẩn bị lực lượng chính trị, vũ trang cho khởi nghĩa." },
                new { id = "cause-b", label = "Chấm dứt hoàn toàn Chiến tranh thế giới thứ nhất ở châu Âu." },
                new { id = "cause-c", label = "Thiết lập chính quyền phong kiến mới thay thế nhà Nguyễn." }
            },
            answerKey = new
            {
                orderedEventIds = new[] { "ev-1930", "ev-1941", "ev-1945-08", "ev-1945-09" },
                correctCausalOptionId = "cause-a"
            }
        });

        return (
            config,
            new ActivityInstructions(
                Title: $"Tái dựng dòng thời gian lịch sử — {s.LessonTitle}",
                Goal: s.LearningObjectives.FirstOrDefault() ?? "Sắp xếp đúng trình tự các sự kiện có dẫn chứng nguồn và giải thích mối liên hệ nhân quả.",
                Steps: [
                    "Đọc tên sự kiện, tóm tắt và nguồn trích dẫn đi kèm.",
                    "Dùng nút Lên / Xuống để sắp xếp các sự kiện theo đúng thứ tự thời gian từ sớm đến muộn.",
                    "Chọn nhận định đúng về mối quan hệ nhân – quả rồi nộp bài."
                ],
                Hints: [
                    "Hội nghị hợp nhất thành lập Đảng diễn ra trước khi thành lập Mặt trận Việt Minh.",
                    "Tổng khởi nghĩa giành chính quyền diễn ra trước lễ đọc Tuyên ngôn Độc lập."
                ]),
            new ActivityAssessmentSpec(100m, 75m, "DETERMINISTIC", 5),
            new ActivityFeedbackSpec(
                OnPass: "Chính xác! Bạn đã sắp xếp đúng trình tự niên đại có dẫn chứng và nắm vững quan hệ nhân – quả.",
                OnRetry: "Một số mốc lịch sử hoặc nhận định nhân – quả chưa chính xác. Hãy đối chiếu nguồn trích dẫn và thử lại.",
                RubricNotes: ["Trình tự dòng thời gian: 70%", "Phân tích quan hệ nhân – quả: 30%"]),
            new ActivityAccessibilitySpec(
                AriaLabel: "Hoạt động sắp xếp dòng thời gian lịch sử có dẫn chứng",
                KeyboardMode: "Dùng nút Đưa lên / Đưa xuống bằng phím Tab và Enter để sắp xếp thứ tự sự kiện.",
                ReducedMotionSafe: true,
                ScreenReaderSummary: "Danh sách 4 sự kiện lịch sử có nguồn trích dẫn kèm câu hỏi nguyên nhân – kết quả."),
            [new ActivityAssetRef("hist-timeline-svg", "SVG_INLINE_DATA", "CC0-1.0-TalentPrep-Vector", "TalentPrep AI", "asset://tpai/history/timeline-axis")]
        );
    }

    private static (JsonElement, ActivityInstructions, ActivityAssessmentSpec, ActivityFeedbackSpec, ActivityAccessibilitySpec, ActivityAssetRef[])
        BuildGeographyMapExplorer(CanonicalLessonSnapshot s)
    {
        var config = JsonSerializer.SerializeToElement(new
        {
            mapId = "vietnam_climate_regions",
            tileLicense = "CC0-1.0-TalentPrep-Vector",
            regions = new[]
            {
                new { id = "north", name = "Miền khí hậu phía Bắc", avgTempC = 23.5, annualRainfallMm = 1750, tempAmplitudeC = 12.5, summary = "Có mùa đông lạnh, biên độ nhiệt năm lớn do ảnh hưởng gió mùa Đông Bắc." },
                new { id = "central", name = "Miền khí hậu duyên hải miền Trung", avgTempC = 25.4, annualRainfallMm = 2450, tempAmplitudeC = 7.8, summary = "Mưa lệch về thu – đông do địa hình đón gió và bão." },
                new { id = "south", name = "Miền khí hậu phía Nam", avgTempC = 27.2, annualRainfallMm = 1920, tempAmplitudeC = 3.2, summary = "Cận xích đạo gió mùa, nóng quanh năm, biên độ nhiệt năm nhỏ, phân hai mùa mưa – khô rõ rệt." }
            },
            climateSeries = new[]
            {
                new { regionId = "north", station = "Hà Nội", janTempC = 16.5, julTempC = 29.0, annualRainMm = 1680 },
                new { regionId = "central", station = "Huế", janTempC = 19.7, julTempC = 29.4, annualRainMm = 2860 },
                new { regionId = "south", station = "TP. Hồ Chí Minh", janTempC = 25.8, julTempC = 27.6, annualRainMm = 1930 }
            },
            comparisonPrompt = "Dựa vào bản đồ các miền khí hậu và bảng số liệu nhiệt – ẩm, hãy chọn miền có biên độ nhiệt năm lớn nhất và miền có lượng mưa trung bình năm cao nhất.",
            answerKey = new
            {
                largestAmplitudeRegionId = "north",
                highestRainfallRegionId = "central"
            }
        });

        return (
            config,
            new ActivityInstructions(
                Title: $"Khám phá bản đồ & biểu đồ khí hậu — {s.LessonTitle}",
                Goal: s.LearningObjectives.FirstOrDefault() ?? "So sánh đặc trưng nhiệt độ, biên độ nhiệt và lượng mưa giữa các miền khí hậu Việt Nam.",
                Steps: [
                    "Chọn từng vùng trên bản đồ vector (hoặc dùng nút vùng tương ứng) để xem số liệu khí hậu chi tiết.",
                    "Đối chiếu biểu đồ nhiệt độ tháng 1 / tháng 7 và tổng lượng mưa năm giữa các trạm tiêu biểu.",
                    "Chọn câu trả lời so sánh hai miền rồi nộp bài để kiểm tra."
                ],
                Hints: [
                    "Biên độ nhiệt năm = Nhiệt độ tháng nóng nhất − Nhiệt độ tháng lạnh nhất.",
                    "Quan sát cột lượng mưa của trạm Huế ở duyên hải miền Trung."
                ]),
            new ActivityAssessmentSpec(100m, 70m, "DETERMINISTIC", 5),
            new ActivityFeedbackSpec(
                OnPass: "Chính xác! Miền Bắc có biên độ nhiệt năm lớn nhất do mùa đông lạnh, còn duyên hải miền Trung (Huế) có lượng mưa năm cao nhất.",
                OnRetry: "Hãy mở lại bảng số liệu của từng miền trên bản đồ để so sánh biên độ nhiệt (tháng 7 − tháng 1) và tổng lượng mưa năm.",
                RubricNotes: ["Xác định miền biên độ nhiệt lớn nhất: 50%", "Xác định miền lượng mưa cao nhất: 50%"]),
            new ActivityAccessibilitySpec(
                AriaLabel: "Bản đồ tương tác và so sánh biểu đồ khí hậu các miền Việt Nam",
                KeyboardMode: "Chọn từng miền bằng phím Tab/Enter; tất cả số liệu bản đồ đều hiển thị đồng thời dưới dạng bảng truy cập được.",
                ReducedMotionSafe: true,
                ScreenReaderSummary: "Bản đồ vector 3 miền khí hậu Việt Nam (CC0) kèm dữ liệu nhiệt độ và lượng mưa 3 trạm Hà Nội, Huế, TP.HCM."),
            [new ActivityAssetRef("geo-vn-climate-map", "SVG_INLINE_DATA", "CC0-1.0-TalentPrep-Vector", "TalentPrep AI (CC0)", "asset://tpai/geography/vietnam-climate-regions-v1")]
        );
    }
}
