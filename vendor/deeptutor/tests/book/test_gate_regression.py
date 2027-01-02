import re
import pytest
from deeptutor.book.coverage_plan import build_coverage_plan, audit_obligations, _check_subpart_tokens
from deeptutor.book.source_manifest import coverage_audit
from deeptutor.book.blocks.figure import _parabola_table
from deeptutor.book.parabola_integrity import check_parabola_svg


def test_variable_declaration_is_not_verbatim_question_requirement():
    source = 'Hỏi giá một quyển vở và một chiếc bút? (Bài toán giả định để luyện tập, không phải báo giá ngoài đời.) Đặt x là giá một quyển vở, y là giá một chiếc bút (đơn vị: nghìn đồng).'
    from deeptutor.book.source_manifest import norm_match
    text = norm_match('Đặt x là giá một quyển vở, y là giá một chiếc bút, cùng tính bằng **nghìn đồng**.')
    assert _check_subpart_tokens(source,text)[0]
    assert not _check_subpart_tokens(source,text.replace('nghìnđồng','đồng'))[0]
    assert not _check_subpart_tokens(source,text.replace('ylàgiámộtchiếcbút','ylàgiámộtquyểnvở'))[0]


def test_physics_worked_example_presentation_normalization_preserves_fail_closed_values():
    item = {
        "id": "worked_example-2",
        "kind": "WORKED_EXAMPLE",
        "label": "2",
        "required": True,
        "quote": "Ví dụ 2: Một điện trở có dòng điện 0,5 A khi đặt dưới hiệu điện thế 9 V. Điện trở R = U/I = 9/0,5 = 18 Ω.",
        "required_tokens": ["0,5", "0,5a", "18", "18ω", "9v", "=9/0,5=18ω"],
    }
    chapter = {"id": "series", "title": "Mạch nối tiếp", "source_item_ids": [item["id"]]}
    plan = build_coverage_plan([chapter], [{"items": [item]}])
    body = r"**Ví dụ 2:** Một điện trở có dòng điện 0{,}5\,\text{A} khi đặt dưới hiệu điện thế 9 V. Điện trở R = U/I = 9/0,5 = 18 Ω."
    page = {"id": "page", "chapter_id": "series", "blocks": [{
        "id": "section", "type": "section", "status": "ready", "params": {}, "payload": {"body": body}
    }]}
    audit = audit_obligations(plan, [page])
    assert audit["rows"][0]["status"] in {"EXACT", "EQUIVALENT_VERIFIED"}
    assert not audit["blocked"]
    source = coverage_audit({"items": [item]}, [("page/section", body)])
    assert not source["blocked"]

    wrong = audit_obligations(plan, [{**page, "blocks": [{**page["blocks"][0], "payload": {"body": body.replace("0{,}5", "0{,}6")}}]}])
    assert wrong["blocked"]
    assert "0,5a" in wrong["rows"][0]["missing_tokens"]


def test_learning_objectives_require_explicit_block_metadata_and_teaching_bodies():
    items = [
        {"id": "lo1", "kind": "LEARNING_OBJECTIVE", "label": "1", "required": True,
         "quote": "Skill 1: Nhận diện đại lượng điện và áp dụng định luật Ohm. Objective: tính đúng U, I hoặc R từ hai đại lượng còn lại, kèm đơn vị."},
        {"id": "lo2", "kind": "LEARNING_OBJECTIVE", "label": "2", "required": True,
         "quote": "Skill 2: Phân tích mạch điện trở nối tiếp và song song. Objective: chọn đúng công thức và tính điện trở tương đương."},
        {"id": "lo3", "kind": "LEARNING_OBJECTIVE", "label": "3", "required": True,
         "quote": "Skill 3: Tính công suất và điện năng. Objective: chuyển đổi đúng W/kW, giờ/giây và kWh/J."},
    ]
    chapters = [{"id": f"c{i}", "title": f"Lesson {i}", "source_item_ids": []} for i in range(5)]
    def page(pid, objectives, body):
        return {"id": pid, "chapter_id": pid, "blocks": [{
            "id": f"b-{pid}", "type": "section", "status": "ready",
            "params": {"objectives": objectives}, "payload": {"body": body},
        }]}
    pages = [
        page("c0", ["Tính đúng U, I hoặc R từ hai đại lượng còn lại, kèm đơn vị."],
             "Hiệu điện thế U, cường độ dòng điện I và điện trở R trong định luật Ohm."),
        page("c1", ["Nhận biết cách tính điện trở tương đương của mạch nối tiếp."],
             "Mạch điện trở nối tiếp có công thức điện trở tương đương."),
        page("c2", ["Nhận biết công thức tính điện trở tương đương của hai điện trở mắc song song."],
             "Mạch điện trở song song có công thức điện trở tương đương."),
        page("c3", ["Tính công suất điện bằng P = U×I, ghi kết quả W."],
             "Công suất điện P, đơn vị W và kW."),
        page("c4", ["Tính điện năng theo E = P×t, dùng kWh và J."],
             "Điện năng E, công suất, thời gian giờ và giây, kWh và J."),
    ]
    plan = build_coverage_plan(chapters, [{"items": items}])
    audit = audit_obligations(plan, pages)
    assert [row["status"] for row in audit["rows"]] == ["EQUIVALENT_VERIFIED"] * 3
    assert not audit["blocked"]

    title_only = audit_obligations(plan, [{"id": "c0", "chapter_id": "c0", "title": "Skill 1: Định luật Ohm", "blocks": [{
        "id": "b", "type": "section", "status": "ready", "params": {}, "payload": {"body": "Nội dung chung."}
    }]}])
    assert title_only["blocked"]
    assert title_only["rows"][0]["reason"] == "OBJECTIVE_METADATA_NOT_BOUND_TO_TEACHING_BLOCK"


