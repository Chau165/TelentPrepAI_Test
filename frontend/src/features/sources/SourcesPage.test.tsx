import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { ToastProvider } from '../../components/ui/Toast';
import type { StagedSource } from '../../lib/types';
import { SourcesPage } from './SourcesPage';

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' }
  });
}

describe('SourcesPage', () => {
  it('refreshes the source list after indexing is blocked', async () => {
    const user = userEvent.setup();
    let sourceListCalls = 0;
    const errorMessage = 'Chưa cấu hình địa chỉ DeepTutor hợp lệ.';
    const source: StagedSource = {
      id: 'source-1', originalFileName: 'document.pdf', sha256: 'a'.repeat(64), sizeBytes: 1024,
      contentType: 'application/pdf', title: 'Tài liệu kiểm tra', sourceCitation: null,
      status: 'LINKED', learningMaterialId: 'material-1', skillId: null, curriculumUnitId: 'unit-1',
      knowledgeBaseName: null, lastError: null, upstreamUploadConfirmed: false, uploadAttempts: 0,
      indexTaskId: null, indexStartedAt: null, indexUpdatedAt: null, indexEvidence: null,
      createdAt: '2026-12-18T10:00:00Z'
    };
    vi.stubGlobal('fetch', vi.fn(async (input: RequestInfo | URL) => {
      const path = String(input);
      if (path.endsWith('/api/academic/sources/source-1/index')) {
        return jsonResponse({ error: errorMessage, code: 'BLOCKED' }, 503);
      }
      if (path.endsWith('/api/academic/sources')) {
        sourceListCalls++;
        return jsonResponse(sourceListCalls === 1 ? [source] : [{ ...source, status: 'BLOCKED', lastError: errorMessage }]);
      }
      return jsonResponse([]);
    }));
    sessionStorage.setItem('tpai-academic-token', 'test-token');
    const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });

    render(
      <QueryClientProvider client={queryClient}>
        <ToastProvider><SourcesPage /></ToastProvider>
      </QueryClientProvider>
    );

    await user.click(await screen.findByRole('button', { name: 'Lập chỉ mục' }));

    await waitFor(() => expect(sourceListCalls).toBe(2));
    expect(await screen.findByText('Bị chặn')).toBeInTheDocument();
    expect(screen.getAllByText(errorMessage).length).toBeGreaterThan(0);
  });
});
