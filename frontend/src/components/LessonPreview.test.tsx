import { fireEvent, render, screen } from '@testing-library/react';
import { expect, it, vi } from 'vitest';
import { LessonPreview, ReviewPanel } from './LessonPreview';

function preview(type: string, payload: object, status = 'ready') {
  return render(<LessonPreview body="raw fallback" blocks={[{ id: 'a', type, payload, status }]} />).container;
}

it('đọc Markdown, bảng và công thức', () => {
  const view = preview('text', { body: '**Đồ thị** $y=x^2$\n\n|x|y|\n|-|-|\n|2|4|' });
  expect(view.querySelector('strong')).toHaveTextContent('Đồ thị');
  expect(view.querySelector('.katex')).toBeTruthy();
  expect(screen.getByRole('table')).toBeVisible();
});

it('vẽ đường từ dữ liệu số và không hiển thị JSON', () => {
  const content = JSON.stringify({ type: 'line', data: { labels: [-2,-1,0,1,2], datasets: [{ data: [2,.5,0,.5,2] }] } });
  const view = preview('figure', { render_type: 'chartjs', code: { content } });
  expect(view.querySelector('svg polyline')).toBeTruthy();
  expect(view).not.toHaveTextContent('datasets');
});

it('chỉ dựng SVG parabol có metadata khi đường cong và điểm khớp hàm số', () => {
  const svg = `<svg viewBox="0 0 700 420" data-quadratic="0.5,350,364,130,100">
    <path data-role="axes" d="M52 364H660 M350 110V390"/>
    <path data-role="quadratic-curve" d="M90 164 Q350 564 610 164"/>
    <circle cx="90" cy="164" r="4"/><circle cx="350" cy="364" r="4"/><circle cx="610" cy="164" r="4"/>
  </svg>`;
  const renderSvg = (content: string) => preview('figure', { render_type: 'svg', code: { content } });
  expect(renderSvg(svg).querySelector('svg path')).toBeTruthy();
  expect(renderSvg(svg.replace('Q350 564', 'Q350 500'))).toHaveTextContent('Không thể');
  expect(renderSvg(svg.replace('M350 110V390', 'M340 110V390'))).toHaveTextContent('Không thể');
  expect(renderSvg(svg.replace('cx="350" cy="364"', 'cx="350" cy="350"'))).toHaveTextContent('Không thể');
  expect(renderSvg(svg.replace('<svg ', '<svg onload="alert(1)" '))).toHaveTextContent('Không thể');
});

it('đọc flowchart nhánh và ví dụ dưới dạng văn bản tĩnh, từ chối chỉ thị lạ', () => {
  const chart = `flowchart TD
    start[Phương trình ax² + bx + c = 0] --> valid{a ≠ 0?}
    valid -- Không --> invalid[Không phải phương trình bậc hai]
    valid -- Có --> delta[Tính Δ = b² − 4ac]
    examples["Ví dụ<br/>3x + 2y = 55; 2x + 3y = 45"] -. minh họa .-> delta
    classDef neutral fill:#f1f3f5,stroke:#495057,color:#212529
    class start,valid neutral`;
  const draw = (content: string) => preview('figure', { render_type: 'mermaid', code: { content } });
  const view = draw(chart);
  expect(view.querySelector('ol[aria-label="Sơ đồ"]')?.children).toHaveLength(4);
  expect(view).toHaveTextContent('a ≠ 0?');
  expect(view).toHaveTextContent('3x + 2y = 55; 2x + 3y = 45');
  expect(view).toHaveTextContent('minh họa');
  expect(draw(chart + '\nclick start "javascript:alert(1)"')).toHaveTextContent('Không thể');
  expect(draw(chart + '\nstyle start fill:red')).toHaveTextContent('Không thể');
  expect(draw(chart.replace('Phương trình', '<script>Phương trình</script>'))).toHaveTextContent('Không thể');
});

it.each([['figure','svg'], ['interactive','html'], ['figure','chartjs'], ['unknown','html']])('cô lập %s %s', (type, format) => {
  const view = preview(type, { render_type: format, code: { content: '<svg onload="alert(1)"><script>attack()</script></svg>' } });
  expect(view.querySelector('script,iframe,[onload]')).toBeNull();
  expect(view).not.toHaveTextContent('attack');
  expect(view).not.toHaveTextContent('raw fallback');
});

it('giữ mã lập trình và xử lý lỗi khối', () => {
  expect(preview('code', { code: { content: 'const a = 1' } }).querySelector('code')).toHaveTextContent('const a');
  expect(preview('text', { body: 'discard' }, 'error')).not.toHaveTextContent('discard');
});