def test_viete_chain_preserves_all_equalities():
    from deeptutor.book.source_manifest import norm_match
    source='Trong ví dụ trên: x₁ + x₂ = 2 + 3 = 5 = -(-5)/1; x₁x₂ = 2 × 3 = 6 = 6/1.'
    body=norm_match(r'x_1+x_2=2+3=5=-(-5)/1; x_1x_2=2\times3=6=6/1.')
    assert _check_subpart_tokens(source,body)[0]
    assert not _check_subpart_tokens(source,body.replace('=6/1','=7/1'))[0]


def test_system_example_still_requires_elimination_values_and_solution():
    quote='Ví dụ 4: Giá hàng. Hệ phương trình 3x+2y=55; 2x+3y=45. Khử ẩn: 9x+6y=165; 4x+6y=90. Suy ra 5x=75 nên x=15, y=5. Kiểm tra 3×15+2×5=55.'
    item=dict(id='system',kind='WORKED_EXAMPLE',label='4',required=True,quote=quote)
    objective='Giải hệ phương trình hai ẩn'
    plan=build_coverage_plan([dict(id='c',title='Hệ phương trình',learning_objectives=[objective],taxonomy={'skills':[{'name':'Giải hệ','objectives':[objective]}]},source_item_ids=['system'])],[{'items':[item]}])
    def audit(text):
        return audit_obligations(plan,[dict(id='p',chapter_id='c',blocks=[dict(id='b',type='section',status='ready',payload={'body':text})])])
    assert not audit(quote)['blocked']
    assert audit(quote.replace('9x+6y=165','9x+6y=166'))['blocked']
    assert audit(quote.replace('x=15','x=16'))['blocked']
    assert audit(quote.replace('4x+6y=90.',''))['blocked']


def test_quadratic_brief_uses_one_affine_coordinate_contract():
    for a in ['0,5','-2','2']:
        svg=_parabola_table(f'Parabol y = {a}x²: đỉnh O(0;0), trục đối xứng Oy')
        assert check_parabola_svg(svg)
        assert not check_parabola_svg(svg.replace('Q350','Q351'))
        assert not check_parabola_svg(svg.replace('M52 364','M52 363')) if a!='-2' else True
        assert not check_parabola_svg(svg.replace('cy="364"','cy="365"')) if a!='-2' else True
    assert not check_parabola_svg('<svg><path d="M145 58 Q320 560 495 58" transform="scale(1,-1)"/></svg>')
    assert _parabola_table('y = 2x² + 3') is None
    # Regression for Math bk_7ec70d1630: prose between formula and explicit x-table must still plot deterministically.
    prose_svg = _parabola_table('Parabol y = 0,5x², đỉnh O và các điểm ứng với x = -2, -1, 0, 1, 2')
    assert prose_svg and check_parabola_svg(prose_svg)
    assert _parabola_table('Parabol y = 0,5x² với x = -1, 0, 2') is None
    assert _parabola_table('Parabol y = 0,5x² và y = 2x² với x = -2, -1, 0, 1, 2') is None


