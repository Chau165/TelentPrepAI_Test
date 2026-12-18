import importlib.util
import tempfile
import os
import unittest
from pathlib import Path

from openpyxl import Workbook


MODULE_PATH = Path(__file__).with_name("import-school-catalog.py")
SPEC = importlib.util.spec_from_file_location("school_catalog_import", MODULE_PATH)
school_catalog_import = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(school_catalog_import)


class SchoolCatalogImportTests(unittest.TestCase):
    def make_csv(self, content: str) -> Path:
        descriptor, name = tempfile.mkstemp(suffix=".csv")
        os.close(descriptor)
        path = Path(name)
        path.write_text(content, encoding="utf-8-sig")
        self.addCleanup(path.unlink, missing_ok=True)
        return path

    def test_csv_normalizes_headers_and_maps_vietnamese_province_names(self):
        path = self.make_csv(
            "Mã nguồn,Tên trường,Quận huyện,Tỉnh thành,Cấp học,Địa chỉ\n"
            "HP-12,Trường THPT Hồng Bàng,Hồng Bàng,Hải Phòng,THPT,10 Lê Hồng Phong\n"
        )
        rows = school_catalog_import.prepare_rows(
            path, provider="haiphong-data", source_url="https://data.example.vn/dataset/12",
            version="2025-1", updated_at="2025-01-10"
        )
        self.assertEqual(rows[0]["providerId"], "HP-12")
        self.assertEqual(rows[0]["province"], "31")
        self.assertEqual(rows[0]["status"], "UNVERIFIED")

    def test_merge_deduplicates_by_name_area_and_level_and_keeps_both_sources(self):
        existing = [{
            "id": "Q123", "name": "Trường Trung học phổ thông Hồng Bàng", "address": None,
            "area": "Hồng Bàng", "province": "31", "updated": "2024-01-01", "level": "THPT",
            "url": "https://www.wikidata.org/entity/Q123", "status": "UNVERIFIED",
            "provider": "wikidata", "providerId": "Q123", "version": "2024-01",
            "sources": [{"provider": "wikidata", "providerId": "Q123", "url": "https://www.wikidata.org/entity/Q123", "updated": "2024-01-01", "version": "2024-01", "status": "UNVERIFIED"}],
        }]
        incoming = [{
            "id": "Iabcd", "name": "THPT Hồng Bàng", "address": "10 Lê Hồng Phong",
            "area": "Hồng Bàng", "province": "31", "updated": "2025-01-10", "level": "THPT",
            "url": "https://data.example.vn/dataset/12", "status": "UNVERIFIED",
            "provider": "haiphong-data", "providerId": "HP-12", "version": "2025-1",
            "sources": [{"provider": "haiphong-data", "providerId": "HP-12", "url": "https://data.example.vn/dataset/12", "updated": "2025-01-10", "version": "2025-1", "status": "UNVERIFIED"}],
        }]
        merged = school_catalog_import.merge_catalog(existing, incoming)
        self.assertEqual(len(merged), 1)
        self.assertEqual(merged[0]["id"], "Q123")
        self.assertEqual(merged[0]["address"], "10 Lê Hồng Phong")
        self.assertEqual({source["provider"] for source in merged[0]["sources"]}, {"wikidata", "haiphong-data"})

    def test_xlsx_import_preserves_distinct_area_and_level_entries(self):
        descriptor, name = tempfile.mkstemp(suffix=".xlsx")
        os.close(descriptor)
        path = Path(name)
        self.addCleanup(path.unlink, missing_ok=True)
        workbook = Workbook()
        sheet = workbook.active
        sheet.append(["name", "area", "province", "level", "provider_id"])
        sheet.append(["Trường THCS Hồng Bàng", "Hồng Bàng", "31", "THCS", "HP-22"])
        workbook.save(path)
        incoming = school_catalog_import.prepare_rows(
            path, provider="haiphong-data", source_url="https://data.example.vn/dataset/22",
            version="2025-1", updated_at="2025-01-10"
        )
        existing = [{
            "id": "Q123", "name": "Trường THPT Hồng Bàng", "area": "Hồng Bàng", "province": "31", "level": "THPT",
            "sources": [],
        }]
        self.assertEqual(len(school_catalog_import.merge_catalog(existing, incoming)), 2)

    def test_duplicate_provider_id_for_a_different_school_is_rejected(self):
        path = self.make_csv("name,area,province,level,provider_id\nTrường A,Quận 1,79,THPT,ID-1\n")
        incoming = school_catalog_import.prepare_rows(
            path, provider="source-a", source_url="https://data.example.vn/a", version="v1", updated_at="2025-01-01"
        )
        existing = [{"id": "Iold", "name": "Trường B", "area": "Quận 2", "province": "79", "level": "THPT",
                     "provider": "source-a", "providerId": "ID-1", "sources": []}]
        with self.assertRaises(ValueError):
            school_catalog_import.merge_catalog(existing, incoming)

    def test_missing_provider_ids_do_not_merge_unrelated_schools(self):
        path = self.make_csv(
            "name,area,province,level\nTrường A,Quận 1,79,THPT\nTrường B,Quận 2,79,THPT\n"
        )
        incoming = school_catalog_import.prepare_rows(
            path, provider="source-a", source_url="https://data.example.vn/a", version="v1", updated_at="2025-01-01"
        )

        self.assertEqual(len(school_catalog_import.merge_catalog([], incoming)), 2)

    def test_large_catalog_merge_and_legacy_incomplete_wikidata_record_are_preserved(self):
        existing = [{
            "id": f"Q{index}", "name": f"Trường {index}", "area": None, "province": "", "level": "THPT",
            "url": f"https://www.wikidata.org/entity/Q{index}", "status": "UNVERIFIED",
        } for index in range(5000)]
        path = self.make_csv("id,name,area,province,level\nQ4999,Trường 4999,Quận 1,79,THPT\n")
        incoming = school_catalog_import.prepare_rows(
            path, provider="wikidata", source_url="https://query.wikidata.org/sparql", version="v1", updated_at="2025-01-01"
        )

        merged = school_catalog_import.merge_catalog(existing, incoming)

        self.assertEqual(len(merged), 5000)
        self.assertEqual(merged[-1]["id"], "Q4999")
        self.assertEqual(merged[-1]["area"], "Quận 1")


if __name__ == "__main__":
    unittest.main()
