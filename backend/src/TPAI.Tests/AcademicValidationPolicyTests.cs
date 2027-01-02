using System.Net;
using System.Text;
using System.Text.Json;
using TPAI.Module.ExamReadiness.Academic;
using Xunit;

namespace TPAI.Tests;

public sealed class AcademicValidationPolicyTests
{
    private static (BlueprintLesson Lesson, SourceManifestItem Item) Fixture(
        string domain = "Giáo dục ngôn ngữ",
        string topic = "Đọc hiểu tiếng Anh lớp 9",
        string claim = "On weekends the garden opens at eight in the morning.",
        string source = "The garden opens at 8:00 a.m. on weekends. Minh went home because he had a music lesson.")
    {
        var block = new LessonBlock("policy-block", "text", "ready", "",
            JsonSerializer.SerializeToElement(new { body = claim }), [], claim, null);
        var lesson = new BlueprintLesson(Guid.NewGuid(), domain, topic, "Reading",
            "Identify the opening time using the passage.", [], "Reading", "Passage", claim, false,
            Guid.NewGuid(), "source.pdf", new string('a', 64), "policy-book", "policy-page", "p1")
        {
            Blocks = [block]
        };
        var manifest = SourceCoverageManifest.BuildFromPages([source], lesson.Hash,
            sourceId: lesson.SourceId.ToString("D"), bookId: lesson.Book);
        return (lesson with { SourceManifest = manifest, SourceCoverageManifestHash = manifest.ManifestHash },
            Assert.Single(manifest.Items));
    }

    private static BlueprintClaimEvidence Supported(BlueprintLesson lesson, SourceManifestItem item,
        string verifier = "fixture") =>
        AcademicAutoValidator.Apply(lesson, Assert.Single(BlueprintBook.ClaimsForReview(lesson)),
            lesson.Blocks[0],
            new("supported", "SOURCE_PARAPHRASED", "The opening time and weekend scope agree.",
                [new(item.ItemId, item.PdfPage, item.RawText)]), verifier);

    private static (BlueprintLesson Lesson, SourceManifestItem Item) AnswerKeyFixture(string text)
    {
        const string answers = "E1: Six. E2: 8:00 a.m. E3: Because he had a music lesson. E4: watered. E5: Six tomato seedlings were planted by them.";
        var (lesson, _) = Fixture("Tiếng Anh", "Reading", text, answers);
        var manifest = SourceCoverageManifest.BuildFromLines(
            [new SourceExtractedLine(1, "Answer key"), new SourceExtractedLine(1, answers)],
            1, lesson.Hash, lesson.SourceId.ToString("D"), lesson.Book);
        var item = Assert.Single(manifest.Items, i => i.ContentType == "ANSWER");
        lesson = lesson with { SourceManifest = manifest, SourceCoverageManifestHash = manifest.ManifestHash };
        var claim = AcademicAutoValidator.Apply(lesson, Assert.Single(BlueprintBook.ClaimsForReview(lesson)),
            lesson.Blocks[0], new("supported", "SOURCE_PARAPHRASED", "Fixture candidate is eligible.",
                [new(item.ItemId, item.PdfPage, item.RawText)]), "fixture");
        return (lesson with { ClaimEvidence = [claim] }, item);
    }