def test_numeric_substitution_chain_accepts_valid_intermediate_steps_and_blocks_errors():
    """Regression for Math bk_7ec70d1630 WORKED_EXAMPLE-3: showing 4-10+6 before =0 is equivalent."""
    from deeptutor.book.coverage_plan import _diagnose_subpart
    from deeptutor.book.source_manifest import norm_match

    subpart = "Kiểm tra: 2²-5×2+6 = 0; 3²-5×3+6 = 0."
    good = r"\(2^2-5\times2+6=4-10+6=0,\) \(3^2-5\times3+6=9-15+6=0.\)"
    assert _diagnose_subpart(subpart, norm_match(good), good) == (True, [], "")

    for bad in (
        r"\(2^2-5\times2+6=4-10+5=0,\) \(3^2-5\times3+6=9-15+6=0.\)",
        r"\(2^2-5\times2+6=4-10+6=1,\) \(3^2-5\times3+6=9-15+6=0.\)",
        r"\(2^2-5\times2+6=4-10+6,\) \(3^2-5\times3+6=9-15+6=0.\)",
        r"\(2^2-5\times2+6=4-10+6=0,0,\) \(3^2-5\times3+6=9-15+6=0.\)",
        r"\(2^2-5\times2+6=4-10+6=0m,\) \(3^2-5\times3+6=9-15+6=0.\)",
        r"\(2^2-5\times2+6=4-10+6=0\)",
    ):
        ok, _miss, _kind = _diagnose_subpart(subpart, norm_match(bad), bad)
        assert not ok, bad


def _chapter(cid: str, title: str, objective: str, skill_name: str, item_ids: list[str]) -> dict:
    return {
        "id": cid,
        "title": title,
        "learning_objectives": [objective],
        "taxonomy": {"skills": [{"name": skill_name, "objectives": [objective]}]},
        "source_item_ids": item_ids,
    }


def _page(pid: str, cid: str, body: str, extra_blocks: list[dict] | None = None) -> dict:
    blocks = [{"id": "blk_sec", "type": "section", "status": "ready", "payload": {"body": body}}]
    if extra_blocks:
        blocks.extend(extra_blocks)
    return {"id": pid, "chapter_id": cid, "blocks": blocks}


_TEST3_SOURCE_SUBPART = (
    "Trong ví dụ trên: x₁ + x₂ = 2 + 3 = 5 = -(-5)/1; "
    "x₁x₂ = 2 × 3 = 6 = 6/1."
)
# Literal excerpt of pg_fda0a8caa5/blk_a3b2086906, subsection "Giải và kiểm tra từng nghiệm".
_TEST3_GENERATED_CHAINS = r"""Trong ví dụ này:
\[
x_1+x_2=2+3=5=-\frac{-5}{1},
\qquad
x_1x_2=2\times3=6=\frac61.
\]"""


def _test3_subpart_audit(body: str, extra_pages: list[dict] | None = None) -> dict:
    # This minimizes the persisted obligation to its one failing subpart.
    plan = {
        "conflicts": [],
        "obligations": [{
            "obligation_id": "ob-718b71d48274",
            "source_item_id": "worked_example-6200cf6e74a3",
            "kind": "WORKED_EXAMPLE",
            "label": "3",
            "obligation_type": "exposition",
            "owner_chapter_id": "ch_651cceb0f6",
            "instructional_topic": "phương trình bậc hai",
            "quote": _TEST3_SOURCE_SUBPART,
            "required_tokens": [],
            "subparts": [_TEST3_SOURCE_SUBPART],
        }],
    }
    pages = [_page("pg_fda0a8caa5", "ch_651cceb0f6", body)]
    return audit_obligations(plan, pages + (extra_pages or []))


def test_test3_actual_fraction_presentations_satisfy_both_complete_chains():
    audit = _test3_subpart_audit(_TEST3_GENERATED_CHAINS)
    assert not audit["blocked"]
    assert audit["rows"][0]["status"] == "EQUIVALENT_VERIFIED"
    assert audit["rows"][0]["missing_tokens"] == []


