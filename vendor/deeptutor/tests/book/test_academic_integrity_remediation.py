"""RED -> GREEN regression tests for TalentPrep AI / DeepTutor academic integrity remediation.

Covers P0-A (question ownership & reuse), P0-B (source span integrity & anchor verification),
P0-C (independent deterministic math/physics oracles), P1-D (curriculum DAG & subject rule packs),
and P1-E (interactive payload safety & server-side grading).
"""
from __future__ import annotations

import pytest

from deeptutor.book import integrity, prerequisites, source_manifest
from deeptutor.book.blocks.quiz import QuizGenerator
from deeptutor.book.models import (
    Block,
    BlockType,
    Chapter,
    ConceptEdge,
    ConceptGraph,
    ConceptNode,
    ContentType,
    ExplorationReport,
    Page,
    Progress,
)
from deeptutor.book import progress as progress_ops

SHA = "f" * 64

MATH_PAGES = [
    "TÀI LIỆU HỌC TẬP\nÔN TẬP TOÁN 9\nPhạm vi: Hàm số y = ax² · Phương trình bậc hai · Hệ phương trình hai ẩn.",
    "01 / Mục tiêu và cấu trúc kiến thức\nHàm số y = ax² Lập bảng giá trị, nhận biết đồ thị parabol.\n"
    "Phương trình bậc hai Tính biệt thức Δ, vận dụng hệ thức Vi-ét.\n"
    "Hệ phương trình hai ẩn Lập hệ từ lời văn, giải hệ bằng thế/cộng đại số.",
    "02 / Hàm số bậc hai: y = ax²\nVới số thực a khác 0, hàm số y = ax² có đồ thị là một parabol.\n"
    "Ví dụ 1: Lập bảng và vẽ đồ thị\nXét hàm số y = 0,5x².\n"
    "Ví dụ 2: Kiểm tra điểm thuộc parabol\nĐiểm M(2;2) thuộc đồ thị y = 0,5x² vì 0,5 × 2² = 2.\n"
    "Ghi nhớ: Muốn kiểm tra A(x₀;y₀) có thuộc đồ thị y = ax² hay không, thay x = x₀.",
    "03 / Phương trình bậc hai và hệ thức Vi-ét\nPhương trình bậc hai một ẩn có dạng ax² + bx + c = 0 với a != 0. "
    "Ta dùng biệt thức Δ = b² - 4ac để xét số nghiệm thực.\n"
    "Δ = 0 Phương trình có một nghiệm kép x = -b/(2a).\n"
    "Ví dụ 3: Giải phương trình\nGiải phương trình x² - 5x + 6 = 0. Hai nghiệm là x₁ = 2 và x₂ = 3.\n"
    "Sai lầm hay gặp: quên điều kiện a != 0.",
    "04 / Bài toán thực tế bằng hệ phương trình\nVí dụ 4: Giá vở và bút\n3x + 2y = 55 ; 2x + 3y = 45 nên x = 15, y = 5.\n"
    "Kiểm tra: 3 × 15 + 2 × 5 = 55.",
    "05 / Bài tập tự luyện và đáp án\n"
    "Bài A — Hàm số: Cho y = 2x². (a) Tính y khi x = -2, 0, 2. (b) Xác định xem điểm A(2;8) có thuộc đồ thị hay không.\n"
    "Bài B — Phương trình bậc hai: Giải x² - 7x + 10 = 0. Tính tổng, tích và bình phương hiệu hai nghiệm.\n"
    "Bài C — Bài toán thực tế: Một điểm tham quan giả định bán 2 vé người lớn và 3 vé học sinh được 210.000 đồng; "
    "bán 3 vé người lớn và 2 vé học sinh được 240.000 đồng. Tính giá một vé mỗi loại.\n"
    "Đáp án kèm lập luận\n"
    "Bài A: (a) y = 8, 0, 8. (b) A(2;8) thuộc đồ thị do 2 × 2² = 8.\n"
    "Bài B: Δ = (-7)² - 4 × 1 × 10 = 9. Hai nghiệm là x = 2 và x = 5. Tổng bằng 7, tích bằng 10, (x₁ - x₂)² = 9.\n"
    "Bài C: Gọi x, y lần lượt là giá vé người lớn và học sinh (nghìn đồng). Ta có 2x+3y=210, 3x+2y=240. "
    "Trừ theo phép khử suy ra x = 60, y = 30. Vậy giá vé là 60.000đ và 30.000đ.\n"
    "Kết quả mong đợi khi kiểm thử DeepTutor\nKhông phải bài tập.",
]

