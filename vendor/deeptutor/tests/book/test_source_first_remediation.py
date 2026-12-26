"""Hồi quy Source-First: manifest nguồn, tiên quyết ngữ nghĩa, cổng học thuật, an toàn payload.

Các fixture dưới đây sao chép đúng dữ kiện bắt buộc trong hai PDF gốc
(Toán trang 6 A/B/C; Vật lí E và ví dụ 5 kWh/J) để khóa hành vi trước khi vá.
"""
from __future__ import annotations

import pytest

from deeptutor.book.integrity import interactive_safety, payload_safety, sanitize_learner_text
from deeptutor.book.models import Chapter, ConceptEdge, ConceptGraph, ConceptNode
from deeptutor.book.prerequisites import validate_prerequisites
from deeptutor.book.source_manifest import (
    anchor_for_item,
    build_source_manifest,
    coverage_audit,
    distinctive_tokens,
    match_items_to_chapter,
)

MATH_PAGES = [
    "TÀI LIỆU HỌC TẬP\nÔN TẬP TOÁN 9\nPhạm vi: Hàm số y = ax² · Phương trình bậc hai · Hệ phương trình hai ẩn.",
    "01 / Mục tiêu và cấu trúc kiến thức\nHàm số y = ax² Lập bảng giá trị, nhận biết đồ thị parabol và tìm điểm thuộc đồ thị.\n"
    "Phương trình bậc hai Tính biệt thức Δ, xét nghiệm; vận dụng hệ thức Vi-ét.\n"
    "Hệ phương trình hai ẩn Lập hệ từ lời văn, giải hệ bằng thế/cộng đại số.",
    "02 / Hàm số bậc hai: y = ax²\nVới số thực a khác 0, hàm số y = ax² có đồ thị là một parabol.\n"
    "Ví dụ 1: Lập bảng và vẽ đồ thị\nXét hàm số y = 0,5x².\n"
    "Ví dụ 2: Kiểm tra điểm thuộc parabol\nĐiểm M(2;2) thuộc đồ thị y = 0,5x² vì 0,5 × 2² = 2. Điểm N(2;3) không thuộc đồ thị.",
    "03 / Phương trình bậc hai và hệ thức Vi-ét\nPhương trình bậc hai một ẩn có dạng ax² + bx + c = 0 với a != 0. Ta dùng biệt thức Δ = b² - 4ac.\n"
    "Ví dụ 3: Giải phương trình\nGiải phương trình x² - 5x + 6 = 0. Hai nghiệm là x₁ = 2 và x₂ = 3.",
    "04 / Bài toán thực tế bằng hệ phương trình\nVí dụ 4: Giá vở và bút\n3x + 2y = 55 ; 2x + 3y = 45 nên x = 15, y = 5.",
    "05 / Bài tập tự luyện và đáp án\n"
    "Bài A — Hàm số: Cho y = 2x². (a) Tính y khi x = -2, 0, 2. (b) Xác định xem điểm A(2;8) có thuộc đồ thị hay không.\n"
    "Bài B — Phương trình bậc hai: Giải x² - 7x + 10 = 0. Tính tổng, tích và bình phương hiệu hai nghiệm.\n"
    "Bài C — Bài toán thực tế: Một điểm tham quan bán 2 vé người lớn và 3 vé học sinh được 210.000 đồng; "
    "bán 3 vé người lớn và 2 vé học sinh được 240.000 đồng. Tính giá một vé mỗi loại.\n"
    "Đáp án kèm lập luận\n"
    "Bài A: (a) y = 8, 0, 8. (b) A(2;8) thuộc đồ thị do 2 × 2² = 8.\n"
    "Bài B: Δ = (-7)² - 4 × 1 × 10 = 9. Hai nghiệm là x = 2 và x = 5. Tổng bằng 7, tích bằng 10, (x₁ - x₂)² = 9.\n"
    "Bài C: 2x+3y=210, 3x+2y=240. x = 60, y = 30. Giá vé là 60.000đ và 30.000đ.",
]

