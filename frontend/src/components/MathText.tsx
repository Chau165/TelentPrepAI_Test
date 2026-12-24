import React, { useMemo } from 'react';
import katex from 'katex';
import 'katex/dist/katex.min.css';

interface MathTextProps {
  text: string;
  className?: string;
}

type Segment =
  | { kind: 'text'; value: string }
  | { kind: 'inline'; value: string }
  | { kind: 'display'; value: string };

const MATH_PATTERN = /(\$\$[\s\S]+?\$\$|\\\[[\s\S]+?\\\]|\$[^$\n]+?\$|\\\([\s\S]+?\\\))/g;

function splitMathSegments(input: string): Segment[] {
  const segments: Segment[] = [];
  let lastIndex = 0;

  for (const match of input.matchAll(MATH_PATTERN)) {
    const idx = match.index ?? 0;
    if (idx > lastIndex) {
      segments.push({ kind: 'text', value: input.slice(lastIndex, idx) });
    }

    const raw = match[0];
    if (raw.startsWith('$$') && raw.endsWith('$$')) {
      segments.push({ kind: 'display', value: raw.slice(2, -2).trim() });
    } else if (raw.startsWith('\\[') && raw.endsWith('\\]')) {
      segments.push({ kind: 'display', value: raw.slice(2, -2).trim() });
    } else if (raw.startsWith('\\(') && raw.endsWith('\\)')) {
      segments.push({ kind: 'inline', value: raw.slice(2, -2).trim() });
    } else {
      segments.push({ kind: 'inline', value: raw.slice(1, -1).trim() });
    }

    lastIndex = idx + raw.length;
  }

  if (lastIndex < input.length) {
    segments.push({ kind: 'text', value: input.slice(lastIndex) });
  }

  return segments;
}

/**
 * Renders mixed Vietnamese prose and LaTeX math ($...$, $$...$$, \(...\), \[...\]) using KaTeX.
 */
export const MathText: React.FC<MathTextProps> = ({ text, className = '' }) => {
  const segments = useMemo(() => splitMathSegments(text), [text]);

  return (
    <span className={className}>
      {segments.map((seg, index) => {
        if (seg.kind === 'text') {
          return <React.Fragment key={index}>{seg.value}</React.Fragment>;
        }

        let html = '';
        try {
          html = katex.renderToString(seg.value, {
            displayMode: seg.kind === 'display',
            throwOnError: true,
            trust: false,
            maxExpand: 200,
            maxSize: 15,
            strict: 'error'
          });
        } catch {
          return seg.kind === 'display' ? (
            <div key={index} className="my-2 overflow-x-auto text-sm">
              {seg.value}
            </div>
          ) : (
            <span key={index}>{seg.value}</span>
          );
        }

        return seg.kind === 'display' ? (
          <div
            key={index}
            className="my-2 overflow-x-auto"
            dangerouslySetInnerHTML={{ __html: html }}
          />
        ) : (
          <span
            key={index}
            className="inline-block align-baseline"
            dangerouslySetInnerHTML={{ __html: html }}
          />
        );
      })}
    </span>
  );
};