PHYS_PAGES = [
    "Mục tiêu: phân biệt các đại lượng và đơn vị; vận dụng U = I×R; tính điện trở tương đương; tính P và E với đơn vị đúng.",
    "01 / Các đại lượng điện và định luật Ohm\nHiệu điện thế U có đơn vị vôn (V); cường độ dòng điện I có đơn vị ampe (A); "
    "điện trở R có đơn vị ôm (Ω). Với vật dẫn tuân theo định luật Ohm: U = I × R.\n"
    "Ví dụ 1: Điện trở 6 Ω, U = 12 V. I = U/R = 12/6 = 2 A.\n"
    "Bài tập A: Điện trở R = 15 Ω, hiệu điện thế U = 30 V. Tính I.\n"
    "Bài tập B: Dòng điện I = 0,2 A chạy qua điện trở R = 40 Ω. Tính U.\n"
    "Lưu ý: Định luật Ohm chỉ áp dụng cho phần tử ohmic.",
    "02 / Điện trở mắc nối tiếp và song song\nMắc nối tiếp: Rtđ = R₁ + R₂.\n"
    "Mắc song song: 1/Rtđ = 1/R₁ + 1/R₂ (với các điện trở dương).\n"
    "Ví dụ 3: R₁ = 4 Ω, R₂ = 8 Ω mắc nối tiếp. Rtđ = 12 Ω.\n"
    "Bài tập C: R₁ = 5 Ω và R₂ = 10 Ω mắc nối tiếp vào nguồn 30 V. Tính Rtđ và I.\n"
    "Bài tập D: R₁ = 12 Ω và R₂ = 6 Ω mắc song song. Tính Rtđ.\n"
    "Sai lầm thường gặp: cộng trực tiếp hai điện trở khi mắc song song.",
    "03 / Công suất điện và điện năng\nCông suất điện P = U × I, đơn vị watt (W). P = I²R hoặc P = U²/R.\n"
    "Điện năng E = P × t. Nếu P bằng kilowatt và t bằng giờ thì E có đơn vị kWh. 1 kWh = 3 600 000 J.\n"
    "Ví dụ 5: Thiết bị 60 W trong 2 giờ. E = 0,06 kW × 2 h = 0,12 kWh = 432 000 J.\n"
    "Bài tập E: Một thiết bị hoạt động ở công suất 100 W trong 3 giờ. Tính điện năng theo kWh và J.\n"
    "Bài tập F: Một điện trở có U = 12 V và I = 2 A. Tính công suất điện.\n"
    "Giới hạn mô hình: số liệu trên là tình huống bài tập.",
    "04 / Đáp án và đối chiếu kiến thức\n"
    "A I = 30/15 = 2 A\n"
    "B U = 0,2 × 40 = 8 V\n"
    "C R tương đương = 5 + 10 = 15 Ω; I = 30/15 = 2 A\n"
    "D 1/R = 1/12 + 1/6 = 1/4; R = 4 Ω\n"
    "E E = 0,1 kW × 3 h = 0,3 kWh = 1 080 000 J\n"
    "F P = 12 × 2 = 24 W\n"
    "Skill 1: Nhận diện đại lượng điện và áp dụng định luật Ohm.\n"
    "Skill 2: Phân tích mạch điện trở nối tiếp và song song.\n"
    "Skill 3: Tính công suất và điện năng.\n"
    "Quan hệ tiên quyết: Skill 1 trước Skill 2; Skill 1 trước Skill 3.",
]


# ── P0-B: Span integrity & boundary extraction ────────────────────────────────

def test_p0b_all_manifest_spans_strictly_in_bounds_and_match_text():
    for pages, doc in ((MATH_PAGES, "math.pdf"), (PHYS_PAGES, "phys.pdf")):
        m = source_manifest.build_source_manifest(pages, document_id=doc, document_sha256=SHA, kb_name="kb-t")
        assert m.get("span_semantics") == source_manifest.SPAN_SEMANTICS
        assert m.get("extraction_version")
        assert len(m.get("page_text_sha256") or []) == len(pages)
        for item in m["items"]:
            sp = item["span"]
            pt = pages[item["pdf_page"] - 1]
            assert 0 <= sp["start"] < sp["end"] <= len(pt), (doc, item["kind"], sp, item["quote"])
            sliced = " ".join(pt[sp["start"]:sp["end"]].split())
            q = " ".join(item["quote"].split())
            assert sliced == q or sliced.startswith(q[:40]) or q.startswith(sliced[:40]), (item["kind"], sliced, q)


def test_p0b_exercise_boundaries_do_not_bleed_notes_or_headings():
    m = source_manifest.build_source_manifest(PHYS_PAGES, document_id="phys.pdf", document_sha256=SHA)
    by_label = {i["label"]: i["quote"] for i in m["items"] if i["kind"] == "EXERCISE"}
    assert "Lưu ý" not in by_label["B"]
    assert "Sai lầm thường gặp" not in by_label["D"]
    assert "Giới hạn mô hình" not in by_label["F"]
    mm = source_manifest.build_source_manifest(MATH_PAGES, document_id="math.pdf", document_sha256=SHA)
    ans_c = [i["quote"] for i in mm["items"] if i["kind"] == "ANSWER" and i["label"] == "C"][0]
    assert "Kết quả mong đợi" not in ans_c