PHYS_PAGES = [
    "Mục tiêu: phân biệt các đại lượng và đơn vị; vận dụng U = I×R; tính điện trở tương đương; tính P và E với đơn vị đúng.",
    "01 / Các đại lượng điện và định luật Ohm\nHiệu điện thế U có đơn vị vôn (V); cường độ dòng điện I có đơn vị ampe (A); điện trở R có đơn vị ôm (Ω).\n"
    "Ví dụ 1: Điện trở 6 Ω được đặt dưới hiệu điện thế 12 V. I = U/R = 12/6 = 2 A.\n"
    "Bài tập A: Điện trở R = 15 Ω, hiệu điện thế U = 30 V. Tính I.\n"
    "Bài tập B: Dòng điện I = 0,2 A chạy qua điện trở R = 40 Ω. Tính U.",
    "02 / Điện trở mắc nối tiếp và song song\nMắc nối tiếp: Rtđ = R₁ + R₂. Mắc song song: 1/Rtđ = 1/R₁ + 1/R₂.\n"
    "Ví dụ 3: R₁ = 4 Ω, R₂ = 8 Ω mắc nối tiếp. Rtđ = 12 Ω.\n"
    "Ví dụ 4: R₁ = 6 Ω, R₂ = 3 Ω mắc song song. Rtđ = 2 Ω.\n"
    "Bài tập C: R₁ = 5 Ω và R₂ = 10 Ω mắc nối tiếp vào nguồn 30 V. Tính Rtđ và I.\n"
    "Bài tập D: R₁ = 12 Ω và R₂ = 6 Ω mắc song song. Tính Rtđ.",
    "03 / Công suất điện và điện năng\nCông suất điện P = U × I, đơn vị watt (W).\n"
    "Điện năng E = P × t. Nếu P bằng kilowatt và t bằng giờ thì E có đơn vị kWh. 1 kWh = 3 600 000 J.\n"
    "Ví dụ 5: Thiết bị 60 W hoạt động trong 2 giờ. E = 0,06 kW × 2 h = 0,12 kWh = 432 000 J.\n"
    "Bài tập E: Một thiết bị hoạt động ở công suất 100 W trong 3 giờ. Tính điện năng theo kWh và J.\n"
    "Bài tập F: Một điện trở có U = 12 V và I = 2 A. Tính công suất điện.",
    "Bài tập\nA I = 30/15 = 2 A\nB U = 0,2 × 40 = 8 V\nC R tương đương = 5 + 10 = 15 Ω; I = 30/15 = 2 A\n"
    "D 1/R = 1/12 + 1/6 = 1/4; R = 4 Ω\nE E = 0,1 kW × 3 h = 0,3 kWh = 1 080 000 J\nF P = 12 × 2 = 24 W\n"
    "Skill 1: Nhận diện đại lượng điện và áp dụng định luật Ohm.\n"
    "Skill 2: Phân tích mạch điện trở nối tiếp và song song.\n"
    "Skill 3: Tính công suất và điện năng.\n"
    "Quan hệ tiên quyết: Skill 1 trước Skill 2; Skill 1 trước Skill 3.",
]

SHA = "a" * 64


def _manifest(pages, doc):
    return build_source_manifest(pages, document_id=doc, document_sha256=SHA, kb_name="kb-test")


def _by_label(manifest, kind, label):
    return [i for i in manifest["items"] if i["kind"] == kind and i.get("label") == label]


def test_manifest_enumerates_math_exercises_with_answers():
    m = _manifest(MATH_PAGES, "toan9.pdf")
    assert m["document_sha256"] == SHA
    for letter in "ABC":
        ex = _by_label(m, "EXERCISE", letter)
        assert ex and ex[0]["required"] is True and ex[0]["pdf_page"] == 6
    ans_c = _by_label(m, "ANSWER", "C")
    assert ans_c
    tokens = " ".join(ans_c[0]["required_tokens"] + ans_c[0].get("expected_tokens", []))
    assert "60" in tokens and "30" in tokens
    # Ví dụ bắt buộc phải có mặt
    for n in "1234":
        assert _by_label(m, "WORKED_EXAMPLE", n), n


