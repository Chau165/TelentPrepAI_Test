import React, { useMemo, useState } from 'react';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { BookOpenCheck, Plus, Search } from 'lucide-react';
import { academicApi } from '../../lib/academicApi';
import { CODE_PATTERN, questionStatusLabel, questionStatusTone, questionTypeLabel, toUserMessage } from '../../lib/format';
import { useQuestions, useSkills, useSources } from '../../query/academicHooks';
import { queryKeys } from '../../query/keys';
import { useToast } from '../../components/ui/Toast';
import { Button, EmptyState, ErrorState, FormField, InlineAlert, LoadingState, PageHeader, SectionCard, Select, StatusBadge, TableWrapper, Td, TextInput, Textarea, Th } from '../../components/ui/primitives';
import { Modal } from '../../components/ui/Modal';
import { Drawer } from '../../components/ui/Modal';
import { JsonDisclosure } from '../../components/ui/JsonDisclosure';
import { JsonValueView, MathPreview } from '../../components/ui/StructuredValue';
import { useQuestion } from '../../query/academicHooks';
import { MathText } from '../../components/MathText';

type QuestionForm = { skillId: string; sourceMaterialId: string; questionCode: string; questionType: string; difficulty: string; promptLatex: string; answerKeyJson: string; rubricJson: string; staticHintLatex: string; stepPrompt: string; stepAnswerJson: string; stepPoints: string };
const initialForm: QuestionForm = { skillId: '', sourceMaterialId: '', questionCode: '', questionType: 'SHORT_ANSWER', difficulty: '1', promptLatex: '', answerKeyJson: '{\n  "answer": ""\n}', rubricJson: '', staticHintLatex: '', stepPrompt: '', stepAnswerJson: '{\n  "answer": ""\n}', stepPoints: '1' };

