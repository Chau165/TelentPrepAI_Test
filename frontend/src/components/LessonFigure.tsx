import { createElement, type ReactNode } from 'react';

const colors = ['#0369a1','#b45309','#15803d','#7e22ce','#be123c','#0f766e','#4338ca','#713f12'];

function chart(content: string) {
  const { type, data } = JSON.parse(content);
  const { labels, datasets } = data;
  if (!['line','bar'].includes(type) || !Array.isArray(labels) || !labels.length || labels.length > 100 ||
    !labels.every(v => ['number','string'].includes(typeof v) && String(v).length <= 40) ||
    !Array.isArray(datasets) || !datasets.length || datasets.length > colors.length ||
    !datasets.every(d => Array.isArray(d.data) && d.data.length === labels.length &&
      d.data.every((n: unknown) => typeof n === 'number' && Math.abs(n) <= 1e9))) return null;
  const values = datasets.flatMap(d => d.data);
  const low = Math.min(0,...values);
  const high = Math.max(0,...values);
  const x = (i: number) => 60 + 520 * (i + .5) / labels.length;
  const y = (v: number) => 238 - 210 * ((v - low) / (high - low || 1));
  const width = 400 / labels.length / datasets.length;
  return <>
    <svg viewBox="0 0 600 280" role="img" aria-label="Biểu đồ dữ liệu" className="w-full">
      <path d={'M60 28V238 M60 '+y(0)+'H580'} stroke="currentColor" fill="none" />
      {[...new Set([low,0,high])].map(n => <text key={n} x="55" y={y(n)} textAnchor="end" fontSize="12">{n}</text>)}
      {labels.map((s,i) => i % Math.ceil(labels.length/10) === 0 &&
        <text key={i} x={x(i)} y="262" textAnchor="middle" fontSize="12">{s}</text>)}
      {datasets.map((d,k) => <g key={k} fill={colors[k]}>
        {type === 'line' && <polyline points={d.data.map((v:number,i:number) => x(i)+','+y(v)).join(' ')}
          stroke={colors[k]} strokeWidth="2" fill="none" />}
        {d.data.map((v:number,i:number) => type === 'line' ?
          <circle key={i} cx={x(i)} cy={y(v)} r="4"><title>{labels[i]} · {v}</title></circle> :
          <rect key={i} x={x(i)+(k-datasets.length/2)*width} width={width} y={Math.min(y(v),y(0))} height={Math.abs(y(v)-y(0))} />)}
      </g>)}
    </svg>
    <details><summary>Bảng dữ liệu</summary><table><tbody>{datasets.map((d,k) =>
      <tr key={k}><th style={{color:colors[k]}}>{typeof d.label === 'string' ? d.label : 'Dãy '+(k+1)}</th>
        {labels.map((s,i) => <td key={i}>{s} → {d.data[i]}</td>)}</tr>)}</tbody></table></details>
  </>;
}

// Rebuild a small static SVG subset. Never inject the provider's markup or load URLs.
function drawing(source: string) {
  if (/<!|<\?|&/.test(source)) return null;
  const root = new DOMParser().parseFromString(source,'image/svg+xml').documentElement;
  if (root.tagName !== 'svg' || root.querySelectorAll('*').length > 500) return null;
  function draw(el: Element, key: number, depth: number): ReactNode {
    if (depth > 14 || !/^(svg|g|line|rect|circle|ellipse|polyline|polygon|path|text|title)$/.test(el.tagName)) throw Error();
    const props: Record<string,string|number> = { key };
    for (const a of Array.from(el.attributes)) {
      if (a.name === 'xmlns') continue;
      if (!/^(viewBox|width|height|x|y|x1|x2|y1|y2|cx|cy|r|rx|ry|points|d|fill|stroke|stroke-width|font-size|text-anchor|opacity)$/.test(a.name) ||
        !/^[\w#.,+\s%-]+$/.test(a.value)) throw Error();
      props[a.name.replace(/-([a-z])/g, (_,c) => c.toUpperCase())] = a.value;
    }
    if (depth === 0) props.role = 'img';
    return createElement(el.tagName, props, el.tagName === 'text' || el.tagName === 'title' ? el.textContent :
      Array.from(el.children).map((child,i) => draw(child,i,depth+1)));
  }
  return draw(root,0,0);
}

// Only simple Mermaid edges. Directives, HTML, links and scripts have no interpreter.
function diagram(content: string) {
  const [header,...edges] = content.trim().split(/[;\n]+/).map(s => s.trim()).filter(Boolean);
  if (!/^(graph|flowchart) (TD|TB|LR)$/.test(header) || !edges.length || edges.length > 40) return null;
  const names = new Map<string,string>();
  const pairs = edges.map(edge => {
    const m = /^(\w+)(?:\[([\p{L}\p{M}\d .,?-]+)\])?\s*-->\s*(\w+)(?:\[([\p{L}\p{M}\d .,?-]+)\])?$/u.exec(edge);
    if (!m) throw Error();
    if (m[2]) names.set(m[1],m[2]);
    if (m[4]) names.set(m[3],m[4]);
    return [m[1],m[3]];
  });
  return <ol aria-label="Sơ đồ">{pairs.map(([a,b],i) => <li key={i}>{names.get(a)||a} → {names.get(b)||b}</li>)}</ol>;
}

export function LessonFigure({ format, content }: { format: string; content: string }) {
  try {
    const figure = content.length <= 128000 && (format === 'chartjs' ? chart(content) :
      format === 'svg' ? drawing(content) : format === 'mermaid' ? diagram(content) : null);
    if (figure) return <figure>{figure}</figure>;
  } catch { /* malformed or outside the allowlist */ }
  return <p role="status">Không thể hiển thị hình an toàn. Cần kiểm tra định dạng và dữ liệu.</p>;
}