it('ẩn mã cũ và giữ lời giảng', () => {
  const view = render(<LessonPreview body={'Bài học\n\n<script>attack()</script>\n\ntype: "line", data: {datasets: []}'} />).container;
  expect(view).toHaveTextContent('Bài học');
  expect(view).not.toHaveTextContent(/attack|datasets/);
});

it('dựng SVG tĩnh và sơ đồ có nhãn', () => {
  const svg = preview('figure', { render_type: 'svg', code: {
    content: '<svg viewBox="0 0 80 40"><g><circle r="3" stroke-width="2"/><text x="2">Điểm A</text></g></svg>'
  } });
  expect(svg.querySelector('svg circle')).toHaveAttribute('r','3');
  expect(svg).toHaveTextContent('Điểm A');
  expect(preview('figure', { render_type: 'mermaid', code: { content: 'graph LR;A[Đề bài] --> B[Lời giải]' } }))
    .toHaveTextContent('Đề bài → Lời giải');
  expect(preview('figure', { render_type: 'mermaid', code: { content: 'graph LR;click A attack' } }))
    .toHaveTextContent('Không thể');
});

it('vẽ cột và bỏ cấu hình không có dữ liệu số', () => {
  const chart = (data: unknown[]) => preview('figure', { render_type: 'chartjs', code: {
    content: JSON.stringify({ type:'bar',data:{ labels:['x'], datasets:[{ label:'y',data }] } })
  } });
  expect(chart([-3]).querySelector('rect')).toBeTruthy();
  expect(chart(['x'])).toHaveTextContent('Không thể');
});

it('đọc các khối học tập và dùng bản sửa của quản lý', () => {
  expect(preview('callout',{label:'Ghi nhớ',body:'Có hai nghiệm'})).toHaveTextContent('Có hai nghiệm');
  expect(preview('section',{subsections:[{heading:'Ví dụ',body:'Giải phương trình'}],key_takeaway:'Kết luận'}))
    .toHaveTextContent('Kết luận');
  expect(preview('quiz',{ questions:[{question:'Chọn số',options:{A:'2'},correct_answer:'A',explanation:'Số chẵn'}] }))
    .not.toHaveTextContent('Số chẵn');
  expect(preview('flash_cards',{cards:[{front:'Tổng',back:'5'}]})).toHaveTextContent('Tổng5');
  const view = render(<LessonPreview blocks={[{ id:'b',type:'section',status:'ready',editedText:'Đã sửa',payload:{intro:'Cũ'} }]} />);
  expect(view.container).toHaveTextContent('Đã sửa');
  expect(view.container).not.toHaveTextContent('Cũ');
});

it('hiển thị bằng chứng, giải trình và mục chưa kiểm chứng', () => {
  const view = render(<ReviewPanel row={{
    quality:{state:'NEEDS_REVIEW',issues:[{blockId:'a',code:'LANGUAGE',severity:'REVIEW',evidence:'Kiểm tra'}],
      claims:[{blockId:'a',origin:'SOURCE_DERIVED',evidence:[{pdfPage:3,snippet:'Parabol'}]}]},
    resolution:{reviewer:'quản lý',reviewedAt:'2026-12-19',note:'Đã kiểm tra'},
    coverage:[{label:'Bài A',pdfPage:null,state:'NOT_VERIFIABLE',blocks:[],excerpt:''}]
  }} />);
  expect(view.container).toHaveTextContent('PDF trang 3');
  expect(view.container).toHaveTextContent('NOT_VERIFIABLE');
  expect(view.container).toHaveTextContent('quản lý');
  expect(view.container).toHaveTextContent('Chẩn đoán chất lượng thô');
  expect(view.container).toHaveTextContent('không phải trạng thái sẵn sàng phê duyệt');
});