export const QuestionsPage: React.FC<{ reviewOnly?: boolean }> = ({ reviewOnly = false }) => {
  const questions = useQuestions();
  const skills = useSkills();
  const sources = useSources();
  const queryClient = useQueryClient();
  const toast = useToast();
  const [search, setSearch] = useState('');
  const [status, setStatus] = useState(reviewOnly ? 'IN_REVIEW' : 'ALL');
  const [createOpen, setCreateOpen] = useState(false);
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [form, setForm] = useState<QuestionForm>(initialForm);
  const [formError, setFormError] = useState<string | null>(null);
  const detail = useQuestion(selectedId);

  const create = useMutation({
    mutationFn: () => {
      if (!form.skillId) throw new Error('Chọn kỹ năng cho câu hỏi.');
      if (!form.promptLatex.trim()) throw new Error('Nhập nội dung câu hỏi.');
      const difficulty = Number(form.difficulty);
      if (!Number.isInteger(difficulty) || difficulty < 1 || difficulty > 5) throw new Error('Độ khó phải trong khoảng 1–5.');
      if (form.questionCode.trim() && !CODE_PATTERN.test(form.questionCode.trim())) throw new Error('Mã câu hỏi chỉ gồm chữ, số, gạch ngang hoặc gạch dưới.');
      const answer = parseJsonInput(form.answerKeyJson, 'Đáp án');
      const rubric = form.rubricJson.trim() ? parseJsonInput(form.rubricJson, 'Rubric') : null;
      const steps = form.stepPrompt.trim() ? [{ stepNo: 1, promptLatex: form.stepPrompt.trim(), answerKeyJson: JSON.stringify(parseJsonInput(form.stepAnswerJson, 'Đáp án bước')), maxPoints: Number(form.stepPoints) }] : undefined;
      if (steps && (!Number.isFinite(steps[0].maxPoints) || steps[0].maxPoints <= 0)) throw new Error('Điểm tối đa của bước phải lớn hơn 0.');
      return academicApi.createQuestion({ skillId: form.skillId, sourceMaterialId: form.sourceMaterialId || null, questionCode: form.questionCode.trim() || null, originType: 'HUMAN', questionType: form.questionType, difficulty, promptLatex: form.promptLatex.trim(), answerKeyJson: JSON.stringify(answer), rubricJson: rubric ? JSON.stringify(rubric) : null, staticHintLatex: form.staticHintLatex.trim() || null, steps });
    },
    onSuccess: async () => { await queryClient.invalidateQueries({ queryKey: queryKeys.questions }); toast.notify('Đã tạo câu hỏi ở trạng thái DRAFT.'); setCreateOpen(false); setForm(initialForm); },
    onError: (error) => setFormError(toUserMessage(error))
  });

  const filtered = useMemo(() => (questions.data ?? []).filter((question) => {
    const statusMatch = status === 'ALL' || question.approvalStatus === status;
    const skill = skills.data?.find((item) => item.id === question.skillId);
    const needle = search.trim().toLocaleLowerCase('vi-VN');
    const textMatch = !needle || `${question.questionCode ?? ''} ${question.promptLatex} ${skill?.code ?? ''} ${skill?.name ?? ''}`.toLocaleLowerCase('vi-VN').includes(needle);
    return statusMatch && textMatch;
  }), [questions.data, skills.data, search, status]);

  const loading = questions.isPending || skills.isPending || sources.isPending;
  const failed = questions.isError || skills.isError || sources.isError;
  const heading = reviewOnly ? 'Hàng đợi duyệt' : 'Ngân hàng câu hỏi';
  const description = reviewOnly ? 'Đọc câu hỏi và đáp án, gửi câu hỏi nháp vào hàng đợi hoặc xử lý câu hỏi đã gửi. Quyết định duyệt thuộc về con người.' : 'Soạn câu hỏi thủ công từ kỹ năng và tài liệu đã có. Câu hỏi mới luôn ở trạng thái DRAFT.';

  const submitReview = useMutation({
    mutationFn: academicApi.submitQuestion,
    onSuccess: async () => { await queryClient.invalidateQueries({ queryKey: queryKeys.questions }); await queryClient.invalidateQueries({ queryKey: queryKeys.question(selectedId ?? '') }); toast.notify('Đã gửi câu hỏi vào hàng đợi duyệt.'); },
    onError: (error) => toast.notify(toUserMessage(error), 'error')
  });
  const approve = useMutation({
    mutationFn: academicApi.approveQuestion,
    onSuccess: async () => { await queryClient.invalidateQueries({ queryKey: queryKeys.questions }); await queryClient.invalidateQueries({ queryKey: queryKeys.question(selectedId ?? '') }); toast.notify('Đã duyệt câu hỏi.'); },
    onError: (error) => toast.notify(toUserMessage(error), 'error')
  });
  const reject = useMutation({
    mutationFn: academicApi.rejectQuestion,
    onSuccess: async () => { await queryClient.invalidateQueries({ queryKey: queryKeys.questions }); await queryClient.invalidateQueries({ queryKey: queryKeys.question(selectedId ?? '') }); toast.notify('Đã từ chối câu hỏi.'); },
    onError: (error) => toast.notify(toUserMessage(error), 'error')
  });

  return (
    <>
      <PageHeader title={heading} description={description} primaryAction={!reviewOnly ? <Button onClick={() => { setForm(initialForm); setFormError(null); setCreateOpen(true); }} leftIcon={<Plus aria-hidden className="h-4 w-4" />}>Soạn câu hỏi</Button> : undefined} secondaryActions={<Button variant="secondary" onClick={() => { setSelectedId(null); setSearch(''); setStatus(reviewOnly ? 'IN_REVIEW' : 'ALL'); }}>{reviewOnly ? 'Xem hàng đợi' : 'Xóa bộ lọc'}</Button>} />
      <InlineAlert tone={reviewOnly ? 'warning' : 'info'} title={reviewOnly ? 'Không có duyệt tự động' : 'Sinh câu hỏi bằng AI hiện chưa được hỗ trợ'}>{reviewOnly ? 'Chỉ câu hỏi ở trạng thái IN_REVIEW mới có thể được duyệt hoặc từ chối. Câu hỏi nháp cần được gửi vào hàng đợi trước.' : 'Nút sinh câu hỏi AI không được cung cấp vì backend chưa có route REST tổng quát đã được chứng minh. Dùng quy trình biên soạn thủ công; không có nội dung giả được tạo.'}</InlineAlert>
      <SectionCard className="mt-5" title="Danh sách câu hỏi" description={`${filtered.length} câu hỏi theo bộ lọc hiện tại.`} actions={<div className="flex w-full flex-col gap-2 sm:w-auto sm:flex-row"><div className="relative"><Search aria-hidden className="absolute left-3 top-2.5 h-4 w-4 text-slate-400" /><TextInput aria-label="Tìm câu hỏi" className="pl-9 sm:w-56" placeholder="Tìm mã, kỹ năng, nội dung…" value={search} onChange={(event) => setSearch(event.target.value)} /></div><Select aria-label="Lọc trạng thái" className="sm:w-40" value={status} onChange={(event) => setStatus(event.target.value)}><option value="ALL">Tất cả trạng thái</option><option value="DRAFT">Bản nháp</option><option value="IN_REVIEW">Chờ duyệt</option><option value="APPROVED">Đã duyệt</option><option value="REJECTED">Bị từ chối</option></Select></div>}>
        {loading ? <LoadingState label="Đang tải ngân hàng câu hỏi…" /> : failed ? <ErrorState message="Không tải được câu hỏi, kỹ năng hoặc nguồn học liệu." onRetry={() => void Promise.all([questions.refetch(), skills.refetch(), sources.refetch()])} /> : !filtered.length ? <EmptyState icon={<BookOpenCheck aria-hidden className="h-5 w-5" />} title={questions.data?.length ? 'Không có câu hỏi phù hợp' : 'Chưa có câu hỏi'} description={questions.data?.length ? 'Thử đổi bộ lọc hoặc cụm từ tìm kiếm.' : 'Tạo câu hỏi thủ công từ kỹ năng trong kho kiến thức.'} action={!reviewOnly && !questions.data?.length ? <Button onClick={() => setCreateOpen(true)}>Soạn câu hỏi đầu tiên</Button> : undefined} /> : <TableWrapper><table className="min-w-full divide-y divide-slate-200"><thead><tr><Th>Mã câu hỏi</Th><Th>Nội dung</Th><Th>Kỹ năng</Th><Th>Loại</Th><Th>Độ khó</Th><Th>Trạng thái</Th><Th>Thao tác</Th></tr></thead><tbody className="divide-y divide-slate-100">{filtered.map((question) => <tr key={question.id}><Td><span className="font-mono text-xs font-semibold">{question.questionCode || '—'}</span></Td><Td className="max-w-lg whitespace-normal"><button type="button" onClick={() => setSelectedId(question.id)} className="line-clamp-2 text-left text-sm text-slate-800 hover:text-brand-700"><MathText text={question.promptLatex} /></button></Td><Td>{skills.data?.find((skill) => skill.id === question.skillId)?.code ?? '—'}<span className="mt-0.5 block text-xs text-slate-500">{skills.data?.find((skill) => skill.id === question.skillId)?.name ?? ''}</span></Td><Td>{questionTypeLabel(question.questionType)}</Td><Td>{question.difficulty}/5</Td><Td><StatusBadge tone={questionStatusTone(question.approvalStatus)}>{questionStatusLabel(question.approvalStatus)}</StatusBadge></Td><Td><Button size="sm" variant="secondary" onClick={() => setSelectedId(question.id)}>Chi tiết</Button></Td></tr>)}</tbody></table></TableWrapper>}
      </SectionCard>

      {!reviewOnly && <Modal open={createOpen} onClose={() => setCreateOpen(false)} title="Soạn câu hỏi mới" description="Câu hỏi được tạo ở trạng thái DRAFT. Việc gửi duyệt và phê duyệt là các thao tác riêng." size="xl" footer={<><Button variant="secondary" onClick={() => setCreateOpen(false)}>Hủy</Button><Button loading={create.isPending} onClick={() => create.mutate()}>Lưu câu hỏi nháp</Button></>}>
        <form className="grid gap-4 sm:grid-cols-2" onSubmit={(event) => { event.preventDefault(); create.mutate(); }}><FormField id="question-skill" label="Kỹ năng" required className="sm:col-span-2"><Select id="question-skill" value={form.skillId} onChange={(event) => setForm({ ...form, skillId: event.target.value })}><option value="">Chọn kỹ năng…</option>{skills.data?.map((skill) => <option key={skill.id} value={skill.id}>{skill.code} · {skill.name}</option>)}</Select></FormField><FormField id="question-code" label="Mã câu hỏi"><TextInput id="question-code" value={form.questionCode} onChange={(event) => setForm({ ...form, questionCode: event.target.value })} /></FormField><FormField id="question-type" label="Loại câu hỏi" required><Select id="question-type" value={form.questionType} onChange={(event) => setForm({ ...form, questionType: event.target.value })}><option value="MCQ">Trắc nghiệm</option><option value="SHORT_ANSWER">Trả lời ngắn</option><option value="PROOF_ESSAY">Tự luận / chứng minh</option><option value="SCAFFOLDED">Câu hỏi nhiều bước</option></Select></FormField><FormField id="question-difficulty" label="Độ khó (1–5)" required><TextInput id="question-difficulty" type="number" min="1" max="5" value={form.difficulty} onChange={(event) => setForm({ ...form, difficulty: event.target.value })} /></FormField><FormField id="question-source" label="Tài liệu nguồn"><Select id="question-source" value={form.sourceMaterialId} onChange={(event) => setForm({ ...form, sourceMaterialId: event.target.value })}><option value="">Không gắn nguồn</option>{sources.data?.filter((source) => !!source.learningMaterialId).map((source) => <option key={source.id} value={source.learningMaterialId!}>{source.title || source.originalFileName}</option>)}</Select></FormField><FormField id="question-prompt" label="Nội dung câu hỏi (LaTeX được hỗ trợ)" required className="sm:col-span-2"><Textarea id="question-prompt" rows={4} value={form.promptLatex} onChange={(event) => setForm({ ...form, promptLatex: event.target.value })} /></FormField><FormField id="question-answer" label="Đáp án chuẩn (JSON)" required><Textarea id="question-answer" rows={5} className="font-mono text-xs" value={form.answerKeyJson} onChange={(event) => setForm({ ...form, answerKeyJson: event.target.value })} /></FormField><FormField id="question-rubric" label="Rubric (JSON, không bắt buộc)"><Textarea id="question-rubric" rows={5} className="font-mono text-xs" value={form.rubricJson} onChange={(event) => setForm({ ...form, rubricJson: event.target.value })} /></FormField><FormField id="question-hint" label="Gợi ý tĩnh (không bắt buộc)" className="sm:col-span-2"><Textarea id="question-hint" rows={2} value={form.staticHintLatex} onChange={(event) => setForm({ ...form, staticHintLatex: event.target.value })} /></FormField><div className="sm:col-span-2 rounded-lg border border-slate-200 p-3"><p className="text-sm font-semibold text-slate-800">Bước giải (tùy chọn)</p><div className="mt-3 grid gap-3 sm:grid-cols-3"><FormField id="step-prompt" label="Nội dung bước"><TextInput id="step-prompt" value={form.stepPrompt} onChange={(event) => setForm({ ...form, stepPrompt: event.target.value })} /></FormField><FormField id="step-answer" label="Đáp án bước (JSON)"><TextInput id="step-answer" className="font-mono text-xs" value={form.stepAnswerJson} onChange={(event) => setForm({ ...form, stepAnswerJson: event.target.value })} /></FormField><FormField id="step-points" label="Điểm tối đa"><TextInput id="step-points" type="number" min="0.01" step="0.01" value={form.stepPoints} onChange={(event) => setForm({ ...form, stepPoints: event.target.value })} /></FormField></div></div>{formError && <p role="alert" className="sm:col-span-2 text-sm text-red-700">{formError}</p>}</form>
      </Modal>}

      <Drawer open={!!selectedId} onClose={() => setSelectedId(null)} title="Chi tiết câu hỏi" description="Đáp án và rubric chỉ hiển thị cho người quản lý học thuật." footer={detail.data && <QuestionActions question={detail.data} reviewOnly={reviewOnly} onSubmit={() => submitReview.mutate(detail.data!.id)} onApprove={() => approve.mutate(detail.data!.id)} onReject={() => reject.mutate(detail.data!.id)} submitting={submitReview.isPending || approve.isPending || reject.isPending} />}>
        {detail.isPending ? <LoadingState label="Đang tải nội dung câu hỏi…" /> : detail.isError ? <ErrorState message={toUserMessage(detail.error)} onRetry={() => void detail.refetch()} /> : detail.data ? <QuestionDetailPanel question={detail.data} /> : <p className="text-sm text-slate-500">Chọn một câu hỏi để xem.</p>}
      </Drawer>
    </>
  );
};

