using System.Text.RegularExpressions;

namespace TPAI.Module.ExamReadiness.Academic;

/// <summary>
/// Shared, verdict-independent classification across four orthogonal dimensions:
/// subject/domain, content type, provenance, and required evidence.
/// Reuses existing lesson, block, claim, and source-manifest metadata without
/// introducing a separate LLM call, database migration, or per-subject pipeline.
/// </summary>
public sealed record AcademicContentClassification(
    string Subject,
    string ContentType,
    string Provenance,
    string[] EvidenceRequirements,
    bool ContainsFactualAssertion,
    bool VerificationRequired,
    string RecommendedMethod,
    string ProvenanceHintSource,
    string ClassifierVersion = AcademicContentClassifier.Version);

public static class AcademicContentClassifier
{
    public const string Version = "1.0";

    // Provenance semantics (never imply VERIFIED).
    public const string SourceGrounded = "SOURCE_GROUNDED";
    public const string SourceDerived = "SOURCE_DERIVED";
    public const string AiEnrichment = "AI_ENRICHMENT";
    public const string PedagogicalTransition = "PEDAGOGICAL_TRANSITION";
    public const string UnknownProvenance = "UNKNOWN";

    // Content types aligned with existing block/manifest semantics.
    public const string LearningObjective = "LEARNING_OBJECTIVE";
    public const string FormulaOrExpression = "FORMULA_OR_EXPRESSION";
    public const string WorkedExample = "WORKED_EXAMPLE";
    public const string PracticeExercise = "PRACTICE_EXERCISE";
    public const string QuestionAnswer = "QUESTION_ANSWER";
    public const string ContextualInference = "CONTEXTUAL_INFERENCE";
    public const string ExplanationOrInterpretation = "EXPLANATION_OR_INTERPRETATION";
    public const string PedagogicalTransitionType = "PEDAGOGICAL_TRANSITION";
    public const string DiagramOrVisual = "DIAGRAM_OR_VISUAL";
    public const string AcademicFactOrDefinition = "ACADEMIC_FACT_OR_DEFINITION";

    // Evidence requirement codes.
    public const string DirectSourceEvidence = "DIRECT_SOURCE_EVIDENCE";
    public const string ValidDerivationOrCalculation = "VALID_DERIVATION_OR_CALCULATION";
    public const string ContextualInferenceWithEvidence = "CONTEXTUAL_INFERENCE_WITH_EVIDENCE";
    public const string AcademicCorrectnessAndApplicability = "ACADEMIC_CORRECTNESS_AND_APPLICABILITY";
    public const string StructuralOrPedagogicalConsistency = "STRUCTURAL_OR_PEDAGOGICAL_CONSISTENCY";
    public const string HumanAcademicJudgment = "HUMAN_ACADEMIC_JUDGMENT";

    private static readonly Regex FactualAssertionRegex = new(
        @"(?i)(?:=|\u2260|\u2265|\u2264|\u00d7|\u00f7|\\frac|\\sqrt|\\Delta|\\begin\{cases\}|\b\d+(?:[.,]\d+)?\s*(?:kwh|kw|w|j|v|a|ohm|\u03a9|kg|g|mol|hz|pa|\u00b0c|m|cm|mm|km|s|h|gi\u1edd|gi\u00e2y|ph\u00fat|\u0111\u1ed3ng)\b|\b(?:l\u00e0\s+(?:ph\u01b0\u01a1ng\s+tr\u00ecnh|c\u00f4ng\s+th\u1ee9c|\u0111\u1ecbnh\s+lu\u1eadt|ph\u1ea3n\s+\u1ee9ng|axit|baz\u01a1|mu\u1ed1i|t\u1ebf\s+b\u00e0o)|v\u00ec\s+v\u1eady|suy\s+ra|b\u1edfi\s+v\u00ec|do\s+\u0111\u00f3|c\u00f3\s+nghi\u1ec7m|is\s+defined\s+as|equals|therefore|because\s+of|always\s+has)\b)",
        RegexOptions.Compiled);

    private static readonly Regex TransitionFramingRegex = new(
        @"(?i)^\s*(?:sau\s+(?:khi|ph\u1ea7n|v\u00ed\s+d\u1ee5)|t\u1eeb\s+(?:ph\u1ea7n|quy\s+t\u1eafc|nh\u1eefng)|ti\u1ebfp\s+theo|c\u00e1c\s+(?:th\u1ebb|c\u00e2u\s+h\u1ecfi|b\u00e0i\s+t\u1eadp)\s+(?:ti\u1ebfp\s+theo|ng\u1eafn)|b\u01b0\u1edbc\s+ti\u1ebfp|after\s+(?:completing|the|this)|next\s*,|following\s+this|the\s+next\s+(?:cards|questions|section|activity)|let['\u2019]s\s+(?:move|review|continue))",
        RegexOptions.Compiled);