it('hiển thị trạng thái trường, manifest, đề xuất tạo lại, trùng lặp và provenance claim', () => {
  const view = render(<ReviewPanel row={{
    quality: {
      state: 'BLOCKED',
      issues: [{ blockId: 'b1', code: 'CLAIM_PROVENANCE', severity: 'BLOCKER', evidence: 'Cần xác minh nguồn gốc.' }],
      claims: [{
        blockId: 'b1', origin: 'SOURCE_DERIVED', evidence: [],
        provenanceOrigin: 'SOURCE_EXACT', verificationStatus: 'UNREVIEWED',
        providerName: 'DeepTutor', providerVersion: '1.7.7', confidence: 1,
        evidencePointers: [{ kind: 'PDF_PAGE', reference: 'pdf-page:3', pdfPage: 3, blockId: 'b1' }],
        reviewHistory: [{ reviewedAt: '2026-12-22T08:00:00Z', decision: 'SUPPORTED', origin: 'SOURCE_EXACT', verificationStatus: 'VERIFIED' }]
      }]
    },
    deepTutorProvenance: {
      providerName: 'DeepTutor', providerVersion: '1.7.7', contractVersion: '1.7.7', revision: '3',
      chapterObjectivesState: 0, pageObjectivesState: 4, chapterAnchorsState: 'EMPTY',
      pageAnchorsState: 'POPULATED', blockAnchorsState: 'UNSUPPORTED',
      validationDiagnostics: ['PAGE_OBJECTIVES_MALFORMED: Dữ liệu mục tiêu sai định dạng.'],
      spineResponseSha256: 'a'.repeat(64), pageResponseSha256: 'b'.repeat(64)
    },
    objectiveSuggestions: [{
      text: 'Giải hệ phương trình bậc nhất hai ẩn', evidenceSnippet: 'Ví dụ 1. Giải hệ phương trình', status: 'UNAPPROVED_SUGGESTION'
    }],
    duplicateCandidates: [
      { id: 'd1', scope: 'BLOCK', kind: 'SOLVED_EXAMPLE', leftKey: '1/b1', rightKey: '2/b2', reason: 'Trùng ví dụ có lời giải', exempt: false, status: 'NEEDS_REVIEW' },
      { id: 'd2', scope: 'BLOCK', kind: 'SOLVED_EXAMPLE', leftKey: '1/b1', rightKey: '4/b4', reason: 'Trùng nội dung ôn tập', exempt: true, exemptionReason: 'Ôn tập có chủ đích', status: 'EXEMPT_PRESERVED' }
    ],
    sourceManifest: {
      manifestVersion: '1.0',
      items: [{
        itemId: 'src-1', pdfPage: 1, contentType: 'ANSWER', state: 'TRANSFORMED',
        protectedTokens: ['EQ:x=60'], missingProtectedTokens: ['EQ:y=30'], coveredByBlockIds: ['b1']
      }],
      regenerateProposals: [{
        itemId: 'src-1', pdfPage: 1, contentType: 'ANSWER',
        reason: 'Số, đơn vị, phương trình hoặc đáp án đã bị thay đổi so với nguồn.',
        suggestedAction: 'Đề xuất tạo bản nháp bổ sung/sửa từ đúng mục nguồn; cần Quản lý học thuật duyệt trước khi thay thế. Không tự động ghi đè.',
        missingProtectedTokens: ['EQ:y=30'], requiresManagerApproval: true, status: 'PROPOSED'
      }]
    }
  }} />);

  expect(view.container).toHaveTextContent('Mục tiêu trang: MALFORMED');
  expect(view.container).toHaveTextContent('Neo nguồn khối: UNSUPPORTED');
  expect(view.container).toHaveTextContent('PAGE_OBJECTIVES_MALFORMED');
  expect(view.container).toHaveTextContent('Hợp đồng DeepTutor và trạng thái trường');
  expect(view.container).toHaveTextContent('Đề xuất mục tiêu chưa được duyệt');
  expect(view.container).toHaveTextContent('Giải hệ phương trình bậc nhất hai ẩn');
  expect(view.container).toHaveTextContent('Ví dụ 1. Giải hệ phương trình');
  expect(view.container).not.toHaveTextContent('Dùng đề xuất mục tiêu');
  expect(view.container).toHaveTextContent('Kế hoạch độ phủ nguồn (phiên bản 1.0)');
  expect(view.container).toHaveTextContent('TRANSFORMED');
  expect(view.container).toHaveTextContent('EQ:y=30');
  expect(view.container).toHaveTextContent('Đề xuất tạo lại có kiểm soát');
  expect(view.container).toHaveTextContent('Không tự động ghi đè');
  expect(view.container).toHaveTextContent('Cảnh báo trùng lặp nội dung');
  expect(view.container).toHaveTextContent('SOLVED_EXAMPLE');
  expect(view.container).toHaveTextContent('Ôn tập có chủ đích');
  expect(view.container).toHaveTextContent('SOURCE_EXACT');
  expect(view.container).toHaveTextContent('UNREVIEWED');
  expect(view.container).toHaveTextContent('pdf-page:3');
  expect(view.container).toHaveTextContent('Lịch sử rà soát claim');
});

