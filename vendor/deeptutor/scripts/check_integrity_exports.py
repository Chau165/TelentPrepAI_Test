"""Kiểm thử ma trận sau khi chạy audit_integrity.py cho cả hai sách."""
import json
from pathlib import Path
import sys


def check(root):
    for book, count, anchored, total, expected in [
        ("bk_5c64e74420",23,37,40,["MISSING"]*3),
        ("bk_e8de4c4790",20,10,36,["EQUIVALENT","EQUIVALENT","PARTIAL","EQUIVALENT","MISSING","EQUIVALENT"]),
    ]:
        def read(name):
            return json.loads((root/f"{book}-{name}.json").read_text(encoding="utf8"))

        report = read("before-after")
        matrix = read("matrix")
        questions = read("questions")
        preview = read("preview")
        assert report["after"] == preview["academic_status"] == "BLOCKED"
        assert len(questions) == count
        assert sum(s.get("with_anchor",0) for s in report["stats"].values()) == anchored
        assert sum(len(p["blocks"]) for p in preview["pages"]) == total
        assert all(edge["valid"] for edge in report["graph"])
        assert [r["status"] for r in matrix if len(r["id"].split("-",1)[1])==1] == expected
        assert all(row["calculation"]["status"]=="MATCH" for row in matrix if row["expected"])
        assert all(row["origin"]=="UNVERIFIED" for row in read("claims"))
        assert report["blockers"]["invalid"] == ([
            "pages/pg_5a6fc801e7.json#/blocks/5/payload/questions/0",
            "pages/pg_5a6fc801e7.json#/blocks/5/payload/questions/2",
            "pages/pg_e8131c7c61.json#/blocks/5/payload/questions/0",
        ] if count==23 else [])
        for q in questions:
            page = next(p for p in preview["pages"] if p["id"]==q["page"])
            block = next(b for b in page["blocks"] if b["id"]==q["block"])
            assert block["payload"]["questions"][int(q["pointer"].split("/")[-1])] == q["original"]
        print(book, "OK")


if __name__ == "__main__":
    check(Path(sys.argv[1]))
