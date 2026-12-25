"""Đối chiếu ngoại tuyến hai bản xuất cố định. Không tải dữ liệu lên mạng."""
import argparse
from collections import Counter, defaultdict
from hashlib import sha256
import json
from pathlib import Path
import re
import sys
from zipfile import ZipFile

import fitz

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "deeptutor/book"))
from integrity import calculation, validate_question, verify_quote

FIXTURES = {
    "bk_5c64e74420": ("f247bc5b729f38de98f92a26036acfbd130213b4e413afa2d8924e49460a81b2",
                      "dd437b9a835a98b040f31f7896a024e14633a2b462985e84906c2ef698028d19", 7),
    "bk_e8de4c4790": ("d88f803e131e63d53938841757144c814d17788ee41b34c6a93ce8b4d0976b18",
                      "87ebd8201223c26a12020e53db8239030788ccbb1d33a66c94348a00632a6f66", 6),
}


def inventory(pages, math):
    def take(page, prefix, count=1):
        lines = pages[page-1].splitlines()
        i = next(i for i, line in enumerate(lines) if line.startswith(prefix))
        return "\n".join(lines[i:i+count])

    if math:
        for letter, result in zip("ABC", [[8,0,8,True], [2,5,7,10,9], [60,30]]):
            yield letter, 6, take(6,"Bài "+letter+" —", 2 if letter=="C" else 1), 6, take(6,"Bài "+letter+":",3 if letter=="C" else 1), result
        for index, prefix, size in [(1,"Hàm số y = ax²",3),(2,"Phương trình bậc hai",3),(3,"Hệ phương trình hai",4)]:
            yield f"objective-{index}",2,take(2,prefix,size),None,None,None
        yield "figure",3,take(3,"Đồ thị minh hoạ",2),None,None,None
        yield "definition",3,take(3,"Với số thực",2),None,None,None
        for i,page,size in [(1,3,2),(2,3,2),(3,4,4),(4,5,9)]:
            yield f"example-{i}",page,take(page,f"Ví dụ {i}:",size),None,None,None
    else:
        for letter,page,result in zip("ABCDEF",[2,2,3,3,4,4],[[2],[8],[15,2],[4],[0.3,1080000],[24]]):
            lines = pages[4].splitlines()
            yield letter,page,take(page,"Bài tập "+letter+":"),5,lines[lines.index(letter)+1],result
        for i,page,size in [(1,2,2),(2,2,2),(3,3,1),(4,3,1),(5,4,2)]:
            yield f"example-{i}",page,take(page,f"Ví dụ {i}:",size),None,None,[0.12,432000] if i==5 else None
        for i in range(1,4):
            yield f"objective-{i}",5,take(5,f"Skill {i}:",2 if i<3 else 1),None,None,None
        yield "definition",4,take(4,"Điện năng E",2),None,None,None


def norm(text):
    return re.sub(r"[\s$\\{}]", "", text.replace(r"\Omega","Ω").replace(r"\text","").replace(r"\,","").replace("²","^2")).casefold()


def strings(value):
    if isinstance(value,str):
        yield value
    elif isinstance(value,list):
        for v in value:
            yield from strings(v)
    elif isinstance(value,dict):
        for k,v in value.items():
            if k not in ("questions","bridge_text","concentration"):
                yield from strings(v)


def anchors(obj):
    return [v for group in (obj.get("source_anchors"),obj.get("sourceAnchors"),obj.get("params",{}).get("anchors"))
            if isinstance(group,list) for v in group if isinstance(v,dict)]


