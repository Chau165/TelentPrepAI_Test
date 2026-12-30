import { Component, useState, type ReactNode } from 'react';
import Markdown from 'react-markdown';
import gfm from 'remark-gfm';
import math from 'remark-math';
import katex from 'katex';
import 'katex/dist/katex.min.css';
import { LessonFigure } from './LessonFigure';
import type { LessonContentData } from '../lib/types';
import { JsonDisclosure } from './ui/JsonDisclosure';
import './LessonPreview.css';

type Data = Record<string,unknown>;
export type LessonBlock = {
  id: string; type: string; status: string; payload: Data; title?: string;
  error?: string; text?: string; editedText?: string | null; editedFigureContent?: string | null; sourceAnchors?: Data[];
};
export type ClaimEvidencePointer = {
  kind: string; reference: string; pdfPage?: number | null; blockId?: string | null; snippetHash?: string | null;
};
export type ClaimReviewHistory = {
  reviewedAt: string; reviewer?: string | null; decision: string; note?: string | null;
  origin: string; verificationStatus: string;
};
export type QualityClaimReview = {
  blockId: string; origin: string; evidence: { pdfPage: number; snippet: string }[];
  provenanceOrigin?: string | null; verificationStatus?: string | null;
  providerName?: string | null; providerVersion?: string | null; modelName?: string | null;
  confidence?: number | null; evidencePointers?: ClaimEvidencePointer[]; reviewHistory?: ClaimReviewHistory[];
};
export type SourceManifestItemReview = {
  itemId: string; pdfPage: number; contentType: string; state: string; rawText?: string;
  protectedTokens?: string[]; missingProtectedTokens?: string[]; coveredByBlockIds?: string[];
  reviewedBy?: string | null; reviewedAt?: string | null; reviewNote?: string | null;
};
export type RegenerateProposal = {
  itemId: string; pdfPage: number; contentType: string; reason: string; suggestedAction: string;
  missingProtectedTokens?: string[]; candidateBlockIds?: string[]; requiresManagerApproval?: boolean; status?: string;
};
export type DuplicateCandidate = {
  id?: string; scope: string; kind: string; leftKey?: string; rightKey?: string; reason: string;
  similarity?: number; exempt?: boolean; exemptionReason?: string | null; status?: string;
};
export type ObjectiveSuggestion = { text: string; evidenceSnippet: string; status?: string };
export type DeepTutorProvenanceReview = {
  providerName?: string; providerVersion?: string; contractVersion?: string; revision?: string;
  sourceId?: string; bookId?: string; pageId?: string; chapterId?: string;
  chapterObjectivesState?: string | number; pageObjectivesState?: string | number;
  chapterAnchorsState?: string | number; pageAnchorsState?: string | number; blockAnchorsState?: string | number;
  validationDiagnostics?: string[];
  spineResponseSha256?: string; pageResponseSha256?: string;
  contentSpineResponseSha256?: string; contentPageResponseSha256?: string;
};
export type LessonReview = {
  blocks?: LessonBlock[];
  quality?: {
    state: string;
    issues: { blockId: string; code: string; severity: string; evidence: string }[];
    claims: QualityClaimReview[];
  };
  coverage?: {
    label: string; pdfPage: number | null; state: string; blocks: string[]; excerpt: string;
    textMatch?: string; sourceAlignment?: string; instructionalCoverage?: string; academicCorrectness?: string;
    reviewedBy?: string | null; reviewedAt?: string | null; reviewNote?: string | null;
  }[];
  sourceManifest?: {
    manifestVersion?: string; manifestHash?: string; sourceHash?: string;
    items?: SourceManifestItemReview[]; regenerateProposals?: RegenerateProposal[];
  } | null;
  duplicateCandidates?: DuplicateCandidate[];
  objectiveSuggestions?: ObjectiveSuggestion[];
  deepTutorProvenance?: DeepTutorProvenanceReview | null;
  resolution?: { reviewer: string; reviewedAt: string; note: string };
  reviewNote?: string;
};

