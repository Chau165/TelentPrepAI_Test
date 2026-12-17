# 9Router ↔ DeepTutor — local setup reference

> Repo public không phân phối credentials/runtime. Các endpoint/model bên dưới là ví dụ cấu hình; mỗi thành viên tự kiểm tra lại với dịch vụ được cấp quyền.

## 1. Endpoint & model config example

- Base URL local example: `http://127.0.0.1:20128/v1`. Giữ gateway trên loopback/private network; không expose ra Internet.
- `GET /v1/models` advertises the model IDs available to your account. Use the exact combo/model alias provided by your service operator; never assume a model ID or capability.

## 2. Thử năng lực sau khi cấu hình dịch vụ của bạn

| Phép thử | Điều kiện chấp nhận |
|---|---|
| `GET /v1/models` | Gateway advertises the exact configured model alias |
| Chat minimal + JSON mode + tool calling | Valid response through the configured alias |
| Streaming/cancel | Verify for the specific client workflow |
| Embedding | Use a separately configured embedding provider; do not assume the LLM gateway provides embeddings |

Configure `NINEROUTER_API_KEY` in a private environment, then verify `/v1/models` and a minimal chat request without printing the key or response headers into logs.

## 3. Private credential setup

Secret handling (local only):

Use `.env.local`, OS secret storage, or the credential manager approved for your team. Never commit secrets, paste them into chat, or copy another operator's secret files.

The application reads `NINEROUTER_API_KEY` in the backend process. The browser must never receive the provider key.

## 4. Configure DeepTutor

DeepTutor không tự nạp `.env` ở thư mục dự án; cấu hình qua `deeptutor config apply <setup.json>` với `api_key_env` là **tên** biến môi trường chứa khóa:

```json
{
  "llm": {
    "provider": "custom",
    "model": "YOUR_ADVERTISED_MODEL_ID",
    "base_url": "http://127.0.0.1:20128/v1",
    "api_key_env": "NINEROUTER_API_KEY",
    "api_format": "openai_chat"
  },
  "system": { "backend_port": 8001, "frontend_port": 3782 }
}
```

Embedding is configured independently of chat. Choose an embedding provider supported by your environment; do not use the chat model as an embedding model.

## 5. Mạng Windows/Docker

- For containers, `127.0.0.1` refers to the container itself. Use an appropriately secured private host address; do not expose the gateway publicly or disable the firewall.
- TalentPrep calls DeepTutor and the provider from its server process. Keep service URLs in private server configuration, never browser configuration.
- Both DeepTutor and TalentPrep may use the same local endpoint. Load `NINEROUTER_API_KEY` into each process from the operator's private environment; do not use owner-specific secret paths.

## 6. Internal validation summary

- `deeptutor config apply setup.json --check` validates provider configuration without writing credentials to source. Store applied provider settings only in a private DeepTutor runtime home.
- Internal validation confirmed DeepTutor-originated chat and separate embeddings. This does not guarantee another account or gateway exposes the same models, formats, or capabilities.
- Re-run provider discovery and minimal model/embedding smoke tests against services you are authorized to use. Do not copy internal credentials, generated files, Knowledge Bases, or runtime state.
