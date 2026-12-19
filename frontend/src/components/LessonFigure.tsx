import { createElement, type ReactNode } from 'react';

const colors = ['#0369a1','#b45309','#15803d','#7e22ce','#be123c','#0f766e','#4338ca','#713f12'];

type Point = { x: number; y: number };
type Series = { label: string; points: Point[] };

// Same allowlist as LessonQuality.ValidChart. Keep the provider's point order.
function chart(content: string) {
  const only = (v: unknown, ...keys: string[]): v is Record<string, unknown> =>
    !!v && typeof v === 'object' && !Array.isArray(v) && Object.keys(v).every(k => keys.includes(k));
  const number = (n: unknown): n is number => typeof n === 'number' && Number.isFinite(n) && Math.abs(n) <= 1e9;
  const label = (s: unknown): s is string => typeof s === 'string' && s.length > 0 && s.length <= 40 &&
    !/[<>{}\[\]();:\x00-\x1f]|on\w+\s*=|javascript|__proto__/i.test(s);
  const root: unknown = JSON.parse(content);
  if (!only(root,'type','data') || !only(root.data,'labels','datasets')) return null;
  const { type, data: { labels, datasets } } = root;
  const xy = labels === undefined;
  if (type !== 'line' && type !== 'bar' && type !== 'scatter') return null;
  if (xy ? type === 'bar' : type === 'scatter' || !Array.isArray(labels) || !labels.length ||
    labels.length > 100 || !labels.every(l => number(l) || label(l))) return null;
  if (!Array.isArray(datasets) || !datasets.length || datasets.length > colors.length) return null;
  const categories = Array.isArray(labels) ? labels : [];
  const series: Series[] = [];
  for (const set of datasets) {
    if (!only(set,'label','data') || (set.label !== undefined && !label(set.label)) ||
      !Array.isArray(set.data) || !set.data.length || set.data.length > 100 ||
      (!xy && set.data.length !== categories.length)) return null;
    const points: Point[] = [];
    for (const v of set.data) {
      if (xy && only(v,'x','y') && number(v.x) && number(v.y)) points.push({x:v.x,y:v.y});
      else if (!xy && number(v)) points.push({x:points.length,y:v});
      else return null;
    }
    series.push({label:set.label ?? 'Dãy '+(series.length+1), points});
  }
  const all = series.flatMap(d => d.points);
  const xs = all.map(p => p.x), ys = all.map(p => p.y);
  const left = Math.min(0,...xs), right = Math.max(0,...xs);
  const low = Math.min(0,...ys), high = Math.max(0,...ys);
  const x = (v: number) => 60 + 520 * (xy ? (v-left)/(right-left || 1) : (v+.5)/categories.length);
  const y = (v: number) => 238 - 210 * ((v-low)/(high-low || 1));
  const width = 400 / (categories.length || 1) / series.length;
  const ticks = xy ? [...new Set([left,0,right])] : categories;
  const value = (p:Point) => (xy ? p.x : categories[p.x])+' → '+p.y;
  return <>
    <svg viewBox="0 0 600 280" role="img" aria-label="Biểu đồ dữ liệu" className="w-full">
      <path d={'M'+(xy ? x(0) : 60)+' 28V238 M60 '+y(0)+'H580'} stroke="currentColor" fill="none" />
      {[...new Set([low,0,high])].map(n => <text key={n} x="55" y={y(n)} textAnchor="end" fontSize="12">{n}</text>)}
      {ticks.map((s,i) => i % Math.ceil(ticks.length/10) === 0 &&
        <text key={i} x={x(xy ? s : i)} y="262" textAnchor="middle" fontSize="12">{s}</text>)}
      {series.map(({points,label},k) => <g key={k} fill={colors[k]}>
        {type === 'line' && <polyline points={points.map(p => x(p.x)+','+y(p.y)).join(' ')}
          stroke={colors[k]} strokeWidth="2" fill="none" />}
        {points.map((p,i) => type !== 'bar' ?
          <circle key={i} cx={x(p.x)} cy={y(p.y)} r="4"><title>{label} · {value(p)}</title></circle> :
          <rect key={i} x={x(i)+(k-series.length/2)*width} width={width} y={Math.min(y(p.y),y(0))} height={Math.abs(y(p.y)-y(0))} />)}
      </g>)}
    </svg>
    {xy && type === 'line' && <figcaption>Các đoạn thẳng nối điểm mẫu theo thứ tự dữ liệu.</figcaption>}
    <details><summary>Bảng dữ liệu</summary><table>
      <caption>{xy ? 'Tọa độ x → y' : 'Nhãn → giá trị'}</caption>
      <tbody>{series.map((d,k) => <tr key={k}><th scope="row" style={{color:colors[k]}}>{d.label}</th>
        {d.points.map((p,i) => <td key={i}>{value(p)}</td>)}</tr>)}</tbody></table></details>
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
