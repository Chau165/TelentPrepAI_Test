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
export type LessonReview = {
  blocks?: LessonBlock[];
  quality?: {
    state: string;
    issues: { blockId: string; code: string; severity: string; evidence: string }[];
    claims: { blockId: string; origin: string; evidence: { pdfPage: number; snippet: string }[] }[];
  };
  coverage?: {
    label: string; pdfPage: number | null; state: string; blocks: string[]; excerpt: string;
    textMatch?: string; sourceAlignment?: string; instructionalCoverage?: string; academicCorrectness?: string;
    reviewedBy?: string | null; reviewedAt?: string | null; reviewNote?: string | null;
  }[];
  resolution?: { reviewer: string; reviewedAt: string; note: string };
  reviewNote?: string;
};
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
  const normalized = clean.replace(/\\\((.*?)\\\)/g,(_,s) => '$'+s+'$')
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
    case 'interactive': return <p>Bản tương tác HTML đã tắt để bảo vệ phiên làm việc.</p>;
    case 'code': return <pre><code>{code}</code></pre>;
    case 'quiz': return <ol>{list(p.questions).map((q,i) => <li key={i}>{prose(q.question || q.stem)}
      {Object.entries(obj(q.options)).map(([key,value]) => <div key={key}>{prose(key+'. '+str(value))}</div>)}
      <details><summary>Đáp án và lời giải</summary>{prose(q.correct_answer || q.answer)}{prose(q.explanation)}</details></li>)}</ol>;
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
        <section>{prose(obj(b).title)}<Block block={b} /><Diagnostics value={b} /></section>
      </SafeReading>) : <SafeReading key={body}>{prose(body)}{artifact.test(str(body)) && <Diagnostics value={body} />}</SafeReading>}
  </div>;
}

export function ReviewPanel({ row }: { row: LessonReview }) {
  const q = row.quality;
  if (!q) return null;
  return <div className="lesson-reading">
    <h3>Kiểm định học thuật · {q.state}</h3>
    {q.issues.map((issue,i) => <p key={i}>{issue.severity} · {issue.blockId} · {issue.code} · {issue.evidence}</p>)}
    {q.claims.map((claim,i) => <div key={i}>{claim.blockId} · {claim.origin}
      {claim.evidence.map((e,j) => <blockquote key={j}>PDF trang {e.pdfPage} · {e.snippet}</blockquote>)}</div>)}
    {row.resolution && <p>Đã rà soát · {row.resolution.reviewer} · {new Date(row.resolution.reviewedAt).toLocaleString('vi-VN')} · {row.resolution.note}</p>}
    {!!row.coverage?.length && <details><summary>Độ phủ tài liệu gốc</summary>
      <table><thead><tr><th>Trang PDF</th><th>Mục gốc</th><th>Đối chiếu</th><th>Nguồn</th><th>Giảng dạy</th><th>Tính đúng</th><th>Trang AI / khối</th></tr></thead>
        <tbody>{row.coverage.map((c,i) => <tr key={i}><td>{c.pdfPage ?? '—'}</td>
          <td><details><summary>{c.label}</summary>{c.excerpt}</details></td><td>{c.state}</td>
          <td>{c.sourceAlignment ?? 'UNASSESSED'}</td><td>{c.instructionalCoverage ?? 'UNASSESSED'}</td>
          <td>{c.academicCorrectness ?? 'UNASSESSED'}</td><td>{c.blocks.join(', ')}</td></tr>)}</tbody></table>
    </details>}
  </div>;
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
