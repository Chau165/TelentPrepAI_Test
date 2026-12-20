import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { ToastProvider } from '../../components/ui/Toast';
import { CurriculumDetailPage } from './CurriculaPage';

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' }
  });
}

describe('CurriculumDetailPage shared chart preview', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it('renders validated quadratic parabola and contradictory math alert identically to Blueprint and AI Studio', async () => {
    const curriculumId = 'curr-chart-p1';
    const validQuadratic = JSON.stringify({
      type: 'line',
      data: {
        labels: ['-2', '-1', '0', '1', '2'],
        datasets: [{ label: 'y = 0.5x²', data: [2, 0.5, 0, 0.5, 2], borderColor: '#2563eb' }]
      },
      options: { plugins: { title: { display: true, text: 'Đồ thị hàm số y = 0.5x²' } } }
    });
    const contradictory = JSON.stringify({
      type: 'line',
      data: { datasets: [{ label: 'y = x²', data: [{ x: -2, y: 2 }, { x: 0, y: 0 }, { x: 2, y: 2 }] }] }
    });

    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        const path = String(input);
        if (path === '/api/academic/curricula') {
          return jsonResponse([
            {
              id: curriculumId, code: 'MATH-9-P1', name: 'Toán 9 Hàm số bậc hai',
              versionNo: 1, status: 'DRAFT', createdBy: null, publishedBy: null,
              publishedAt: null, createdAt: '2026-12-19T00:00:00Z'
            }
          ]);
        }
        if (path === '/api/academic/skills') return jsonResponse([]);
        if (path === `/api/academic/curricula/${curriculumId}/units`) {
          return jsonResponse([
            {
              id: 'u-1', curriculumVersionId: curriculumId, parentUnitId: null,
              skillId: null, unitType: 'LESSON', title: 'Parabol y = ax²',
              sortOrder: 1, estimatedMinutes: 45, isActive: true
            }
          ]);
        }
        if (path === `/api/academic/curricula/${curriculumId}/lesson-drafts`) {
          return jsonResponse([
            {
              unitId: 'u-1', unitTitle: 'Chương IV', unitType: 'LESSON', sortOrder: 1,
              skillId: null, lessonId: 'l-1', lessonTitle: 'Parabol y = ax²',
              approvalStatus: 'DRAFT', sourceMaterialId: null,
              contentJson: JSON.stringify({
                title: 'Parabol y = ax²',
                body: 'Nội dung fallback',
                blocks: [
                  { id: 'f-ok', type: 'figure', status: 'ready', payload: { render_type: 'chartjs', code: { content: validQuadratic } } },
                  { id: 'f-bad', type: 'figure', status: 'ready', payload: { render_type: 'chartjs', code: { content: contradictory } } }
                ]
              })
            }
          ]);
        }
        return jsonResponse({ error: 'Not found' }, 404);
      })
    );

    const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    const { container } = render(
      <QueryClientProvider client={client}>
        <ToastProvider>
          <MemoryRouter initialEntries={[`/academic/curricula/${curriculumId}`]}>
            <Routes>
              <Route path="/academic/curricula/:id" element={<CurriculumDetailPage />} />
            </Routes>
          </MemoryRouter>
        </ToastProvider>
      </QueryClientProvider>
    );

    expect(await screen.findByRole('img', { name: 'Đồ thị hàm số bậc hai: Đồ thị hàm số y = 0.5x²' })).toBeVisible();
    expect(container.querySelectorAll('path[data-chart-role="quadratic-curve"]')).toHaveLength(1);
    const alert = screen.getByRole('alert');
    expect(alert).toHaveTextContent(/Cảnh báo mâu thuẫn toán học/);
  });
});