def test_manifest_enumerates_phys_E_example5_and_formulas():
    m = _manifest(PHYS_PAGES, "vatli9.pdf")
    ex_e = _by_label(m, "EXERCISE", "E")
    assert ex_e and ex_e[0]["required"] is True
    joined = " ".join(i["quote"] for i in m["items"])
    assert "100 W" in joined and "3 giờ" in joined
    ex5 = _by_label(m, "WORKED_EXAMPLE", "5")
    assert ex5
    all_tokens = " ".join(t for i in m["items"] for t in i["required_tokens"])
    norm = all_tokens.replace(" ", "").replace(".", "").replace(",", "").casefold()
    assert "0,3kwh" in all_tokens.casefold()
    assert "1080000" in norm
    assert "432000" in norm
    formula_quotes = " ".join(i["quote"] for i in m["items"] if i["kind"] == "FORMULA")
    assert "P=U" in formula_quotes.replace(" ", "") or "P = U" in formula_quotes
    assert "kWh" in formula_quotes and ("3 600 000" in formula_quotes or "3600000" in formula_quotes.replace(" ", ""))


def test_coverage_partial_is_not_pass():
    m = _manifest(PHYS_PAGES, "vatli9.pdf")
    # Chỉ có Rtđ, thiếu I -> PARTIAL cho bài C; thiếu hoàn toàn E.
    candidates = [("pg1#blocks/0", "Bài tập nối tiếp R₁=5Ω R₂=10Ω nguồn 30V tính Rtđ = 15Ω")]
    audit = coverage_audit(m, candidates)
    rows = {r["item_id"]: r for r in audit["rows"]}
    ex_c = _by_label(m, "EXERCISE", "C")[0]
    assert rows[ex_c["id"]]["status"] == "PARTIAL"
    assert audit["blocked"] is True
    assert any(b.startswith("missing:") or b.startswith("partial:") for b in audit["blockers"])


def test_coverage_semantic_equivalent_passes():
    m = _manifest(PHYS_PAGES, "vatli9.pdf")
    ex_e = _by_label(m, "EXERCISE", "E")[0]
    text = ("Thiết bị 100 W chạy 3 giờ. Điện năng E = 0,1 kW × 3 h = 0,3 kWh = 1 080 000 J.")
    audit = coverage_audit(m, [("pg#blocks/1", text)])
    rows = {r["item_id"]: r for r in audit["rows"]}
    assert rows[ex_e["id"]]["status"] in ("EXACT", "SEMANTIC_EQUIVALENT")


def test_anchor_for_item_is_verifiable_and_path_free():
    m = _manifest(PHYS_PAGES, "vatli9.pdf")
    item = _by_label(m, "EXERCISE", "E")[0]
    anchor = anchor_for_item(item, kb_name="kb-test")
    assert anchor["document_sha256"] == SHA
    assert anchor["source_document_sha256"] == SHA
    assert anchor["pdf_page"] == item["pdf_page"]
    assert anchor["chunk_id"] and anchor["quote"] == item["quote"]
    assert anchor["item_id"] == item["id"]
    assert "\\" not in anchor["ref"] and ":" not in anchor["ref"].split("/")[-1]
    assert anchor["origin"] in ("SOURCE_EXACT", "SOURCE_DERIVED")


def test_distinctive_tokens_keep_units_and_formulas():
    toks = distinctive_tokens("Thiết bị 100 W trong 3 giờ, E = P × t, 1 kWh = 3 600 000 J")
    joined = " ".join(toks).casefold()
    assert "100" in joined and "kwh" in joined


def test_match_items_to_chapter_by_keywords():
    m = _manifest(PHYS_PAGES, "vatli9.pdf")
    ids = match_items_to_chapter(
        "Công suất điện và điện năng", ["Tính công suất P và điện năng E theo kWh và J"], m)
    labels = {i["label"] for i in m["items"] if i["id"] in ids and i["kind"] == "EXERCISE"}
    assert "E" in labels or "F" in labels


def _reversed_phys_chapters():
    return [
        {"id": "ch_power", "title": "Công suất điện và tính toán mạch điện", "prerequisite_ids": []},
        {"id": "ch_ohm", "title": "Phần tử ohmic và định luật Ohm", "prerequisite_ids": ["ch_power"]},
        {"id": "ch_review", "title": "Ôn tập và tránh sai lầm khi tính điện trở", "prerequisite_ids": []},
        {"id": "ch_series", "title": "Mạch nối tiếp, mạch song song và điện trở tương đương",
         "prerequisite_ids": ["ch_review"]},
        {"id": "ch_qty", "title": "Các đại lượng trong mạch điện",
         "prerequisite_ids": ["ch_ohm", "ch_series", "ch_power"]},
    ]


