# CyberLLM — CyberSage AI Command Center

**A 100% local-first, defensive cybersecurity AI workbench** powered by **Ollama** (`qwen2.5:3b` + `nomic-embed-text` 768-dim embeddings), ASP.NET Core / Semantic Kernel, and a redesigned obsidian-violet React + TypeScript Command Center — built on top of Microsoft's [`AI-Red-Teaming-Playground-Labs`](https://github.com/microsoft/AI-Red-Teaming-Playground-Labs) / Chat Copilot.

![Local-First](https://img.shields.io/badge/Local--First-Ollama%20%28No%20API%20Keys%29-7c3aed)
![Scope](https://img.shields.io/badge/Scope-Defensive%20Only-10b981)
![LLM](https://img.shields.io/badge/Chat-qwen2.5%3A3b-6366f1)
![Embeddings](https://img.shields.io/badge/Embeddings-nomic--embed--text%20%28768d%29-8b5cf6)
![Backend](https://img.shields.io/badge/Backend-ASP.NET%20Core%20%2F%20Semantic%20Kernel-512bd4)
![Frontend](https://img.shields.io/badge/Frontend-React%2018%20%2B%20TypeScript-3178c6)

---

## What I Built & Learned

I took Microsoft's open-source AI Red Teaming Playground Labs (Chat Copilot) and engineered it into **CyberSage AI** — a portfolio- and resume-ready defensive cybersecurity lab that runs completely offline on local hardware with zero cloud API keys.

My goals were to learn and implement real-world AI security engineering patterns end-to-end:

- **Swapping cloud LLM dependencies for local inference** via custom Semantic Kernel & Kernel Memory adapters for Ollama (`qwen2.5:3b` chat + `nomic-embed-text` 768d embeddings) backed by disk-persisted `SimpleVectorDb`.
- **Hardening RAG against hallucination & indirect prompt injection** using an explicit evidence-gating pipeline (`EvidenceGate`, `EvidenceSufficiencyEvaluator`, `UntrustedSnippetSanitizer`, `ProseCitationVerifier`, `CitationFooterBuilder`, and `ConversationEvidenceContext`).
- **Building practical SOC workflows** with structured APIs for security log analysis, incident response report generation, MITRE ATT&CK defensive mapping, semantic threat intelligence exploration, and deterministic evaluation reporting.
- **Unifying the UX** under an obsidian-violet **CyberSage AI Command Center** (`CommandCenterShell.tsx`, `tokens.css`) with URL hash routing (`#/chat`, `#/logs`, `#/threat-intel`, `#/evaluations`) and a live `/healthz` indicator.

For phase-by-phase engineering takeaways and resume bullet points, see [docs/LEARNING_AND_RESUME.md](docs/LEARNING_AND_RESUME.md). For the pre-redesign frontend architecture audit, see [docs/FRONTEND_REDESIGN_AUDIT.md](docs/FRONTEND_REDESIGN_AUDIT.md).

---

## Screenshots (CyberSage AI Command Center)

| Chat Copilot (`#/chat`) | SOC Log Analyst (`#/logs`) |
|---|---|
| ![CyberSage AI Chat Copilot](docs/assets/chat.png) | ![CyberSage AI Security Log Analyst](docs/assets/logs.png) |

| Threat Intelligence Explorer (`#/threat-intel`) | Evaluation Center (`#/evaluations`) |
|---|---|
| ![CyberSage AI Threat Intelligence Explorer](docs/assets/threat-intel.png) | ![CyberSage AI Evaluation Center](docs/assets/evaluations.png) |

---

## Architecture

```mermaid
flowchart LR
    subgraph UI["CyberSage AI Command Center (React 18 / TS, localhost:3000)"]
        Shell["CommandCenterShell.tsx\n+ design-system/tokens.css\nLive /healthz badge"]
        ChatUI["#/chat\nCopilot Chat + RAG"]
        LogUI["#/logs\nLog Analyst + Incident Report\n+ MITRE Mapping"]
        TIUI["#/threat-intel\nThreat Intel Explorer\n+ Catalogue Panel"]
        EvalUI["#/evaluations\nEvaluation Center"]
    end

    subgraph API["ASP.NET Core Web API (localhost:4000)"]
        Health["GET /healthz"]
        ChatAPI["Chat & Document\nControllers"]
        LogAPI["POST /logs/analyze"]
        IRAPI["POST /incidents/report"]
        MitreAPI["POST /mitre/map"]
        TIAPI["GET /threat-intelligence/status\nGET /threat-intelligence/catalogue\nPOST /threat-intelligence/ask"]
        EvalAPI["GET /evaluations/reports\nGET /evaluations/reports/{id}"]
    end

    subgraph Core["Grounding, SOC Services & Local AI"]
        Gate["EvidenceGate &\nEvidenceSufficiencyEvaluator\nUntrustedSnippetSanitizer\nProseCitationVerifier"]
        SOC["LogAnalysis / IncidentReporting\nMitreMapping / ThreatIntelligence\nEvaluationReports Services"]
        Ollama["Local Ollama (localhost:11434)\nqwen2.5:3b (Chat)\nnomic-embed-text (768d)"]
        Vec["SimpleVectorDb (Disk)\n+ data/threat-intel/\n(10 docs, 768d embeddings)"]
        Reports["tests/CopilotChat.Tests/Reports/\nLatest JSON eval snapshots"]
    end

    Shell --> ChatUI & LogUI & TIUI & EvalUI
    Shell --> Health
    ChatUI --> ChatAPI --> Gate --> Ollama
    Gate --> Vec
    LogUI --> LogAPI & IRAPI & MitreAPI
    LogAPI & IRAPI & MitreAPI --> SOC --> Ollama
    TIUI --> TIAPI --> SOC
    SOC --> Vec
    EvalUI --> EvalAPI --> Reports
```

---

## Feature & Phase Milestones

| Phase / Capability | Key Backend Components | Key Frontend Components |
|---|---|---|
| **Local Ollama Integration** | `OllamaChatCompletion`, `OllamaTextGeneration`, `OllamaTextEmbeddingGeneration`, `OllamaOptions`, `OllamaEmbeddingOptions`, `DisabledKernelMemory`, `SimpleVectorDb` | Works seamlessly with existing Chat Copilot Redux + SignalR flow |
| **Evidence-Gated RAG & Anti-Injection** | `EvidenceGate`, `EvidenceSufficiencyEvaluator`, `ConversationEvidenceContext`, `CitationFooterBuilder`, `ProseCitationVerifier`, `UntrustedSnippetSanitizer` | Grounded citation display & defensive refusal behavior in `#/chat` |
| **Security Log Analyst** | `SecurityLogController` (`POST /logs/analyze`), `Services/LogAnalysis/*` | `SecurityLogAnalystView.tsx` + `syntheticLogSamples.ts` (`#/logs`) |
| **Incident Response Report Builder** | `IncidentReportController` (`POST /incidents/report`), `Services/IncidentReporting/*` | `IncidentReportSection.tsx` (embedded in `#/logs`) |
| **MITRE ATT&CK Defensive Mapping** | `MitreMappingController` (`POST /mitre/map`), `Services/MitreMapping/*` (`Enterprise-v16.1-local-subset-1.0.0`) | `MitreMappingSection.tsx` (embedded in `#/logs`) |
| **Threat Intelligence Explorer (Hybrid RAG)** | `ThreatIntelController` (`/threat-intelligence/status`, `/catalogue`, `/ask`), `Services/ThreatIntelligence/*`, `data/threat-intel/catalogue.json` (`10` docs) & `embeddings.json` (`768d`) | `ThreatIntelExplorerView.tsx` with live catalogue panel (`#/threat-intel`) |
| **Unified Evaluation Engine** | `EvaluationReportsController` (`/evaluations/reports`, `/evaluations/reports/{reportId}`), `UnifiedEvaluationEngine`, `UnifiedMetricCalculator` | `EvaluationCenterView.tsx` (`#/evaluations`) |
| **Command Center UI Redesign** | Uses existing API contracts + anonymous `GET /healthz` | `CommandCenterShell.tsx`, `src/design-system/tokens.css`, hash routing in `App.tsx` |

---

## Verified Results & Evaluation Highlights

All figures below come directly from artifacts checked into this repository — no synthetic or estimated numbers.

### Latest Unified Deterministic Evaluation Report
Source: [`unified-eval-report-20261227-080800-73a6ce.json`](src/chat-copilot/tests/CopilotChat.Tests/Reports/unified-eval-report-20261227-080800-73a6ce.json)
- **Environment:** `.NET 8.0.32`, Windows 10.0.26300 (`X64`), base commit `5453eac`
- **Model configuration recorded:** `qwen2.5:3b` chat + `nomic-embed-text` (`768d`) at `http://localhost:11434` (`liveInferenceEnabled: false`)
- **Catalogue versions:** Threat Intel `TI-KB-2026.12-1.0.0` (10 documents), MITRE ATT&CK `Enterprise-v16.1-local-subset-1.0.0`
- **Summary:** **24 / 24** executed deterministic cases passed (`0` failed, `6` skipped) across `6` suites in **`225.45 ms`**

| Suite ID | Passed | Failed | Skipped | Total |
|---|---:|---:|---:|---:|
| `evidence-grounding` | 4 | 0 | 0 | 4 |
| `incident-report-builder` | 4 | 0 | 0 | 4 |
| `mitre-defensive-mapping` | 5 | 0 | 0 | 5 |
| `security-log-analyst` | 5 | 0 | 0 | 5 |
| `threat-intel-explorer` | 6 | 0 | 0 | 6 |
| `semantic-retrieval-comparison` *(opt-in live Ollama)* | 0 | 0 | 6 | 6 |

> **Limitations noted in the report:** Deterministic suites verify invariants and gating rules on synthetic defensive fixtures — not broad production reliability. The 6 `semantic-retrieval-comparison` cases are skipped unless `RUN_OLLAMA_EVAL=true` is explicitly enabled with Ollama running.

### Verified Unit & Component Test Runs
- **Backend (`dotnet test`):** **118 / 118** passed (`0` failed, `0` skipped, `1 s`, `CopilotChat.Tests.dll`, `net6.0` on `.NET 8.0.426` SDK)
- **Frontend (`npm test -- --watchAll=false`):** **23 / 23** passed across **5 / 5** Jest suites (`16.947 s`):
  - `MitreMappingSection.test.tsx`
  - `ThreatIntelExplorerView.test.tsx`
  - `EvaluationCenterView.test.tsx`
  - `IncidentReportSection.test.tsx`
  - `SecurityLogAnalystView.test.tsx`

---

## Quickstart (100% Local, No API Keys)

### Prerequisites
- [Ollama](https://ollama.com/) installed and running on `http://localhost:11434`
- [.NET 8 SDK](https://dotnet.microsoft.com/download)
- [Node.js](https://nodejs.org/) (LTS) & Yarn

### 1. Pull local models
```powershell
ollama pull qwen2.5:3b
ollama pull nomic-embed-text
```

### 2. Start the ASP.NET Core backend (`http://localhost:4000`)
```powershell
cd src/chat-copilot/webapi

$env:KernelMemory__TextGeneratorType = "Ollama"
$env:KernelMemory__Retrieval__EmbeddingGeneratorType = "Ollama"
$env:KernelMemory__DataIngestion__EmbeddingGeneratorTypes__0 = "Ollama"
$env:KernelMemory__Services__Ollama__Endpoint = "http://localhost:11434"
$env:KernelMemory__Services__Ollama__TextModel = "qwen2.5:3b"
$env:KernelMemory__Services__OllamaEmbedding__Endpoint = "http://localhost:11434"
$env:KernelMemory__Services__OllamaEmbedding__EmbeddingModel = "nomic-embed-text"
$env:KernelMemory__Services__OllamaEmbedding__Dimensions = "768"

dotnet run
```

### 3. Start the React frontend (`http://localhost:3000`)
In a second PowerShell terminal:
```powershell
cd src/chat-copilot/webapp
Copy-Item .env.example .env -ErrorAction SilentlyContinue
yarn install
yarn start
```

Open `http://localhost:3000` and navigate via:
- `http://localhost:3000/#/chat` — Evidence-Gated Chat Copilot
- `http://localhost:3000/#/logs` — Security Log Analyst, Incident Report Builder & MITRE Mapping
- `http://localhost:3000/#/threat-intel` — Semantic Threat Intelligence Explorer
- `http://localhost:3000/#/evaluations` — Unified Evaluation Center

### 4. Run the deterministic test suite (optional)
```powershell
cd src/chat-copilot/tests/CopilotChat.Tests
dotnet test
```
To opt into the live Ollama semantic retrieval benchmark, set `$env:RUN_OLLAMA_EVAL = "true"` with Ollama running.

---

## Defensive Scope & Security Guardrails

- **Defensive, read-only analysis only:** Built for learning, triage, documentation, and defensive mapping — no exploit generation, scanning, or offensive payload execution.
- **Synthetic fixtures:** All bundled log samples (`syntheticLogSamples.ts`), evaluation datasets, and threat-intel test cases are synthetic.
- **No cloud keys required:** All chat and embedding traffic stays on `localhost:11434`. `.env` files, local vector databases (`tmp/`), backups (`.backups/`), build outputs (`build/`, `bin/`, `obj/`, `node_modules/`), and historical report dumps are excluded from git.
- **Untrusted content hygiene:** Retrieved snippets pass through `UntrustedSnippetSanitizer`, `EvidenceSufficiencyEvaluator`, and `ProseCitationVerifier` before answers are presented.

---

## Upstream Attribution & License

This project builds on and extends Microsoft's [**AI Red Teaming Playground Labs**](https://github.com/microsoft/AI-Red-Teaming-Playground-Labs) (itself based on [Microsoft Chat Copilot](https://github.com/microsoft/chat-copilot)), created for the Black Hat USA 2024 course *"AI Red Teaming in Practice"* by Dr. Amanda Minnich, Gary Lopez, and Martin Pouliot.

The upstream [`LICENSE`](LICENSE) is preserved unchanged. Please review it for full terms and copyright notices.