    [Fact]
    public async Task Verifier_consumes_subject_and_evidence_policy_in_system_message()
    {
        var (lesson, item) = Fixture();
        var provider = new FixtureProvider(new("insufficient", "SOURCE_PARAPHRASED",
            "The selected passage is not sufficient to establish the entire claim.", [new(item.ItemId, item.PdfPage)]));
        var keyName = "TPAI_PHASEC_FIXTURE_" + Guid.NewGuid().ToString("N");
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider, new()
            {
                BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName
            });
            var result = Assert.Single(await validator.ValidateAsync([lesson], CancellationToken.None, verifyCoverage: false));
            Assert.Equal("INCONCLUSIVE", Assert.Single(result.ClaimEvidence).MachineResult);
            using var request = JsonDocument.Parse(Assert.Single(provider.Requests));
            var messages = request.RootElement.GetProperty("messages").EnumerateArray().ToArray();
            var system = string.Join("\n", messages.Where(m => m.GetProperty("role").GetString() == "system")
                .Select(m => m.GetProperty("content").GetString()));
            using var input = JsonDocument.Parse(messages.Last().GetProperty("content").GetString()!);
            Assert.Equal("English", input.RootElement.GetProperty("contentClassification").GetProperty("subject").GetString());
            Assert.Equal(lesson.Objective, input.RootElement.GetProperty("learningObjective").GetString());
            Assert.Contains("PHASE_C_ACADEMIC_POLICY", system);
            Assert.Contains("Subject focus: English", system);
            Assert.Contains("classification is only a hint", system);
            Assert.Contains("factual assertions", system);
            Assert.Contains("evidence-binding contract", system);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public void Legacy_semantic_verdict_is_stale_and_blocked_but_original_record_is_preserved()
    {
        var (lesson, item) = Fixture();
        var claim = Supported(lesson, item) with { MachineVerifierVersion = AcademicAutoValidator.Version + "/old-model" };
        claim = claim with { MachineContentHash = AcademicAutoValidator.RecordHash(claim) };
        lesson = lesson with { ClaimEvidence = [claim] };
        Assert.True(AcademicAutoValidator.BoundTo(lesson, lesson.Blocks[0], claim));
        Assert.False(AcademicAutoValidator.ValidRecord(claim));

        var projected = Assert.Single(BlueprintBook.ClaimsForReview(lesson));
        Assert.Equal("INCONCLUSIVE", projected.MachineResult);
        Assert.Equal("BLOCKED", projected.AcademicGateStatus);
        Assert.Throws<AcademicValidationException>(() => BlueprintPublicationPolicy.ValidateClaimForPublication(projected));
        var review = BlueprintReviewPolicy.Build([lesson], null, "", null, 2027);
        Assert.Contains(review.Exceptions, exception => exception.Kind == "CLAIM" && exception.BlockId == claim.BlockId);
        Assert.False(review.CanApprove);
        Assert.False(review.CanPublish);
        Assert.Equal("VERIFIED", Assert.Single(lesson.ClaimEvidence).MachineResult);
        Assert.Equal(claim.MachineContentHash, Assert.Single(lesson.ClaimEvidence).MachineContentHash);

        var validator = new AcademicAutoValidator(new FixtureProvider(null),
            new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture" });
        Assert.True(validator.HasStaleClaimContext([lesson]));
    }

    [Fact]
    public void Legacy_contradiction_remains_blocking_and_is_eligible_for_policy_revalidation()
    {
        var (lesson, item) = Fixture();
        var claim = AcademicAutoValidator.Apply(lesson, Assert.Single(BlueprintBook.ClaimsForReview(lesson)),
            lesson.Blocks[0], new("contradicted", "SOURCE_PARAPHRASED", "The source conflicts with this fixture.",
                [new(item.ItemId, item.PdfPage, item.RawText)]), "old-model");
        claim = claim with { MachineVerifierVersion = AcademicAutoValidator.Version + "/old-model" };
        claim = claim with { MachineContentHash = AcademicAutoValidator.RecordHash(claim) };
        lesson = lesson with { ClaimEvidence = [claim] };
        var projected = Assert.Single(BlueprintBook.ClaimsForReview(lesson));
        Assert.Equal("INCORRECT", projected.MachineResult);
        Assert.Equal("BLOCKED", projected.AcademicGateStatus);
        var validator = new AcademicAutoValidator(new FixtureProvider(null),
            new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture" });
        Assert.True(validator.HasStaleClaimContext([lesson]));
        Assert.Equal("INCORRECT", Assert.Single(lesson.ClaimEvidence).MachineResult);
    }

    [Fact]
    public void Compatible_policy_result_is_reused_but_changed_context_becomes_stale()
    {
        var (lesson, item) = Fixture();
        var claim = Supported(lesson, item);
        lesson = lesson with { ClaimEvidence = [claim] };
        var validator = new AcademicAutoValidator(new FixtureProvider(null),
            new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture" });
        Assert.True(AcademicAutoValidator.ValidRecord(claim));
        Assert.Equal("VERIFIED", Assert.Single(BlueprintBook.ClaimsForReview(lesson)).AcademicGateStatus);
        Assert.False(validator.HasStaleClaimContext([lesson]));

        var changed = lesson with { Objective = "Evaluate whether a physical calculation has valid units." };
        var projected = Assert.Single(BlueprintBook.ClaimsForReview(changed));
        Assert.Equal("INCONCLUSIVE", projected.MachineResult);
        Assert.Equal("BLOCKED", projected.AcademicGateStatus);
        Assert.Throws<AcademicValidationException>(() => BlueprintPublicationPolicy.ValidateClaimForPublication(projected));
        Assert.True(validator.HasStaleClaimContext([changed]));
        Assert.Equal("VERIFIED", Assert.Single(changed.ClaimEvidence).MachineResult);
    }

    [Theory]
    [InlineData("/phase-c-policy-1/")]
    [InlineData("/phase-c-policy-2/")]
    public void Previous_phase_c_policy_cache_is_preserved_as_history_but_not_reused(string oldMarker)
    {
        var (lesson, item) = Fixture();
        var historical = Supported(lesson, item);
        historical = historical with
        {
            MachineVerifierVersion = historical.MachineVerifierVersion.Replace(
                "/phase-c-policy-3/", oldMarker, StringComparison.Ordinal)
        };
        historical = historical with { MachineContentHash = AcademicAutoValidator.RecordHash(historical) };
        lesson = lesson with { ClaimEvidence = [historical] };

        Assert.False(AcademicAutoValidator.ClaimPolicyCompatible(lesson, lesson.Blocks[0], historical));
        Assert.Equal("INCONCLUSIVE", Assert.Single(BlueprintBook.ClaimsForReview(lesson)).MachineResult);
        Assert.Equal("VERIFIED", Assert.Single(lesson.ClaimEvidence).MachineResult);
    }

    [Fact]
    public async Task Compatible_cached_claim_does_not_dispatch_again()
    {
        var (lesson, item) = Fixture();
        var claim = Supported(lesson, item);
        lesson = lesson with { ClaimEvidence = [claim] };
        var provider = new FixtureProvider(null);
        var validator = new AcademicAutoValidator(provider,
            new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture" });
        var result = Assert.Single(await validator.ValidateAsync([lesson], CancellationToken.None, verifyCoverage: false));
        Assert.Empty(provider.Requests);
        Assert.Equal(claim.MachineContentHash, Assert.Single(result.ClaimEvidence).MachineContentHash);
        Assert.Equal("VERIFIED", Assert.Single(BlueprintBook.ClaimsForReview(result)).AcademicGateStatus);
    }

    [Fact]
    public async Task Untrusted_transition_label_does_not_exempt_a_factual_formula()
    {
        const string text = "Sau phần luyện tập, hãy nhớ 2 kW × 3 giờ = 6 J.";
        var (lesson, item) = Fixture("Vật lí", "Điện năng", text,
            "Điện năng E = P × t; P bằng kilowatt và t bằng giờ thì E tính bằng kWh.");
        var block = lesson.Blocks[0] with
        {
            Payload = JsonSerializer.SerializeToElement(new
            {
                body = text,
                provenance = new { origin = "PEDAGOGICAL_TRANSITION" }
            })
        };
        lesson = lesson with { Blocks = [block] };
        var provider = new FixtureProvider(new("contradicted", "SOURCE_DERIVED",
            "The stated unit is incorrect.", [new(item.ItemId, item.PdfPage)]));
        var keyName = "TPAI_PHASEC_FIXTURE_" + Guid.NewGuid().ToString("N");
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider, new()
            {
                BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName
            });
            var result = Assert.Single(await validator.ValidateAsync([lesson], CancellationToken.None, verifyCoverage: false));
            Assert.Equal("INCORRECT", Assert.Single(result.ClaimEvidence).MachineResult);
            using var request = JsonDocument.Parse(Assert.Single(provider.Requests));
            var messages = request.RootElement.GetProperty("messages");
            Assert.Contains("never exempts factual assertions", messages[0].GetProperty("content").GetString());
            using var input = JsonDocument.Parse(messages[messages.GetArrayLength() - 1].GetProperty("content").GetString()!);
            Assert.Equal("PEDAGOGICAL_TRANSITION",
                input.RootElement.GetProperty("contentClassification").GetProperty("provenance").GetString());
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public void Changed_retrieved_source_context_invalidates_verdict_even_if_short_quote_still_matches()
    {
        var (lesson, item) = Fixture();
        var claim = AcademicAutoValidator.Apply(lesson, Assert.Single(BlueprintBook.ClaimsForReview(lesson)),
            lesson.Blocks[0], new("supported", "SOURCE_PARAPHRASED", "Fixture judgment.",
                [new(item.ItemId, item.PdfPage, "The garden opens")]), "fixture");
        var manifest = JsonSerializer.Deserialize<SourceCoverageManifest>(JsonSerializer.Serialize(lesson.SourceManifest))!;
        manifest.Items = [item with { RawText = item.RawText + " Additional contextual qualification." }];
        var changed = lesson with { SourceManifest = manifest, ClaimEvidence = [claim] };

        Assert.True(AcademicAutoValidator.BoundTo(changed, changed.Blocks[0], claim));
        var projected = Assert.Single(BlueprintBook.ClaimsForReview(changed));
        Assert.Equal("INCONCLUSIVE", projected.MachineResult);
        Assert.Equal("BLOCKED", projected.AcademicGateStatus);
    }

    [Fact]
    public void Changed_structural_context_used_in_request_invalidates_the_cached_claim()
    {
        var (lesson, item) = Fixture();
        var target = lesson.Blocks[0] with
        {
            Payload = JsonSerializer.SerializeToElement(new
            {
                body = lesson.Blocks[0].Text,
                bridge_text = "Next, review the following section."
            })
        };
        var before = new LessonBlock("before", "text", "ready", "Before",
            JsonSerializer.SerializeToElement(new { body = "Previous activity." }), [], "Previous activity.", null);
        var after = new LessonBlock("after", "text", "ready", "After",
            JsonSerializer.SerializeToElement(new { body = "Following activity." }), [], "Following activity.", null);
        lesson = lesson with { Blocks = [before, target, after] };
        var context = AcademicAutoValidator.BuildInternalBookContext(lesson, 1, target);
        Assert.Equal(2, context.Length);
        var verdict = new AcademicAutoValidator.Verdict("supported", "SOURCE_PARAPHRASED",
            "Fixture judgment with structural context.", [new(item.ItemId, item.PdfPage, item.RawText)])
        {
            InternalEvidence = [new(context[0].Reference)]
        };
        var claim = AcademicAutoValidator.ApplyWithInternalContext(lesson,
            BlueprintBook.ClaimsForReview(lesson).Single(c => c.BlockId == target.Id), target, verdict, "fixture", context);
        var changed = lesson with { Blocks = [before, target, after with { Title = "Different subsequent activity" }], ClaimEvidence = [claim] };
        Assert.True(AcademicAutoValidator.BoundTo(changed, target, claim));
        Assert.Equal("INCONCLUSIVE",
            BlueprintBook.ClaimsForReview(changed).Single(c => c.BlockId == target.Id).MachineResult);
    }

    [Fact]
    public void Supported_bridge_is_blocked_when_its_next_figure_is_actually_before_the_current_block()
    {
        const string claim = "“Yesterday” cho biết hành động đã xảy ra trong quá khứ. Động từ có quy tắc “water” thêm “-ed” thành “watered”; hãy dùng dạng này trong câu.";
        const string bridge = "Các động từ có quy tắc thêm “-ed” để diễn tả hành động đã kết thúc trong quá khứ. Sơ đồ thời gian tiếp theo giúp xác định vì sao câu cần dùng dạng quá khứ.";
        var (lesson, item) = Fixture("Tiếng Anh", "Past simple", claim,
            "Choose the correct verb: Yesterday, Hoa (water / watered) the plants.");
        var precedingFigure = new LessonBlock("preceding-figure", "figure", "ready", "Timeline",
            JsonSerializer.SerializeToElement(new { description = "Yesterday and the completed action." }), [],
            "Timeline figure", null);
        var current = new LessonBlock("current-callout", "callout", "ready", "",
            JsonSerializer.SerializeToElement(new { body = claim, bridge_text = bridge }), [], claim, null);
        var followingActivity = new LessonBlock("following-interactive", "interactive", "ready", "",
            JsonSerializer.SerializeToElement(new { prompt = "Practice the past tense." }), [],
            "Practice the past tense.", null);
        lesson = lesson with { Blocks = [precedingFigure, current, followingActivity] };
        var context = AcademicAutoValidator.BuildInternalBookContext(lesson, 1, current);
        var supported = new AcademicAutoValidator.Verdict("supported", "SOURCE_DERIVED", "The grammar is correct.",
            [new(item.ItemId, item.PdfPage, item.RawText)]);

        var actual = AcademicAutoValidator.ConstrainSupportedBridgeVerdict(lesson, 1, current, supported, context);

        Assert.Equal("partial", actual.Outcome);
        Assert.Contains("next", actual.Rationale, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(context.Length, actual.InternalEvidence!.Length);
    }

    [Fact]
    public void Supported_bridge_remains_valid_when_the_promised_figure_follows_the_current_block()
    {
        const string claim = "“Yesterday” cho biết hành động đã xảy ra trong quá khứ. Động từ có quy tắc “water” thêm “-ed” thành “watered”; hãy dùng dạng này trong câu.";
        const string bridge = "Các động từ có quy tắc thêm “-ed” để diễn tả hành động đã kết thúc trong quá khứ. Sơ đồ thời gian tiếp theo giúp xác định vì sao câu cần dùng dạng quá khứ.";
        var (lesson, item) = Fixture("Tiếng Anh", "Past simple", claim,
            "Choose the correct verb: Yesterday, Hoa (water / watered) the plants.");
        var current = new LessonBlock("current-callout", "callout", "ready", "",
            JsonSerializer.SerializeToElement(new { body = claim, bridge_text = bridge }), [], claim, null);
        var followingFigure = new LessonBlock("following-figure", "figure", "ready", "Timeline",
            JsonSerializer.SerializeToElement(new { description = "Yesterday and the completed action." }), [],
            "Timeline figure", null);
        lesson = lesson with { Blocks = [current, followingFigure] };
        var context = AcademicAutoValidator.BuildInternalBookContext(lesson, 0, current);
        var supported = new AcademicAutoValidator.Verdict("supported", "SOURCE_DERIVED", "The grammar and bridge are correct.",
            [new(item.ItemId, item.PdfPage, item.RawText)]);

        var actual = AcademicAutoValidator.ConstrainSupportedBridgeVerdict(lesson, 0, current, supported, context);

        Assert.Equal("supported", actual.Outcome);
    }

    [Fact]
    public void Supported_bridge_is_blocked_when_it_promises_spelling_changes_not_taught_by_the_block()
    {
        const string claim = "Ôn cách dùng -ed và những thay đổi chính tả khi chia động từ có quy tắc ở quá khứ đơn.";
        const string bridge = "Sau phần luyện tập, hãy rà soát nhanh cách thêm đuôi “-ed” và những thay đổi chính tả khi chia động từ có quy tắc ở quá khứ đơn.";
        var (lesson, item) = Fixture("Tiếng Anh", "Past simple", claim,
            "Choose the correct verb: Yesterday, Hoa (water / watered) the plants.");
        var current = new LessonBlock("current-cards", "flash_cards", "ready", "",
            JsonSerializer.SerializeToElement(new
            {
                bridge_text = bridge,
                cards = new[]
                {
                    new { front = "Trong câu “Yesterday, I ___ the plants.”, chọn dạng đúng của động từ “water”.", back = "watered", hint = "Thêm -ed." },
                    new { front = "Vì sao dùng “watered” trong câu có “Yesterday”?", back = "“Water” là động từ có quy tắc nên chuyển thành “watered”.", hint = "Xét thời điểm." },
                    new { front = "Đổi “I water the plants” thành câu kể về hôm qua.", back = "I watered the plants yesterday.", hint = "Dùng quá khứ đơn." }
                }
            }), [], claim, null);
        lesson = lesson with { Blocks = [current] };
        var context = AcademicAutoValidator.BuildInternalBookContext(lesson, 0, current);
        var supported = new AcademicAutoValidator.Verdict("supported", "SOURCE_DERIVED", "The examples are correct.",
            [new(item.ItemId, item.PdfPage, item.RawText)]);

        var actual = AcademicAutoValidator.ConstrainSupportedBridgeVerdict(lesson, 0, current, supported, context);

        Assert.Equal("partial", actual.Outcome);
        Assert.Contains("spelling", actual.Rationale, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Supported_bridge_remains_valid_when_spelling_changes_are_taught()
    {
        const string claim = "Regular past-tense spelling changes: study becomes studied, and stop becomes stopped.";
        const string bridge = "Review spelling changes for regular past-tense verbs.";
        var (lesson, item) = Fixture("Tiếng Anh", "Past simple", claim,
            "Regular past-tense forms use -ed.");
        var current = new LessonBlock("current-cards", "flash_cards", "ready", "",
            JsonSerializer.SerializeToElement(new
            {
                bridge_text = bridge,
                cards = new[]
                {
                    new { front = "study", back = "studied" },
                    new { front = "stop", back = "stopped" }
                }
            }), [], claim, null);
        lesson = lesson with { Blocks = [current] };
        var context = AcademicAutoValidator.BuildInternalBookContext(lesson, 0, current);
        var supported = new AcademicAutoValidator.Verdict("supported", "SOURCE_DERIVED", "The examples are correct.",
            [new(item.ItemId, item.PdfPage, item.RawText)]);

        var actual = AcademicAutoValidator.ConstrainSupportedBridgeVerdict(lesson, 0, current, supported, context);

        Assert.Equal("supported", actual.Outcome);
    }

    [Fact]
    public async Task Claim_only_pipeline_downgrades_a_supported_bridge_with_the_wrong_figure_order()
    {
        const string claim = "“Yesterday” cho biết hành động đã xảy ra trong quá khứ. Động từ có quy tắc “water” thêm “-ed” thành “watered”; hãy dùng dạng này trong câu.";
        const string bridge = "Sơ đồ thời gian tiếp theo giúp xác định vì sao câu cần dùng dạng quá khứ.";
        var (lesson, item) = Fixture("Tiếng Anh", "Past simple", claim,
            "Choose the correct verb: Yesterday, Hoa (water / watered) the plants.");
        var precedingFigure = new LessonBlock("preceding-figure", "figure", "ready", "Timeline",
            JsonSerializer.SerializeToElement(new { description = "Yesterday and the completed action." }), [],
            "Timeline figure", null);
        var current = new LessonBlock("current-callout", "callout", "ready", "",
            JsonSerializer.SerializeToElement(new { body = claim, bridge_text = bridge }), [], claim, null);
        var followingActivity = new LessonBlock("following-interactive", "interactive", "ready", "",
            JsonSerializer.SerializeToElement(new { prompt = "Practice the past tense." }), [],
            "Practice the past tense.", null);
        lesson = lesson with { Blocks = [precedingFigure, current, followingActivity] };
        var originalPayloads = lesson.Blocks.Select(AcademicAutoValidator.PayloadHash).ToArray();
        var provider = new FixtureProvider(new("supported", "SOURCE_DERIVED", "The grammar is correct.",
            [new(item.ItemId, item.PdfPage, item.RawText)]));
        var keyName = "TPAI_PHASEC_FIXTURE_" + Guid.NewGuid().ToString("N");
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider, new()
            {
                BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName
            });

            var result = Assert.Single(await validator.ValidateAsync([lesson], CancellationToken.None,
                verifyCoverage: false, claimOnly: true));
            var target = Assert.Single(result.ClaimEvidence, claimEvidence => claimEvidence.BlockId == current.Id);

            Assert.Equal("partial", target.MachineOutcome);
            Assert.Equal("INCONCLUSIVE", target.MachineResult);
            Assert.Contains("figure", target.MachineRationale, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(originalPayloads, result.Blocks.Select(AcademicAutoValidator.PayloadHash));
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Verifier_prompt_separates_source_paraphrase_derivation_and_bridge_content_checks()
    {
        const string claim = "The source says six seedlings; the learner may answer in a complete sentence.";
        var (lesson, item) = Fixture("Tiếng Anh", "Reading", claim,
            "Minh and Hoa planted six tomato seedlings. Answer key: E1: Six.");
        var bridge = lesson.Blocks[0] with
        {
            Payload = JsonSerializer.SerializeToElement(new
            {
                body = claim,
                bridge_text = "Next, compare the answer with the source."
            })
        };
        lesson = lesson with { Blocks = [bridge] };
        var provider = new FixtureProvider(new("supported", "SOURCE_PARAPHRASED",
            "The answer is a faithful paraphrase.", [new(item.ItemId, item.PdfPage)]));
        var keyName = "TPAI_PHASEC_FIXTURE_" + Guid.NewGuid().ToString("N");
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider, new()
            {
                BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName
            });

            _ = await validator.ValidateAsync([lesson], CancellationToken.None, verifyCoverage: false);

            using var request = JsonDocument.Parse(Assert.Single(provider.Requests));
            var system = request.RootElement.GetProperty("messages")[0].GetProperty("content").GetString()!;
            Assert.Contains("A source-grounded paraphrase may use different wording", system);
            Assert.Contains("A valid derivation does not need to appear verbatim in the PDF", system);
            Assert.Contains("check every bridge promise against the current block's actual content", system);
            Assert.Contains("A direction to find a fact is not a claim that the fact is missing", system);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Verifier_receives_matching_lesson_objective_evidence_for_derived_conversion_content()
    {
        const string claim = "Convert W to kW and hours to seconds before using E = P × t.";
        const string objective = "Skill 3 Objective: convert W/kW, hours/seconds and kWh/J.";
        var (lesson, _) = Fixture("Vật lí", "Điện năng", claim, "E = P × t.");
        var decoys = Enumerable.Range(1, 10).Select(index =>
        {
            var text = $"{claim} Related generated example {index}.";
            return new SourceManifestItem($"decoy-{index}", 5, "CONCEPT", text,
                text, "", AcademicAutoValidator.Hash(text), [], []);
        }).ToArray();
        var sourceItem = new SourceManifestItem("objective-page-5", 5, "OBJECTIVE", objective,
            objective, "", AcademicAutoValidator.Hash(objective), [], []);
        var manifest = new SourceCoverageManifest
        {
            SourceId = lesson.SourceId.ToString("D"),
            SourceHash = lesson.Hash,
            BookId = lesson.Book,
            PageCount = 5,
            Items = [.. decoys, sourceItem]
        }.Seal();
        lesson = lesson with
        {
            SourceManifest = manifest,
            SourceCoverageManifestHash = manifest.ManifestHash
        };
        var provider = new FixtureProvider(new("insufficient", "SOURCE_DERIVED",
            "The evidence does not establish all details.", [new(sourceItem.ItemId, sourceItem.PdfPage)]));
        var keyName = "TPAI_PHASEC_FIXTURE_" + Guid.NewGuid().ToString("N");
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider, new()
            {
                BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName
            });

            _ = await validator.ValidateAsync([lesson], CancellationToken.None, verifyCoverage: false);

            using var request = JsonDocument.Parse(Assert.Single(provider.Requests));
            var messages = request.RootElement.GetProperty("messages");
            using var input = JsonDocument.Parse(messages[messages.GetArrayLength() - 1]
                .GetProperty("content").GetString()!);
            Assert.Contains(input.RootElement.GetProperty("source").EnumerateArray(),
                source => source.GetProperty("itemId").GetString() == sourceItem.ItemId &&
                    source.GetProperty("pdfPage").GetInt32() == 5);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Theory]
    [InlineData("Toán học", "Hệ phương trình", "Giá vé là 60 và 30 nghìn đồng; 2x+3y=210, 3x+2y=240.", "Hai vé người lớn và ba vé học sinh giá 210 nghìn; ba vé người lớn và hai vé học sinh giá 240 nghìn.", "supported", "Mathematics")]
    [InlineData("Toán học", "Hệ phương trình", "Giá vé là 60 và 30 nghìn đồng; 3x+2y=210, 2x+3y=240.", "Hai vé người lớn và ba vé học sinh giá 210 nghìn; ba vé người lớn và hai vé học sinh giá 240 nghìn.", "contradicted", "Mathematics")]
    [InlineData("Ngữ văn", "Đọc hiểu", "Lan nhặt chiếc lá và đặt nó vào đâu? Đáp án: sổ tay.", "Lan nhặt chiếc lá rơi bên bậc thềm, đặt vào trang sổ tay.", "supported", "Literature")]
    [InlineData("Ngữ văn", "Đọc hiểu", "Lan đặt vật gì vào sổ tay? Đáp án: sổ tay.", "Lan nhặt chiếc lá rơi bên bậc thềm, đặt vào trang sổ tay.", "contradicted", "Literature")]
    [InlineData("Giáo dục ngôn ngữ", "Tiếng Anh lớp 9", "The garden opens at eight in the morning on weekends.", "The garden opens at 8:00 a.m. on weekends.", "supported", "English")]
    [InlineData("Giáo dục ngôn ngữ", "Tiếng Anh lớp 9", "The garden opens at 11:30 a.m. on weekends.", "The garden opens at 8:00 a.m. on weekends. Minh left at 11:30 a.m.", "contradicted", "English")]
    [InlineData("Vật lí", "Điện năng", "2 kW hoạt động 3 giờ tiêu thụ 6 kWh.", "Điện năng E = P × t; P tính bằng kilowatt và t tính bằng giờ thì E tính bằng kWh.", "supported", "Physics")]
    [InlineData("Vật lí", "Điện năng", "2 kW hoạt động 3 giờ tiêu thụ 6 J.", "Điện năng E = P × t; P tính bằng kilowatt và t tính bằng giờ thì E tính bằng kWh.", "contradicted", "Physics")]
    [InlineData("Vật lí", "Điện năng", "Theo PDF, thiết bị 2 kW chạy 3 giờ tiêu thụ 6 kWh.", "Điện năng E = P × t; P tính bằng kilowatt và t tính bằng giờ thì E tính bằng kWh.", "insufficient", "Physics")]
    [InlineData("Hóa học", "Phản ứng", "2H2 + O2 → 2H2O bảo toàn số nguyên tử.", "Hai phân tử hydrogen phản ứng với một phân tử oxygen tạo thành hai phân tử nước.", "supported", "Chemistry")]
    [InlineData("Hóa học", "Phản ứng", "2H2 + O2 → H2O bảo toàn số nguyên tử.", "Hai phân tử hydrogen phản ứng với một phân tử oxygen tạo thành hai phân tử nước.", "contradicted", "Chemistry")]
    [InlineData("", "", "Một phát biểu không có căn cứ đầy đủ.", "Đây là một đoạn nguồn không chứng minh phát biểu trên.", "insufficient", "General")]
    public async Task Subject_policy_and_verdict_mapping_use_the_shared_http_path(
        string domain, string topic, string text, string source, string outcome, string focus)
    {
        // Expected outcomes are independently specified fixture labels. The provider is mocked;
        // this test verifies the application contract, not the real model's academic accuracy.
        var (lesson, item) = Fixture(domain, topic, text, source);
        var provider = new FixtureProvider(new(outcome, "SOURCE_DERIVED",
            "Independent fixture judgment for this source and claim.", [new(item.ItemId, item.PdfPage)]));
        var keyName = "TPAI_PHASEC_FIXTURE_" + Guid.NewGuid().ToString("N");
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider, new()
            {
                BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName
            });
            var result = Assert.Single(await validator.ValidateAsync([lesson], CancellationToken.None, verifyCoverage: false));
            var claim = Assert.Single(result.ClaimEvidence);
            Assert.Equal(outcome == "supported" ? "VERIFIED" : outcome == "contradicted" ? "INCORRECT" : "INCONCLUSIVE",
                claim.MachineResult);
            Assert.True(AcademicAutoValidator.BoundTo(result, result.Blocks[0], claim));
            using var request = JsonDocument.Parse(Assert.Single(provider.Requests));
            var system = request.RootElement.GetProperty("messages")[0].GetProperty("content").GetString()!;
            Assert.Contains("Subject focus: " + focus, system);
            if (focus == "General")
                Assert.Contains("conservation", system);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Verbatim_source_is_not_by_itself_proof_that_an_unbalanced_reaction_is_correct()
    {
        const string reaction = "2H₂ + O₂ → H₂O";
        var (lesson, item) = Fixture("Hóa học 9", "Cân bằng phản ứng", reaction, reaction);
        var provider = new FixtureProvider(new("contradicted", "SOURCE_PARAPHRASED",
            "The hydrogen and oxygen atom counts do not balance.", [new(item.ItemId, item.PdfPage)]));
        var keyName = "TPAI_PHASEC_FIXTURE_" + Guid.NewGuid().ToString("N");
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider, new()
            {
                BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName
            });
            var result = Assert.Single(await validator.ValidateAsync([lesson], CancellationToken.None, verifyCoverage: false));
            Assert.Single(provider.Requests);
            Assert.Equal("INCORRECT", Assert.Single(result.ClaimEvidence).MachineResult);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Theory]
    [InlineData("2x+3y=210; 3x+2y=240; x=60, y=30.", false)]
    [InlineData("3x+2y=240; 2x+3y=210; x=60, y=30.", false)]
    [InlineData("2x+3y=210; 3x+2y=240; x=70, y=20.", true)]
    [InlineData("2x+3y=240; 3x+2y=210; x=60, y=30.", true)]
    public async Task Ticket_system_uses_existing_deterministic_blocker_before_semantic_verdict(string text, bool incorrect)
    {
        const string source = "Hai vé người lớn và ba vé học sinh giá 210 nghìn; ba vé người lớn và hai vé học sinh giá 240 nghìn.";
        var (lesson, item) = Fixture("Toán học", "Hệ phương trình", text, source);
        lesson = lesson with { GradeNineMath = true };
        var provider = new FixtureProvider(new("supported", "SOURCE_DERIVED",
            "Mock provider claims the calculation is supported.", [new(item.ItemId, item.PdfPage)]));
        var keyName = "TPAI_PHASEC_FIXTURE_" + Guid.NewGuid().ToString("N");
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider, new()
            {
                BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName
            });
            var result = Assert.Single(await validator.ValidateAsync([lesson], CancellationToken.None, verifyCoverage: false));
            var claim = Assert.Single(result.ClaimEvidence);
            if (incorrect)
            {
                Assert.Empty(provider.Requests);
                Assert.NotEqual("VERIFIED", claim.AcademicGateStatus);
                Assert.Contains(LessonQuality.Review(result).Issues, issue => issue.Code == "SYSTEM" && issue.Severity == "BLOCKER");
                Assert.False(BlueprintReviewPolicy.Build([result], null, "", null, 2027).CanApprove);
            }
            else
            {
                Assert.Single(provider.Requests);
                Assert.Equal("VERIFIED", claim.AcademicGateStatus);
            }
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public void Unverified_exact_source_anchor_does_not_count_as_academically_checked()
    {
        const string reaction = "2H₂ + O₂ → H₂O";
        var (lesson, item) = Fixture("Hóa học 9", "Cân bằng phản ứng", reaction, reaction);
        var claim = Assert.Single(BlueprintBook.ClaimsForReview(lesson)) with
        {
            Origin = "SOURCE_EXACT",
            EvidencePointers = [new ClaimEvidencePointer("PDF_PAGE", item.ItemId, item.PdfPage)]
        };
        Assert.Equal("BLOCKED", claim.AcademicGateStatus);
        Assert.False(BlueprintReviewPolicy.IsAutoCheckedClaim(claim));
    }

    [Fact]
    public void Insufficient_outcome_is_not_relabelled_as_missing_content_from_rationale_alone()
    {
        Assert.Equal("INSUFFICIENT_EVIDENCE",
            CoverageVerificationDiagnostic.ClassifyCategory("insufficient", "Missing evidence for the explanation."));
        Assert.Equal("MISSING_CONTENT",
            CoverageVerificationDiagnostic.ClassifyCategory("partial", "The exercise answer is missing."));
        Assert.Equal("CONFLICTING_EVIDENCE",
            CoverageVerificationDiagnostic.ClassifyCategory("contradicted", "The answer conflicts with the source."));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public async Task Multi_answer_coverage_needs_identifiable_support_for_every_entry(bool includeThirdAnswer, bool citeAnotherAnswer)
    {
        var text = "E1: Six. E2: 8:00 a.m. " +
            (includeThirdAnswer ? "E3: He had a music lesson. " : "E3: Why did Minh go home at 11:30 a.m.? ") +
            "E4: watered. E5: Six tomato seedlings were planted.";
        var (lesson, item) = AnswerKeyFixture(text);
        var manifest = lesson.SourceManifest!;
        Assert.Equal(5, SourceCoverageManifest.AnswerEntryPairs(item.RawText).Length);
        var blockId = lesson.Page + "/" + lesson.Blocks[0].Id;
        var verdict = new AcademicAutoValidator.Verdict("supported", "SOURCE_PARAPHRASED",
            "The mock asserts complete coverage.", [new(item.ItemId, item.PdfPage)])
        {
            BlockIds = [blockId],
            CoverageEntries =
            [
                new("E1", blockId, "Six"),
                new("E2", blockId, "8:00 a.m."),
                new("E3", blockId, includeThirdAnswer ? "He had a music lesson." :
                    citeAnotherAnswer ? "Six" : "Why did Minh go home at 11:30 a.m.?"),
                new("E4", blockId, "watered"),
                new("E5", blockId, "Six tomato seedlings were planted.")
            ]
        };
        var provider = new FixtureProvider(verdict);
        var keyName = "TPAI_PHASEC_FIXTURE_" + Guid.NewGuid().ToString("N");
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider, new()
            {
                BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName
            });
            var result = Assert.Single(await validator.ValidateAsync([lesson], CancellationToken.None, coverageOnly: true));
            Assert.Single(provider.Requests);
            using var request = JsonDocument.Parse(provider.Requests[0]);
            Assert.Contains("coverageEntries", request.RootElement.GetProperty("messages")[1].GetProperty("content").GetString());
            var evaluated = Assert.Single(result.SourceManifest!.Evaluate([result]).Items, i => i.ItemId == item.ItemId);
            if (includeThirdAnswer)
            {
                Assert.Equal(SourceCoverageManifest.Covered, evaluated.State);
                Assert.NotNull(evaluated.MachineVerification);
                Assert.Equal(5, evaluated.MachineVerification!.EntryEvidence!.Length);
                var restored = JsonSerializer.Deserialize<BlueprintLesson>(JsonSerializer.Serialize(result))!;
                var restoredItem = Assert.Single(restored.SourceManifest!.Items, i => i.ItemId == item.ItemId);
                Assert.True(restoredItem.MachineVerification!.Valid(item.RawText, [restored]));
                var tampered = restoredItem.MachineVerification with
                {
                    EntryEvidence = restoredItem.MachineVerification.EntryEvidence!
                        .Select(entry => entry.Label == "E3" ? entry with { AnswerQuote = "Six" } : entry).ToArray()
                };
                Assert.False(tampered.Valid(item.RawText, [restored]));
                var legacy = evaluated.MachineVerification! with
                {
                    VerifierVersion = AcademicAutoValidator.Version + "/old-model"
                };
                Assert.False(legacy.Valid(item.RawText, [result]));
                const string singleEntry = "E1: Six.";
                legacy = legacy with
                {
                    InputHash = MachineCoverageVerification.Bind(singleEntry, [result], legacy.BlockIds)
                };
                Assert.True(legacy.Valid(singleEntry, [result]));
            }
            else
            {
                Assert.Equal(SourceCoverageManifest.Partial, evaluated.State);
                Assert.Null(evaluated.MachineVerification);
                Assert.Equal("INSUFFICIENT_EVIDENCE", evaluated.LastDiagnostic!.Category);
                Assert.Contains("E3", evaluated.LastDiagnostic.Rationale);
            }
            Assert.Equal(manifest.ManifestHash, SourceCoverageManifest.ComputeManifestHash(
                manifest.ManifestVersion, manifest.SourceHash, result.SourceManifest.Items));
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Multi_answer_coverage_binds_each_quiz_question_to_its_own_answer(bool includeThirdAnswer)
    {
        var (lesson, item) = AnswerKeyFixture("Fixture seed text.");
        var thirdAnswer = includeThirdAnswer ? "E3: Because he had a music lesson." : "";
        var questions = new[]
        {
            new { question = "Question E1 How many seedlings?", correct_answer = "E1: Six." },
            new { question = "Question E2 When does the garden open?", correct_answer = "E2: 8:00 a.m." },
            new { question = "Question E3 Why did Minh go home?", correct_answer = thirdAnswer }
        };
        var firstText = string.Join("\n", questions.Select(q => q.question + "\n" + q.correct_answer));
        var first = new LessonBlock("first-quiz", "quiz", "ready", "",
            JsonSerializer.SerializeToElement(new { questions }), [], firstText, null);
        var fourth = new LessonBlock("fourth-quiz", "quiz", "ready", "",
            JsonSerializer.SerializeToElement(new { questions = new[] { new { question = "Question E4 Choose the verb.", correct_answer = "E4: watered." } } }),
            [], "Question E4 Choose the verb.\nE4: watered.", null);
        var fifth = new LessonBlock("fifth-quiz", "quiz", "ready", "",
            JsonSerializer.SerializeToElement(new { questions = new[] { new { question = "Question E5 Rewrite the sentence.", correct_answer = "E5: Six tomato seedlings were planted." } } }),
            [], "Question E5 Rewrite the sentence.\nE5: Six tomato seedlings were planted.", null);
        lesson = lesson with { Blocks = [first, fourth, fifth], ClaimEvidence = [] };
        var claims = BlueprintBook.ClaimsForReview(lesson).Select(claim =>
            AcademicAutoValidator.Apply(lesson, claim, lesson.Blocks.Single(block => block.Id == claim.BlockId),
                new("supported", "SOURCE_PARAPHRASED", "Synthetic eligibility fixture.",
                    [new(item.ItemId, item.PdfPage, item.RawText)]), "fixture")).ToArray();
        lesson = lesson with { ClaimEvidence = claims };
        var firstId = lesson.Page + "/" + first.Id;
        var fourthId = lesson.Page + "/" + fourth.Id;
        var fifthId = lesson.Page + "/" + fifth.Id;
        var verdict = new AcademicAutoValidator.Verdict("supported", "SOURCE_PARAPHRASED",
            "The mock asserts all answers are covered.", [new(item.ItemId, item.PdfPage)])
        {
            BlockIds = [firstId, fourthId, fifthId],
            CoverageEntries =
            [
                new("E1", firstId, "Six."),
                new("E2", firstId, "8:00 a.m."),
                new("E3", firstId, includeThirdAnswer ? "Because he had a music lesson." : "Why did Minh go home"),
                new("E4", fourthId, "watered."),
                new("E5", fifthId, "Six tomato seedlings were planted.")
            ]
        };
        var provider = new FixtureProvider(verdict);
        var keyName = "TPAI_PHASEC_FIXTURE_" + Guid.NewGuid().ToString("N");
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider, new()
            {
                BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName
            });
            var result = Assert.Single(await validator.ValidateAsync([lesson], CancellationToken.None, coverageOnly: true));
            Assert.Single(provider.Requests);
            var actual = Assert.Single(result.SourceManifest!.Evaluate([result]).Items, i => i.ItemId == item.ItemId);
            if (includeThirdAnswer)
                Assert.Equal(SourceCoverageManifest.Covered, actual.State);
            else
            {
                Assert.Equal(SourceCoverageManifest.Partial, actual.State);
                Assert.Null(actual.MachineVerification);
                Assert.Contains("E3", actual.LastDiagnostic!.Rationale);
            }
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Theory]
    [InlineData("partial", "The E3 answer is missing.", "MISSING_CONTENT")]
    [InlineData("contradicted", "The E3 answer conflicts with the source.", "CONFLICTING_EVIDENCE")]
    [InlineData("insufficient", "Missing evidence for the E3 answer.", "INSUFFICIENT_EVIDENCE")]
    public async Task Coverage_diagnostics_preserve_the_actual_negative_provider_reason(
        string outcome, string rationale, string expectedCategory)
    {
        var (lesson, item) = AnswerKeyFixture("E1: Six. E2: 8:00 a.m. E4: watered.");
        var provider = new FixtureProvider(new(outcome, "SOURCE_PARAPHRASED", rationale, [new(item.ItemId, item.PdfPage)]));
        var keyName = "TPAI_PHASEC_FIXTURE_" + Guid.NewGuid().ToString("N");
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider, new()
            {
                BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName
            });
            var result = Assert.Single(await validator.ValidateAsync([lesson], CancellationToken.None, coverageOnly: true));
            var actual = Assert.Single(result.SourceManifest!.Items, i => i.ItemId == item.ItemId);
            Assert.Single(provider.Requests);
            Assert.Null(actual.MachineVerification);
            Assert.Equal(outcome, actual.LastDiagnostic!.Outcome);
            Assert.Equal(expectedCategory, actual.LastDiagnostic.Category);
            Assert.Equal(rationale, actual.LastDiagnostic.Rationale);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Theory]
    [InlineData("")]
    [InlineData("{not-json")]
    public async Task Empty_or_malformed_coverage_response_reports_technical_failure_without_inventing_academic_reason(string content)
    {
        var (lesson, item) = AnswerKeyFixture("E1: Six. E2: 8:00 a.m. E4: watered.");
        var provider = new RawFixtureProvider(content);
        var keyName = "TPAI_PHASEC_FIXTURE_" + Guid.NewGuid().ToString("N");
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider, new()
            {
                BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName
            });
            var result = Assert.Single(await validator.ValidateAsync([lesson], CancellationToken.None, coverageOnly: true));
            var actual = Assert.Single(result.SourceManifest!.Items, i => i.ItemId == item.ItemId);
            Assert.Equal(2, provider.Calls);
            Assert.Null(actual.MachineVerification);
            Assert.Equal("TECHNICAL_FAILURE", actual.LastDiagnostic!.Category);
            Assert.Equal("verifier verdict invalid", actual.LastDiagnostic.Rationale);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public void Internal_book_context_summarizes_interactive_html_and_skips_empty_neighbors()
    {
        var section = new LessonBlock("sec-0", "section", "ready", "",
            JsonSerializer.SerializeToElement(new { intro = "Find direct details in the reading passage." }),
            [], "Find direct details in the reading passage.", null);
        var interactive = new LessonBlock("int-1", "interactive", "ready", "",
            JsonSerializer.SerializeToElement(new
            {
                render_type = "html",
                code = new { language = "html", content = "<!DOCTYPE html><html><head><title>Ghép câu hỏi &amp; dữ kiện</title></head><body></body></html>" }
            }),
            [], "", null);
        var emptyBlock = new LessonBlock("empty-2", "text", "ready", "",
            JsonSerializer.SerializeToElement(new { body = "" }), [], "", null);
        var callout = new LessonBlock("call-3", "callout", "ready", "",
            JsonSerializer.SerializeToElement(new
            {
                text = "Keep times distinct.",
                bridge_text = "Sau khi luyện tìm thông tin trực tiếp, hãy nhớ đối chiếu câu gốc."
            }),
            [], "Keep times distinct.", null);
        var lesson = new BlueprintLesson(Guid.NewGuid(), "Tiếng Anh", "Reading", "Skill",
            "Find details.", [], "Ch", "T", "Body", false, Guid.NewGuid(), "source.pdf",
            new string('a', 64), "book", "pg_1", "p1")
        {
            Blocks = [section, interactive, emptyBlock, callout]
        };

        var ctx = AcademicAutoValidator.BuildInternalBookContext(lesson, 3, callout);
        var preceding = Assert.Single(ctx, entry => entry.Relation == "preceding");
        Assert.Equal("pg_1/int-1", preceding.Reference);
        Assert.Contains("INTERNAL INTERACTIVE", preceding.ContentSummary);
        Assert.Contains("Ghép câu hỏi & dữ kiện", preceding.ContentSummary);
    }

    [Fact]
    public void Internal_book_context_falls_back_past_blank_interactive_to_nearest_non_empty_preceding_block()
    {
        var section = new LessonBlock("sec-0", "section", "ready", "",
            JsonSerializer.SerializeToElement(new { intro = "Reading practice instructions." }),
            [], "Reading practice instructions.", null);
        var blankInteractive = new LessonBlock("int-1", "interactive", "ready", "",
            JsonSerializer.SerializeToElement(new { render_type = "html", code = new { content = "<div></div>" } }),
            [], "", null);
        var callout = new LessonBlock("call-2", "callout", "ready", "",
            JsonSerializer.SerializeToElement(new { body = "Check scope.", bridge_text = "After practice, check scope." }),
            [], "Check scope.", null);
        var lesson = new BlueprintLesson(Guid.NewGuid(), "Tiếng Anh", "Reading", "Skill",
            "Find details.", [], "Ch", "T", "Body", false, Guid.NewGuid(), "source.pdf",
            new string('a', 64), "book", "pg_1", "p1")
        {
            Blocks = [section, blankInteractive, callout]
        };

        var ctx = AcademicAutoValidator.BuildInternalBookContext(lesson, 2, callout);
        var preceding = Assert.Single(ctx, entry => entry.Relation == "preceding");
        Assert.Equal("pg_1/sec-0", preceding.Reference);
        Assert.Contains("Reading practice instructions", preceding.ContentSummary);
    }

    [Theory]
    [InlineData("Công suất P = U × I. Với điện trở ohmic, có thể suy ra P = I²R hoặc P = U²/R.", "Dùng P = I²R khi biết I và R; dùng P = U²/R khi biết U và R.", "partial")]
    [InlineData("Công suất P = U × I. Với điện trở ohmic, có thể suy ra P = I²R hoặc P = U²/R.", "Với điện trở ohmic, ta có P = I²R và P = U²/R.", "supported")]
    [InlineData("Công suất điện tính theo P = U × I, đơn vị watt (W).", "Dùng P = I²R và P = U²/R để kiểm tra.", "supported")]
    [InlineData("Công suất P = U × I. Với điện trở ohmic, có thể suy ra P = I²R hoặc P = U²/R.", "Định luật Ohm: U = I × R.", "supported")]
    public void Physics_applicability_guard_blocks_omitted_ohmic_condition_when_source_states_it(
        string sourceText, string blockText, string expectedOutcome)
    {
        var block = new LessonBlock("phys-1", "flash_cards", "ready", "",
            JsonSerializer.SerializeToElement(new { body = blockText }), [], blockText, null);
        var manifest = SourceCoverageManifest.BuildFromPages([sourceText], new string('a', 64),
            sourceId: Guid.NewGuid().ToString("D"), bookId: "book");
        var sourceItem = Assert.Single(manifest.Items);
        var verdict = new AcademicAutoValidator.Verdict("supported", "SOURCE_PARAPHRASED",
            "Formula check.", [new(sourceItem.ItemId, sourceItem.PdfPage, sourceItem.RawText)]);

        var actual = AcademicAutoValidator.ConstrainSupportedApplicabilityVerdict(block, [sourceItem], verdict);
        Assert.Equal(expectedOutcome, actual.Outcome);
        if (expectedOutcome == "partial")
            Assert.Contains("ohmic", actual.Rationale, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Diagnose_missing_coverage_entry_evidence_reports_specific_rejection_reasons()
    {
        const string excerpt = "E1: Six. E2: 8:00 a.m. E4: watered.";
        var quiz12 = new LessonBlock("q12", "quiz", "ready", "",
            JsonSerializer.SerializeToElement(new
            {
                questions = new[]
                {
                    new { question = "Question E1 How many?", correct_answer = "E1: Six." },
                    new { question = "Question E2 What time?", correct_answer = "E2: 8:00 a.m." }
                }
            }),
            [], "Question E1 How many?\nE1: Six.\nQuestion E2 What time?\nE2: 8:00 a.m.", null);
        var quiz4 = new LessonBlock("q4", "quiz", "ready", "",
            JsonSerializer.SerializeToElement(new
            {
                questions = new[]
                {
                    new { question = "Question E4 Choose verb.", correct_answer = "E4: watered." }
                }
            }),
            [], "Question E4 Choose verb.\nE4: watered.", null);
        var unlabeledText = new LessonBlock("exp4", "text", "ready", "",
            JsonSerializer.SerializeToElement(new { body = "Yesterday, Hoa watered the plants." }),
            [], "Yesterday, Hoa watered the plants.", null);

        (string id, string text, object candidate) Cand(LessonBlock b) =>
            ("pg/" + b.Id, b.Text, AcademicAutoValidator.BuildCoverageCandidate(
                "pg/" + b.Id, b, b.Text, JsonSerializer.SerializeToElement(AcademicAutoValidator.EffectivePayload(b))));

        var candidates = new[] { Cand(quiz12), Cand(quiz4), Cand(unlabeledText) };

        Assert.Empty(AcademicAutoValidator.DiagnoseMissingCoverageEntryEvidence(excerpt, candidates,
        [
            new("E1", "pg/q12", "Six."),
            new("E2", "pg/q12", "8:00 a.m."),
            new("E4", "pg/q4", "watered.")
        ]));

        var unlabeled = Assert.Single(AcademicAutoValidator.DiagnoseMissingCoverageEntryEvidence(excerpt, candidates,
        [
            new("E1", "pg/q12", "Six."),
            new("E2", "pg/q12", "8:00 a.m."),
            new("E4", "pg/exp4", "watered")
        ]));
        Assert.Equal(("E4", "label_not_anchored_in_block"), unlabeled);

        var wrongQuote = Assert.Single(AcademicAutoValidator.DiagnoseMissingCoverageEntryEvidence(excerpt, candidates,
        [
            new("E1", "pg/q12", "Six."),
            new("E2", "pg/q12", "8:00 a.m."),
            new("E4", "pg/q4", "Yesterday, Hoa watered the plants.")
        ]));
        Assert.Equal(("E4", "quote_not_in_block"), wrongQuote);

        var wrongBlock = Assert.Single(AcademicAutoValidator.DiagnoseMissingCoverageEntryEvidence(excerpt, candidates,
        [
            new("E1", "pg/q12", "Six."),
            new("E2", "pg/q12", "8:00 a.m."),
            new("E4", "pg/missing", "watered.")
        ]));
        Assert.Equal(("E4", "block_not_supported"), wrongBlock);

        var wrongQuizAnswer = Assert.Single(AcademicAutoValidator.DiagnoseMissingCoverageEntryEvidence(excerpt, candidates,
        [
            new("E1", "pg/q12", "8:00 a.m."),
            new("E2", "pg/q12", "8:00 a.m."),
            new("E4", "pg/q4", "watered.")
        ]));
        Assert.Equal(("E1", "label_not_anchored_in_block"), wrongQuizAnswer);

        var missingCount = AcademicAutoValidator.DiagnoseMissingCoverageEntryEvidence(excerpt, candidates,
        [
            new("E1", "pg/q12", "Six."),
            new("E2", "pg/q12", "8:00 a.m.")
        ]);
        Assert.Equal(3, missingCount.Length);
        Assert.All(missingCount, item => Assert.Equal("entry_count_or_label_mismatch", item.Reason));
    }

    [Fact]
    public async Task Coverage_prompt_requires_label_anchored_block_and_diagnostic_includes_failure_reason()
    {
        var (lesson, item) = AnswerKeyFixture("E1: Six. E2: 8:00 a.m. E3: Because he had a music lesson. E4: watered. E5: Six tomato seedlings were planted.");
        var verdict = new AcademicAutoValidator.Verdict("supported", "SOURCE_PARAPHRASED",
            "Mock asserts supported.", [new(item.ItemId, item.PdfPage)])
        {
            BlockIds = [lesson.Page + "/" + lesson.Blocks[0].Id],
            CoverageEntries =
            [
                new("E1", lesson.Page + "/" + lesson.Blocks[0].Id, "Six."),
                new("E2", lesson.Page + "/" + lesson.Blocks[0].Id, "8:00 a.m."),
                new("E3", lesson.Page + "/" + lesson.Blocks[0].Id, "Because he had a music lesson."),
                new("E4", lesson.Page + "/unlabeled-block", "watered."),
                new("E5", lesson.Page + "/" + lesson.Blocks[0].Id, "Six tomato seedlings were planted.")
            ]
        };
        var provider = new FixtureProvider(verdict);
        var keyName = "TPAI_PHASEC_FIXTURE_" + Guid.NewGuid().ToString("N");
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider, new()
            {
                BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName
            });
            var result = Assert.Single(await validator.ValidateAsync([lesson], CancellationToken.None, coverageOnly: true));
            using var request = JsonDocument.Parse(Assert.Single(provider.Requests));
            var system = string.Join("\n", request.RootElement.GetProperty("messages").EnumerateArray()
                .Where(m => m.GetProperty("role").GetString() == "system")
                .Select(m => m.GetProperty("content").GetString()));
            Assert.Contains("not an unlabeled explanation block", system);
            Assert.Contains("correct_answer", system);
            var actual = Assert.Single(result.SourceManifest!.Items, i => i.ItemId == item.ItemId);
            Assert.Null(actual.MachineVerification);
            Assert.Contains("E4 (block_not_supported)", actual.LastDiagnostic!.Rationale);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public void Retrieve_matches_vietnamese_time_unit_objective_after_distractors()
    {
        var distractors = Enumerable.Range(1, 10)
            .Select(i => new SourceExtractedLine(4, $"Đoạn nền {i} về công thức và ví dụ cơ bản số {i}."))
            .ToArray();
        var objective = new SourceExtractedLine(5, "Skill 3: Chuyển đổi đúng giờ/giây trong bài toán năng lượng.");
        var (lesson, _) = Fixture("Vật lí", "Điện năng", "Đổi 2 giờ sang giây bằng cách nhân 3.600.", "Seed");
        var manifest = SourceCoverageManifest.BuildFromLines(
            [.. distractors, objective], 5, lesson.Hash, lesson.SourceId.ToString("D"), lesson.Book);
        var retrieved = AcademicAutoValidator.Retrieve(manifest, "Đổi 2 giờ sang giây bằng cách nhân 3.600.");
        Assert.Contains(retrieved, item => item.PdfPage == 5 && item.RawText.Contains("giờ/giây", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Source_exact_origin_mismatch_triggers_single_corrective_recheck_and_stays_fail_closed(bool fixOnRetry)
    {
        var (lesson, item) = Fixture("Vật lí", "Công suất điện",
            "Bài E: 100 W × 3 h = 0,3 kWh = 1 080 000 J. Bài F: P = 12 × 2 = 24 W.",
            "Bài E: 100 W trong 3 giờ. E = 0,1 kW × 3 h = 0,3 kWh = 1 080 000 J.");
        var first = new AcademicAutoValidator.Verdict("supported", "SOURCE_EXACT",
            "Answers match.", [new(item.ItemId, item.PdfPage)]);
        var second = new AcademicAutoValidator.Verdict("supported", fixOnRetry ? "SOURCE_DERIVED" : "SOURCE_EXACT",
            "Combined derived quiz answers.", [new(item.ItemId, item.PdfPage)]);
        var provider = new SequenceFixtureProvider(first, second);
        var keyName = "TPAI_PHASEE_FIXTURE_" + Guid.NewGuid().ToString("N");
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider, new()
            {
                BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName
            });
            var result = Assert.Single(await validator.ValidateAsync([lesson], CancellationToken.None, verifyCoverage: false));
            Assert.Equal(2, provider.Requests.Count);
            Assert.Contains("SOURCE_EXACT", provider.Requests[1]);
            Assert.Contains("SOURCE_PARAPHRASED or SOURCE_DERIVED", provider.Requests[1]);
            if (fixOnRetry)
            {
                Assert.Equal("VERIFIED", Assert.Single(result.ClaimEvidence).MachineResult);
                Assert.Equal("SOURCE_DERIVED", Assert.Single(result.ClaimEvidence).Origin);
                Assert.Contains(result.AutomaticValidationActions, a => a.Contains("corrective verifier recheck completed"));
            }
            else
            {
                Assert.NotEqual("VERIFIED", Assert.Single(result.ClaimEvidence).MachineResult);
                Assert.Contains(result.AutomaticValidationDiagnostics, d => d.Contains("SOURCE_EXACT"));
            }
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    private sealed class SequenceFixtureProvider(params AcademicAutoValidator.Verdict[] verdicts) : HttpMessageHandler, IHttpClientFactory
    {
        public List<string> Requests { get; } = [];
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(await request.Content!.ReadAsStringAsync(ct));
            var v = verdicts[Math.Min(Requests.Count - 1, verdicts.Length - 1)];
            var content = JsonSerializer.Serialize(v, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(new
                {
                    choices = new[] { new { message = new { content } } }
                }), Encoding.UTF8, "application/json")
            };
        }
    }

    private sealed class RawFixtureProvider(string content) : HttpMessageHandler, IHttpClientFactory
    {
        public int Calls { get; private set; }
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(new
                {
                    choices = new[] { new { message = new { content } } }
                }), Encoding.UTF8, "application/json")
            });
        }
    }

    private sealed class FixtureProvider(AcademicAutoValidator.Verdict? verdict) : HttpMessageHandler, IHttpClientFactory
    {
        public List<string> Requests { get; } = [];
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(await request.Content!.ReadAsStringAsync(ct));
            if (verdict is null) throw new InvalidOperationException("Unexpected verifier call.");
            var content = JsonSerializer.Serialize(verdict, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(new
                {
                    choices = new[] { new { message = new { content } } }
                }), Encoding.UTF8, "application/json")
            };
        }
    }
}