def test_reversed_physics_prerequisites_are_flagged():
    result = validate_prerequisites(_reversed_phys_chapters())
    assert result["valid"] is False
    text = " ".join(v["detail"] for v in result["violations"])
    assert "đại lượng" in text or "Công suất" in text or "Ohm" in text


def test_correct_physics_order_passes():
    chapters = [
        {"id": "ch_qty", "title": "Các đại lượng trong mạch điện", "prerequisite_ids": []},
        {"id": "ch_ohm", "title": "Phần tử ohmic và định luật Ohm", "prerequisite_ids": ["ch_qty"]},
        {"id": "ch_series", "title": "Mạch nối tiếp, mạch song song và điện trở tương đương",
         "prerequisite_ids": ["ch_qty", "ch_ohm"]},
        {"id": "ch_power", "title": "Công suất điện và điện năng", "prerequisite_ids": ["ch_qty", "ch_ohm", "ch_series"]},
        {"id": "ch_review", "title": "Ôn tập", "prerequisite_ids": ["ch_series", "ch_power"]},
    ]
    result = validate_prerequisites(chapters)
    assert result["valid"] is True, result["violations"]


def test_topo_valid_but_semantically_reversed_edges_flagged():
    chapters = [
        {"id": "ch_power", "title": "Công suất điện", "prerequisite_ids": []},
        {"id": "ch_qty", "title": "Các đại lượng trong mạch điện", "prerequisite_ids": ["ch_power"]},
    ]
    edges = [ConceptEdge(src="cong_suat_dien", dst="cac_dai_luong", relation="depends_on")]
    graph = ConceptGraph(
        nodes=[ConceptNode(id="cong_suat_dien", label="Công suất điện", chapter_id="ch_power"),
               ConceptNode(id="cac_dai_luong", label="Các đại lượng trong mạch điện", chapter_id="ch_qty")],
        edges=edges,
    )
    result = validate_prerequisites(chapters, concept_graph=graph)
    assert result["valid"] is False


def test_spine_materialise_rejects_reversed_physics():
    from deeptutor.book.agents.spine_synthesizer import SpineSynthesizer
    from deeptutor.book.models import BookProposal

    payload = {
        "concept_graph": {
            "nodes": [
                {"id": "cong_suat_dien", "label": "Công suất điện"},
                {"id": "dinh_luat_ohm", "label": "Định luật Ohm"},
                {"id": "cac_dai_luong", "label": "Các đại lượng trong mạch điện"},
            ],
            "edges": [
                {"src": "cong_suat_dien", "dst": "dinh_luat_ohm", "relation": "depends_on", "rationale": ""},
                {"src": "dinh_luat_ohm", "dst": "cac_dai_luong", "relation": "depends_on", "rationale": ""},
            ],
        },
        "chapters": [
            {"title": "Công suất điện", "covers": ["cong_suat_dien"], "summary": "P"},
            {"title": "Định luật Ohm", "covers": ["dinh_luat_ohm"], "summary": "Ohm"},
            {"title": "Các đại lượng trong mạch điện", "covers": ["cac_dai_luong"], "summary": "U I R"},
        ],
    }
    synth = SpineSynthesizer(max_rounds=1)
    proposal = BookProposal(title="Vật lí 9", estimated_chapters=3)
    with pytest.raises(ValueError, match="[Pp]rerequisite|tiên quyết|semantic|Semantic"):
        synth._materialise(book_id="bk_x", proposal=proposal, payload=payload, exploration=None)


def test_interactive_safety_rejects_external_and_svg_script():
    ok, reasons = interactive_safety('<html><script src="https://evil.example/x.js"></script></html>', "html")
    assert ok is False and reasons
    ok2, reasons2 = interactive_safety('<svg viewBox="0 0 1 1"><script>alert(1)</script></svg>', "svg")
    assert ok2 is False
    ok3, reasons3 = interactive_safety('<svg viewBox="0 0 1 1" onload="alert(1)"></svg>', "svg")
    assert ok3 is False
    ok4, _ = interactive_safety('<html><script>const x=1;</script></html>', "html")
    assert ok4 is True


