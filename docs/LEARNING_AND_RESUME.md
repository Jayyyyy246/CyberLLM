# CyberSage AI — Engineering Takeaways & Resume Bullets

A concise summary of what I built, what I learned at each phase, and truthful resume bullets derived strictly from the code and evaluation artifacts in this repository.

---

## Phase-by-Phase Engineering Takeaways

1. **Local-First LLM & Embedding Integration (Ollama)**
   - Replaced cloud OpenAI / Azure OpenAI dependencies with custom Semantic Kernel & Kernel Memory adapters (`OllamaChatCompletion`, `OllamaTextGeneration`, `OllamaTextEmbeddingGeneration`) targeting `qwen2.5:3b` and `nomic-embed-text` (768d embeddings) on `http://localhost:11434`.
   - Configured disk-persisted `SimpleVectorDb` and `DisabledKernelMemory` fallbacks so the app boots reliably offline with zero API keys.
   - *Key lesson:* Decoupling chat and embedding providers lets you swap or evaluate retrieval quality independently of generation latency.

2. **Evidence-Gated RAG & Prompt-Injection Hardening**
   - Added an explicit grounding pipeline before and after model output: `UntrustedSnippetSanitizer`, `EvidenceSufficiencyEvaluator`, `EvidenceGate`, `ConversationEvidenceContext`, `ProseCitationVerifier`, and `CitationFooterBuilder`.
   - *Key lesson:* Small local models (`3B`) hallucinate readily when retrieved evidence is weak; deterministic gating and post-hoc citation verification are far more reliable than prompt instructions alone.

3. **Defensive SOC Workflows (Logs, Incident Reports, MITRE Mapping)**
   - Implemented structured ASP.NET Core endpoints (`POST /logs/analyze`, `POST /incidents/report`, `POST /mitre/map`) backed by synthetic fixtures and a local MITRE ATT&CK subset (`Enterprise-v16.1-local-subset-1.0.0`).
   - *Key lesson:* Typed DTO contracts shared between C# controllers and TypeScript services prevent silent schema drift across multi-stage workflows.

4. **Semantic Threat Intelligence Explorer (Hybrid RAG)**
   - Built `ThreatIntelController` (`/threat-intelligence/status`, `/catalogue`, `/ask`) over a local 10-document knowledge base (`TI-KB-2026.12-1.0.0`) with precomputed 768-dimensional embeddings (`embeddings.json`).
   - *Key lesson:* Exposing catalogue metadata and health status directly in the UI makes RAG coverage transparent to analysts.

5. **Unified Evaluation Engine**
   - Built `UnifiedEvaluationEngine` and `UnifiedMetricCalculator` emitting versioned JSON reports (`schemaVersion: 1.0.0`) surfaced in the UI via `GET /evaluations/reports`.
   - Latest deterministic run (`unified-eval-report-20261227-080800-73a6ce.json`) passed **24/24** executed cases across 6 suites in `225.45 ms`, with 6 opt-in live Ollama cases explicitly marked skipped unless `RUN_OLLAMA_EVAL=true`.
   - *Key lesson:* Separating fast, deterministic invariant tests from opt-in live-inference benchmarks keeps CI honest and avoids conflating "skipped" with "passed."

6. **Command Center UI Redesign**
   - Audited the legacy Chat Copilot frontend (`docs/FRONTEND_REDESIGN_AUDIT.md`) and built a unified obsidian-violet shell (`CommandCenterShell.tsx` + `src/design-system/tokens.css`) with hash routing (`#/chat`, `#/logs`, `#/threat-intel`, `#/evaluations`) and a live `/healthz` badge.
   - *Key lesson:* Centralizing CSS design tokens and introducing real URL routing eliminates visual drift and enables deep-linking between analyst workflows.

---

## Resume Bullet Points (Copy-Paste Ready)

- **Built CyberSage AI (CyberLLM)**, a 100% local-first defensive cybersecurity AI workbench extending Microsoft's Chat Copilot with custom ASP.NET Core / Semantic Kernel adapters for **Ollama** (`qwen2.5:3b` chat + `nomic-embed-text` 768-dim embeddings) and disk-backed `SimpleVectorDb` — zero cloud API keys required.
- **Engineered an evidence-gated RAG pipeline** (`EvidenceGate`, `EvidenceSufficiencyEvaluator`, `UntrustedSnippetSanitizer`, `ProseCitationVerifier`, `CitationFooterBuilder`) to sanitize untrusted snippets, refuse unsupported queries, and verify prose citations before presenting responses.
- **Delivered end-to-end SOC analysis & evaluation APIs** covering log triage (`POST /logs/analyze`), incident reporting (`POST /incidents/report`), MITRE ATT&CK defensive mapping (`POST /mitre/map`), hybrid Threat Intel RAG (`/threat-intelligence/*`), and a unified evaluation runner (**24/24** deterministic cases passing across 6 suites in `225.45 ms`; 6 opt-in live Ollama cases gated by `RUN_OLLAMA_EVAL=true`).
- **Redesigned the React 18 / TypeScript frontend** into an obsidian-violet Command Center (`CommandCenterShell.tsx`, `tokens.css`) with hash routing (`#/chat`, `#/logs`, `#/threat-intel`, `#/evaluations`), a live `/healthz` status indicator, and a Threat Intel catalogue panel.