const fieldStateLabels = ['MISSING', 'NULL', 'EMPTY', 'POPULATED', 'MALFORMED', 'UNSUPPORTED'];
function fieldState(value: unknown) {
  if (typeof value === 'number') return fieldStateLabels[value] ?? String(value);
  const text = str(value);
  return text || 'MISSING';
}
const obj = (v:unknown): Data => v && typeof v === 'object' && !Array.isArray(v) ? v as Data : {};
const list = (v:unknown) => Array.isArray(v) ? v.slice(0,100).map(obj) : [];
const str = (v:unknown) => typeof v === 'string' ? v : '';
const artifact = /^\s*(?:[{\[]\s*["']|["']?(?:type|data|datasets|labels|options)["']?\s*:|(?:var|let|const|function)\s+\w+|(?:window|document)\.|new Chart\b|\x60{3}(?:json|html|js|javascript|svg|mermaid)\b)|<\s*(?:!doctype|\/?[a-z][\w:-]*(?:\s[^<>]*)?\/?)>|["']?datasets["']?\s*:/im;

class SafeReading extends Component<{children:ReactNode}> {
  state = { failed: false };
  static getDerivedStateFromError() { return { failed:true }; }
  render() { return this.state.failed ? <p>Không thể đọc khối. Cần kiểm tra định dạng.</p> : this.props.children; }
}

function prose(input:unknown) {
  const text = str(input);
  if (!text) return null;
  if (text.length > 100000) return <p>Đoạn quá dài để xem trước.</p>;
  const clean = artifact.test(text) ? text.split(/\n\s*\n/).map(s =>
    artifact.test(s) ? '⚠ Đoạn kỹ thuật đã ẩn. Cần kiểm tra bản gốc.' : s).join('\n\n') : text;
  const normalized = clean.replace(/R_\{tđ\}/g, 'R_{\\text{tđ}}')
    // KaTeX strict mode rejects the Vietnamese ờ glyph inside \text{}. Keep
    // the visible word while expressing that character through its codepoint.
    .replace(/\\text\{giờ\}/g, String.raw`\text{gi\char"1EDD}`)
    // Keep display math delimiters on their own lines. DeepTutor may emit
    // `$$...$$` without the line breaks required by remark-math, which would
    // otherwise route the expression through the generic code path.
    .replace(/\$\$([\s\S]*?)\$\$/g, (_,s) => '\n$$\n'+s.trim()+'\n$$\n')
    .replace(/\\\((.*?)\\\)/g,(_,s) => '$'+s+'$')
    .replace(/\\\[([\s\S]*?)\\\]/g,(_,s) => '\n$$\n'+s+'\n$$\n');
  return <Markdown skipHtml remarkPlugins={[gfm,math]}
    components={{ img: () => null, a: ({children}) => <span>{children}</span>,
      code: ({className,children}) => className?.includes('language-math') ?
        <span ref={el => {
          if (!el) return;
          try {
            katex.render(String(children),el,{displayMode:className.includes('math-display'),
              throwOnError:true,trust:false,maxExpand:200,maxSize:15,strict:'error'});
          } catch { el.textContent = 'Công thức lỗi, cần kiểm tra.'; }
        }} /> : <code>{children}</code> }}>{normalized}</Markdown>;
}

function quizQuestion(input: unknown, questionType: unknown) {
  const text = str(input);
  if (str(questionType).toLowerCase() !== 'fill_in_blank') return text;
  // A generated fill-in question may use an underscore run as the answer slot
  // inside TeX (for example `$U=____$`). KaTeX treats that as an invalid
  // subscript. Replace only that pedagogical blank with a valid square; other
  // malformed formulas still go through the normal fail-closed renderer.
  return text
    .replace(/(\$[^$]*?)_{2,}([^$]*\$)/g, '$1\\square$2')
    .replace(/(\\\([^)]*?)_{2,}([^)]*\\\))/g, '$1\\square$2');
}

function Block({ block }: { block:LessonBlock }) {
  const p = obj(block.payload);
  const code = str(obj(p.code).content) || str(p.code) || str(p.content);
  if (block.status !== 'ready' || block.error) return <p>Khối chưa hoàn tất hoặc bị lỗi.</p>;
  if (block.editedText) return prose(block.editedText);
  switch (block.type) {
    case 'text': case 'markdown': case 'user_note': return prose(p.body || p.content || p.markdown || p.text);
    case 'callout': return <aside>{prose(p.label)}{prose(p.body)}</aside>;
    case 'section': return <>{prose(p.intro)}{list(p.subsections).map((s,i) =>
      <section key={i}><div className="font-semibold">{prose(s.heading)}</div>{prose(s.body)}</section>)}
      {prose(p.key_takeaway)}</>;
    case 'figure': return <><LessonFigure content={block.editedFigureContent ?? code} format={str(p.render_type)} />{prose(p.description)}</>;
    case 'interactive': return <aside>Bản tương tác HTML đã tắt để bảo vệ phiên làm việc.{prose(p.description)}</aside>;
    case 'code': return <pre><code>{code}</code></pre>;
    case 'quiz': return <aside>
      <strong>Chưa kiểm định · Đã khóa đáp án và chấm điểm.</strong>
      <ol>{list(p.questions).map((q,i) => <li key={i}>
        {/\[generation failed\]/i.test(str(q.question)) ? 'Câu lỗi đã cách ly.' : prose(quizQuestion(q.question || q.stem, q.question_type))}
      </li>)}</ol>
    </aside>;
    case 'flash_cards': case 'flashcards': return <>{list(p.cards).map((c,i) =>
      <details key={i}><summary>{prose(c.front)}</summary>{prose(c.back)}</details>)}</>;
    default: return <p>Loại khối chưa được hỗ trợ.</p>;
  }
}

function Diagnostics({ value }: { value: unknown }) {
  const [open,setOpen] = useState(false);
  return <details onToggle={e => setOpen(e.currentTarget.open)}>
    <summary>Chi tiết kỹ thuật và nguồn</summary>
    {open && <pre>{JSON.stringify(value,null,2)}</pre>}
  </details>;
}

export function LessonPreview({ body, blocks }: { body?: string; blocks?: unknown }) {
  return <div className="lesson-reading">
    {Array.isArray(blocks) && blocks.length ? blocks.slice(0,100).map((b,i) =>
      <SafeReading key={i+'-'+str(obj(b).id)}>
        <section>{prose(obj(b).title)}<Block block={b} />{obj(b).type !== 'quiz' && <Diagnostics value={b} />}</section>
      </SafeReading>) : <SafeReading key={body}>{prose(body)}{artifact.test(str(body)) && <Diagnostics value={body} />}</SafeReading>}
  </div>;
}

export function ReviewPanel({ row, onApplySuggestion }: {
  row: LessonReview; onApplySuggestion?: (text: string) => void;
}) {
  const q = row.quality;
  if (!q) return null;
  const provenance = row.deepTutorProvenance;
  const manifest = row.sourceManifest;
  const proposals = manifest?.regenerateProposals ?? [];
  return <div className="lesson-reading">
    <h3>Chẩn đoán chất lượng thô · {q.state}</h3>
    <p>Đây là kết quả kiểm tra thô để đối chiếu, không phải trạng thái sẵn sàng phê duyệt của chương trình.</p>
    {q.issues.map((issue,i) => <p key={i}>{issue.severity} · {issue.blockId} · {issue.code} · {issue.evidence}</p>)}
    {q.claims.map((claim,i) => <div key={i}>
      <p>{claim.blockId} · {claim.provenanceOrigin ?? claim.origin}
        {claim.verificationStatus ? ` · ${claim.verificationStatus}` : ''}</p>
      {(claim.providerName || claim.providerVersion || claim.modelName) && <small>
        Nguồn tạo: {[claim.providerName, claim.providerVersion, claim.modelName].filter(Boolean).join(' · ')}
        {typeof claim.confidence === 'number' ? ` · Độ tin cậy ${claim.confidence}` : ''}
      </small>}
      {claim.evidence.map((e,j) => <blockquote key={j}>PDF trang {e.pdfPage} · {e.snippet}</blockquote>)}
      {!!claim.evidencePointers?.length && <details><summary>Bằng chứng gắn với claim ({claim.evidencePointers.length})</summary>
        <ul>{claim.evidencePointers.map((pointer,j) => <li key={j}>
          {pointer.kind} · {pointer.reference}{pointer.pdfPage ? ` · PDF trang ${pointer.pdfPage}` : ''}{pointer.blockId ? ` · ${pointer.blockId}` : ''}
        </li>)}</ul>
      </details>}
      {!!claim.reviewHistory?.length && <details><summary>Lịch sử rà soát claim ({claim.reviewHistory.length})</summary>
        <ul>{claim.reviewHistory.map((entry,j) => <li key={j}>
          {entry.reviewedAt} · {entry.decision} · {entry.origin} · {entry.verificationStatus}{entry.note ? ` · ${entry.note}` : ''}
        </li>)}</ul>
      </details>}
    </div>)}
    {row.resolution && <p>Đã rà soát · {row.resolution.reviewer} · {new Date(row.resolution.reviewedAt).toLocaleString('vi-VN')} · {row.resolution.note}</p>}
    {provenance && <details open>
      <summary>Hợp đồng DeepTutor và trạng thái trường</summary>
      <p>{[provenance.providerName, provenance.providerVersion, provenance.contractVersion && `Hợp đồng ${provenance.contractVersion}`,
        provenance.revision && `Bản ${provenance.revision}`].filter(Boolean).join(' · ')}</p>
      <ul>
        <li>Mục tiêu chương: {fieldState(provenance.chapterObjectivesState)}</li>
        <li>Mục tiêu trang: {fieldState(provenance.pageObjectivesState)}</li>
        <li>Neo nguồn chương: {fieldState(provenance.chapterAnchorsState)}</li>
        <li>Neo nguồn trang: {fieldState(provenance.pageAnchorsState)}</li>
        <li>Neo nguồn khối: {fieldState(provenance.blockAnchorsState)}</li>
      </ul>
      {!!provenance.validationDiagnostics?.length && <ul>
        {provenance.validationDiagnostics.map((diagnostic,i) => <li key={i}>{diagnostic}</li>)}
      </ul>}
      <small>{[provenance.sourceId && `Nguồn ${provenance.sourceId}`, provenance.bookId && `Sách ${provenance.bookId}`,
        provenance.pageId && `Trang ${provenance.pageId}`, provenance.chapterId && `Chương ${provenance.chapterId}`].filter(Boolean).join(' · ')}</small>
      <details><summary>Mã băm phản hồi gốc</summary><pre>{JSON.stringify({
        spine: provenance.spineResponseSha256, page: provenance.pageResponseSha256,
        contentSpine: provenance.contentSpineResponseSha256, contentPage: provenance.contentPageResponseSha256
      }, null, 2)}</pre></details>
    </details>}
    {!!row.objectiveSuggestions?.length && <details open>
      <summary>Đề xuất mục tiêu chưa được duyệt ({row.objectiveSuggestions.length})</summary>
      <p>Đây chỉ là đề xuất từ DeepTutor kèm đoạn trích; hệ thống không tự điền mục tiêu. Quản lý học thuật phải tự xem xét và áp dụng thủ công.</p>
      <ul>{row.objectiveSuggestions.map((suggestion,i) => <li key={i}>
        <strong>{suggestion.status ?? 'UNAPPROVED_SUGGESTION'}</strong> · {suggestion.text}
        <blockquote>{suggestion.evidenceSnippet}</blockquote>
        {onApplySuggestion && <button type="button" onClick={() => onApplySuggestion(suggestion.text)}>
          Dùng đề xuất mục tiêu: {suggestion.text}
        </button>}
      </li>)}</ul>
    </details>}
    {!!duplicateCandidates(row) && <details open>
      <summary>Cảnh báo trùng lặp nội dung ({row.duplicateCandidates?.length ?? 0})</summary>
      <p>Chỉ gắn cờ rà soát, không tự động xóa hoặc gộp khối. Ngoại lệ ôn tập/củng cố/giàn giáo được giữ nguyên.</p>
      <ul>{(row.duplicateCandidates ?? []).map((candidate,i) => <li key={candidate.id ?? i}>
        {candidate.scope} · {candidate.kind} · {candidate.status ?? 'NEEDS_REVIEW'}
        {candidate.exempt ? ` · Được giữ nguyên: ${candidate.exemptionReason ?? 'ôn tập/củng cố có chủ đích'}` : ''}
        {' · '}{candidate.reason}
        {candidate.leftKey || candidate.rightKey ? ` (${candidate.leftKey ?? '—'} ↔ ${candidate.rightKey ?? '—'})` : ''}
      </li>)}</ul>
    </details>}
    {!!manifest?.items?.length && <details>
      <summary>Kế hoạch độ phủ nguồn {manifest.manifestVersion ? `(phiên bản ${manifest.manifestVersion})` : ''} — {manifest.items.length} mục</summary>
      <p>Đối chiếu từng mục gốc theo số, đơn vị, phương trình và đáp án. Đề xuất tạo lại chỉ được tạo khi Quản lý học thuật quyết định; không tự động ghi đè bài học.</p>
      <table><thead><tr><th>Trang PDF</th><th>Loại</th><th>Trạng thái</th><th>Token bảo vệ còn thiếu</th><th>Khối bao phủ</th></tr></thead>
        <tbody>{manifest.items.map(item => <tr key={item.itemId}>
          <td>{item.pdfPage}</td><td>{item.contentType}</td><td>{item.state}</td>
          <td>{(item.missingProtectedTokens ?? []).join(', ') || '—'}</td>
          <td>{(item.coveredByBlockIds ?? []).join(', ') || '—'}</td>
        </tr>)}</tbody></table>
      {!!proposals.length && <section>
        <h4>Đề xuất tạo lại có kiểm soát ({proposals.length})</h4>
        <ul>{proposals.map(proposal => <li key={proposal.itemId}>
          Trang PDF {proposal.pdfPage} · {proposal.contentType} · {proposal.status ?? 'PROPOSED'}
          {proposal.requiresManagerApproval ? ' · Cần Quản lý học thuật duyệt' : ''}
          <p>{proposal.reason}</p><p>{proposal.suggestedAction}</p>
          {!!proposal.missingProtectedTokens?.length && <small>Token thiếu: {proposal.missingProtectedTokens.join(', ')}</small>}
        </li>)}</ul>
      </section>}
    </details>}
    {!!row.coverage?.length && <details><summary>Độ phủ tài liệu gốc</summary>
      <table><thead><tr><th>Trang PDF</th><th>Mục gốc</th><th>Đối chiếu</th><th>Nguồn</th><th>Giảng dạy</th><th>Tính đúng</th><th>Trang AI / khối</th></tr></thead>
        <tbody>{row.coverage.map((c,i) => <tr key={i}><td>{c.pdfPage ?? '—'}</td>
          <td><details><summary>{c.label}</summary>{c.excerpt}</details></td><td>{c.state}</td>
          <td>{c.sourceAlignment ?? 'UNASSESSED'}</td><td>{c.instructionalCoverage ?? 'UNASSESSED'}</td>
          <td>{c.academicCorrectness ?? 'UNASSESSED'}</td><td>{c.blocks.join(', ')}</td></tr>)}</tbody></table>
    </details>}
  </div>;
}

function duplicateCandidates(row: LessonReview) {
  return (row.duplicateCandidates?.length ?? 0) > 0;
}

export function LessonAudit({ content }: { content: LessonContentData }) {
  return <div className="mt-3 space-y-2">
    <SafeReading><ReviewPanel row={content as LessonReview} /></SafeReading>
    {Array.isArray(content.citations) && content.citations.length > 0 && <details>
      <summary>Rà soát trích dẫn</summary>
      <ul>{content.citations.map((item,i) => {
        const c = obj(item);
        const status = c.status === 'ACCEPTED_UNRESOLVED' ? 'Chấp nhận khi chưa xác minh'
          : c.status === 'VERIFIED' || c.decision === 'VERIFIED' ? 'Đã xác minh'
          : c.status === 'VERIFIED_SOURCE_MATCH' ? 'Khớp nguồn' : 'Chưa xác minh';
        return <li key={i}>{str(c.value)} · {status}
          <p>{[c.evidence,c.note,c.reviewedBy,c.reviewedAt].map(str).filter(Boolean).join(' · ')}</p>
        </li>;
      })}</ul>
    </details>}
    <JsonDisclosure label="Nguồn gốc và provenance" value={{ provenance:content.provenance,
      sourceCitation:content.sourceCitation, sourceAnchors:content.sourceAnchors }} />
  </div>;
}