def test_payload_safety_flags_unsafe_html():
    result = payload_safety({"code": {"content": '<script src="http://evil/x.js"></script>'}})
    assert result["safe"] is False
    result2 = payload_safety({"code": {"content": "<svg viewBox='0 0 1 1'></svg>"}})
    assert result2["safe"] is True


def test_sanitize_learner_text_strips_citation_ids_and_paths():
    text = "Xem [TPAI-TOAN9-001] tại P:\\TalentPrepAI-DeepTutor-Runtime\\raw\\a.pdf rồi học."
    clean = sanitize_learner_text(text)
    assert "[TPAI-" not in clean
    assert "P:\\" not in clean and "DeepTutor-Runtime" not in clean


def test_export_zip_contains_only_one_book(tmp_path):
    from deeptutor.book.export import write_book_zip

    book_dir = tmp_path / "book_bk_test1"
    (book_dir / "pages").mkdir(parents=True)
    (book_dir / "manifest.json").write_text('{"id":"bk_test1"}', encoding="utf-8")
    (book_dir / "pages" / "pg_1.json").write_text("{}", encoding="utf-8")
    sibling = tmp_path / "book_bk_other"
    sibling.mkdir()
    (sibling / "manifest.json").write_text('{"id":"bk_other"}', encoding="utf-8")
    out = tmp_path / "book_bk_test1.zip"
    names = write_book_zip(book_dir, out)
    assert names and all(n.startswith("book_bk_test1/") for n in names)
    assert not any("bk_other" in n for n in names)


def test_distinctive_tokens_ignore_subquestion_markers():
    toks = distinctive_tokens("Bài A: (a) y = 8, 0, 8. (b) A(2;8) thuộc đồ thị")
    assert "y=8,0,8" in toks
    assert not any(":" in t for t in toks)


def test_quiz_required_items_are_exercises_only_and_capped():
    from deeptutor.book.blocks.base import BlockContext
    from deeptutor.book.blocks.quiz import QuizGenerator
    from deeptutor.book.models import Block, BlockType, Chapter, ExplorationReport, Page

    manifest = _manifest(MATH_PAGES, "toan9.pdf")
    ex_ids = [i["id"] for i in manifest["items"] if i["kind"] in ("EXERCISE", "WORKED_EXAMPLE")]
    chapter = Chapter(title="Ôn tập")
    page = Page(book_id="bk_t", chapter_id=chapter.id)
    block = Block(type=BlockType.QUIZ, params={"source_item_ids": ex_ids})
    ctx = BlockContext(book_id="bk_t", chapter=chapter, page=page, block=block,
                       exploration=ExplorationReport(source_manifests=[manifest]))
    items = QuizGenerator._required_source_items(ctx)
    assert {i["kind"] for i in items} == {"EXERCISE"}
    assert len(items) == 3  # không giới hạn: cả A, B, C
    capped = QuizGenerator._required_source_items(ctx, limit=2)
    assert [i["label"] for i in capped] == ["A", "B"]


def test_source_preserving_questions_preserve_givens_and_both_outputs():
    from deeptutor.book.blocks.quiz import QuizGenerator
    from deeptutor.book.integrity import quiz_status

    m = _manifest(PHYS_PAGES, "vatli9.pdf")
    ex_e = _by_label(m, "EXERCISE", "E")[0]
    ans_e = _by_label(m, "ANSWER", "E")[0]
    built = QuizGenerator._source_preserving_questions([(ex_e, ans_e)], 3, "blk_x")
    assert built is not None
    questions, selected = built
    assert quiz_status(questions, 1) == "NEEDS_REVIEW"
    q = questions[0]
    assert "100 W" in q["question"] and "3 giờ" in q["question"]
    assert "0,3" in q["correct_answer"] and "1 080 000 J" in q["correct_answer"]
    assert selected == [ex_e]
    # Thiếu đáp án -> không dựng xác định (đường LLM + cổng bao phủ sẽ xử lý).
    assert QuizGenerator._source_preserving_questions([(ex_e, None)], 3, "blk_x") is None


