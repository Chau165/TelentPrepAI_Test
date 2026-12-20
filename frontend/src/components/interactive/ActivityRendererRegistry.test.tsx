import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { ActivityRendererRegistry } from './ActivityRendererRegistry';
import type { PublicActivitySpec } from '../../lib/interactiveTypes';

function baseSpec(
  activityType: string,
  subjectCode: string,
  title: string,
  configuration: Record<string, unknown>,
  gradingMode: 'DETERMINISTIC' | 'RUBRIC_GUIDED' = 'DETERMINISTIC'
): PublicActivitySpec {
  return {
    schemaVersion: '1.0',
    activityType,
    subjectId: '11111111-1111-1111-1111-111111111111',
    subjectCode,
    grade: 9,
    locale: subjectCode === 'ENGLISH' ? 'en-US' : 'vi-VN',
    sourceSnapshotId: '22222222-2222-2222-2222-222222222222',
    curriculumVersionId: '33333333-3333-3333-3333-333333333333',
    lessonContentId: '44444444-4444-4444-4444-444444444444',
    lessonVersion: 1,
    lessonHash: 'a'.repeat(64),
    skillIds: ['55555555-5555-5555-5555-555555555555'],
    taxonomyConfidence: 'EXPLICIT_VERIFIED',
    learningObjectives: ['Vận dụng kiến thức bài học vào tương tác trực quan'],
    claimsAndCitations: [{ text: 'SGK chuẩn lớp 9', status: 'VERIFIED', evidence: 'Trang 42' }],
    instructions: {
      title,
      goal: 'Hoàn thành nhiệm vụ tương tác',
      steps: ['Quan sát thông số', 'Thao tác tương tác', 'Nộp bài để nhận phản hồi'],
      hints: ['Gợi ý chuẩn xác theo bài học']
    },
    configuration,
    assessment: { maxScore: 100, passingScore: 70, gradingMode, maxAttemptsPerSession: 5 },
    feedback: { onPass: 'Đạt yêu cầu!', onRetry: 'Hãy thử lại.', rubricNotes: ['Tiêu chí 1'] },
    accessibility: {
      ariaLabel: title,
      keyboardMode: 'Hỗ trợ đầy đủ bàn phím',
      reducedMotionSafe: true,
      screenReaderSummary: title
    },
    assets: [{ id: 'a1', kind: 'SVG_INLINE_DATA', license: 'CC0-1.0-TalentPrep-Vector', attribution: 'TalentPrep', sourceRef: 'asset://tpai/test' }],
    generationMetadata: {
      generatorVersion: '1.0.0',
      provider: 'deterministic-template-fallback',
      usedFallbackTemplate: false,
      promptTokens: 0,
      completionTokens: 0,
      estimatedCostUsd: 0,
      generatedAtUtc: '2026-12-20T00:00:00Z'
    },
    state: 'PUBLISHED'
  };
}