def test_p0b_formula_extraction_keeps_fractions_and_skips_answer_table():
    mm = source_manifest.build_source_manifest(MATH_PAGES, document_id="math.pdf", document_sha256=SHA)
    fq_math = [i["quote"] for i in mm["items"] if i["kind"] == "FORMULA"]
    assert any("ax² + bx + c = 0" in q for q in fq_math), fq_math
    assert not any(q.startswith("c = 0") for q in fq_math), fq_math

    mp = source_manifest.build_source_manifest(PHYS_PAGES, document_id="phys.pdf", document_sha256=SHA)
    fq_phys = [i["quote"] for i in mp["items"] if i["kind"] == "FORMULA"]
    assert any("1/Rtđ = 1/R₁ + 1/R₂" in q for q in fq_phys), fq_phys
    assert not any(q.startswith("ng =") for q in fq_phys), fq_phys
    assert not any(i["pdf_page"] == 5 and i["kind"] == "FORMULA" for i in mp["items"]), [
        i for i in mp["items"] if i["pdf_page"] == 5 and i["kind"] == "FORMULA"
    ]


def test_p0b_verify_anchor_statuses_and_aliases():
    pages = ["Định luật Ohm: U = I × R (Ω).\nHiệu điện thế đo bằng V.", "Bài tập A: R = 15 Ω, U = 30 V."]
    ver = source_manifest.DEFAULT_EXTRACTION_VERSION
    m = source_manifest.build_source_manifest(pages, document_id="p.pdf", document_sha256=SHA, extraction_version=ver)
    item = [i for i in m["items"] if i["kind"] == "EXERCISE" and i["label"] == "A"][0]
    good = source_manifest.anchor_for_item(item, kb_name="kb-p")
    res = source_manifest.verify_anchor_against_pages(good, pages, document_sha256=SHA, extraction_version=ver)
    assert res["status"] == "VERIFIED_EXACT"

    # Legacy end=0 anchor is flagged, never fabricated as verified
    legacy = dict(good, span={"start": 0, "end": 0})
    assert source_manifest.verify_anchor_against_pages(legacy, pages, document_sha256=SHA, extraction_version=ver)["status"] == "LEGACY_UNBOUNDED_END_ZERO"
    # Wrong document hash
    assert source_manifest.verify_anchor_against_pages(good, pages, document_sha256="e" * 64, extraction_version=ver)["status"] == "WRONG_DOCUMENT_HASH"
    # Wrong extraction version
    assert source_manifest.verify_anchor_against_pages(good, pages, document_sha256=SHA, extraction_version="old-v0")["status"] == "WRONG_EXTRACTION_VERSION"
    # Out of bounds span
    oob = dict(good, span={"start": 0, "end": 9999})
    assert source_manifest.verify_anchor_against_pages(oob, pages, document_sha256=SHA, extraction_version=ver)["status"] == "INVALID_SPAN"
    # Ambiguous quote (appears twice on page)
    dup_pages = ["U = I × R. Sau đó nhắc lại U = I × R."]
    amb = dict(good, pdf_page=1, quote="U = I × R", span=None)
    assert source_manifest.verify_anchor_against_pages(amb, dup_pages, document_sha256=SHA, extraction_version=ver)["status"] == "AMBIGUOUS_MATCH"
    # Text mismatch
    bad_q = dict(good, quote="P = 999 W")
    assert source_manifest.verify_anchor_against_pages(bad_q, pages, document_sha256=SHA, extraction_version=ver)["status"] == "TEXT_MISMATCH"
    # Missing anchor
    assert source_manifest.verify_anchor_against_pages({}, pages, document_sha256=SHA, extraction_version=ver)["status"] == "MISSING_ANCHOR"
    # Alias precedence: source_anchors > sourceAnchors > params.anchors
    block = {
        "source_anchors": [{"ref": "a.pdf", "quote": "q1"}],
        "sourceAnchors": [{"ref": "b.pdf", "quote": "q2"}],
        "params": {"anchors": [{"ref": "c.pdf", "quote": "q3"}]},
    }
    normed = source_manifest.normalize_anchors(block)
    assert [a["alias_source"] for a in normed] == ["source_anchors", "sourceAnchors", "params.anchors"]


# ── P0-A: Question ownership, deduplication, and reuse ────────────────────────