function parseJsonInput(text: string, label: string): unknown {
  try { return JSON.parse(text); } catch { throw new Error(`${label} phải là JSON hợp lệ.`); }
}

const QuestionActions: React.FC<{ question: NonNullable<ReturnType<typeof useQuestion>['data']>; reviewOnly: boolean; onSubmit: () => void; onApprove: () => void; onReject: () => void; submitting: boolean }> = ({ question, reviewOnly, onSubmit, onApprove, onReject, submitting }) => <>
  {question.approvalStatus === 'DRAFT' || question.approvalStatus === 'REJECTED' ? <Button loading={submitting} onClick={onSubmit}>Gửi duyệt</Button> : null}
  {reviewOnly && question.approvalStatus === 'IN_REVIEW' && <><Button variant="warning" loading={submitting} onClick={onReject}>Từ chối</Button><Button loading={submitting} onClick={onApprove}>Duyệt câu hỏi</Button></>}
</>;

const QuestionDetailPanel: React.FC<{ question: NonNullable<ReturnType<typeof useQuestion>['data']> }> = ({ question }) => <div className="space-y-5"><div><div className="flex flex-wrap items-center gap-2"><StatusBadge tone={questionStatusTone(question.approvalStatus)}>{questionStatusLabel(question.approvalStatus)}</StatusBadge><span className="font-mono text-xs text-slate-500">{question.questionCode || 'Chưa đặt mã'}</span></div><div className="mt-3"><MathPreview text={question.promptLatex} /></div></div><div className="grid grid-cols-2 gap-3 rounded-lg bg-slate-50 p-3 text-xs"><div><p className="font-semibold text-slate-500">Kỹ năng</p><p className="mt-1 text-slate-800">{question.skillCode} · {question.skillName}</p></div><div><p className="font-semibold text-slate-500">Loại / độ khó</p><p className="mt-1 text-slate-800">{questionTypeLabel(question.questionType)} · {question.difficulty}/5</p></div><div className="col-span-2"><p className="font-semibold text-slate-500">Nguồn học liệu</p><p className="mt-1 text-slate-800">{question.sourceMaterialTitle || 'Không gắn nguồn'} {question.sourceMaterialCitation ? `· ${question.sourceMaterialCitation}` : ''}</p></div></div><section><h3 className="text-sm font-bold text-slate-900">Đáp án chuẩn</h3><div className="mt-2"><JsonValueView json={question.answerKeyJson} /></div></section>{question.rubricJson && <section><h3 className="text-sm font-bold text-slate-900">Rubric chấm điểm</h3><div className="mt-2"><JsonValueView json={question.rubricJson} /></div></section>}{question.staticHintLatex && <section><h3 className="text-sm font-bold text-slate-900">Gợi ý</h3><div className="mt-2 text-sm text-slate-700"><MathText text={question.staticHintLatex} /></div></section>}{!!question.steps.length && <section><h3 className="text-sm font-bold text-slate-900">Các bước giải</h3><ol className="mt-2 space-y-2">{question.steps.map((step) => <li key={step.id} className="rounded-lg border border-slate-200 p-3"><p className="text-xs font-semibold text-slate-500">Bước {step.stepNo} · {step.maxPoints} điểm</p><div className="mt-2 text-sm"><MathText text={step.promptLatex} /></div><div className="mt-2"><JsonValueView json={step.answerKeyJson} compact /></div></li>)}</ol></section>}<JsonDisclosure label="Siêu dữ liệu kỹ thuật" value={{ id: question.id, originType: question.originType, versionNo: question.versionNo, createdBy: question.createdBy, approvedBy: question.approvedBy, approvedAt: question.approvedAt }} /></div>;