@pytest.mark.parametrize(
    ("old", "new"),
    [
        (r"\frac{-5}{1}", r"\frac{5}{1}"),
        (r"\frac{-5}{1}", r"\frac{-5}{2}"),
        (r"\frac{-5}{1}", r"\frac{-5}{0}"),
        (r"\frac61", r"\frac62"),
        (r"\frac61", r"\frac610"),
        (r"\frac61", r"\frac61+1"),
        (r"\frac61", r"\frac61^2"),
        (r"\frac61", r"\frac61x"),
        (r"\frac61", r"\frac61\text{m}"),
        (r"\frac61", r"\frac61\)\text{m}"),
        (r"\frac61", r"\frac61\)m"),
        (r"\frac61", r"\frac61\)+1\("),
        (r"\frac61", r"\frac{6}{\frac12}"),
        (r"\frac{-5}{1}", r"\frac{-\sqrt{25}}{1}"),
        ("2+3=5", "2+3=6"),
        (r"x_1x_2=2\times3=6=\frac61", "thiếu phép tính tích"),
        ("x_1+x_2=2+3", "ax_1+x_2=2+3"),
        ("x_1+x_2=2+3", r"a\(x_1+x_2=2+3"),
    ],
)
def test_test3_fraction_comparison_fails_closed_for_wrong_or_unresolved_expressions(old, new):
    assert old in _TEST3_GENERATED_CHAINS
    audit = _test3_subpart_audit(_TEST3_GENERATED_CHAINS.replace(old, new))
    assert audit["blocked"]
    assert audit["rows"][0]["status"] not in {"EXACT", "EQUIVALENT_VERIFIED"}


def test_test3_correct_chain_in_another_chapter_does_not_repair_owner():
    wrong_owner = _TEST3_GENERATED_CHAINS.replace(r"\frac61", r"\frac62")
    unrelated = _page("other", "other_chapter", _TEST3_GENERATED_CHAINS)
    assert _test3_subpart_audit(wrong_owner, [unrelated])["blocked"]


@pytest.mark.parametrize("suffix", ["+1", "-1", "*2", "/2", "^2", "=7", "0"])
def test_plain_fraction_chain_cannot_match_a_longer_expression(suffix):
    body = r"x_1+x_2=2+3=5=-(-5)/1; x_1x_2=2\times3=6=6/1" + suffix
    assert _test3_subpart_audit(body)["blocked"]


def test_plain_fraction_chain_cannot_match_inside_another_variable():
    body = r"ax_1+x_2=2+3=5=-(-5)/1; x_1x_2=2\times3=6=6/1"
    assert _test3_subpart_audit(body)["blocked"]


_TEST3_EXERCISE_B_QUOTE = (
    "Bài B — Phương trình bậc hai: Giải x² - 7x + 10 = 0. "
    "Tính tổng, tích và bình phương hiệu hai nghiệm."
)
_TEST3_EXERCISE_B_ANSWER = (
    "Bài B: Δ = (-7)² - 4 × 1 × 10 = 9. Hai nghiệm là x = 2 và x = 5. "
    "Tổng bằng 7, tích bằng 10, (x₁ - x₂)² = 9."
)
# Literal teaching excerpt in pg_47b77f4734/blk_d50f19c0c4 after the automatic repair.
_TEST3_EXERCISE_B_BODY = r"""### Tính tổng, tích và bình phương hiệu

Với phương trình
\[
x^2-7x+10=0,
\]
ta phân tích thành
\[
(x-2)(x-5)=0.
\]
Do đó, hai nghiệm là \(x_1=2\) và \(x_2=5\).

Tổng hai nghiệm:
\[
x_1+x_2=2+5=7.
\]

Tích hai nghiệm:
\[
x_1x_2=2\cdot5=10.
\]

Bình phương hiệu hai nghiệm cần ghi rõ phép trừ trước khi bình phương:
\[
(x_1-x_2)^2=(2-5)^2=(-3)^2=9.
\]"""


def _test3_exercise_b_audit(
    body: str, answer: str = _TEST3_EXERCISE_B_ANSWER, extra_pages: list[dict] | None = None
) -> dict:
    item = {
        "id": "exercise-c177e218c7ef",
        "kind": "EXERCISE",
        "label": "B",
        "required": True,
        "quote": _TEST3_EXERCISE_B_QUOTE,
        "required_tokens": ["10", "x^2-7x+10=0"],
    }
    answer_item = {"id": "answer-c0023769456e", "kind": "ANSWER", "label": "B", "quote": answer}
    chapter = _chapter(
        "ch_078375db99", "Ôn tập phương trình bậc hai và Vi-ét",
        "Giải phương trình bậc hai và vận dụng Vi-ét", "Giải và kiểm tra", [item["id"]],
    )
    plan = build_coverage_plan([chapter], [{"items": [item, answer_item]}])
    return audit_obligations(plan, [_page("pg_47b77f4734", chapter["id"], body)] + (extra_pages or []))


def test_test3_exercise_b_actual_teaching_satisfies_the_three_requested_outputs():
    audit = _test3_exercise_b_audit(_TEST3_EXERCISE_B_BODY)
    exposition = next(r for r in audit["rows"] if r["obligation_type"] == "exposition")
    quiz = next(r for r in audit["rows"] if r["obligation_type"] == "quiz")
    assert exposition["status"] == "EQUIVALENT_VERIFIED"
    assert exposition["missing_tokens"] == []
    # An exposition match must never substitute for the independently required quiz.
    assert quiz["status"] == "MISSING"
    assert audit["blocked"]