it('chỉ áp dụng đề xuất mục tiêu khi quản lý bấm xác nhận thủ công', () => {
  const apply = vi.fn();
  render(<ReviewPanel onApplySuggestion={apply} row={{
    quality: { state: 'NEEDS_REVIEW', issues: [], claims: [] },
    objectiveSuggestions: [{ text: 'Nhận biết hằng đẳng thức', evidenceSnippet: 'Trang 5' }]
  }} />);
  fireEvent.click(screen.getByRole('button', { name: 'Dùng đề xuất mục tiêu: Nhận biết hằng đẳng thức' }));
  expect(apply).toHaveBeenCalledWith('Nhận biết hằng đẳng thức');
});

it('cô lập ảnh, liên kết và công thức lỗi', () => {
  const view = preview('text',{body:'![hình](https://example.org) [x](https://example.org) '+String.raw`\(y=x^2\) $\badcommand{1}$`});
  expect(view.querySelector('img,a')).toBeNull();
  expect(view.querySelector('.katex')).toBeTruthy();
  expect(view).toHaveTextContent('Công thức lỗi');
});

it('hiển thị ô trống của câu điền khuyết mà không làm hỏng công thức', () => {
  const view = preview('quiz', { questions: [
    { question: String.raw`Theo định luật Ohm, ta có $U=____$.`, question_type: 'fill_in_blank' },
  ] });
  expect(view).toHaveTextContent('Theo định luật Ohm');
  expect(view).not.toHaveTextContent('Công thức lỗi');
  expect(view.querySelector('.katex')).toBeTruthy();
});

it('chuẩn hóa chỉ số tiếng Việt của điện trở tương đương', () => {
  const view = preview('text', { body: String.raw`Công thức: \(R_{tđ}=R_1+R_2\).` });
  expect(view).not.toHaveTextContent('Công thức lỗi');
  expect(view.querySelector('.katex')).toBeTruthy();
});

it('giữ công thức display emit trên một dòng trong luồng KaTeX', () => {
  const view = preview('text', { body: String.raw`$$R_{\text{tđ}}=\frac{12\times6}{12+6}=4\,\Omega$$` });
  expect(view).not.toHaveTextContent('Công thức lỗi');
  expect(view.querySelector('.katex')).toBeTruthy();
});

it('hiển thị đơn vị giờ tiếng Việt trong công thức', () => {
  const view = preview('text', { body: String.raw`$3\ \text{giờ}=10\,800\ \text{s}$` });
  expect(view).not.toHaveTextContent('Công thức lỗi');
  expect(view).toHaveTextContent('giờ');
});

it.each([
  [true, '{"type":"line","data":{"datasets":[{"label":"y=x²","data":[{"x":-2,"y":4},{"x":0,"y":0},{"x":2,"y":4}]}]}}'],
  [true, '{"type":"scatter","data":{"datasets":[{"data":[{"x":3,"y":-1},{"x":-2,"y":4}]},{"data":[{"x":0,"y":1}]}]}}'],
  [true, '{"type":"bar","data":{"labels":["a","b"],"datasets":[{"data":[-1,3]}]}}'],
  [false, '{"type":"line","data":{"datasets":[{"data":[]}]}}'],
  [false, '{"type":"bar","data":{"datasets":[{"data":[{"x":1,"y":1}]}]}}'],
  [false, '{"type":"line","data":{"datasets":[{"data":[{"x":1,"y":1},2]}]}}'],
  [false, '{"type":"line","data":{"datasets":[{"data":[{"x":1e999,"y":1}]}]}}'],
  [false, '{"type":"line","data":{"datasets":[{"data":[{"x":1,"y":1,"__proto__":{}}]}]}}'],
  [false, '{"type":"line","data":{"labels":["<script>"],"datasets":[{"data":[0]}]}}'],
  [true, '{"type":"line","options":{"plugins":{}},"data":{"labels":[1],"datasets":[{"data":[0]}]}}'],
  [false, '{"type":"line","options":{"plugins":{"annotation":{}}},"data":{"labels":[1],"datasets":[{"data":[0]}]}}'],
  [false, '{"type":"line","data":{"labels":[1],"datasets":[{"label":"javascript:alert(1)","data":[1]}]}}'],
  [false, '{"type":"line","data":{"datasets":[null]}}'],
  [false, '{"type":"line","data":{"datasets":[{"data":[{"x":"1","y":0}]}]}}'],
  [false, '{"type":"line","data":{"datasets":[{"data":[{"x":1,"y":NaN}]}]}}'],
  [false, '{'],
] as const)('kiểm tra hợp đồng biểu đồ %s %s', (supported, content) => {
  const view = preview('figure', { render_type:'chartjs', code:{ content } });
  expect(!!view.querySelector('svg')).toBe(supported);
  expect(view.querySelector('script')).toBeNull();
});

