#!/usr/bin/env python3
"""Merge a reviewed CSV/XLSX school export into the bundled catalog."""

import argparse
import csv
import hashlib
import json
import os
import re
import tempfile
import unicodedata
from datetime import date, datetime, timedelta
from pathlib import Path
from urllib.parse import urlparse


ROOT = Path(__file__).resolve().parents[1]
DEFAULT_CATALOG = ROOT / "backend/src/TPAI.Module.ExamReadiness/Academic/DirectoryData/schools.json"
DEFAULT_WARDS = ROOT / "backend/src/TPAI.Module.ExamReadiness/Academic/DirectoryData/wards.txt"
ALIASES = {
    "provider_id": {"providerid", "sourceid", "id", "manguon", "maso", "schoolid"},
    "name": {"name", "schoolname", "tentruong", "tencoso", "truong"},
    "address": {"address", "diachi", "diachichitiet"},
    "area": {"area", "district", "ward", "administrativearea", "quanhuyen", "xaphuong", "khuvuc"},
    "province": {"province", "provincecode", "city", "tinhthanh", "tinh thanh", "matinh", "tinhthanhpho"},
    "level": {"level", "schoollevel", "cap", "captruong", "caphoc"},
    "updated": {"updated", "updatedat", "updateddate", "ngaycapnhat", "thoigiancapnhat"},
    "url": {"url", "sourceurl", "link", "nguon", "duongdan"},
    "version": {"version", "datasetversion", "phienban", "lanphathanh"},
}


def fold(value):
    value = str(value or "").strip().lower().replace("đ", "d")
    value = "".join(c for c in unicodedata.normalize("NFD", value) if unicodedata.category(c) != "Mn")
    value = re.sub(r"\btrung hoc pho thong\b", "thpt", value)
    value = re.sub(r"\btrung hoc co so\b", "thcs", value)
    value = re.sub(r"^truong(?:\s+|$)", "", value)
    return re.sub(r"[^a-z0-9]+", " ", value).strip()


def canonical_header(value):
    return fold(value).replace(" ", "")


def normalize_level(value):
    level = canonical_header(value)
    aliases = {
        "th": "TH", "primary": "TH", "primaryschool": "TH", "tieuhoc": "TH",
        "thcs": "THCS", "lowersecondary": "THCS", "secondary": "THCS", "trunghoccoso": "THCS",
        "thpt": "THPT", "uppersecondary": "THPT", "highschool": "THPT", "trunghocphothong": "THPT",
        "other": "OTHER", "khac": "OTHER",
    }
    if level not in aliases:
        raise ValueError(f"Cấp học không được hỗ trợ: {value!r}")
    return aliases[level]


def load_provinces(wards_path):
    provinces = {}
    if not wards_path or not Path(wards_path).exists():
        return provinces
    for line in Path(wards_path).read_text(encoding="utf-8-sig").splitlines():
        fields = line.strip().split("|")
        if len(fields) != 4:
            continue
        code, city = fields[0], fields[1]
        provinces[code] = code
        provinces[fold(city)] = code
    return provinces


def read_rows(path):
    path = Path(path)
    suffix = path.suffix.lower()
    if suffix == ".json":
        rows = json.loads(path.read_text(encoding="utf-8-sig"))
        if not isinstance(rows, list) or any(not isinstance(row, dict) for row in rows):
            raise ValueError("JSON nguồn phải là một mảng các đối tượng.")
        return rows
    if suffix == ".csv":
        with path.open("r", encoding="utf-8-sig", newline="") as stream:
            return list(csv.DictReader(stream))
    if suffix in {".xlsx", ".xlsm"}:
        try:
            from openpyxl import load_workbook
        except ImportError as exc:
            raise ValueError("Đọc XLSX cần openpyxl. Cài scripts/requirements-school-directory.txt.") from exc
        workbook = load_workbook(path, read_only=True, data_only=True)
        try:
            sheet = workbook.active
            iterator = sheet.iter_rows(values_only=True)
            headers = next(iterator, None)
            if not headers:
                return []
            names = [str(value or "").strip() for value in headers]
            if not any(names):
                raise ValueError("Trang tính đầu tiên thiếu hàng tiêu đề.")
            return [dict(zip(names, values)) for values in iterator if any(value is not None for value in values)]
        finally:
            workbook.close()
    raise ValueError("Chỉ hỗ trợ tệp CSV, XLSX, XLSM hoặc JSON chuẩn hóa.")


def normalize_date(value):
    if isinstance(value, datetime):
        return value.date().isoformat()
    if isinstance(value, date):
        return value.isoformat()
    if isinstance(value, (int, float)):
        return (datetime(1899, 12, 30) + timedelta(days=float(value))).date().isoformat()
    text = str(value or "").strip()
    if not text:
        return ""
    try:
        return date.fromisoformat(text[:10]).isoformat()
    except ValueError as exc:
        raise ValueError(f"Ngày cập nhật phải theo ISO-8601: {text!r}") from exc