@pytest.mark.parametrize(
    ("old", "new"),
    [
        ("x^2-7x+10=0", "x^2-8x+10=0"),
        ("x_1=2", "x_1=3"),
        ("x_1+x_2=2+5=7", "x_1+x_2=2+5=8"),
        ("x_1+x_2=2+5=7", "x_1+x_2=2+5=7+1"),
        (r"x_1x_2=2\cdot5=10", r"x_1x_2=2\cdot5=9"),
        ("(x_1-x_2)^2=(2-5)^2=(-3)^2=9", "(x_1+x_2)^2=(2-5)^2=(-3)^2=9"),
        ("(x_1-x_2)^2=(2-5)^2=(-3)^2=9", "(x_1-x_2)^2=(2-5)^2=(-3)^2=8"),
        ("(x_1-x_2)^2=(2-5)^2=(-3)^2=9", "thiếu phép tính bình phương hiệu"),
    ],
)
def test_test3_exercise_b_requires_correct_complete_bound_calculations(old, new):
    assert old in _TEST3_EXERCISE_B_BODY
    audit = _test3_exercise_b_audit(_TEST3_EXERCISE_B_BODY.replace(old, new))
    exposition = next(r for r in audit["rows"] if r["obligation_type"] == "exposition")
    assert exposition["status"] not in {"EXACT", "EQUIVALENT_VERIFIED"}


def test_test3_exercise_b_prompt_or_inconsistent_source_answer_is_not_proof():
    prompt_only = _TEST3_EXERCISE_B_QUOTE + " Đáp số là 2, 5, 7, 10 và 9."
    for body, answer in (
        (prompt_only, _TEST3_EXERCISE_B_ANSWER),
        (_TEST3_EXERCISE_B_BODY, _TEST3_EXERCISE_B_ANSWER.replace("Tổng bằng 7", "Tổng bằng 8")),
    ):
        audit = _test3_exercise_b_audit(body, answer)
        exposition = next(r for r in audit["rows"] if r["obligation_type"] == "exposition")
        assert exposition["status"] not in {"EXACT", "EQUIVALENT_VERIFIED"}


@pytest.mark.parametrize(
    "contradiction",
    [r"\(x_1=3\)", r"\(x_1+x_2=2+5=8\)", r"\(x_1x_2=2\cdot5=9\)",
     r"\((x_1-x_2)^2=(2-5)^2=8\)"],
)
def test_test3_exercise_b_rejects_a_contradictory_calculation_in_the_same_body(contradiction):
    audit = _test3_exercise_b_audit(_TEST3_EXERCISE_B_BODY + "\n" + contradiction)
    exposition = next(r for r in audit["rows"] if r["obligation_type"] == "exposition")
    assert exposition["status"] not in {"EXACT", "EQUIVALENT_VERIFIED"}


def test_test3_exercise_b_other_chapter_cannot_fulfill_owner():
    wrong_owner = _TEST3_EXERCISE_B_BODY.replace("x_1+x_2=2+5=7", "x_1+x_2=2+5=8")
    unrelated = _page("other", "other_chapter", _TEST3_EXERCISE_B_BODY)
    audit = _test3_exercise_b_audit(wrong_owner, extra_pages=[unrelated])
    exposition = next(r for r in audit["rows"] if r["obligation_type"] == "exposition")
    assert exposition["status"] not in {"EXACT", "EQUIVALENT_VERIFIED"}