describe('ActivityRendererRegistry — 8-subject interactive renderers & security boundary', () => {
  it('rejects unknown activityType or unsupported schemaVersion without executing arbitrary code', async () => {
    const unsupported = baseSpec('custom_eval_widget', 'MATH', 'Unsafe', {});
    render(<ActivityRendererRegistry spec={unsupported} mode="student" onSubmit={vi.fn()} />);
    expect(await screen.findByRole('alert')).toHaveTextContent(/chưa được hỗ trợ/i);
  });

  it('1. Mathematics (quadratic_explorer): updates parabola interactively and submits prediction', async () => {
    const onSubmit = vi.fn().mockResolvedValue({
      score: 100, maxScore: 100, isPassed: true, gradingMode: 'DETERMINISTIC',
      summary: 'Chính xác!', feedbackItems: [{ code: 'MATH_VERTEX_X', passed: true, message: 'Đúng x_I' }], rubricGuidance: []
    });
    const spec = baseSpec('quadratic_explorer', 'MATH', 'Khảo sát parabol', {
      aRange: { min: -3, max: 3, step: 0.5 },
      bRange: { min: -6, max: 6, step: 1 },
      cRange: { min: -6, max: 6, step: 1 },
      initial: { a: 1, b: -2, c: -3 },
      xDomain: { min: -5, max: 5 },
      yDomain: { min: -6, max: 8 },
      targetPrompt: 'Khảo sát y = x^2 - 2x - 3',
      predictionTask: { targetA: 1, targetB: -2, targetC: -3, sampleX: 3, question: 'Tìm đỉnh và f(3)' }
    });
    const user = userEvent.setup();
    render(<ActivityRendererRegistry spec={spec} mode="student" onSubmit={onSubmit} />);

    const aInput = await screen.findByLabelText(/Hệ số a/i);
    fireEvent.change(aInput, { target: { value: '2' } });
    expect(screen.getByTestId('quadratic-formula')).toHaveTextContent('2x²');
    fireEvent.change(aInput, { target: { value: '1' } });

    await user.clear(screen.getByLabelText(/Hoành độ đỉnh/i));
    await user.type(screen.getByLabelText(/Hoành độ đỉnh/i), '1');
    await user.clear(screen.getByLabelText(/Tung độ đỉnh/i));
    await user.type(screen.getByLabelText(/Tung độ đỉnh/i), '-4');
    await user.clear(screen.getByLabelText(/Giá trị f\(3\)/i));
    await user.type(screen.getByLabelText(/Giá trị f\(3\)/i), '0');
    await user.click(screen.getByRole('button', { name: /Nộp bài/i }));

    await waitFor(() => expect(onSubmit).toHaveBeenCalledWith(expect.objectContaining({ vertexX: 1, vertexY: -4, opensUp: true, sampleY: 0 })));
    expect(await screen.findByText('Chính xác!')).toBeInTheDocument();
  });

  it('2. English (sentence_builder): assembles tokens via keyboard buttons and submits orderedTokenIds', async () => {
    const onSubmit = vi.fn().mockResolvedValue({
      score: 100, maxScore: 100, isPassed: true, gradingMode: 'DETERMINISTIC',
      summary: 'Well done!', feedbackItems: [], rubricGuidance: []
    });
    const spec = baseSpec('sentence_builder', 'ENGLISH', 'First Conditional Builder', {
      prompt: 'Arrange the sentence',
      contextDialogue: 'Teacher: What happens?',
      grammarFocus: 'First Conditional',
      tokens: [
        { id: 't1', text: 'If' },
        { id: 't2', text: 'you' },
        { id: 't3', text: 'study,' }
      ],
      distractorTokens: [{ id: 'd1', text: 'will study' }]
    });
    const user = userEvent.setup();
    render(<ActivityRendererRegistry spec={spec} mode="student" onSubmit={onSubmit} />);

    await user.click(await screen.findByRole('button', { name: 'Thêm từ If' }));
    await user.click(screen.getByRole('button', { name: 'Thêm từ you' }));
    await user.click(screen.getByRole('button', { name: 'Thêm từ study,' }));
    await user.click(screen.getByRole('button', { name: /Nộp bài/i }));

    await waitFor(() => expect(onSubmit).toHaveBeenCalledWith({ orderedTokenIds: ['t1', 't2', 't3'] }));
  });

  it('3. Vietnamese Literature (text_annotation): pairs segments with literary devices and shows rubric guidance', async () => {
    const onSubmit = vi.fn().mockResolvedValue({
      score: 100, maxScore: 100, isPassed: true, gradingMode: 'RUBRIC_GUIDED',
      summary: 'Tốt lắm!', feedbackItems: [], rubricGuidance: ['Tiêu chí dẫn chứng']
    });
    const spec = baseSpec('text_annotation', 'LITERATURE', 'Chú giải thơ', {
      passageTitle: 'Đoàn thuyền đánh cá',
      author: 'Huy Cận',
      sourceCitation: 'SGK Ngữ văn 9',
      segments: [
        { id: 'seg-1', text: 'Mặt trời xuống biển như hòn lửa,' },
        { id: 'seg-2', text: 'Sóng đã cài then, đêm sập cửa.' }
      ],
      literaryDevices: [
        { id: 'so_sanh', label: 'So sánh' },
        { id: 'nhan_hoa', label: 'Nhân hóa' }
      ],
      rubricCriteria: ['Chỉ đúng dẫn chứng', 'Gọi đúng tên biện pháp'],
      allowOpenReflection: true
    }, 'RUBRIC_GUIDED');
    const user = userEvent.setup();
    render(<ActivityRendererRegistry spec={spec} mode="student" onSubmit={onSubmit} />);

    await user.selectOptions(await screen.findByLabelText(/Biện pháp cho đoạn 1/i), 'so_sanh');
    await user.selectOptions(screen.getByLabelText(/Biện pháp cho đoạn 2/i), 'nhan_hoa');
    await user.type(screen.getByLabelText(/Nhận xét nghệ thuật/i), 'Biện pháp so sánh và nhân hóa gợi hình ảnh vũ trụ kỳ vĩ.');
    await user.click(screen.getByRole('button', { name: /Nộp bài/i }));

    await waitFor(() => expect(onSubmit).toHaveBeenCalledWith(expect.objectContaining({
      annotations: [
        { segmentId: 'seg-1', deviceId: 'so_sanh' },
        { segmentId: 'seg-2', deviceId: 'nhan_hoa' }
      ]
    })));
  });

  it('4. Physics (motion_explorer): computes consistent SI motion and submits predictions', async () => {
    const onSubmit = vi.fn().mockResolvedValue({
      score: 100, maxScore: 100, isPassed: true, gradingMode: 'DETERMINISTIC',
      summary: 'Khớp định luật II Newton!', feedbackItems: [], rubricGuidance: []
    });
    const spec = baseSpec('motion_explorer', 'PHYSICS', 'Định luật II Newton', {
      scenario: 'Xe trên mặt phẳng ngang không ma sát',
      massRangeKg: { min: 1, max: 20, step: 1, initial: 4 },
      forceRangeN: { min: 0, max: 40, step: 2, initial: 12 },
      timeRangeS: { min: 1, max: 10, step: 1, initial: 5 },
      initialVelocityMs: 0,
      units: { mass: 'kg', force: 'N', time: 's', acceleration: 'm/s^2', velocity: 'm/s', distance: 'm' },
      predictionPrompt: 'Tính a, v, s'
    });
    const user = userEvent.setup();
    render(<ActivityRendererRegistry spec={spec} mode="student" onSubmit={onSubmit} />);

    expect(await screen.findByTestId('physics-live-readout')).toHaveTextContent('3.00 m/s²');
    await user.clear(screen.getByLabelText(/Dự đoán gia tốc/i));
    await user.type(screen.getByLabelText(/Dự đoán gia tốc/i), '3');
    await user.clear(screen.getByLabelText(/Dự đoán vận tốc cuối/i));
    await user.type(screen.getByLabelText(/Dự đoán vận tốc cuối/i), '15');
    await user.clear(screen.getByLabelText(/Dự đoán quãng đường/i));
    await user.type(screen.getByLabelText(/Dự đoán quãng đường/i), '37.5');
    await user.click(screen.getByRole('button', { name: /Nộp bài/i }));

    await waitFor(() => expect(onSubmit).toHaveBeenCalledWith(expect.objectContaining({
      acceleration: 3, finalVelocity: 15, distance: 37.5
    })));
  });

  it('5. Chemistry (equation_balancer): adjusts integer coefficients with live atom balance table', async () => {
    const onSubmit = vi.fn().mockResolvedValue({
      score: 100, maxScore: 100, isPassed: true, gradingMode: 'DETERMINISTIC',
      summary: 'Cân bằng hoàn hảo!', feedbackItems: [], rubricGuidance: []
    });
    const spec = baseSpec('equation_balancer', 'CHEMISTRY', 'Cân bằng phản ứng', {
      equationDisplay: 'Fe + O₂ → Fe₃O₄',
      reactants: [{ formula: 'Fe', label: 'Sắt' }, { formula: 'O2', label: 'Oxi' }],
      products: [{ formula: 'Fe3O4', label: 'Oxit sắt từ' }],
      maxCoefficient: 12
    });
    const user = userEvent.setup();
    render(<ActivityRendererRegistry spec={spec} mode="student" onSubmit={onSubmit} />);

    const feInput = await screen.findByLabelText(/Hệ số Fe/i);
    const o2Input = screen.getByLabelText(/Hệ số O2/i);
    fireEvent.change(feInput, { target: { value: '3' } });
    fireEvent.change(o2Input, { target: { value: '2' } });
    expect(screen.getByTestId('chemistry-balance-status')).toHaveTextContent(/đã bảo toàn/i);
    await user.click(screen.getByRole('button', { name: /Nộp bài/i }));

    await waitFor(() => expect(onSubmit).toHaveBeenCalledWith({ coefficients: [3, 2, 1] }));
  });

  it('6. Biology (anatomy_labeler): labels plant cell hotspots via keyboard selects', async () => {
    const onSubmit = vi.fn().mockResolvedValue({
      score: 100, maxScore: 100, isPassed: true, gradingMode: 'DETERMINISTIC',
      summary: 'Đúng tất cả bào quan!', feedbackItems: [], rubricGuidance: []
    });
    const spec = baseSpec('anatomy_labeler', 'BIOLOGY', 'Tế bào thực vật', {
      diagramKind: 'plant_cell',
      diagramTitle: 'Sơ đồ tế bào thực vật',
      mode: 'LABEL_HOTSPOTS',
      hotspots: [
        { id: 'h1', labelNumber: 1, x: 50, y: 48, hint: 'Điều khiển di truyền' },
        { id: 'h2', labelNumber: 2, x: 25, y: 32, hint: 'Quang hợp' }
      ],
      labelBank: [
        { id: 'nucleus', name: 'Nhân tế bào', functionSummary: 'ADN' },
        { id: 'chloroplast', name: 'Lục lạp', functionSummary: 'Quang hợp' }
      ]
    });
    const user = userEvent.setup();
    render(<ActivityRendererRegistry spec={spec} mode="student" onSubmit={onSubmit} />);

    await user.selectOptions(await screen.findByLabelText(/Vị trí số 1/i), 'nucleus');
    await user.selectOptions(screen.getByLabelText(/Vị trí số 2/i), 'chloroplast');
    await user.click(screen.getByRole('button', { name: /Nộp bài/i }));

    await waitFor(() => expect(onSubmit).toHaveBeenCalledWith({ mapping: { h1: 'nucleus', h2: 'chloroplast' } }));
  });

  it('7. History (timeline_reconstruction): reorders cited events via keyboard buttons and answers causal prompt', async () => {
    const onSubmit = vi.fn().mockResolvedValue({
      score: 100, maxScore: 100, isPassed: true, gradingMode: 'DETERMINISTIC',
      summary: 'Đúng dòng thời gian!', feedbackItems: [], rubricGuidance: []
    });
    const spec = baseSpec('timeline_reconstruction', 'HISTORY', 'Cách mạng 1930-1945', {
      eraTitle: '1930-1945',
      events: [
        { id: 'ev-1930', year: 1930, displayDate: '02/1930', title: 'Thành lập Đảng', summary: 'Hợp nhất', citation: 'SGK Sử 9' },
        { id: 'ev-1945', year: 1945, displayDate: '08/1945', title: 'Cách mạng tháng Tám', summary: 'Giành chính quyền', citation: 'SGK Sử 9' }
      ],
      initialShuffledIds: ['ev-1945', 'ev-1930'],
      causalPrompt: 'Ý nghĩa chính?',
      causalOptions: [{ id: 'c1', label: 'Đoàn kết toàn dân' }, { id: 'c2', label: 'Khác' }]
    });
    const user = userEvent.setup();
    render(<ActivityRendererRegistry spec={spec} mode="student" onSubmit={onSubmit} />);

    // Đưa sự kiện thứ 2 (Thành lập Đảng) lên trên
    await user.click(await screen.findByRole('button', { name: /Đưa lên.*Thành lập Đảng/i }));
    await user.click(screen.getByLabelText('Đoàn kết toàn dân'));
    await user.click(screen.getByRole('button', { name: /Nộp bài/i }));

    await waitFor(() => expect(onSubmit).toHaveBeenCalledWith({
      orderedEventIds: ['ev-1930', 'ev-1945'],
      causalOptionId: 'c1'
    }));
  });

  it('8. Geography (map_region_explorer): selects climate regions on licensed vector map and submits comparison', async () => {
    const onSubmit = vi.fn().mockResolvedValue({
      score: 100, maxScore: 100, isPassed: true, gradingMode: 'DETERMINISTIC',
      summary: 'So sánh khí hậu chính xác!', feedbackItems: [], rubricGuidance: []
    });
    const spec = baseSpec('map_region_explorer', 'GEOGRAPHY', 'Khí hậu Việt Nam', {
      mapId: 'vietnam_climate_regions',
      tileLicense: 'CC0-1.0-TalentPrep-Vector',
      regions: [
        { id: 'north', name: 'Miền Bắc', avgTempC: 23.5, annualRainfallMm: 1750, tempAmplitudeC: 12.5, summary: 'Mùa đông lạnh' },
        { id: 'central', name: 'Miền Trung', avgTempC: 25.4, annualRainfallMm: 2450, tempAmplitudeC: 7.8, summary: 'Mưa thu đông' }
      ],
      climateSeries: [
        { regionId: 'north', station: 'Hà Nội', janTempC: 16.5, julTempC: 29.0, annualRainMm: 1680 },
        { regionId: 'central', station: 'Huế', janTempC: 19.7, julTempC: 29.4, annualRainMm: 2860 }
      ],
      comparisonPrompt: 'Chọn miền biên độ nhiệt lớn nhất và mưa nhiều nhất'
    });
    const user = userEvent.setup();
    render(<ActivityRendererRegistry spec={spec} mode="student" onSubmit={onSubmit} />);

    await user.click(await screen.findByRole('button', { name: /Xem vùng Miền Trung/i }));
    expect(screen.getByTestId('geo-region-summary')).toHaveTextContent('Mưa thu đông');

    await user.selectOptions(screen.getByLabelText(/Biên độ nhiệt năm lớn nhất/i), 'north');
    await user.selectOptions(screen.getByLabelText(/Lượng mưa trung bình năm cao nhất/i), 'central');
    await user.click(screen.getByRole('button', { name: /Nộp bài/i }));

    await waitFor(() => expect(onSubmit).toHaveBeenCalledWith({
      largestAmplitudeRegionId: 'north',
      highestRainfallRegionId: 'central'
    }));
  });
});