def test_p0a_canonical_ownership_assigns_single_owner_per_exercise():
    mm = source_manifest.build_source_manifest(MATH_PAGES, document_id="math.pdf", document_sha256=SHA)
    math_chapters = [
        Chapter(id="ch_ov", title="Cách đọc cuốn sách này", content_type=ContentType.OVERVIEW),
        Chapter(id="ch_para", title="Hàm số y = ax² và đồ thị parabol", learning_objectives=["Lập bảng giá trị và kiểm tra điểm thuộc parabol"]),
        Chapter(id="ch_quad", title="Phương trình bậc hai và hệ thức Vi-ét", learning_objectives=["Tính biệt thức Δ và vận dụng Vi-ét"]),
        Chapter(id="ch_sys", title="Giải bài toán bằng cách lập hệ phương trình", learning_objectives=["Lập hệ hai ẩn giải bài toán thực tế"]),
    ]
    ownership = source_manifest.assign_canonical_owners(math_chapters, [mm])
    ex_by_label = {i["label"]: i["id"] for i in mm["items"] if i["kind"] == "EXERCISE"}
    assert ownership["owners"][ex_by_label["A"]]["primary_owner_chapter_id"] == "ch_para"
    assert ownership["owners"][ex_by_label["B"]]["primary_owner_chapter_id"] == "ch_quad"
    assert ownership["owners"][ex_by_label["C"]]["primary_owner_chapter_id"] == "ch_sys"
    # Exclusive ownership: each chapter only receives its owned exercises
    assert ex_by_label["A"] in math_chapters[1].source_item_ids
    assert ex_by_label["A"] not in math_chapters[2].source_item_ids
    assert ex_by_label["C"] not in math_chapters[1].source_item_ids

    mp = source_manifest.build_source_manifest(PHYS_PAGES, document_id="phys.pdf", document_sha256=SHA)
    phys_chapters = [
        Chapter(id="ch_ohm", title="Các đại lượng điện và định luật Ohm", learning_objectives=["Vận dụng U = I × R tính U, I, R"]),
        Chapter(id="ch_sp", title="Mạch nối tiếp, song song và điện trở tương đương", learning_objectives=["Tính điện trở tương đương Rtđ"]),
        Chapter(id="ch_pe", title="Công suất điện và điện năng", learning_objectives=["Tính công suất P, điện năng E theo kWh và J"]),
    ]
    p_own = source_manifest.assign_canonical_owners(phys_chapters, [mp])
    p_ex = {i["label"]: i["id"] for i in mp["items"] if i["kind"] == "EXERCISE"}
    assert p_own["owners"][p_ex["A"]]["primary_owner_chapter_id"] == "ch_ohm"
    assert p_own["owners"][p_ex["B"]]["primary_owner_chapter_id"] == "ch_ohm"
    assert p_own["owners"][p_ex["C"]]["primary_owner_chapter_id"] == "ch_sp"
    assert p_own["owners"][p_ex["D"]]["primary_owner_chapter_id"] == "ch_sp"
    assert p_own["owners"][p_ex["E"]]["primary_owner_chapter_id"] == "ch_pe"
    assert p_own["owners"][p_ex["F"]]["primary_owner_chapter_id"] == "ch_pe"