def test_figure_provenance_caption_separated_without_dropping_math_or_explanation():
    from deeptutor.book.coverage_plan import parse_atomic_subparts
    from deeptutor.book.integrity import evaluate_book_gate

    quote = (
        "Ví dụ 1: Lập bảng và vẽ đồ thị Xét hàm số y = 0,5x². "
        "Thay các giá trị x vào công thức để tìm y: x -2 -1 0 1 2 y = 0,5x² 2 0,5 0 0,5 2 "
        "Đồ thị minh hoạ: y = 0,5x² Hình 1. "
        "Đồ thị minh họa được tự vẽ từ công thức, không phải hình chụp từ đề thi chính thức."
    )
    item = {
        "id": "worked_example-9490dbbc0c6c",
        "kind": "WORKED_EXAMPLE",
        "label": "1",
        "required": True,
        "quote": quote,
        "pdf_page": 3,
        "span": {"start": 275, "end": 558},
        "required_tokens": ["0,5", "y=0,5x^2"],
    }
    manifest = {"items": [item]}
    chapter = _chapter("ch_f", "Hàm số và đồ thị", "Vẽ đồ thị hàm số y = ax²", "Lập bảng giá trị", [item["id"]])
    plan = build_coverage_plan([chapter], [manifest])
    ob = plan["obligations"][0]
    assert ob["quote"] == quote
    assert ob["span"] == {"start": 275, "end": 558}
    assert ob["provenance_subparts"] == [
        "Đồ thị minh họa được tự vẽ từ công thức, không phải hình chụp từ đề thi chính thức."
    ]
    assert all("không phải hình chụp" not in sp for sp in ob["subparts"])

    valid_svg = _parabola_table("Parabol y = 0,5x²: đỉnh O(0;0), trục đối xứng Oy")
    good_body = (
        "Ví dụ 1: Xét hàm số y = 0,5x². Lập bảng: x = -2, -1, 0, 1, 2 cho y = 2; 0,5; 0; 0,5; 2. "
        "Hình minh họa được tự vẽ từ công thức, không phải hình chụp từ đề thi chính thức."
    )
    good_fig = {"id": "blk_fig", "type": "figure", "status": "ready", "payload": {"render_type": "svg", "description": "y = 0,5x²", "code": {"content": valid_svg}}}
    assert not audit_obligations(plan, [_page("p1", "ch_f", good_body, [good_fig])])["blocked"]
    gate_ok = evaluate_book_gate([_page("p1", "ch_f", good_body, [good_fig])], [chapter], manifest=manifest)
    assert gate_ok["academic_status"] == "NEEDS_REVIEW" and not gate_ok["blockers"]

    # Invalid or empty quadratic figure must still fail closed.
    bad_fig = {"id": "blk_fig", "type": "figure", "status": "ready", "payload": {"render_type": "svg", "description": "y = 0,5x²", "code": {"content": valid_svg.replace("Q350", "Q351")}}}
    gate_bad_svg = evaluate_book_gate([_page("p1", "ch_f", good_body, [bad_fig])], [chapter], manifest=manifest)
    assert gate_bad_svg["academic_status"] == "BLOCKED"
    assert any(b.startswith("invalid_quadratic_svg:") for b in gate_bad_svg["blockers"])

    empty_fig = {"id": "blk_fig", "type": "figure", "status": "ready", "payload": {"render_type": "svg", "description": "y = 0,5x²", "code": {"content": ""}}}
    gate_missing_svg = evaluate_book_gate([_page("p1", "ch_f", good_body, [empty_fig])], [chapter], manifest=manifest)
    assert gate_missing_svg["academic_status"] == "BLOCKED"
    assert any(b.startswith("invalid_quadratic_svg:") for b in gate_missing_svg["blockers"])

    # Negative controls: provenance heuristic must NEVER drop math content, explanatory prose, or a sole caption.
    math_caption = "Ví dụ 1: Xét hàm số y = 0,5x². Hình 1. Đồ thị minh họa có đỉnh O(0;0), tự vẽ từ công thức."
    assert any("O(0;0)" in sp for sp in parse_atomic_subparts(math_caption, "WORKED_EXAMPLE"))
    teaching_note = "Ví dụ 1: Xét hàm số y = 0,5x². Giải thích: đồ thị tự vẽ từ công thức nên cần đối chiếu lại bảng giá trị."
    assert any("Giải thích:" in sp for sp in parse_atomic_subparts(teaching_note, "WORKED_EXAMPLE"))
    sole_caption = "Đồ thị minh họa được tự vẽ từ công thức, không phải hình chụp từ đề thi chính thức."
    assert parse_atomic_subparts(sole_caption, "WORKED_EXAMPLE") == [sole_caption]