    private static readonly Regex IllustrativeExampleRegex = new(
        @"(?i)(?:^\s*v\u00ed\s+d\u1ee5\s*:|^\s*example\s*:|\bv\u00ed\s+d\u1ee5\s+minh\s+h\u1ecda\b|\bgi\u1ea3\s+\u0111\u1ecbnh\s+\u0111\u1ec3\s+luy\u1ec7n\b|\bpractice\s+example\b|\bself-contained\s+example\b)",
        RegexOptions.Compiled);

    private static readonly Regex WorkedExampleRegex = new(
        @"(?i)(?:\bv\u00ed\s+d\u1ee5\s*\d*\s*[:\u2014–-]|\bworked\s+example\b|\bl\u1eddi\s+gi\u1ea3i\s+m\u1eabu\b|\bgi\u1ea3i\s*:\s*)",
        RegexOptions.Compiled);

    private static readonly Regex FormulaRegex = new(
        @"(?i)(?:\\begin\{|\\frac|\\sqrt|\\Delta|[A-Za-z\u0394]\s*=\s*[-+0-9A-Za-z\u00b2\u00b3\u2081\u2082\u00d7\u00f7*/(]|\u00b2|\u00b3|\u2265|\u2264|\u2260|->|\u2192)",
        RegexOptions.Compiled);

    private static readonly Regex ContextualInferenceRegex = new(
        @"(?i)(?:\bsuy\s+lu\u1eadn\b|\bng\u1ee5\s+\u00fd\b|\bc\u00e1ch\s+hi\u1ec3u\b|\bl\u1eddi\s+k\u1ec3\b|\bl\u1eddi\s+nh\u00e2n\s+v\u1eadt\b|\binfer(?:ence|red)?\b|\bimplied\b|\bauthor['\u2019]s\s+intent\b|\bcontextual\b)",
        RegexOptions.Compiled);

    public static string NormalizeSubject(string? rawSubject)
    {
        var trimmed = (rawSubject ?? "").Trim();
        if (trimmed.Length == 0) return "GENERAL";
        var lower = trimmed.ToLowerInvariant();
        if (lower.Contains("to\u00e1n") || lower.Contains("math")) return "Mathematics";
        if (lower.Contains("ng\u1eef v\u0103n") || lower.Contains("v\u0103n h\u1ecdc") || lower.Contains("literature")) return "Literature";
        if (lower.Contains("ti\u1ebfng anh") || lower.Contains("english")) return "English";
        if (lower.Contains("v\u1eadt l\u00fd") || lower.Contains("v\u1eadt l\u00ed") || lower.Contains("physics")) return "Physics";
        if (lower.Contains("h\u00f3a h\u1ecdc") || lower.Contains("ho\u00e1 h\u1ecdc") || lower.Contains("chemistry")) return "Chemistry";
        if (lower.Contains("sinh h\u1ecdc") || lower.Contains("biology")) return "Biology";
        if (lower.Contains("l\u1ecbch s\u1eed") || lower.Contains("history")) return "History";
        if (lower.Contains("\u0111\u1ecba l\u00fd") || lower.Contains("\u0111\u1ecba l\u00ed") || lower.Contains("geography")) return "Geography";
        return trimmed;
    }

    private static string LessonSubject(BlueprintLesson lesson)
    {
        var domain = NormalizeSubject(lesson.Domain);
        var topic = NormalizeSubject(lesson.Topic);
        static bool IsKnownSubject(string subject) => subject is
            "Mathematics" or "Literature" or "English" or "Physics" or "Chemistry" or
            "Biology" or "History" or "Geography";
        if (IsKnownSubject(domain)) return domain;
        if (IsKnownSubject(topic)) return topic;
        return domain != "GENERAL" ? domain : topic;
    }

    /// <summary>
    /// Classifies a lesson block/claim strictly from structural metadata and content.
    /// Deliberately ignores MachineResult, MachineOutcome, and ReviewerDecision.
    /// </summary>
    public static AcademicContentClassification Classify(
        BlueprintLesson lesson,
        LessonBlock? block,
        BlueprintClaimEvidence? claim = null)
    {
        var subject = LessonSubject(lesson);
        var text = (claim?.ClaimText ?? block?.EditedText ?? block?.Text ?? "").Trim();
        var blockType = (block?.Type ?? "").Trim().ToLowerInvariant();
        var hasFactual = FactualAssertionRegex.IsMatch(text);
        var contentType = DetermineContentType(blockType, text, hasFactual, block);
        var (provenance, hintSource) = DetermineProvenance(block, claim, text, contentType, hasFactual);
        var requirements = DetermineEvidenceRequirements(subject, contentType, provenance, hasFactual);
        var verificationRequired = true; // Never silently exempt content from verification.
        var method = DetermineRecommendedMethod(contentType, provenance, hasFactual);
        return new AcademicContentClassification(
            Subject: subject,
            ContentType: contentType,
            Provenance: provenance,
            EvidenceRequirements: requirements,
            ContainsFactualAssertion: hasFactual,
            VerificationRequired: verificationRequired,
            RecommendedMethod: method,
            ProvenanceHintSource: hintSource);
    }

