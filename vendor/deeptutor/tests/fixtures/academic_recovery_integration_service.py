from __future__ import annotations

import argparse
import sys
from pathlib import Path

from fastapi import FastAPI

PACKAGE_ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(PACKAGE_ROOT))

from deeptutor.api.routers import book as book_router  # noqa: E402
from deeptutor.book.blocks import base as blocks_base  # noqa: E402
from deeptutor.book.engine import BookEngine  # noqa: E402
from deeptutor.book.models import (  # noqa: E402
    Block,
    BlockStatus,
    BlockType,
    Book,
    BookStatus,
    Chapter,
    Page,
    PageStatus,
    Spine,
)
from deeptutor.book.storage import BookStorage  # noqa: E402
import deeptutor.book.storage as storage_module  # noqa: E402
from deeptutor.services.path_service import PathService  # noqa: E402


def create_app(root: Path, book_id: str) -> FastAPI:
    path_service = PathService(workspace_root=root.resolve())
    storage_module.get_path_service = lambda: path_service
    storage_module._storages.clear()
    storage = BookStorage(path_service=path_service)
    engine = BookEngine(storage=storage)
    generation = {"calls": 0}

    class CandidateGenerator:
        async def generate(self, context):
            generation["calls"] += 1
            context.block.payload = {
                "body": (
                    "Ví dụ: The treaty was signed in 1919. The example preserves the classroom explanation and chronology. "
                    "The example preserves the classroom explanation and chronology. "
                    "The example preserves the classroom explanation and chronology."
                )
            }
            context.block.status = BlockStatus.READY
            return context.block

    class Registry:
        def get(self, block_type):
            return CandidateGenerator()

    async def attach_bridge_text(*args, **kwargs):
        return None

    blocks_base.get_block_registry = lambda: Registry()
    engine.compiler.attach_bridge_text = attach_bridge_text
    book_router.get_book_engine = lambda: engine
    book_router.resolve_book = lambda _book_id: None
    book_router.log_admin_action = lambda *args, **kwargs: None
    book_router.log_usage = lambda *args, **kwargs: None

    storage.save_book(
        Book(
            id=book_id,
            status=BookStatus.READY,
            revision=1,
            chapter_count=1,
            page_count=1,
        )
    )
    storage.save_spine(
        Spine(
            book_id=book_id,
            chapters=[
                Chapter(
                    id="chapter-recovery",
                    title="Recovery fixture",
                    page_ids=["page-first"],
                )
            ],
        )
    )
    storage.save_page(
        Page(
            id="page-first",
            book_id=book_id,
            chapter_id="chapter-recovery",
            status=PageStatus.READY,
            blocks=[
                Block(
                    id="b-first",
                    type=BlockType.TEXT,
                    status=BlockStatus.READY,
                    payload={
                        "body": (
                            "Ví dụ: The treaty was signed in 1918. The example preserves the classroom explanation and chronology. "
                            "The example preserves the classroom explanation and chronology. "
                            "The example preserves the classroom explanation and chronology."
                        )
                    },
                )
            ],
        )
    )

    app = FastAPI()
    app.include_router(book_router.router, prefix="/api")

    @app.get("/__fixture/state")
    def fixture_state():
        book = storage.load_book(book_id)
        page = storage.load_page(book_id, "page-first")
        return {
            "book_id": book_id,
            "book_revision": book.revision,
            "block_payload": page.block_by_id("b-first").payload,
            "generation_calls": generation["calls"],
            "operations": storage.list_academic_recovery_operations(book_id),
        }

    @app.post("/__fixture/restart-store")
    def restart_store():
        nonlocal storage, engine
        storage = BookStorage(path_service=path_service)
        engine = BookEngine(storage=storage)
        engine.compiler.attach_bridge_text = attach_bridge_text
        book_router.get_book_engine = lambda: engine
        return fixture_state()

    return app


def main() -> None:
    import uvicorn

    parser = argparse.ArgumentParser()
    parser.add_argument("--root", required=True, type=Path)
    parser.add_argument("--book-id", required=True)
    parser.add_argument("--port", required=True, type=int)
    args = parser.parse_args()
    args.root.mkdir(parents=True, exist_ok=True)
    uvicorn.run(create_app(args.root, args.book_id), host="127.0.0.1", port=args.port, log_level="warning")


if __name__ == "__main__":
    main()