def test_source_preserving_questions_rotate_when_more_exercises_than_slots():
    from deeptutor.book.blocks.quiz import QuizGenerator

    m = _manifest(MATH_PAGES, "toan9.pdf")
    pairs = []
    for letter in "ABC":
        ex = _by_label(m, "EXERCISE", letter)[0]
        ans = _by_label(m, "ANSWER", letter)[0]
        pairs.append((ex, ans))
    built_a = QuizGenerator._source_preserving_questions(pairs, 2, "blk_a")
    built_b = QuizGenerator._source_preserving_questions(pairs, 2, "blk_b")
    assert built_a is not None and built_b is not None
    assert len(built_a[0]) == 2 and len(built_b[0]) == 2
    # Hai khối khác nhau có thể xoay khác nhau, nhưng mỗi khối vẫn đủ 2 bài phân biệt.
    assert len({q["question_id"] for q in built_a[0]}) == 2


def test_simple_formula_with_multiplication_is_not_filtered_from_coverage():
    m = _manifest(PHYS_PAGES, "vatli9.pdf")
    formulas = [i for i in m["items"] if i["kind"] == "FORMULA" and "P = U" in i["quote"]]
    assert formulas
    audit = coverage_audit(m, [("q", "Công suất điện P = U × I, đơn vị watt (W).")])
    rows = {r["item_id"]: r for r in audit["rows"]}
    assert rows[formulas[0]["id"]]["status"] in ("EXACT", "SEMANTIC_EQUIVALENT")


def test_neq_symbol_normalizes_like_ascii():
    from deeptutor.book.source_manifest import norm_match

    assert norm_match("a ≠ 0") == norm_match("a != 0")
    assert "a!=0" in distinctive_tokens("điều kiện a ≠ 0")


def test_build_manifests_for_kbs_resolves_kb_subdirectory(tmp_path, monkeypatch):
    """KnowledgeResource.base_dir là thư mục cha; KB nằm ở base_dir/<physical>/raw."""
    import types

    kb_root = tmp_path / "knowledge_bases"
    raw = kb_root / "tpai-test-kb" / "raw"
    raw.mkdir(parents=True)
    (raw / "vatli.txt").write_text(
        "Bài tập E: 100 W trong 3 giờ. Tính điện năng theo kWh và J.", encoding="utf-8")

    fake_resource = types.SimpleNamespace(
        base_dir=str(kb_root), name="tpai-test-kb", physical_name="tpai-test-kb")
    import deeptutor.multi_user.knowledge_access as ka_module

    monkeypatch.setattr(ka_module, "resolve_kb", lambda name, require_write=False: fake_resource)

    from deeptutor.book.source_manifest import build_manifests_for_kbs

    manifests = build_manifests_for_kbs(["tpai-test-kb"])
    assert len(manifests) == 1
    assert manifests[0]["document_id"] == "vatli.txt"
    assert any(i["kind"] == "EXERCISE" and i["label"] == "E" for i in manifests[0]["items"])


def test_topo_sort_resolves_concept_slug_prerequisite_unique_chapter():
    """LLM đặt slug khái niệm vào prerequisites: phân giải qua covers khi duy nhất."""
    from deeptutor.book.agents.spine_synthesizer import _topological_sort

    qty = Chapter(title="Các đại lượng trong mạch điện")
    qty.__pydantic_extra__ = {"covers": ["dai_luong_dien"]}
    ohm = Chapter(title="Định luật Ohm", prerequisites=["dai_luong_dien"])
    ohm.__pydantic_extra__ = {"covers": ["dinh_luat_ohm"]}
    ordered = _topological_sort([ohm, qty], ConceptGraph())
    assert [c.title for c in ordered] == ["Các đại lượng trong mạch điện", "Định luật Ohm"]
    assert ordered[1].prerequisite_ids == [qty.id]


def test_chapter_objects_supported_by_validator():
    chapters = [
        Chapter(id="ch_b", title="Công suất điện", prerequisites=[]),
        Chapter(id="ch_a", title="Các đại lượng trong mạch điện", prerequisites=["Công suất điện"]),
    ]
    # prerequisite_ids nằm trong extra khi tạo qua Chapter(...)
    for ch in chapters:
        if not getattr(ch, "prerequisite_ids", None):
            ch.prerequisite_ids = ["ch_b"] if ch.id == "ch_a" else []
    result = validate_prerequisites(chapters)
    assert result["valid"] is False


