import { render, screen } from '@testing-library/react';
import { it, expect } from 'vitest';
import { LessonPreview } from './LessonPreview';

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