it('giữ thứ tự và khoảng cách theo x, hiển thị bảng dữ liệu', () => {
  const content = JSON.stringify({type:'line',data:{datasets:[{data:[{x:3,y:-1},{x:-1,y:2},{x:0,y:0}]}]}});
  const view = preview('figure', {render_type:'chartjs', code:{content}});
  const x = Array.from(view.querySelectorAll('circle'), el => Number(el.getAttribute('cx')));
  expect(x).toEqual([580,60,190]);
  expect(view.querySelector('table')).toHaveTextContent('3 → -1');
});

it('cách ly câu lỗi và không tin nhãn xác minh do mô hình tự khai', () => {
  const view = preview('quiz', { academic_status:'VERIFIED', questions:[
    { question:'[Generation failed]', correct_answer:'N/A' },
    { question:'Bài thử', correct_answer:'Đáp án sai', explanation:'Lời giải sai' },
  ] });
  expect(view).toHaveTextContent('Chưa kiểm định');
  expect(view).not.toHaveTextContent(/Generation failed|Đáp án sai|Lời giải sai/);
});

it('không thực thi mã HTML hay tự tải tài nguyên ngoài', () => {
  const view = preview('interactive',{code:{content:'<iframe src="https://example.org"></iframe>'},description:'![ảnh](https://example.org/a.png)'});
  expect(view.querySelector('iframe,img,script')).toBeNull();
  expect(view).toHaveTextContent('đã tắt');
});

it('dựng an toàn flowchart khai báo node riêng, nhãn ống và chuỗi mũi tên nhiều bước', () => {
  const pipeChart = `flowchart TD
    equation["ax² + bx + c = 0"] --> check{"a ≠ 0?"}
    check -->|Có| delta["Tính Δ = b² − 4ac"]
    check -->|Không| invalid["Không phải phương trình bậc hai"]
    classDef neutral fill:#f3f4f6,stroke:#6b7280,color:#111827
    class equation,delta,invalid neutral`;
  const pipeView = preview('figure', { render_type: 'mermaid', code: { content: pipeChart } });
  expect(pipeView.querySelectorAll('ol[aria-label="Sơ đồ"] li')).toHaveLength(3);
  expect(pipeView).toHaveTextContent('(Có)');
  expect(pipeView).toHaveTextContent('(Không)');

  const standaloneChart = `flowchart TB
    equation["Phương trình: ax² + bx + c = 0, a ≠ 0"]
    roots["Hai nghiệm: x₁ và x₂"]
    sum["Tổng: x₁ + x₂ = −b/a"]
    equation --> roots
    roots --> sum`;
  const standaloneView = preview('figure', { render_type: 'mermaid', code: { content: standaloneChart } });
  expect(standaloneView.querySelectorAll('ol[aria-label="Sơ đồ"] li')).toHaveLength(2);
  expect(standaloneView).toHaveTextContent('Phương trình: ax² + bx + c = 0, a ≠ 0 → Hai nghiệm: x₁ và x₂');

  const chainedChart = `flowchart TD
    read[Đọc dữ kiện]
    unknown[Đặt hai ẩn]
    solve[Giải hệ]
    read --> unknown --> solve`;
  const chainedView = preview('figure', { render_type: 'mermaid', code: { content: chainedChart } });
  expect(chainedView.querySelectorAll('ol[aria-label="Sơ đồ"] li')).toHaveLength(2);
  expect(chainedView).toHaveTextContent('Đọc dữ kiện → Đặt hai ẩn');
  expect(chainedView).toHaveTextContent('Đặt hai ẩn → Giải hệ');

  const unsafeSvg = '<svg viewBox="0 0 100 100"><defs><marker id="a"></marker></defs><path class="arr" marker-end="url(#a)" d="M0 0L10 10"/><text>a &gt; 0</text></svg>';
  expect(preview('figure', { render_type: 'svg', code: { content: unsafeSvg } })).toHaveTextContent('Không thể hiển thị hình an toàn');
  expect(preview('figure', { render_type: 'mermaid', code: { content: chainedChart + '\nclick read "javascript:alert(1)"' } })).toHaveTextContent('Không thể hiển thị hình an toàn');
});