def test_p0a_validate_question_ownership_catches_bad_reuse_and_allows_justified_review():
    mp = source_manifest.build_source_manifest(PHYS_PAGES, document_id="phys.pdf", document_sha256=SHA)
    ex_a = [i for i in mp["items"] if i["kind"] == "EXERCISE" and i["label"] == "A"][0]
    chapters = [
        Chapter(id="ch_ohm", title="Các đại lượng điện và định luật Ohm", source_item_ids=[ex_a["id"]]),
        Chapter(id="ch_pe", title="Công suất điện và điện năng", source_item_ids=[]),
    ]
    q_primary = {
        "source_item_id": ex_a["id"],
        "source_item_ids": [ex_a["id"]],
        "question_id": "q_ohm_a",
        "question_instance_id": "qi_ohm_a_1",
        "primary_owner_chapter_id": "ch_ohm",
        "placement_chapter_id": "ch_ohm",
        "primary_skill_ids": ["ohm"],
        "placement_skill_ids": ["ohm"],
        "reuse_type": "PRIMARY",
        "reuse_reason": "",
        "content_hash": "h1",
        "generation_version": "v2",
        "question": ex_a["quote"],
        "correct_answer": "I = 2 A",
        "provenance": {"origin": "SOURCE_EXACT", "document_sha256": SHA},
    }
    # 1. Valid cumulative review placement in power/energy chapter is ALLOWED
    q_review = dict(
        q_primary,
        question_instance_id="qi_ohm_a_review_2",
        placement_chapter_id="ch_pe",
        placement_skill_ids=["ohm"],
        reuse_type="CUMULATIVE_ASSESSMENT",
        reuse_reason="Ôn tập định luật Ohm khi tính công suất P = U×I.",
    )
    ok_res = integrity.validate_question_ownership(
        [
            {"id": "pg1", "chapter_id": "ch_ohm", "blocks": [{"id": "b1", "type": "quiz", "payload": {"questions": [q_primary]}}]},
            {"id": "pg2", "chapter_id": "ch_pe", "blocks": [{"id": "b2", "type": "quiz", "payload": {"questions": [q_review]}}]},
        ],
        chapters,
        manifest={"items": [ex_a]},
    )
    assert ok_res["valid"] is True, ok_res["violations"]

    # Orphan exercises (B..F missing from pages) are caught when checked against the full manifest
    orphan_res = integrity.validate_question_ownership(
        [
            {"id": "pg1", "chapter_id": "ch_ohm", "blocks": [{"id": "b1", "type": "quiz", "payload": {"questions": [q_primary]}}]},
        ],
        chapters,
        manifest=mp,
    )
    assert any(v["code"] == "ORPHAN_SOURCE_EXERCISE" for v in orphan_res["violations"])

    # 2. Unjustified clone with duplicate question_instance_id is REJECTED
    q_bad_clone = dict(q_primary, placement_chapter_id="ch_pe")
    bad_res = integrity.validate_question_ownership(
        [
            {"id": "pg1", "chapter_id": "ch_ohm", "blocks": [{"id": "b1", "type": "quiz", "payload": {"questions": [q_primary]}}]},
            {"id": "pg2", "chapter_id": "ch_pe", "blocks": [{"id": "b2", "type": "quiz", "payload": {"questions": [q_bad_clone]}}]},
        ],
        chapters,
        manifest=mp,
    )
    assert bad_res["valid"] is False
    codes = {v["code"] for v in bad_res["violations"]}
    assert "DUPLICATE_QUESTION_INSTANCE_ID" in codes
    assert "UNJUSTIFIED_CROSS_CHAPTER_REUSE" in codes

    # 3. Same question_id with divergent content_hash is REJECTED
    q_divergent = dict(q_review, content_hash="h_DIFFERENT", question="Different stem?")
    div_res = integrity.validate_question_ownership(
        [
            {"id": "pg1", "chapter_id": "ch_ohm", "blocks": [{"id": "b1", "type": "quiz", "payload": {"questions": [q_primary]}}]},
            {"id": "pg2", "chapter_id": "ch_pe", "blocks": [{"id": "b2", "type": "quiz", "payload": {"questions": [q_divergent]}}]},
        ],
        chapters,
        manifest=mp,
    )
    assert any(v["code"] == "QUESTION_ID_CONTENT_DIVERGENCE" for v in div_res["violations"])

    # 4. Separate question_id with identical prompt text is REJECTED
    q_prompt_dup = dict(q_primary, question_id="q_fake_other", question_instance_id="qi_fake_2")
    dup_res = integrity.validate_question_ownership(
        [
            {"id": "pg1", "chapter_id": "ch_ohm", "blocks": [{"id": "b1", "type": "quiz", "payload": {"questions": [q_primary, q_prompt_dup]}}]},
        ],
        chapters,
        manifest=mp,
    )
    assert any(v["code"] == "DUPLICATE_PROMPT_DIFFERENT_ID" for v in dup_res["violations"])


def test_p0a_progress_tracks_instances_independently():
    p = Progress(book_id="bk_t")
    progress_ops.record_attempt(
        p, page_id="pg1", block_id="b1", question_id="q_shared",
        question_instance_id="qi_1", user_answer="2 A", is_correct=True,
        page_to_chapter={"pg1": "c1", "pg2": "c2"},
    )
    progress_ops.record_attempt(
        p, page_id="pg1", block_id="b1", question_id="q_shared",
        question_instance_id="qi_2", user_answer="5 A", is_correct=False,
        page_to_chapter={"pg1": "c1", "pg2": "c2"},
    )
    assert p.score == 1
    assert p.weak_chapters == ["c1"]


# ── P0-C: Independent deterministic oracles for Math A–C & Physics A–F ────────

