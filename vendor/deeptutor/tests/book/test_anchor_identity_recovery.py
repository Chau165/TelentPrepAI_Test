from deeptutor.book.source_manifest import build_source_manifest, resolve_anchor_identity


def test_unique_exact_quote_recovers_identity_without_verifying_generated_claim():
    m = build_source_manifest(["Ví dụ 1: Treaty\nThe treaty was signed in 1919."], document_id="history.pdf", document_sha256="a" * 64)
    a = resolve_anchor_identity({"kind": "kb", "snippet": "The treaty was signed in 1919."}, [m])
    assert a["document_id"] == "history.pdf"
    assert a["document_sha256"] == "a" * 64
    assert a["pdf_page"] == 1
    assert a["verification_status"] == "UNVERIFIED"
    assert a["span"]["end"] - a["span"]["start"] == len(a["quote"])


def test_fabricated_ambiguous_and_wrong_hash_anchors_stay_unknown():
    text = "Ví dụ 1: Treaty\nThe treaty was signed in 1919."
    m = build_source_manifest([text, text], document_id="history.pdf", document_sha256="a" * 64)
    for a in [{"snippet": "The treaty was signed in 1920."},
              {"snippet": "The treaty was signed in 1919."},
              {"snippet": "The treaty was signed in 1919.", "document_sha256": "b" * 64}]:
        assert resolve_anchor_identity(a, [m]) == a
