import { expect, it } from 'vitest';
import { targets, type Direction } from './workflow';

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
