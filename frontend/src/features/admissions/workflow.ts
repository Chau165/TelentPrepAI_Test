import type { ExamComponent, ExamTrack, RuleSet, RuleSetBody, School, Subject } from '../../lib/types';

export type Score = { id: string; weight: number; isRequired: boolean };
export type Direction = { schoolId: string; trackId?: string; name: string; papers: Score[] };
export type Paper = ExamComponent & { curriculumId?: string };
export type Draft = { id: string; stamp?: string; rule: RuleSetBody; papers: Paper[]; directions: Direction[]; authority: string };
export type Program = Omit<Direction, 'papers'> & {
  id: string; school: string; year: number; reference: string; selected?: boolean;
  papers: Array<Score & { name: string; examType: string; durationMinutes: number; maxScore: number;
    curriculumId?: string; curriculum?: string; version?: number; ready: boolean }>;
};
export type Report = { rule: RuleSet; programs: Program[]; unassigned?: Program[]; managed: boolean; stamp: string; blockers: string[]; readinessLevelsJson?: string };
export type Workspace = {
  userId: string; reports: Report[]; schools: School[]; subjects: Subject[]; components: Paper[]; tracks: ExamTrack[];
  curricula: Array<{ examComponentId: string; id: string; name: string; versionNo: number; isPrimary: boolean; status: string }>;
  progress: Array<{ id?: string; curriculumId: string; trackId: string; revision: number; approvedAt?: string; sources: number; job?: string; exceptions: number }>;
};

export function targets<T extends Direction>(directions: T[]) {
  const groups = new Map<string, T[]>();
  for (const d of directions) for (const p of d.papers) {
    const key = ('curriculumId' in p && typeof p.curriculumId === 'string') ? p.curriculumId : p.id;
    const rows = groups.get(key) ?? [];
    if (!rows.includes(d)) rows.push(d);
    groups.set(key, rows);
  }
  return Array.from(groups, ([id, directions]) => ({ id, directions }));
}

export function draftFor(data: Workspace, existing?: Report): Draft {
  const id = existing?.rule.id ?? crypto.randomUUID();
  const rule = existing ? { ...existing.rule, readinessLevelsJson: existing.readinessLevelsJson } :
    { code: `TS-${id.replace(/-/g, '')}`, name: '', academicYear: 0, scopeType: '' };
  const programs = [...existing?.programs ?? [], ...existing?.unassigned ?? []];
  const directions = programs.map(({ schoolId, trackId, name, papers }) => ({
    schoolId, trackId, name, papers: papers.map(({ id, weight, isRequired }) => ({ id, weight, isRequired }))
  }));
  const papers = targets(directions).map(({ id, directions }) => {
    const score = directions[0].papers.find(x => x.id === id)!;
    return { ...data.components.find(x => x.id === id)!, ...score,
      curriculumId: programs.flatMap(x => x.papers).find(x => x.id === id)?.curriculumId };
  });
  return { id, rule, stamp: existing?.stamp, directions, papers, authority: papers[0]?.authorityName ?? '' };
}

export const score = (p: Paper): Score => ({ id: p.id, weight: p.weight ?? 0, isRequired: !!p.isRequired });
export const scoring = (p: Score) => `${p.isRequired ? 'Bắt buộc' : 'Tự chọn'} · hệ số ${p.weight}`;
export const storageKey = (user: string, id = 'new') => `tpai:admissions:v3:${user}:${id}`;

export function issues(d: Draft, data: Workspace) {
  const r = d.rule;
  const errors: Array<{ step: number; message: string }> = [];
  const problem = (step: number, message: string) => errors.push({ step, message });
  if (!r.name.trim() || !Number.isInteger(r.academicYear) || r.academicYear < 2020 || r.academicYear > 2100 ||
    !['PROVINCE', 'SCHOOL'].includes(r.scopeType) || !r.provinceCode?.trim() || !r.sourceReference?.trim() ||
    (r.scopeType === 'SCHOOL' && !r.targetSchoolName?.trim()) || !d.authority.trim())
    problem(0, 'Nhập tên kỳ thi, năm từ 2020 đến 2100, phạm vi, đơn vị ra đề và căn cứ áp dụng.');
  if (r.effectiveFrom && r.effectiveTo && r.effectiveFrom > r.effectiveTo) problem(0, 'Ngày kết thúc phải từ ngày bắt đầu.');
  if (r.readinessLevelsJson) {
    try { JSON.parse(r.readinessLevelsJson); } catch { problem(0, 'Dữ liệu mức độ sẵn sàng chưa đúng định dạng JSON.'); }
  }
  for (const p of d.papers) {
    const step = p.examType === 'COMMON' ? 1 : 2;
    if (!p.name?.trim() || !p.subjectId || !p.authorityName?.trim() || p.authorityName === 'UNSPECIFIED' ||
      !p.authorityScope || p.authorityScope === 'UNSPECIFIED' || !p.examVersion?.trim() ||
      !(p.maxScore > 0 && p.maxScore <= 1000) || !Number.isInteger(p.durationMinutes) || !(Number(p.durationMinutes) > 0) ||
      Number(p.durationMinutes) > 32767 || !(Number(p.weight) > 0) || (p.questionCount != null && (!Number.isInteger(p.questionCount) || p.questionCount < 1)))
      problem(step, `${p.name || 'Bài thi'}: kiểm tra môn, đơn vị ra đề, phiên bản, thời lượng, điểm và hệ số.`);
    if (!d.directions.some(x => x.papers.some(y => y.id === p.id))) problem(2, `${p.name}: chưa áp dụng cho hướng nào.`);
    if (!p.curriculumId && data.curricula.some(x => x.examComponentId === p.id)) problem(3, `Chọn học liệu cho ${p.name}.`);
  }
  if (!d.directions.length) problem(2, 'Thêm ít nhất một trường và hướng tuyển sinh.');
  for (const x of d.directions) {
    const school = data.schools.find(s => s.id === x.schoolId);
    if (!school || school.provinceCode !== r.provinceCode || (r.scopeType === 'SCHOOL' && school.name !== r.targetSchoolName))
      problem(2, `${school?.name ?? 'Trường'}: kiểm tra phạm vi theo quy chế.`);
    if (!x.name.trim() || !x.papers.length || x.papers.some(p => !(p.weight > 0 && p.weight < 10000) || Number(p.weight.toFixed(2)) !== p.weight))
      problem(2, 'Mỗi hướng cần tên, ít nhất một bài thi và hệ số dương dưới 10.000, tối đa hai chữ số thập phân.');
  }
  return errors;
}