    /// <summary>Classifies a source manifest obligation for coverage verification.</summary>
    public static AcademicContentClassification ClassifyObligation(BlueprintLesson lesson, SourceManifestItem item)
    {
        var subject = LessonSubject(lesson);
        var text = (item.RawText ?? "").Trim();
        var hasFactual = FactualAssertionRegex.IsMatch(text);
        var contentType = (item.ContentType ?? "").ToUpperInvariant() switch
        {
            "OBJECTIVE" => LearningObjective,
            "EQUATION" => FormulaOrExpression,
            "EXAMPLE" => WorkedExample,
            "EXERCISE" => PracticeExercise,
            "ANSWER" => QuestionAnswer,
            "FIGURE" => DiagramOrVisual,
            _ => AcademicFactOrDefinition
        };
        var requirements = new List<string> { DirectSourceEvidence, AcademicCorrectnessAndApplicability };
        if (contentType is FormulaOrExpression or WorkedExample or PracticeExercise)
            requirements.Add(ValidDerivationOrCalculation);
        return new AcademicContentClassification(
            Subject: subject,
            ContentType: contentType,
            Provenance: SourceGrounded,
            EvidenceRequirements: requirements.Distinct(StringComparer.Ordinal).ToArray(),
            ContainsFactualAssertion: hasFactual || contentType is not LearningObjective,
            VerificationRequired: true,
            RecommendedMethod: "SOURCE_COVERAGE_VERIFIER",
            ProvenanceHintSource: "SOURCE_MANIFEST");
    }

    private static string DetermineContentType(string blockType, string text, bool hasFactual, LessonBlock? block)
    {
        if (blockType == "figure") return DiagramOrVisual;
        if (blockType is "quiz" or "flash_cards" or "interactive") return QuestionAnswer;
        if (blockType == "bridge" || (text.Length > 0 && text.Length <= 280 && TransitionFramingRegex.IsMatch(text) && !hasFactual))
            return PedagogicalTransitionType;
        if (WorkedExampleRegex.IsMatch(text)) return WorkedExample;
        if (Regex.IsMatch(text, @"(?i)(?:^\s*m\u1ee5c\s+ti\u00eau\b|\blearning\s+objective\b)")) return LearningObjective;
        if (Regex.IsMatch(text, @"(?i)(?:^\s*b\u00e0i(?:\s+t\u1eadp)?\s+[a-z0-9]+\b|\bpractice\s+exercise\b|\bchoose\s+the\s+correct\b|\brewrite\s+without\b)"))
            return PracticeExercise;
        if (ContextualInferenceRegex.IsMatch(text)) return ContextualInference;
        if (FormulaRegex.IsMatch(text)) return FormulaOrExpression;
        if (blockType == "callout" || (block?.Payload.ValueKind == System.Text.Json.JsonValueKind.Object && block.Payload.TryGetProperty("explanation", out _)))
            return ExplanationOrInterpretation;
        return AcademicFactOrDefinition;
    }