def prepare_rows(path, provider, source_url, version, updated_at=None, verification="UNVERIFIED",
                 verification_note=None, wards_path=DEFAULT_WARDS):
    provider = re.sub(r"[^a-z0-9._-]", "-", str(provider or "").strip().lower())
    if not provider or not version or not valid_url(source_url):
        raise ValueError("Cần provider, phiên bản và URL nguồn HTTP(S) hợp lệ.")
    if verification not in {"UNVERIFIED", "VERIFIED"}:
        raise ValueError("verification chỉ nhận UNVERIFIED hoặc VERIFIED.")
    if verification == "VERIFIED" and not str(verification_note or "").strip():
        raise ValueError("Đánh dấu VERIFIED cần ghi chú đối chiếu.")

    provinces = load_provinces(wards_path)
    prepared = []
    for line_number, row in enumerate(read_rows(path), start=2):
        values = {canonical_header(key): value for key, value in row.items() if key is not None}
        mapped = {}
        for name, aliases in ALIASES.items():
            for alias in aliases:
                if canonical_header(alias) in values:
                    mapped[name] = values[canonical_header(alias)]
                    break
        name = str(mapped.get("name") or "").strip()
        area = str(mapped.get("area") or "").strip()
        province_value = str(mapped.get("province") or "").strip()
        level = normalize_level(mapped.get("level"))
        if not name or len(name) > 250 or not (area or province_value):
            raise ValueError(f"Dòng {line_number}: cần tên trường và khu vực hành chính.")
        province = ""
        if province_value:
            province = provinces.get(province_value, provinces.get(fold(province_value), ""))
            if not province:
                raise ValueError(f"Dòng {line_number}: mã hoặc tên tỉnh/thành chưa khớp danh mục 34 tỉnh.")
        row_updated = normalize_date(mapped.get("updated") or updated_at)
        if not row_updated:
            raise ValueError(f"Dòng {line_number}: cần ngày cập nhật nguồn.")
        row_url = str(mapped.get("url") or source_url).strip()
        if not valid_url(row_url):
            raise ValueError(f"Dòng {line_number}: URL nguồn không hợp lệ.")
        provider_id = str(mapped.get("provider_id") or "").strip() or None
        row_version = str(mapped.get("version") or version).strip()
        identity = (fold(name), fold(area or province), level)
        stable_key = provider_id or "|".join(identity)
        catalog_id = "I" + hashlib.sha256(f"{provider}:{stable_key}".encode("utf-8")).hexdigest()[:20]
        source = {
            "provider": provider, "providerId": provider_id, "url": row_url,
            "updated": row_updated, "version": row_version, "status": verification,
        }
        if verification_note:
            source["verificationNote"] = str(verification_note).strip()
        prepared.append({
            "id": catalog_id, "name": name, "address": clean(mapped.get("address")),
            "area": area, "province": province, "updated": row_updated, "level": level,
            "url": row_url, "status": verification, "provider": provider,
            "providerId": provider_id, "version": row_version, "sources": [source],
        })
    if not prepared:
        raise ValueError("Nguồn không có bản ghi trường để nhập.")
    return prepared


def clean(value):
    text = str(value or "").strip()
    return text or None


def valid_url(value):
    parsed = urlparse(str(value or ""))
    return parsed.scheme in {"http", "https"} and bool(parsed.netloc)


def identity(row, required=True):
    name = fold(row.get("name"))
    location = fold(row.get("area") or row.get("province"))
    level = normalize_level(row.get("level"))
    if not name or not location:
        if required:
            raise ValueError("Bản ghi catalog thiếu tên trường hoặc khu vực để đối chiếu.")
        return None
    return name, location, level


def source_identity(source):
    return (str(source.get("provider") or "").lower(), str(source.get("providerId") or ""), str(source.get("url") or ""))


def provider_identity(source):
    source_id = str(source.get("providerId") or "").strip()
    return (str(source.get("provider") or "").lower(), source_id) if source_id else None


def sources_for(row):
    sources = list(row.get("sources") or [])
    if not sources and not row.get("provider") and str(row.get("id") or "").startswith("Q") and "wikidata.org/entity/" in str(row.get("url") or ""):
        row["provider"], row["providerId"] = "wikidata", row["id"]
    if not sources and row.get("provider") and (row.get("providerId") or row.get("url")):
        sources.append({
            "provider": row["provider"], "providerId": row.get("providerId"), "url": row.get("url"),
            "updated": row.get("updated"), "version": row.get("version"), "status": row.get("status", "UNVERIFIED"),
        })
    return sources


