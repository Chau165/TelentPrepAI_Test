import { expect, it } from 'vitest';
import { issues, targets, type Direction, type Draft, type Workspace } from './workflow';

it('gộp ba bài chung, giữ riêng hai bài chuyên và hệ số của từng hướng', () => {
  const directions: Direction[] = ['Vật lý', 'Hóa học'].map((name, i) => ({
    name, schoolId: String(i), papers: ['Toán', 'Ngữ văn', 'Tiếng Anh', name].map((id, j) =>
      ({ id, weight: j === 3 ? 2 : 1, isRequired: true }))
  }));
  expect(directions.flatMap(d => d.papers)).toHaveLength(8);
  expect(targets(directions)).toHaveLength(5);
  expect(targets(directions)[0].directions).toHaveLength(2);
  directions[1].papers[0].weight = 3;
  expect(targets(directions)).toHaveLength(5);
  expect(directions[0].papers[0].weight).toBe(1);
});

it('cho phép bỏ trống căn cứ quy chế ở bước thông tin kỳ thi', () => {
  const draft: Draft = {
    id: 'draft',
    rule: {
      code: 'TS-2027',
      name: 'Tuyển sinh lớp 10',
      academicYear: 2027,
      scopeType: 'PROVINCE',
      provinceCode: '79',
      sourceReference: null,
    },
    papers: [],
    directions: [],
    authority: 'Sở GD&ĐT TP.HCM',
  };
  const data = { schools: [], curricula: [] } as unknown as Workspace;

  expect(issues(draft, data)).toEqual([
    { step: 2, message: 'Thêm ít nhất một trường và hướng tuyển sinh.' },
  ]);
});
