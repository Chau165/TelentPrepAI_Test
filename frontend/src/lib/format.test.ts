import { expect, it } from 'vitest';
import { jobStatusLabel, jobStatusTone } from './format';

it('phân biệt hoàn tất sinh bản nháp với lỗi kỹ thuật kiểm định', () => {
  const job = { status: 'COMPLETED', stage: 'CONTENT_RETRIEVED',
    isBlueprintManaged: true, academicValidationStatus: 'TECHNICAL_PENDING' };
  expect(jobStatusLabel(job)).toContain('chờ xử lý kỹ thuật');
  expect(jobStatusTone(job)).toBe('warning');
});
