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