def test_omitted_substantive_explanation_reports_exact_clause_and_blocks():
    from deeptutor.book.integrity import evaluate_book_gate

    missing_clause = "Đồ thị minh họa không phải đường gấp khúc mà là đường cong trơn đối xứng qua trục tung."
    quote = f"Ví dụ 1: Xét hàm số y = 0,5x². {missing_clause}"
    item = {
        "id": "we_explain",
        "kind": "WORKED_EXAMPLE",
        "label": "1",
        "required": True,
        "quote": quote,
        "required_tokens": ["0,5", "y=0,5x^2"],
    }
    manifest = {"items": [item]}
    chapter = _chapter("ch_f", "Hàm số và đồ thị", "Vẽ đồ thị hàm số y = ax²", "Đọc đồ thị", [item["id"]])
    plan = build_coverage_plan([chapter], [manifest])
    audit = audit_obligations(plan, [_page("p1", "ch_f", "Ví dụ 1: Xét hàm số y = 0,5x².")])
    row = audit["rows"][0]
    assert row["status"] == "PARTIAL"
    assert row["reason"] == "MISSING_SUBSTANTIVE_SUBPART"
    assert row["missing_tokens"] == []
    assert row["missing_subparts"] == [missing_clause]
    gate = evaluate_book_gate([_page("p1", "ch_f", "Ví dụ 1: Xét hàm số y = 0,5x².")], [chapter], manifest=manifest)
    assert gate["academic_status"] == "BLOCKED"
    assert "obligation:PARTIAL:WORKED_EXAMPLE-1:MISSING_SUBSTANTIVE_SUBPART" in gate["blockers"]


def test_viete_chains_full_boundary_with_tex_spacing_and_negative_controls():
    from deeptutor.book.integrity import evaluate_book_gate

    quote = (
        "Ví dụ 3: Giải phương trình Giải phương trình x² - 5x + 6 = 0. "
        "Ta có a = 1, b = -5, c = 6. "
        "Δ = (-5)² - 4 × 1 × 6 = 25 - 24 = 1 > 0 Hai nghiệm là x₁ = (5 - 1)/2 = 2 và x₂ = (5 + 1)/2 = 3. "
        "Kiểm tra: 2²-5×2+6 = 0; 3²-5×3+6 = 0. "
        "Hệ thức Vi-ét Nếu phương trình ax² + bx + c = 0 có hai nghiệm x₁, x₂ thì x₁ + x₂ = -b/a và x₁x₂ = c/a. "
        "Trong ví dụ trên: x₁ + x₂ = 2 + 3 = 5 = -(-5)/1; x₁x₂ = 2 × 3 = 6 = 6/1."
    )
    item = {
        "id": "worked_example-6200cf6e74a3",
        "kind": "WORKED_EXAMPLE",
        "label": "3",
        "required": True,
        "quote": quote,
        "required_tokens": [
            "+c=0", "24", "25", "2^2-5×2+6=0;3^2-5×3+6=0", "a=1,b=-5,c=6",
            "x1+x2=", "x1+x2=2+3=5=-(-5)/1;x1x2=2×3=6=6/1", "x1=(5-1)/2=2",
            "x1x2=", "x2=(5+1)/2=3", "x^2-5x+6=0",
        ],
    }
    manifest = {"items": [item]}
    chapter = _chapter(
        "ch_q",
        "Phương trình bậc hai",
        "Giải phương trình bậc hai và vận dụng Vi-ét",
        "Hệ thức Vi-ét",
        [item["id"]],
    )
    prefix = (
        r"Giải phương trình \(x^2 - 5x + 6 = 0\). Ta có \(a=1,\, b=-5,\, c=6\). "
        r"\(\Delta = (-5)^2 - 4\times 1\times 6 = 25 - 24 = 1 > 0\), "
        r"\(x_1=(5-1)/2=2\), \(x_2=(5+1)/2=3\). "
        r"Kiểm tra: \(2^2-5\times2+6=0;\quad 3^2-5\times3+6=0\). "
        r"Với \(ax^2+bx+c=0\), \(x_1+x_2=-b/a\), \(x_1x_2=c/a\). "
    )

    valid_variants = [
        prefix + r"\[x_1+x_2=2+3=5=-(-5)/1;\qquad x_1x_2=2\times3=6=6/1.\]",
        prefix + r"\(x_{1} + x_{2} = 2 + 3 = 5 = -(-5)/1\)\, và \; \(x_{1}x_{2} = 2 \cdot 3 = 6 = 6/1\).",
        prefix + r"\[x_1+x_2=2+3=5=-\frac{-5}{1},\qquad x_1x_2=2\times3=6=\frac61.\]",
        prefix + r"\[x_1+x_2=2+3=5=-\frac{-5}{1};\qquad x_1x_2=2\times3=6=\frac{6}{1}.\]",
    ]
    plan = build_coverage_plan([chapter], [manifest])
    for body in valid_variants:
        pg = _page("p1", "ch_q", body)
        assert not audit_obligations(plan, [pg])["blocked"]
        gate = evaluate_book_gate([pg], [chapter], manifest=manifest)
        assert gate["academic_status"] == "NEEDS_REVIEW" and not gate["blockers"]

    # Wrong sum, wrong product, wrong roots, wrong fraction, prefix trap (/10), missing one chain, altered check equation.
    bad_variants = [
        prefix + r"x_1+x_2=2+3=6=-(-5)/1;\qquad x_1x_2=2\times3=6=6/1",
        prefix + r"x_1+x_2=2+3=5=-(-5)/1;\qquad x_1x_2=2\times3=7=6/1",
        prefix + r"x_1+x_2=1+4=5=-(-5)/1;\qquad x_1x_2=2\times3=6=6/1",
        prefix + r"x_1+x_2=2+3=5=-(-5)/2;\qquad x_1x_2=2\times3=6=6/1",
        prefix + r"x_1+x_2=2+3=5=-(-5)/1;\qquad x_1x_2=2\times3=6=6/10",
        prefix + r"x_1+x_2=2+3=5=-\frac{5}{1};\qquad x_1x_2=2\times3=6=\frac61",
        prefix + r"x_1+x_2=2+3=5=-\frac{-5}{2};\qquad x_1x_2=2\times3=6=\frac61",
        prefix + r"x_1+x_2=2+3=5=-\frac{-5}{1};\qquad x_1x_2=2\times3=6=\frac61+1",
        prefix + r"x_1+x_2=2+3=5=-(-5)/1",
        prefix.replace(r"3^2-5\times3+6=0", r"3^2+5\times3+6=0") + r"x_1+x_2=2+3=5=-(-5)/1;\qquad x_1x_2=2\times3=6=6/1",
    ]
    for body in bad_variants:
        pg = _page("p1", "ch_q", body)
        audit = audit_obligations(plan, [pg])
        assert audit["blocked"] is True
        gate = evaluate_book_gate([pg], [chapter], manifest=manifest)
        assert gate["academic_status"] == "BLOCKED"

    # Unrelated \frac in the general formula must NOT mask a wrong-number sum as a format error.
    wrong_with_general_frac = (
        prefix.replace(r"\(x_1+x_2=-b/a\)", r"\(x_1+x_2=-\frac{b}{a}\)")
        + r"x_1+x_2=2+3=6=-(-5)/1;\qquad x_1x_2=2\times3=6=6/1"
    )
    wrong_row = audit_obligations(plan, [_page("p1", "ch_q", wrong_with_general_frac)])["rows"][0]
    assert wrong_row["reason"] == "MISSING_SUBPART_OR_EXPRESSION_TOKENS"
    assert "x1+x2=2+3=5=-(-5)/1" in wrong_row["missing_tokens"]

    # Nested square roots remain unsupported, even though integer TeX fractions are now recognized.
    unsupported = prefix + r"\[x_1+x_2=2+3=5=-\frac{-\sqrt{25}}{1};\qquad x_1x_2=2\times3=6=\frac61.\]"
    fmt_row = audit_obligations(plan, [_page("p1", "ch_q", unsupported)])["rows"][0]
    assert fmt_row["status"] == "PARTIAL"
    assert fmt_row["reason"] == "UNSUPPORTED_EXPRESSION_FORMAT"
    assert "x1+x2=2+3=5=-(-5)/1" in fmt_row["missing_tokens"]