def merge_catalog(existing, incoming):
    result = [dict(row) for row in existing]
    identity_index = {}
    provider_index = {}

    def index_add(index, key, row_index):
        if key is not None:
            index.setdefault(key, set()).add(row_index)

    def index_remove(index, key, row_index):
        if key in index:
            index[key].discard(row_index)
            if not index[key]:
                del index[key]

    for row_index, row in enumerate(result):
        row["sources"] = sources_for(row)
        index_add(identity_index, identity(row, required=False), row_index)
        for source in row["sources"]:
            index_add(provider_index, provider_identity(source), row_index)

    for candidate in incoming:
        candidate_key = identity(candidate)
        candidate_sources = sources_for(candidate)
        if not candidate_sources:
            raise ValueError("Bản ghi nguồn thiếu provenance.")
        provider_key = provider_identity(candidate_sources[0])
        by_source = list(provider_index.get(provider_key, ())) if provider_key else []
        by_identity = list(identity_index.get(candidate_key, ()))
        if len(by_source) > 1 or len(by_identity) > 1:
            raise ValueError(f"Đối chiếu không duy nhất cho trường {candidate.get('name')!r}.")
        if by_source and by_identity and by_source[0] != by_identity[0]:
            raise ValueError(f"Mã nguồn trùng với một trường có danh tính khác: {provider_key[1]!r}.")
        if by_source and identity(result[by_source[0]], required=False) not in (None, candidate_key):
            raise ValueError(f"Mã nguồn trùng với một tên, khu vực hoặc cấp học khác: {provider_key[1]!r}.")
        if by_source:
            match = by_source[0]
        elif by_identity:
            match = by_identity[0]
        else:
            match = None

        if match is None:
            result.append(dict(candidate, sources=candidate_sources))
            index_add(identity_index, candidate_key, len(result) - 1)
            for source in candidate_sources:
                index_add(provider_index, provider_identity(source), len(result) - 1)
            continue

        current = result[match]
        previous_key = identity(current, required=False)
        index_remove(identity_index, previous_key, match)
        source_map = {source_identity(source): source for source in current["sources"]}
        for source in candidate_sources:
            source_map[source_identity(source)] = source
        current["sources"] = list(source_map.values())
        verified = current.get("status") == "VERIFIED" or candidate.get("status") == "VERIFIED"
        if current.get("provider") is None:
            for key in ("provider", "providerId", "url", "updated", "version"):
                current[key] = candidate.get(key)
        for key in ("address", "area", "province"):
            if not current.get(key) and candidate.get(key):
                current[key] = candidate[key]
        if candidate.get("status") == "VERIFIED":
            current["name"] = candidate["name"]
        current["status"] = "VERIFIED" if verified else "UNVERIFIED"
        index_add(identity_index, identity(current, required=False), match)
        for source in candidate_sources:
            index_add(provider_index, provider_identity(source), match)
    return result


def write_catalog(path, rows):
    path = Path(path)
    path.parent.mkdir(parents=True, exist_ok=True)
    fd, temporary = tempfile.mkstemp(prefix=path.name + ".", suffix=".tmp", dir=path.parent)
    try:
        with os.fdopen(fd, "w", encoding="utf-8", newline="\n") as stream:
            json.dump(rows, stream, ensure_ascii=False, separators=(",", ":"))
            stream.write("\n")
        os.replace(temporary, path)
    finally:
        if os.path.exists(temporary):
            os.unlink(temporary)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--input", required=True, type=Path, help="CSV/XLSX export or normalized JSON export")
    parser.add_argument("--provider", required=True)
    parser.add_argument("--source-url", required=True)
    parser.add_argument("--version", required=True)
    parser.add_argument("--updated-at", help="Fallback ISO date when rows have no updated column")
    parser.add_argument("--verification", choices=["UNVERIFIED", "VERIFIED"], default="UNVERIFIED")
    parser.add_argument("--verification-note")
    parser.add_argument("--catalog", type=Path, default=DEFAULT_CATALOG)
    parser.add_argument("--wards", type=Path, default=DEFAULT_WARDS)
    parser.add_argument("--write", action="store_true", help="Persist merged catalog. Without this flag, only validate and preview.")
    args = parser.parse_args()

    incoming = prepare_rows(args.input, args.provider, args.source_url, args.version, args.updated_at,
                            args.verification, args.verification_note, args.wards)
    existing = json.loads(args.catalog.read_text(encoding="utf-8-sig")) if args.catalog.exists() else []
    merged = merge_catalog(existing, incoming)
    added = len(merged) - len(existing)
    print(f"Đã kiểm tra {len(incoming)} bản ghi. Thêm {added}, tổng {len(merged)} trường.")
    if args.write:
        write_catalog(args.catalog, merged)
        print(f"Đã ghi catalog: {args.catalog}")
    else:
        print("Chế độ xem trước. Thêm --write để ghi, các mục hiện có được giữ lại.")


if __name__ == "__main__":
    main()