def test_p0c_independent_oracles_math_a_b_c_and_physics_a_to_f():
    # Math A: y=2x² at x=-2,0,2 -> 8,0,8; (2,8) belongs
    assert integrity.verify_math_parabola(2, [-2, 0, 2], [8, 0, 8], point=(2, 8), claimed_on_graph=True)["status"] == "VERIFIED"
    assert integrity.verify_math_parabola(2, [-2, 0, 2], [8, 0, -8])["status"] == "INCORRECT"
    assert integrity.verify_math_parabola(2, [], [], point=(2, 8), claimed_on_graph=False)["status"] == "INCORRECT"

    # Math B: x²-7x+10=0 -> roots 2,5, sum=7, product=10, (x1-x2)^2=9
    assert integrity.verify_quadratic_viete(1, -7, 10, claimed_roots=[2, 5], claimed_sum=7, claimed_product=10, claimed_diff_sq=9)["status"] == "VERIFIED"
    assert integrity.verify_quadratic_viete(1, -7, 10, claimed_roots=[2, 5], claimed_diff_sq=25)["status"] == "INCORRECT"

    # Math C: 2x+3y=210000, 3x+2y=240000 -> x=60000, y=30000 VND
    assert integrity.verify_linear_system_2x2(2, 3, 210000, 3, 2, 240000, claimed_x=60000, claimed_y=30000)["status"] == "VERIFIED"
    assert integrity.verify_linear_system_2x2(2, 3, 210000, 3, 2, 240000, claimed_x=30000, claimed_y=60000)["status"] == "INCORRECT"

    # Physics A..F
    assert integrity.verify_ohm(u=30, r=15, claimed_value=2, claimed_unit="A")["status"] == "VERIFIED"
    assert integrity.verify_ohm(u=30, r=15, claimed_value=2, claimed_unit="V")["status"] == "INCORRECT"
    assert integrity.verify_ohm(i="0.2", r=40, claimed_value=8, claimed_unit="V")["status"] == "VERIFIED"
    assert integrity.verify_series_circuit(5, 10, u=30, claimed_req=15, claimed_req_unit="Ω", claimed_i=2, claimed_i_unit="A")["status"] == "VERIFIED"
    assert integrity.verify_series_circuit(5, 10, u=30, claimed_req=15, claimed_req_unit="Ω", claimed_i=None)["status"] == "INCORRECT"
    assert integrity.verify_parallel_resistors(12, 6, claimed_req=4, claimed_req_unit="Ω")["status"] == "VERIFIED"
    assert integrity.verify_parallel_resistors(12, 6, claimed_req=18, claimed_req_unit="Ω")["status"] == "INCORRECT"
    assert integrity.verify_electric_energy(100, 3, claimed_kwh="0.3", claimed_j=1080000)["status"] == "VERIFIED"
    assert integrity.verify_electric_energy(100, 3, claimed_kwh="0.3", claimed_j=360000)["status"] == "INCORRECT"
    assert integrity.verify_electric_power(u=12, i=2, claimed_p=24, claimed_unit="W")["status"] == "VERIFIED"
    assert integrity.verify_electric_power(u=12, i=2, claimed_p=24, claimed_unit="J")["status"] == "INCORRECT"


# ── P1-D: Curriculum DAG cycles, roles, and subject rule packs ────────────────

def test_p1d_dag_cycles_and_math_rule_pack():
    # Direct cycle in validate_prerequisites must report diagnostic cycle path
    cyc = [
        {"id": "c1", "title": "Chương A", "prerequisite_ids": ["c2"]},
        {"id": "c2", "title": "Chương B", "prerequisite_ids": ["c1"]},
    ]
    res = prerequisites.validate_prerequisites(cyc)
    assert res["valid"] is False
    assert any(v["code"] == "CHAPTER_CYCLE" and "c1" in v["detail"] and "c2" in v["detail"] for v in res["violations"])

    # Math overview chapter mentioning "ôn tập" must NOT be flagged as Physics review
    math_ch = [
        {"id": "ch_ov", "title": "Cách đọc cuốn sách này", "content_type": "overview"},
        {"id": "ch_scope", "title": "Phạm vi nội dung tài liệu", "learning_objectives": ["Nhận biết nội dung ôn tập Toán 9."]},
        {"id": "ch_quad", "title": "Phương trình bậc hai và biệt thức Δ"},
        {"id": "ch_viete", "title": "Hệ thức Vi-ét", "prerequisite_ids": ["ch_quad"]},
        {"id": "ch_para", "title": "Hàm số y = ax² và đồ thị", "prerequisite_ids": ["ch_viete"]},
    ]
    m_res = prerequisites.validate_prerequisites(math_ch, subject="math")
    assert m_res["stages"].get("ch_scope") != "review"
    assert any(v["code"] == "SPURIOUS_DEPENDENCY" for v in m_res["violations"])

    # Misplaced overview midway must be flagged
    mid_ov = [
        {"id": "c1", "title": "Phương trình bậc hai"},
        {"id": "c2", "title": "Tổng quan tài liệu", "content_type": "overview"},
    ]
    ov_res = prerequisites.validate_prerequisites(mid_ov, subject="math")
    assert any(v["code"] == "MISPLACED_OVERVIEW" for v in ov_res["violations"])

    # Valid alternate Math order (parabola before quadratic, no Viète dependency) passes
    good_math = [
        {"id": "ch_ov", "title": "Cách đọc", "content_type": "overview"},
        {"id": "ch_para", "title": "Hàm số y = ax² và đồ thị"},
        {"id": "ch_quad", "title": "Phương trình bậc hai"},
        {"id": "ch_viete", "title": "Hệ thức Vi-ét", "prerequisite_ids": ["ch_quad"]},
        {"id": "ch_sys", "title": "Hệ phương trình hai ẩn"},
    ]
    assert prerequisites.validate_prerequisites(good_math, subject="math")["valid"] is True


