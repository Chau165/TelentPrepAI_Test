import re
from deeptutor.book.coverage_plan import build_coverage_plan, audit_obligations, _check_subpart_tokens
from deeptutor.book.blocks.figure import _parabola_table
from deeptutor.book.parabola_integrity import check_parabola_svg


def test_variable_declaration_is_not_verbatim_question_requirement():
    source = 'Hỏi giá một quyển vở và một chiếc bút? (Bài toán giả định để luyện tập, không phải báo giá ngoài đời.) Đặt x là giá một quyển vở, y là giá một chiếc bút (đơn vị: nghìn đồng).'
    from deeptutor.book.source_manifest import norm_match
    text = norm_match('Đặt x là giá một quyển vở, y là giá một chiếc bút, cùng tính bằng **nghìn đồng**.')
    assert _check_subpart_tokens(source,text)[0]
    assert not _check_subpart_tokens(source,text.replace('nghìnđồng','đồng'))[0]
    assert not _check_subpart_tokens(source,text.replace('ylàgiámộtchiếcbút','ylàgiámộtquyểnvở'))[0]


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

    # Unsupported formatting on the exact chain still fails closed with a format-specific reason.
    frac_only = prefix + r"\[x_1+x_2=2+3=5=-\frac{-5}{1};\qquad x_1x_2=2\times3=6=\frac61.\]"
    fmt_row = audit_obligations(plan, [_page("p1", "ch_q", frac_only)])["rows"][0]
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
