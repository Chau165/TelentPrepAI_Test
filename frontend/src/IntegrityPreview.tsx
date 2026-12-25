import { useState } from 'react';
import { createRoot } from 'react-dom/client';
import { LessonPreview } from './components/LessonPreview';

type Page = {id:string; title:string; order:number; blocks:unknown[]};
const examples = {
  bk_5c64e74420: {title:'Toán · Trang 6, bài A', label:'Với y = 2x², tính y khi x = 2.', answer:2*2**2, proof:'2 × 2² = 8'},
  bk_e8de4c4790: {title:'Vật lí · Trang 4, bài E', label:'Thiết bị 100 W chạy 3 giờ tiêu thụ bao nhiêu kWh?', answer:100*3/1000, proof:'100 × 3 / 1000 = 0,3 kWh = 1 080 000 J'},
};
type BookId = keyof typeof examples;

function Practice({id}:{id:BookId}) {
  const task = examples[id];
  const key = 'practice-v1-'+id;
  const [result,setResult] = useState(() => {
    try { return sessionStorage.getItem(key) ?? ''; } catch { return ''; }
  });
  const [value,setValue] = useState('');
  function record(state:string) {
    setResult(state);
    try { sessionStorage.setItem(key,state); } catch { /* chỉ dùng bộ nhớ */ }
  }
  return <article>
    <small>Thực hành từ PDF · Không tính điểm</small><h2>{task.title}</h2>
    {id==='bk_5c64e74420' && <svg viewBox="0 0 260 140" width="300" role="img" aria-label="Parabol y bằng hai x bình phương, đi qua điểm (2, 8)">
      <path d="M5 120H255 M130 0V135" stroke="#789"/>
      <path d="M30 20 Q130 220 230 20" stroke="#126458" strokeWidth="3" fill="none"/>
      <circle cx="230" cy="20" r="4" fill="#99381a"/><text x="174" y="18">(2, 8)</text>
    </svg>}
    <form onSubmit={e=>{
      e.preventDefault();
      record(/^[+-]?\d{1,10}([.,]\d{1,10})?$/.test(value.trim()) && Number(value.replace(',','.'))===task.answer?'ok':'retry');
    }} onReset={()=>{setValue(''); record('');}}>
      <label>{task.label}<br/><input required inputMode="decimal" maxLength={22} value={value}
        onChange={e=>{setValue(e.target.value);record('');}}/></label>
      <button>Kiểm tra</button><button type="reset">Làm lại</button>
      <output>{result==='ok'?'Đúng. '+task.proof:result==='retry'?'Thử lại. Kiểm tra phép tính và đơn vị.':''}</output>
    </form>
  </article>;
}

function Preview() {
  const [book,setBook] = useState<{id:BookId; pages:Page[]}>();
  const [index,setIndex] = useState(0);
  const [error,setError] = useState('');
  async function load(file?:File) {
    setBook(undefined); setError(''); setIndex(0);
    if (!file) return;
    try {
      if(file.size>8000000) throw Error();
      const {id,pages,version} = JSON.parse(await file.text());
      if(version!==1 || typeof id!=='string' || !Object.hasOwnProperty.call(examples,id) ||
        !Array.isArray(pages) || !pages.length || pages.length>50 ||
        !pages.every(p=>typeof p?.title==='string' && Number.isInteger(p.order) && Array.isArray(p.blocks))) throw Error();
      setBook({id:id as BookId,pages:pages.sort((a,b)=>a.order-b.order)});
    } catch { setError('Tệp không đúng định dạng bản đối chiếu.'); }
  }
  return <>
    <h1>Đối chiếu học liệu</h1>
    <label>Mở bản JSON cục bộ <input type="file" accept=".json" onChange={e=>load(e.target.files?.[0])}/></label>
    <p role="alert">{error}</p>
    {book && <>
      <Practice key={book.id} id={book.id}/>
      <small>Bản nháp do AI tạo · Chưa xác minh nguồn và đáp án</small><br/>
      <select aria-label="Trang sách" value={index} onChange={e=>setIndex(Number(e.target.value))}>
        {book.pages.map((p,i)=><option key={i} value={i}>{p.title}</option>)}
      </select>
      <LessonPreview key={book.id+index} blocks={book.pages[index].blocks}/>
    </>}
  </>;
}

createRoot(document.getElementById('root')!).render(<Preview/>);