def test_worked_example_tex_json_matches_pdf_but_preserves_powers_and_inequality():
    import json

    quote = "Điểm M(2;2) thuộc đồ thị y = 0,5x² vì 0,5 × 2² = 2. Điểm N(2;3) không thuộc vì 0,5 × 2² != 3."
    payload = r"M(2;2), y=0,5x^2, 0,5\times2^2=2; N(2;3), 0,5\times2^2\ne3"
    legacy = ["0,5", "0,5×22!=3", "0,5×22=2", "m(2;2)", "n(2;3)", "y=0,5x2"]
    for tokens in (legacy, distinctive_tokens(quote)):
        item = dict(id="ex2", kind="WORKED_EXAMPLE", label="2", quote=quote,
                    required=True, required_tokens=tokens)
        def blocked(text):
            return coverage_audit({"items": [item]}, [("block", json.dumps({"text": text}, ensure_ascii=False))])["blocked"]

        assert not blocked(payload)
        assert not blocked(payload.replace(r"\ne", r"\neq "))
        assert blocked(payload.replace(r"\ne", "="))
        assert blocked(payload.replace("2^2", "22"))
        assert blocked(payload.replace("=2;", "=4;"))


def test_system_owner_requires_instruction_and_skill_even_in_combined_chapter():
    from deeptutor.book.coverage_plan import build_coverage_plan
    from deeptutor.book.source_manifest import assign_canonical_owners

    items = [
        dict(id="notebooks", kind="WORKED_EXAMPLE", required=True, quote="Giá vở và bút: 3x + 2y = 55 ; 2x + 3y = 45"),
        dict(id="tickets", kind="EXERCISE", required=True, quote="Giá vé người lớn và vé học sinh",
             expected_tokens=["2x+3y=210,3x+2y=240"]),
    ]
    manifest = {"items": items}
    chapters = [dict(id="q", title="Vi-ét", learning_objectives=["Tính tổng hai nghiệm"]),
                dict(id="p", title="Đồ thị", learning_objectives=["Tính giá trị hàm số"])]
    assert not assign_canonical_owners(chapters, [manifest])["owners"]
    chapters[0]["source_item_ids"] = ["notebooks"]
    chapters[1]["source_item_ids"] = ["tickets"]
    conflicts = build_coverage_plan(chapters, [manifest])["conflicts"]
    assert [c["code"] for c in conflicts] == ["MISSING_INSTRUCTION", "WRONG_INSTRUCTIONAL_OWNER", "WRONG_INSTRUCTIONAL_OWNER"]
    chapters[0]["learning_objectives"].append("Lập hệ phương trình để tìm giá")
    chapters[0]["taxonomy"] = {"skills": [{"name": "Giải hệ hai ẩn", "objectives": ["Kiểm tra giá vở và bút"]}]}
    owners = assign_canonical_owners(chapters, [manifest])["owners"]
    assert {key: val["primary_owner_chapter_id"] for key, val in owners.items()} == {"notebooks": "q", "tickets": "q"}
    assert not build_coverage_plan(chapters, [manifest])["conflicts"]



def test_quadratic_and_viete_cannot_be_substituted_by_a_system_chapter():
    from deeptutor.book.coverage_plan import build_coverage_plan
    from deeptutor.book.source_manifest import assign_canonical_owners

    manifest = {"items": [
        dict(id="ex3", kind="WORKED_EXAMPLE", required=True, quote="Giải x² - 5x + 6 = 0. Hệ thức Vi-ét"),
        dict(id="B", kind="EXERCISE", required=True, quote="Giải x² - 7x + 10 = 0."),
    ]}
    chapter = dict(id="sys", title="Ứng dụng", learning_objectives=["Giải hệ phương trình"],
                   source_item_ids=["ex3", "B"])
    plan = build_coverage_plan([chapter], [manifest])
    assert {c.get("topic") for c in plan["conflicts"] if c["code"] == "MISSING_INSTRUCTION"} == {
        "phương trình bậc hai", "Vi-ét"}
    obj = "Giải phương trình bậc hai và vận dụng hệ thức Vi-ét"
    combined = dict(id="q", title="Đại số", learning_objectives=[obj],
                    taxonomy={"skills": [{"name": "Tính biệt thức và áp dụng Vi-ét", "objectives": [obj]}]})
    assign_canonical_owners([chapter, combined], [manifest])
    assert combined["source_item_ids"] == ["ex3", "B"]
    assert not build_coverage_plan([chapter, combined], [manifest])["conflicts"]