def audit(pdf, archive, out):
    book = archive.stem.removeprefix("book_")
    digest, checksum, size = FIXTURES[book]
    if (sha256(pdf.read_bytes()).hexdigest(),sha256(archive.read_bytes()).hexdigest()) != (digest,checksum):
        raise ValueError("Sai SHA-256")
    with fitz.open(pdf) as doc:
        originals = [p.get_text() for p in doc]
    with ZipFile(archive) as z:
        data = {name.split("/",1)[1]:json.loads(z.read(name)) for name in z.namelist() if name.endswith(".json")}
    manifest,spine = data["manifest.json"],data["spine.json"]
    if len(originals)!=size or manifest["id"]!=book or spine["book_id"]!=book:
        raise ValueError("Sai mã sách hoặc số trang")
    kb = manifest["knowledge_bases"][0]
    chunks = data["exploration.json"]["chunks"]
    by_id = defaultdict(list)
    for c in chunks:
        if c["kb_name"]==kb:
            by_id[c["chunk_id"]].append(c["text"])
    unique = {k:v[0] for k,v in by_id.items() if len(v)==1}
    pages = sorted((p for key,p in data.items() if key.startswith("pages/")),key=lambda p:p["order"])
    graph = spine["concept_graph"]
    nodes = {n["id"]:n["chapter_id"] for n in graph["nodes"]}
    order = {c["id"]:i for i,c in enumerate(spine["chapters"])}
    edges = []
    for edge in graph["edges"]:
        if edge["relation"]=="depends_on":
            src,dst = nodes[edge["src"]],nodes[edge["dst"]]
            edges.append(dict(src=src,dst=dst,valid=order[src]<order[dst]))
    claims,questions,candidates = [],[],[]
    stats = defaultdict(Counter)
    for page in pages:
        for i,block in enumerate(page["blocks"]):
            path = f"pages/{page['id']}.json#/blocks/{i}"
            typ = block["type"]
            evidence = anchors(block)
            stats[typ]["blocks"]+=1
            stats[typ]["with_anchor"]+=int(bool(evidence))
            payload = block["payload"]
            base = dict(page=page["id"],chapter=page["chapter_id"],block=block["id"])
            def record(pointer,text,scope,kind):
                resolved = [a for a in scope if verify_quote(a,text,block["id"],digest,originals,unique,kb,pdf.name)]
                claims.append(dict(**base,pointer=pointer,type=kind,source_document_sha256=digest,
                                   kb=kb,document_id=pdf.name,scope_anchors=scope,proof=resolved,
                                   origin="SOURCE_DERIVED" if resolved else "UNVERIFIED",
                                   machine="QUOTE_MATCH" if resolved else "NOT_RUN"))
                stats[kind]["claims"]+=1
                stats[kind]["resolved"]+=int(bool(resolved))
                candidates.append((pointer,norm(text),base))
            if typ!="quiz":
                record(path," ".join(strings(payload)),evidence,typ)
            for j,q in enumerate(payload.get("questions",[])):
                ptr = f"{path}/payload/questions/{j}"
                trace = calculation(q["question"])
                questions.append(dict(**base,pointer=ptr,original=q,status=validate_question(q),
                                      computed=[str(trace[0]),trace[1]] if trace else None))
                record(ptr,q["question"]+" "+str(q["correct_answer"])+" "+q["explanation"],anchors(q),"question")
    matrix = []
    for key,page,quote,ap,answer,expected in inventory(originals,size==7):
        canonical = norm(quote)
        linked = [i for i,c in enumerate(chunks) if canonical in norm(c["text"])]
        hits = []
        for ptr,text,base in candidates:
            status = None
            if canonical in text:
                status = "EXACT" if not answer or norm(answer) in text else "PARTIAL"
            # Chỉ áp dụng quy tắc tương đương đã đối chiếu cho hai ZIP đúng SHA.
            if size==6:
                rules = {
                    "A":(["15Ω","30v","cườngđộdòngđiện"],["2a"]),
                    "B":(["0,2a","40Ω","tínhu"],["u=8v"]),
                    "C":(["5Ω","10Ω","30v","nốitiếp","cườngđộ"],["15Ω","2a","tínhđiệntrở"]),
                    "D":(["12Ω","6Ω","songsong","điệntrởtươngđương"],["4ω"]),
                    "E":(["100w","3giờ","kwh"],["0,3kwh","1080000j"]),
                    "F":(["12v","2a","côngsuất"],["24w"]),
                    "example-5":(["60w","2giờ"],["0,12kwh","432000j"]),
                }
                reviewed = {
                    "A": "pg_00cd4a15b4.json#/blocks/6/payload/questions/2",
                    "B": "pg_f7a1085612.json#/blocks/3",
                    "C": "pg_ac597c87a7.json#/blocks/5/payload/questions/4",
                    "D": "pg_ac597c87a7.json#/blocks/5/payload/questions/3",
                    "F": "pg_744817682a.json#/blocks/5/payload/questions/2",
                }
                if key in rules and (key not in reviewed or ptr.endswith(reviewed[key])):
                    givens,outputs=rules[key]
                    if all(v.casefold() in text for v in givens):
                        status="EQUIVALENT" if all(v in text for v in outputs) else "PARTIAL"
            if status:
                hits.append(dict(**base,pointer=ptr,status=status))
        state=next((s for s in ["EXACT","EQUIVALENT","PARTIAL"] if any(h["status"]==s for h in hits)),
                   "UNVERIFIED" if key.startswith("objective") else "MISSING")
        matrix.append(dict(id=digest[:12]+"-"+key,page=page,quote=quote,answer_page=ap,answer=answer,
                           expected=expected,chunk_indices=linked,matches=hits,status=state,
                           required=len(key)==1 or key.startswith("objective") or key=="example-5"))
    # Kiểm tra độc lập kết quả mong đợi, không dùng đáp án do mô hình sinh.
    if size == 7:
        x,y = (3*240-2*210)//5, (3*210-2*240)//5
        roots = [r for r in range(-10,11) if r*r-7*r+10 == 0]
        oracle = {"A":[2*t*t for t in (-2,0,2)]+[2*2**2==8],
                  "B":roots+[sum(roots),roots[0]*roots[1],(roots[1]-roots[0])**2],
                  "C":[x,y]}
    else:
        oracle = {"A":[30/15],"B":[40/5],"C":[5+10,30/(5+10)],"D":[12*6/(12+6)],
                  "E":[100*3/1000,100*3*3600],"F":[12*2],"example-5":[60*2/1000,60*2*3600]}
    for row in matrix:
        key = row["id"].split("-",1)[1]
        if key in oracle:
            if row["expected"] != oracle[key]:
                raise ValueError(f"Sai kết quả đối chiếu {key}")
            row["calculation"] = dict(origin="CALCULATED_FROM_SOURCE",values=oracle[key],status="MATCH")
    blockers = {
        "invalid": [q["pointer"] for q in questions if q["status"]=="INVALID"],
        "unresolved_required": [r["id"] for r in matrix if r["required"] and r["status"] not in ("EXACT","EQUIVALENT")],
        "unverified": [c["pointer"] for c in claims if not c["proof"] and c["type"]!="concept_graph"],
        "order": [edge for edge in edges if not edge["valid"]],
    }
    status = "BLOCKED" if any(blockers.values()) else "NEEDS_REVIEW"
    def save(name,value):
        (out/f"{book}-{name}.json").write_text(json.dumps(value,ensure_ascii=False,indent=2),encoding="utf8")
    save("preview",dict(version=1,id=book,pages=pages,academic_status=status))
    save("claims",claims)
    save("matrix",matrix)
    save("questions",questions)
    save("before-after",dict(version=1,verifier="integrity-v1",pdf=str(pdf.resolve()),zip=str(archive.resolve()),
        source_document_sha256=digest,archive_sha256=checksum,book=book,kb=kb,model=manifest.get("model"),
        config=manifest["metadata"],before=manifest["status"],after=status,blockers=blockers,live="NOT_RUN",
        page_anchors={p["id"]:anchors(p) for p in pages},graph=edges,chapters=spine["chapters"],
        stats=stats,question_status=Counter(q["status"] for q in questions),
        chunks=[dict(index=i,id=c["chunk_id"],kb=c["kb_name"]) for i,c in enumerate(chunks)]))
    print(book,[(q["pointer"],q["status"]) for q in questions if q["status"]=="INVALID"])
    print([(r["id"][-2:],r["status"],len(r["chunk_indices"])) for r in matrix if r["required"]])
    print({k:(v["with_anchor"],v["blocks"],v["claims"]) for k,v in stats.items()})


if __name__=="__main__":
    parser=argparse.ArgumentParser()
    for arg in ["pdf","archive","out"]:
        parser.add_argument(arg,type=Path)
    args=parser.parse_args()
    args.out.mkdir(parents=True,exist_ok=True)
    audit(**vars(args))
