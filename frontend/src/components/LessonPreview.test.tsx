import { render, screen } from '@testing-library/react';
import { it, expect } from 'vitest';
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
    .toHaveTextContent('Số chẵn');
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
});

it('cô lập ảnh, liên kết và công thức lỗi', () => {
  const view = preview('text',{body:'![hình](https://example.org) [x](https://example.org) '+String.raw`\(y=x^2\) $\badcommand{1}$`});
  expect(view.querySelector('img,a')).toBeNull();
  expect(view.querySelector('.katex')).toBeTruthy();
  expect(view).toHaveTextContent('Công thức lỗi');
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
