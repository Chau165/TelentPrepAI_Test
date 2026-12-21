namespace TPAI.Module.ExamReadiness.Interactive;

/// <summary>
/// Pedagogical Activity Planner: chooses a supported interactive activity type using
/// verified Subject + Domain/Topic/Skill taxonomy and evidence constraints.
/// Never hallucinates an activity when source content is insufficient or unsupported.
/// </summary>
public static class ActivityPlanner
{
    public const int MinimumBodyCharacters = 80;

    public static ActivityPlanDecision Plan(CanonicalLessonSnapshot snapshot)
    {
        var signals = new List<string>();
        var subjectCode = ActivityTypeCatalog.NormalizeSubjectCode(snapshot.SubjectCode, snapshot.SubjectName);

        if (snapshot.BodyText.Trim().Length < MinimumBodyCharacters)
        {
            return new ActivityPlanDecision(
                Supported: false,
                ActivityType: null,
                SubjectCode: subjectCode,
                ValidationState: ActivityValidationStates.Unsupported,
                Reason: $"Nội dung bài học quá ngắn ({snapshot.BodyText.Trim().Length} ký tự < {MinimumBodyCharacters}) để dựng hoạt động tương tác có cơ sở.",
                PedagogicalSignals: signals);
        }

        if (snapshot.Skills.Count == 0 || snapshot.LearningObjectives.Count == 0)
        {
            return new ActivityPlanDecision(
                Supported: false,
                ActivityType: null,
                SubjectCode: subjectCode,
                ValidationState: ActivityValidationStates.RequiresManualReview,
                Reason: "Bài học thiếu kỹ năng chuẩn hoặc mục tiêu học tập đo lường được.",
                PedagogicalSignals: signals);
        }

        if (!ActivityTypeCatalog.SubjectCodeToDefaultActivity.TryGetValue(subjectCode, out var mappedType))
        {
            return new ActivityPlanDecision(
                Supported: false,
                ActivityType: null,
                SubjectCode: subjectCode,
                ValidationState: ActivityValidationStates.Unsupported,
                Reason: $"Môn học '{snapshot.SubjectName}' ({subjectCode}) chưa có bộ renderer và kiểm định sư phạm được phê duyệt.",
                PedagogicalSignals: signals);
        }

        var taxonomyText = $"{snapshot.DomainName} {snapshot.TopicName} {snapshot.LessonTitle} {string.Join(" ", snapshot.LearningObjectives)}".ToLowerInvariant();
        signals.Add($"subject={subjectCode}");
        signals.Add($"domain={snapshot.DomainName}");
        signals.Add($"topic={snapshot.TopicName}");
        signals.Add($"skills={snapshot.Skills.Count}");
        signals.Add($"citations={snapshot.Citations.Count}");

        // Bổ sung đánh giá độ khớp sư phạm theo mạch kiến thức/chủ đề
        var semanticFit = subjectCode switch
        {
            "MATH" => HasAny(taxonomyText, "hàm số", "đồ thị", "parabol", "bậc hai", "tọa độ", "phương trình", "quadratic", "đại số", "hình học"),
            "ENGLISH" => HasAny(taxonomyText, "grammar", "syntax", "sentence", "conditional", "tense", "dialogue", "conversation", "câu", "ngữ pháp", "giao tiếp", "tiếng anh"),
            "LITERATURE" => HasAny(taxonomyText, "đọc hiểu", "tu từ", "thơ", "văn bản", "nghị luận", "truyện", "tác phẩm", "dẫn chứng", "ngữ văn"),
            "PHYSICS" => HasAny(taxonomyText, "chuyển động", "lực", "newton", "vận tốc", "gia tốc", "cơ học", "điện", "quang", "năng lượng", "vật lý", "vật lí"),
            "CHEMISTRY" => HasAny(taxonomyText, "phản ứng", "phương trình", "cân bằng", "nguyên tử", "hóa học", "oxit", "axit", "bazơ", "muối", "tuần hoàn"),
            "BIOLOGY" => HasAny(taxonomyText, "tế bào", "cấu tạo", "giải phẫu", "chu trình", "cơ quan", "di truyền", "quang hợp", "sinh học", "hô hấp"),
            "HISTORY" => HasAny(taxonomyText, "lịch sử", "cách mạng", "niên đại", "mốc", "giai đoạn", "chiến dịch", "triều đại", "thế kỷ", "kháng chiến"),
            "GEOGRAPHY" => HasAny(taxonomyText, "địa lý", "địa lí", "bản đồ", "khí hậu", "vùng", "miền", "nhiệt độ", "lượng mưa", "dân cư", "kinh tế"),
            _ => false
        };

        if (semanticFit)
            signals.Add("taxonomy_domain_fit=HIGH");
        else
            signals.Add("taxonomy_domain_fit=BASELINE_SUBJECT_FALLBACK");

        var validationState = snapshot.RequiresSkillConfirmation || !semanticFit
            ? ActivityValidationStates.RequiresManualReview
            : ActivityValidationStates.MechanicallyValid;

        var reason = semanticFit
            ? $"Khớp mạch kiến thức '{snapshot.DomainName}' / chủ đề '{snapshot.TopicName}' cho hoạt động '{mappedType}'."
            : $"Sử dụng mẫu tương tác chuẩn '{mappedType}' cho môn {snapshot.SubjectName}; cần Quản lý học thuật kiểm duyệt độ sát mục tiêu.";

        return new ActivityPlanDecision(
            Supported: true,
            ActivityType: mappedType,
            SubjectCode: subjectCode,
            ValidationState: validationState,
            Reason: reason,
            PedagogicalSignals: signals);
    }

    private static bool HasAny(string haystack, params string[] keywords) =>
        keywords.Any(k => haystack.Contains(k, StringComparison.OrdinalIgnoreCase));
}