def test_p1d_spine_synthesizer_never_silently_drops_chapter_cycles():
    from deeptutor.book.agents.spine_synthesizer import SpineSynthesizer
    from deeptutor.book.models import BookProposal

    synth = SpineSynthesizer(max_rounds=1)
    payload = {
        "concept_graph": {"nodes": [], "edges": []},
        "chapters": [
            {"title": "Chương 1", "prerequisites": ["Chương 2"]},
            {"title": "Chương 2", "prerequisites": ["Chương 1"]},
        ],
    }
    with pytest.raises(ValueError, match="[Cc]ycle"):
        synth._materialise(book_id="bk_c", proposal=BookProposal(title="T"), payload=payload, exploration=None)


# ── P1-E: Malicious payload safety & server-side grading ──────────────────────

@pytest.mark.parametrize("code,render_type", [
    ("<html><script>window.parent.postMessage('x','*')</script></html>", "html"),
    ("<html><script>window.top.location='https://evil.test'</script></html>", "html"),
    ("<html><script>localStorage.getItem('tok')</script></html>", "html"),
    ("<html><script>fetch('/api/secret')</script></html>", "html"),
    ("<html><script>eval('1+1')</script></html>", "html"),
    ("<html><meta http-equiv='refresh' content='0;url=https://evil.test'></html>", "html"),
    ("<svg><animate attributeName='href' values='javascript:alert(1)'/></svg>", "svg"),
    ("<svg><feImage href='https://evil.test/x.png'/></svg>", "svg"),
    ("<svg><image xlink:href='https://evil.test/x.png'/></svg>", "svg"),
    ("<svg><style>@import url('https://evil.test/x.css');</style></svg>", "svg"),
    ("%%{init: {'theme': 'base'}}%%\ngraph TD; A-->B;", "mermaid"),
    ("graph TD; A-->B; click A \"javascript:alert(1)\"", "mermaid"),
])
def test_p1e_interactive_safety_blocks_malicious_payloads(code, render_type):
    safe, reasons = integrity.interactive_safety(code, render_type)
    assert safe is False and reasons


def test_p1e_server_side_grading_with_units_and_tolerance():
    q_num = {"question_id": "q1", "question_type": "numeric", "correct_answer": "0,3 kWh", "unit": "kWh", "tolerance": 0.001}
    assert integrity.grade_quiz_answer(q_num, "0.3 kWh")["is_correct"] is True
    assert integrity.grade_quiz_answer(q_num, "0.3 J")["is_correct"] is False
    assert integrity.grade_quiz_answer(q_num, "0.3005 kWh")["is_correct"] is True
    assert integrity.grade_quiz_answer(q_num, "0.5 kWh")["is_correct"] is False

    q_mc = {"question_id": "q2", "question_type": "multiple_choice", "options": {"A": "1", "B": "2", "C": "3"}, "correct_answer": ["A", "C"]}
    assert integrity.grade_quiz_answer(q_mc, ["C", "A"])["is_correct"] is True
    assert integrity.grade_quiz_answer(q_mc, ["A"])["is_correct"] is False

    q_written = {"question_id": "q3", "question_type": "written", "correct_answer": "I = 2 A"}
    assert integrity.grade_quiz_answer(q_written, "some text")["is_correct"] is None


def test_p0a_quiz_generator_emits_canonical_ownership_and_instance_ids():
    mp = source_manifest.build_source_manifest(PHYS_PAGES, document_id="phys.pdf", document_sha256=SHA)
    ex_e = [i for i in mp["items"] if i["kind"] == "EXERCISE" and i["label"] == "E"][0]
    ans_e = [i for i in mp["items"] if i["kind"] == "ANSWER" and i["label"] == "E"][0]
    built = QuizGenerator._source_preserving_questions(
        [(ex_e, ans_e)],
        2,
        "blk_1",
        book_id="bk_phys",
        page_id="pg_1",
        chapter_id="ch_pe",
        owner_map={ex_e["id"]: "ch_pe"},
    )
    assert built is not None
    q = built[0][0]
    assert q["source_item_id"] == ex_e["id"]
    assert q["primary_owner_chapter_id"] == "ch_pe"
    assert q["placement_chapter_id"] == "ch_pe"
    assert q["reuse_type"] == "PRIMARY"
    assert q["question_instance_id"].startswith("qi-")
    assert q["content_hash"] and len(q["content_hash"]) == 64
    assert q["provenance"]["document_sha256"] == SHA
    # Different block produces distinct instance_id while preserving canonical question_id
    built2 = QuizGenerator._source_preserving_questions(
        [(ex_e, ans_e)],
        2,
        "blk_2",
        book_id="bk_phys",
        page_id="pg_2",
        chapter_id="ch_rev",
        owner_map={ex_e["id"]: "ch_pe"},
        reuse_map={ex_e["id"]: {"reuse_type": "CUMULATIVE_ASSESSMENT", "reuse_reason": "Ôn tập đổi đơn vị."}},
    )
    q2 = built2[0][0]
    assert q2["question_id"] == q["question_id"]
    assert q2["question_instance_id"] != q["question_instance_id"]
    assert q2["reuse_type"] == "CUMULATIVE_ASSESSMENT"