    private static (string Provenance, string HintSource) DetermineProvenance(
        LessonBlock? block, BlueprintClaimEvidence? claim, string text, string contentType, bool hasFactual)
    {
        // Purely organizational transition without factual assertions.
        if (contentType == PedagogicalTransitionType && !hasFactual)
            return (PedagogicalTransition, "CONTENT_HEURISTIC");

        // Explicit block-level provenance from DeepTutor / ingestion pipeline (preferred over heuristic).
        if (block?.Payload.ValueKind == System.Text.Json.JsonValueKind.Object)
        {
            var payload = block.Payload;
            if (payload.TryGetProperty("provenance", out var prov) && prov.ValueKind == System.Text.Json.JsonValueKind.Object &&
                prov.TryGetProperty("origin", out var originEl) && originEl.ValueKind == System.Text.Json.JsonValueKind.String)
            {
                var mapped = MapExplicitOrigin(originEl.GetString());
                if (mapped is not null) return (mapped, "BLOCK_PROVENANCE");
            }
            if (payload.TryGetProperty("questions", out var qs) && qs.ValueKind == System.Text.Json.JsonValueKind.Array)
            {
                var origins = qs.EnumerateArray()
                    .Where(q => q.ValueKind == System.Text.Json.JsonValueKind.Object &&
                        q.TryGetProperty("provenance", out var qp) && qp.ValueKind == System.Text.Json.JsonValueKind.Object &&
                        qp.TryGetProperty("origin", out var qo) && qo.ValueKind == System.Text.Json.JsonValueKind.String)
                    .Select(q => MapExplicitOrigin(q.GetProperty("provenance").GetProperty("origin").GetString()))
                    .Where(o => o is not null)
                    .Distinct(StringComparer.Ordinal)
                    .ToArray();
                if (origins.Length == 1) return (origins[0]!, "BLOCK_PROVENANCE");
                if (origins.Contains(AiEnrichment, StringComparer.Ordinal)) return (AiEnrichment, "BLOCK_PROVENANCE");
                if (origins.Length > 1) return (UnknownProvenance, "BLOCK_PROVENANCE");
            }
        }

        // Fallback to claim.Origin ONLY when non-empty and not legacy default/unverified ambiguity.
        if (claim is not null && !string.IsNullOrWhiteSpace(claim.Origin))
        {
            var mapped = MapExplicitOrigin(claim.Origin);
            if (mapped is not null)
            {
                // Keep illustrative practice examples marked AI_ENRICHMENT when they explicitly
                // frame invented practice numbers rather than claiming verbatim source text.
                if (mapped == SourceDerived && IllustrativeExampleRegex.IsMatch(text))
                    return (AiEnrichment, "CONTENT_HEURISTIC");
                return (mapped, "CLAIM_ORIGIN");
            }
        }

        if (IllustrativeExampleRegex.IsMatch(text))
            return (AiEnrichment, "CONTENT_HEURISTIC");

        if (block?.SourceAnchors.Any(a => LessonBlock.Field(a, "origin") == "SOURCE_EXACT") == true)
            return (SourceGrounded, "BLOCK_PROVENANCE");

        return (UnknownProvenance, "LEGACY_MISSING");
    }

    private static string? MapExplicitOrigin(string? raw) => (raw ?? "").Trim().ToUpperInvariant() switch
    {
        "SOURCE_EXACT" or "SOURCE_PARAPHRASED" or "SOURCE_GROUNDED" => SourceGrounded,
        "SOURCE_DERIVED" or "SOURCE_ADAPTED" => SourceDerived,
        "AI_ADDED" or "AI_ENRICHMENT" => AiEnrichment,
        "PEDAGOGICAL_TRANSITION" => PedagogicalTransition,
        _ => null
    };

    private static string[] DetermineEvidenceRequirements(
        string subject, string contentType, string provenance, bool hasFactual)
    {
        var reqs = new List<string>();
        if (contentType == PedagogicalTransitionType && !hasFactual)
        {
            reqs.Add(StructuralOrPedagogicalConsistency);
            return reqs.ToArray();
        }
        if (contentType == DiagramOrVisual)
        {
            reqs.Add(AcademicCorrectnessAndApplicability);
            reqs.Add(DirectSourceEvidence);
            reqs.Add(HumanAcademicJudgment);
            return reqs.ToArray();
        }
        if (provenance is SourceGrounded or UnknownProvenance)
            reqs.Add(DirectSourceEvidence);
        if (provenance is SourceDerived or AiEnrichment || contentType is FormulaOrExpression or WorkedExample or PracticeExercise)
            reqs.Add(ValidDerivationOrCalculation);
        if (contentType == ContextualInference || (subject == "Literature" && contentType == ExplanationOrInterpretation))
        {
            reqs.Add(ContextualInferenceWithEvidence);
            reqs.Add(DirectSourceEvidence);
        }
        if (hasFactual || provenance is AiEnrichment or UnknownProvenance)
            reqs.Add(AcademicCorrectnessAndApplicability);
        if (TransitionFramingRegex.IsMatch(contentType))
            reqs.Add(StructuralOrPedagogicalConsistency);
        if (contentType == ContextualInference && provenance == UnknownProvenance)
            reqs.Add(HumanAcademicJudgment);
        if (reqs.Count == 0)
            reqs.Add(DirectSourceEvidence);
        return reqs.Distinct(StringComparer.Ordinal).ToArray();
    }

    private static string DetermineRecommendedMethod(string contentType, string provenance, bool hasFactual)
    {
        if (contentType == PedagogicalTransitionType && !hasFactual) return "STRUCTURAL_OUTLINE_CHECK";
        if (contentType == DiagramOrVisual) return "DIAGRAM_SYNTAX_AND_LOGIC_CHECK";
        if (contentType == ContextualInference) return "CLAIM_VERIFIER_CONTEXTUAL_INFERENCE";
        if (provenance is SourceDerived or AiEnrichment || contentType is FormulaOrExpression or WorkedExample)
            return "CLAIM_VERIFIER_WITH_DERIVATION";
        return "CLAIM_VERIFIER_WITH_SOURCE";
    }
}
