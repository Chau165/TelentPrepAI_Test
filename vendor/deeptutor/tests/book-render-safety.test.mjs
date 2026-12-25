import { readFileSync } from "node:fs";
import { test } from "node:test";
import assert from "node:assert/strict";

const source = readFileSync(new URL("../web/app/(workspace)/learning/books/components/blocks/BlockRenderer.tsx", import.meta.url), "utf8");
for (const kind of ["interactive", "quiz"]) {
  test("Không chuyển dữ liệu chưa xác minh vào bộ thực thi " + kind, () => {
    const branch = source.split('case "' + kind + '":')[1].split("break;")[0];
    assert.doesNotMatch(branch, /<InteractiveBlock|<QuizBlock|dangerouslySetInnerHTML|srcDoc|onAttempt/);
    assert.match(branch, /role="note"/);
  });
}