def test_live_bug_ai_pipeline_questions_get_scoped_ids_and_provenance():
    """Live Math 9 bk_1a14567c35 regression: unscoped q_1 from two AI quiz blocks collided."""
    summary_a = {
        "results": [
            {
                "success": True,
                "qa_pair": {
                    "question_id": "q_1",
                    "question": "Phương trình bậc hai nào có Δ = 1?",
                    "question_type": "short_answer",
                    "correct_answer": "2x^2 - 3x + 1 = 0",
                    "explanation": "Δ = 9 - 8 = 1",
                },
            }
        ]
    }
    summary_b = {
        "results": [
            {
                "success": True,
                "qa_pair": {
                    "question_id": "q_1",
                    "question": "Giải hệ x + y = 5 và x - y = 1.",
                    "question_type": "short_answer",
                    "correct_answer": "x = 3, y = 2",
                    "explanation": "Cộng hai phương trình được 2x = 6.",
                },
            }
        ]
    }
    qa = QuizGenerator._extract_questions(
        summary_a, book_id="bk_m", page_id="pg_1", block_id="blk_1", chapter_id="ch_1"
    )
    qb = QuizGenerator._extract_questions(
        summary_b, book_id="bk_m", page_id="pg_2", block_id="blk_2", chapter_id="ch_2"
    )
    assert qa[0]["question_id"] != qb[0]["question_id"]
    assert qa[0]["question_id"].startswith("q-")
    assert qa[0]["question_instance_id"].startswith("qi-")
    assert qa[0]["primary_owner_chapter_id"] == "ch_1"
    assert qa[0]["placement_chapter_id"] == "ch_1"
    assert qa[0]["reuse_type"] == "PRIMARY"
    assert qa[0]["provenance"]["origin"] == "AI_ADDED"
    assert len(qa[0]["content_hash"]) == 64

    pages = [
        {"id": "pg_1", "chapter_id": "ch_1", "blocks": [{"id": "blk_1", "type": "quiz", "payload": {"questions": qa}}]},
        {"id": "pg_2", "chapter_id": "ch_2", "blocks": [{"id": "blk_2", "type": "quiz", "payload": {"questions": qb}}]},
    ]
    chapters = [{"id": "ch_1", "title": "PT bậc hai"}, {"id": "ch_2", "title": "Hệ PT"}]
    own = integrity.validate_question_ownership(pages, chapters)
    assert own["valid"] is True, own["violations"]


def test_live_bug_unresolved_and_self_prerequisite_diagnostics():
    """Live Physics 9 bk_fc543baf77 regression: _topological_sort must distinguish self, missing, and ambiguous refs."""
    from deeptutor.book.agents.spine_synthesizer import _topological_sort

    ch_ohm = Chapter(id="ch_ohm", title="Định luật Ohm", order=0, prerequisites=[])
    ch_pow_self = Chapter(id="ch_pow", title="Công suất điện", order=1, prerequisites=["Công suất điện"])
    with pytest.raises(ValueError, match="Self-prerequisite forbidden"):
        _topological_sort([ch_ohm, ch_pow_self], ConceptGraph(nodes=[], edges=[]))

    ch_pow_miss = Chapter(id="ch_pow", title="Công suất điện và điện năng", order=1, prerequisites=["Điện trở"])
    with pytest.raises(ValueError, match="Valid chapter titles/ids"):
        _topological_sort([ch_ohm, ch_pow_miss], ConceptGraph(nodes=[], edges=[]))

    ch_dup1 = Chapter(id="ch_a", title="Tổng quan", order=0, prerequisites=[])
    ch_dup2 = Chapter(id="ch_b", title="Tổng quan", order=1, prerequisites=[])
    ch_c = Chapter(id="ch_c", title="Ứng dụng", order=2, prerequisites=["Tổng quan"])
    with pytest.raises(ValueError, match="Ambiguous prerequisite"):
        _topological_sort([ch_dup1, ch_dup2, ch_c], ConceptGraph(nodes=[], edges=[]))


def test_live_bug_confirm_proposal_returns_422_for_validation_error():
    """Validation ValueError in confirm_proposal must return 422, not 404."""
    import pathlib

    src = pathlib.Path(r"p:\TelentPrepAI_Test\vendor\deeptutor\deeptutor\api\routers\book.py").read_text(encoding="utf-8")
    idx = src.index('async def confirm_proposal(')
    snippet = src[idx : idx + 1200]
    assert "422" in snippet
    assert "not found" in snippet.lower()