def test_non_math_physics_shared_matcher_unaffected_by_tex_spacing():
    from deeptutor.book.integrity import evaluate_book_gate
    from deeptutor.book.source_manifest import build_source_manifest

    text = "Ví dụ 1: Mạch điện có U = 12 V và I = 2 A. Công thức P = U × I = 24 W; R = U/I = 6 Ω."
    sm = build_source_manifest([text], document_id="physics.pdf", document_sha256="b" * 64)
    ex = [i for i in sm["items"] if i["kind"] == "WORKED_EXAMPLE"][0]
    chapter = _chapter("ch_p", "Công suất điện", "Tính công suất điện", "Định luật Ohm", [ex["id"]])
    plan = build_coverage_plan([chapter], [sm])

    ok_body = r"Với \(U = 12\,\text V\), \(I = 2\,\text A\): \(P = U \cdot I = 24\,\text W\);\qquad \(R = U/I = 6\,\Omega\)."
    assert not evaluate_book_gate([_page("p1", "ch_p", ok_body)], [chapter], manifest=sm)["academic_blocked"]

    wrong_body = r"Với \(U = 12\,\text V\), \(I = 2\,\text A\): \(P = U \cdot I = 25\,\text W\);\qquad \(R = U/I = 6\,\Omega\)."
    assert evaluate_book_gate([_page("p1", "ch_p", wrong_body)], [chapter], manifest=sm)["academic_blocked"]