def test_parabola_curve_and_points_share_the_table_origin():
    from xml.etree import ElementTree
    from deeptutor.book.blocks.figure import _parabola_table
    from deeptutor.agents.visualize.utils import validate_visualization
    from deeptutor.book.integrity import interactive_safety

    svg = _parabola_table("Bảng giá trị và các điểm tương ứng của y = 0,5x² với x = -2, -1, 0, 1, 2; trục Oy.")
    assert svg and validate_visualization(svg, "svg")[0] and interactive_safety(svg, "svg")[0]
    root = ElementTree.fromstring(svg)
    assert [t.text for t in root.findall(".//{*}text") if t.get("y") == "82"][1:] == ["2,0", "0,5", "0,0", "0,5", "2,0"]
    assert root.findall(".//{*}path")[0].get("d").startswith("M52 364H")
    assert root.findall(".//{*}path")[1].get("d") == "M90 164 Q350 564 610 164"
    for i, point in enumerate(root.findall(".//{*}circle")):
        t = i / 4
        assert float(point.get("cx")) == 90 + 520*t
        assert float(point.get("cy")) == 164 + 800*t*(1-t) == 364 - 100*0.5*(i-2)**2
    assert _parabola_table("y=-2x^2 với x = -1, 0, 1")
    assert not _parabola_table("y=2x²+1 với x = -1, 0, 1")
    assert not _parabola_table("y=2x² với x = -1, 0, 2")


def test_fraction_keeps_denominator_group_and_sign_in_raw_and_json():
    import json
    from deeptutor.book.source_manifest import norm_match

    expected = norm_match("x = -b/(2a)")
    tex = r"x = \frac{-b}{2a}"
    assert expected == norm_match(tex)
    assert expected in norm_match(json.dumps(tex))
    for wrong in (r"x=\frac{b}{2a}", r"x=\frac{-b}{2}a", r"x=\frac{-b+1}{2a}"):
        assert expected not in norm_match(wrong)


def test_worked_example_stops_before_next_process_table():
    from deeptutor.book.coverage_plan import parse_atomic_subparts

    example = "Ví dụ 4: Giá vở và bút. Ta có 3x+2y=55. Kết luận x=15 và y=5."
    text = example + "\nQuy trình mô hình hóa\nBước\nThao tác\n1\nXác định hai đại lượng cần tìm."
    item = build_source_manifest([text], document_id="test.pdf", document_sha256="a"*64)["items"][0]
    assert item["quote"] == example
    assert item["span"]["end"] == len(example)
    assert parse_atomic_subparts(text, "WORKED_EXAMPLE") == parse_atomic_subparts(example, "WORKED_EXAMPLE")
    assert "y=5" in parse_atomic_subparts(text, "WORKED_EXAMPLE")[-1]


def test_worked_assertion_math_delimiters_do_not_change_roots():
    from deeptutor.book.coverage_plan import build_coverage_plan, audit_obligations

    quote = "Kiểm tra: 2²-5×2+6 = 0; 3²-5×3+6 = 0."
    item = dict(id="test", kind="WORKED_EXAMPLE", label="example", required=True, quote=quote)
    plan = build_coverage_plan([dict(id="ch", source_item_ids=["test"])], [{"items": [item]}])
    body = r"Kiểm tra: \(2²-5×2+6 = 0\); \(3²-5×3+6 = 0\)."

    def audit(text):
        block = dict(type="section", id="b", status="ready", payload={"body": text})
        return audit_obligations(plan, [dict(id="p", chapter_id="ch", blocks=[block])])

    assert not audit(body)["blocked"]
    assert audit(body.replace("3²-5", "3²+5"))["blocked"]


def test_fill_in_blank_must_not_reveal_its_answer():
    from deeptutor.book.quiz_grounding import validate_quiz_question_grounding

    q = dict(question_type="fill_in_blank", correct_answer="9", explanation="3²=9.",
             question="Bình phương hiệu $(5-2)^2$ bằng ____; kết quả này bằng $9$.")
    assert "ANSWER_IN_STEM" in validate_quiz_question_grounding(q)["codes"]
    q["question"] = "Tính $9-5+5$ bằng ____."
    assert "ANSWER_IN_STEM" not in validate_quiz_question_grounding(q)["codes"]
