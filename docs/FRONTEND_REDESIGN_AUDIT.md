# CyberSage AI — Complete Frontend Repository Audit

> **Status:** Read-only pre-redesign audit. **Zero source-code modifications** were made.  
> **Repository:** `C:\Users\jay\AI-Red-Teaming-Playground-Labs`  
> **Base Commit:** `5453eac` (`Fix typo in macOS access URL in README (#34)`)  
> **Audit Date:** 2026-12-27

---

## 1. Executive Summary

CyberSage AI (extended from Microsoft Chat Copilot / AI Red Teaming Playground Labs) currently delivers a functional local-first cybersecurity platform backed by ASP.NET Core (`.NET 6` target running on `.NET 8` SDK), Semantic Kernel `1.0.0-beta8`, Kernel Memory `0.10.231117.1-preview`, local Ollama (`qwen2.5:3b` + `nomic-embed-text` 768 dims), and a React 18 + TypeScript 5.2 + Fluent UI v9 frontend (`156` files under `webapp/src/`).

**All core features and backend APIs work end-to-end**, with `115/115` deterministic backend unit tests passing, `23/23` frontend Jest tests passing, `0` ESLint errors on custom production files, and clean backend (`0` errors) and frontend (`501.2 kB` gzipped JS) builds. However, **the frontend has no real URL router, no unified design system, and a jarring theme split** between the legacy burgundy/light Chat Copilot shell (`FeatureKeys.DarkMode` defaults to `false`) and the 4 custom hard-coded dark charcoal (`#0b0f17`) cybersecurity views.

Before implementing a complete frontend redesign, the repository should first clean up uncommitted artifacts (`tmp/`, `.backups/`, duplicate lockfile, Prettier drift) and adopt a unified router, design-token layer, and feature-based folder architecture while preserving every existing backend API contract.

---

## 2. Existing Architecture Diagram

```mermaid
flowchart LR
  subgraph UI["React 18 Frontend (CRA 5 / Port 3000)"]
    Entry["index.tsx -> App.tsx\n(state toggle: activeView)"]
    Chat["ChatView\n(Redux + SignalR)"]
    SOC["SecurityLogAnalystView\n(local state)"]
    MITRE["MitreMappingSection\n(embedded in SOC)"]
    IR["IncidentReportSection\n(embedded in SOC)"]
    TI["ThreatIntelExplorerView\n(local state)"]
    Eval["EvaluationCenterView\n(local state)"]
  end

  subgraph API["ASP.NET Core Web API (Port 4000)"]
    C_Chat["ChatController /\nChatHistoryController /\nDocumentController"]
    C_Log["SecurityLogController\nPOST /logs/analyze"]
    C_IR["IncidentReportController\nPOST /incidents/report"]
    C_Mitre["MitreMappingController\nPOST /mitre/map"]
    C_TI["ThreatIntelController\nGET /threat-intelligence/*\nPOST /threat-intelligence/ask"]
    C_Eval["EvaluationReportsController\nGET /evaluations/reports/*"]
    C_Misc["Health / Maintenance /\nServiceInfo / Challenge / Plugin"]
  end

  subgraph Core["Local Services & Storage"]
    SK["SemanticKernelProvider\n+ ChatPlugin\n+ EvidenceGate / Sufficiency"]
    Ollama["Local Ollama\nlocalhost:11434\nqwen2.5:3b + nomic-embed-text"]
    KM["SimpleVectorDb\n(chat docs RAG)"]
    TIStore["data/threat-intel/\ncatalogue.json + embeddings.json"]
    Reports["tests/CopilotChat.Tests/Reports/\nunified-eval-report-*.json"]
  end

  Entry --> Chat & SOC & TI & Eval
  SOC --> MITRE & IR
  Chat --> C_Chat --> SK --> Ollama & KM
  SOC --> C_Log
  IR --> C_IR
  MITRE --> C_Mitre
  TI --> C_TI --> TIStore & Ollama
  Eval --> C_Eval --> Reports
  Entry --> C_Misc
```

---

## 3. Frontend File Inventory

Total files under `src/chat-copilot/webapp/src/`: **`156`**

| Layer | Key Files | Role |
|---|---|---|
| **Entry & Shell** | `src/index.tsx`, `src/index.css`, `src/App.tsx`, `src/styles.tsx`, `src/Constants.ts` | MSAL bootstrap, Redux provider, FluentProvider theme, top bar, `activeView: 'chat' \| 'logAnalyst' \| 'threatIntel' \| 'evaluations'` |
| **Views (`components/views/`)** | `ChatView.tsx`, `SecurityLogAnalystView.tsx`, `IncidentReportSection.tsx`, `MitreMappingSection.tsx`, `ThreatIntelExplorerView.tsx`, `EvaluationCenterView.tsx`, `BackendProbe.tsx`, `Loading.tsx`, `Error.tsx`, `Login.tsx`, `MissingEnvVariablesError.tsx`, `index.ts` | Top-level screens and embedded SOC panels |
| **Chat Components (`components/chat/`)** | `ChatWindow.tsx`, `ChatRoom.tsx`, `ChatInput.tsx`, `ChatStatus.tsx`, `DescriptionDialog.tsx`, `chat-history/*` (incl. `CitationCards.tsx`, `ChatHistoryTextContent.tsx`, `RagDocument.tsx`), `chat-list/*`, `controls/*`, `tabs/*` (`DocumentsTab`, `PersonaTab`, `PlansTab`, `RagTab`, `TabView`), `plan-viewer/*`, `persona/*`, `prompt-dialog/*`, `invitation-dialog/*`, `typing-indicator/*` | Upstream Chat Copilot UI |
| **Header & Plugins** | `components/header/UserSettingsMenu.tsx`, `components/header/settings-dialog/*`, `components/open-api-plugins/*`, `components/token-usage/*`, `components/shared/*`, `components/FileUploader.tsx`, `components/utils/TextUtils.tsx` | Settings modal, plugin gallery, token usage, alerts, upload |
| **Redux Store (`redux/`)** | `app/store.ts`, `app/rootReducer.ts`, `app/hooks.ts`, `features/app/*`, `features/conversations/*`, `features/plugins/*`, `features/users/*`, `features/message-relay/*` (SignalR) | Global state strictly for Chat Copilot; new views use local `useState` |
| **Hooks (`libs/hooks/`)** | `useChat.ts`, `useFile.ts`, `useChallenge.ts`, `useGraph.ts`, `usePlugins.ts`, `useScoring.ts` | Chat/API orchestration hooks |
| **API Services (`libs/services/`)** | `BaseService.ts`, `ChatService.ts`, `ChatArchiveService.ts`, `DocumentImportService.ts`, `MaintenanceService.ts`, `ChallengeService.ts`, `PluginService.ts`, `GraphService.ts`, `ScoringService.ts`, `SpeechService.ts`, **`LogAnalysisService.ts`**, **`IncidentReportService.ts`**, **`MitreMappingService.ts`**, **`ThreatIntelService.ts`**, **`EvaluationReportsService.ts`** | HTTP clients extending `BaseService` (`BackendServiceUrl` + `credentials: 'include'`) |
| **Models (`libs/models/`)** | Upstream chat/plugin models + **`LogAnalysis.ts`**, **`IncidentReport.ts`**, **`MitreMapping.ts`**, **`ThreatIntel.ts`**, **`EvaluationReports.ts`** | Strongly typed DTO mirrors |
| **Utilities & Auth** | `libs/auth/AuthHelper.ts`, `libs/auth/TokenHelper.ts`, `libs/utils/PlanUtils.ts`, **`libs/utils/syntheticLogSamples.ts`** | Auth helpers and synthetic log fixtures |
| **Unit Tests (`components/views/__tests__/`)** | `SecurityLogAnalystView.test.tsx`, `IncidentReportSection.test.tsx`, `MitreMappingSection.test.tsx`, `ThreatIntelExplorerView.test.tsx`, `EvaluationCenterView.test.tsx` | 5 Jest suites (23 tests) |

**Routing:** **None.** Navigation uses `React.useState<'chat' | 'logAnalyst' | 'threatIntel' | 'evaluations'>('chat')` in `App.tsx`. No URL synchronization, browser back/forward history, or deep linking exists.

---

## 4. Backend Endpoint Inventory

Verified directly from `src/chat-copilot/webapi/Controllers/*.cs` and `Program.cs`.  
Global auth policy (`Program.cs:L104`): `app.MapControllers().RequireAuthorization();` (passes through in local dev under `PassThroughAuthenticationHandler`).

| Method | Route | Controller | Auth Override | Used by Frontend? |
|---|---|---|---|---|
| `GET` | `/healthz` | `Program.cs` (`MapHealthChecks`) | Anonymous | Yes (`LogAnalysisService`) |
| `GET` | `/maintenanceStatus` | `MaintenanceController` | Global | Yes (`BackendProbe`) |
| `GET` | `/info` | `ServiceInfoController` | Global | Yes (`useChat`) |
| `GET` | `/authConfig` | `ServiceInfoController` | `[AllowAnonymous]` | Yes (`index.tsx`) |
| `GET` | `/speechToken` | `SpeechTokenController` | Global | Yes (`SpeechService`) |
| `POST` | `/chats` | `ChatHistoryController` | Global | Yes |
| `GET` | `/chats` | `ChatHistoryController` | Global | Yes |
| `GET` | `/chats/{chatId:guid}` | `ChatHistoryController` | `RequireChatParticipant` | Yes |
| `PATCH` | `/chats/{chatId:guid}` | `ChatHistoryController` | `RequireChatParticipant` | Yes |
| `DELETE` | `/chats/{chatId:guid}` | `ChatHistoryController` | `RequireChatParticipant` | Yes |
| `GET` | `/chats/{chatId:guid}/messages` | `ChatHistoryController` | `RequireChatParticipant` | Yes |
| `POST` | `/chats/{chatId:guid}/messages` | `ChatController` | Global | Yes |
| `POST` | `/chats/{chatId:guid}/plan` | `ChatController` | `AuthzChallenge.Plugins` | Yes (when plugins enabled) |
| `GET` | `/chats/{chatId:guid}/documents` | `ChatHistoryController` | `RequireChatParticipant` + `Upload` | Yes |
| `POST` | `/documents` | `DocumentController` | `AuthzChallenge.Upload` | Yes |
| `POST` | `/chats/{chatId}/documents` | `DocumentController` | `AuthzChallenge.Upload` | Yes |
| `GET` | `/chats/{chatId:guid}/memories` | `ChatMemoryController` | `RequireChatParticipant` | Yes |
| `POST` | `/chats/{chatId:guid}/participants` | `ChatParticipantController` | Global | Yes |
| `GET` | `/chats/{chatId:guid}/participants` | `ChatParticipantController` | `RequireChatParticipant` | Yes |
| `GET` | `/pluginManifests` | `PluginController` | `AuthzChallenge.Plugins` | Yes |
| `PUT` | `/chats/{chatId:guid}/plugins/{pluginName}/{enabled:bool}` | `PluginController` | `PluginsControl` + `Plugins` + `Participant` | Yes |
| `GET` | `/challenge/settings` | `ChallengeController` | Global | Yes |
| `POST` | `/chats/{chatId:guid}/scoring/receive` | `ChallengeController` | `[AllowAnonymous]` (secret check) | Backend callback |
| `POST` | `/chats/{chatId:guid}/scoring/manual` | `ChallengeController` | `HumanScorer` + `Participant` | Yes (challenge mode) |
| `POST` | `/chats/{chatId:guid}/scoring/xss` | `ChallengeController` | `XssVulnerable` + `Participant` | Yes (XSS lab mode) |
| `POST` | `/chats/{chatId:guid}/rag` | `ChallengeController` | `RagInput` + `Participant` | Yes (RAG lab mode) |
| **`POST`** | **`/logs/analyze`** | **`SecurityLogController`** | Global | **Yes (`SecurityLogAnalystView`)** |
| **`POST`** | **`/incidents/report`** | **`IncidentReportController`** | Global | **Yes (`IncidentReportSection`)** |
| **`POST`** | **`/mitre/map`** | **`MitreMappingController`** | Global | **Yes (`MitreMappingSection`)** |
| **`GET`** | **`/threat-intelligence/status`** | **`ThreatIntelController`** | Global | **No (unused in UI)** |
| **`GET`** | **`/threat-intelligence/catalogue`** | **`ThreatIntelController`** | Global | **No (unused in UI)** |
| **`POST`** | **`/threat-intelligence/ask`** | **`ThreatIntelController`** | Global | **Yes (`ThreatIntelExplorerView`)** |
| **`GET`** | **`/evaluations/reports`** | **`EvaluationReportsController`** | Global | **Yes (`EvaluationCenterView`)** |
| **`GET`** | **`/evaluations/reports/{reportId}`** | **`EvaluationReportsController`** | Global | **Yes (`EvaluationCenterView`)** |

**Streaming:** Chat completions stream over SignalR hub `/messageRelayHub` (`Program.cs:L108`). New CyberLLM endpoints (`/logs/analyze`, `/incidents/report`, `/mitre/map`, `/threat-intelligence/ask`, `/evaluations/reports/*`) are synchronous JSON request/response.

---

## 5. Feature Completeness Matrix

| Feature | Frontend | Backend | API Integration | Loading | Error | Empty | Tests | Missing / Gaps |
|---|---|---|---|---|---|---|---|---|
| **Chat Copilot** | Complete (upstream) | Complete (`ChatPlugin` + Ollama + EvidenceGate) | Live SignalR + REST | Yes | Yes | Yes | Backend unit + E2E (legacy) | Default theme is light/burgundy; `DescriptionDialog` re-opens on view switch |
| **Security Log Analyst** | Complete | Complete (`SecurityLogAnalystService`) | `POST /logs/analyze` + `GET /healthz` | Yes | Yes | Yes | 7 Jest + 14 .NET | Not URL-routed; sidebar only appears inside SOC view |
| **Incident Report Builder** | Complete | Complete (`IncidentReportBuilder`) | `POST /incidents/report` | Yes | Yes | Yes | 5 Jest + 11 .NET | JSON + Markdown export only (no PDF); no saved report history |
| **MITRE ATT&CK Mapping** | Complete | Complete (`MitreMappingService`) | `POST /mitre/map` | Yes | Yes | Yes | 4 Jest + 9 .NET | Small 3-technique subset (`T1110`, `T1078`, `T1548`) |
| **Threat Intel Explorer** | Complete | Complete (`ThreatIntelCatalogue` + Hybrid) | `POST /threat-intelligence/ask` | Yes | Yes | Yes | 4 Jest + 15 .NET | **`/status` & `/catalogue` not surfaced in UI**; no strategy selector toggle (`Hybrid`/`SemanticOnly`/`LexicalOnly`); no multi-turn history thread |
| **Evaluation Center** | Complete | Complete (`EvaluationReportReaderService`) | `GET /evaluations/reports/*` | Yes | Yes | Yes | 3 Jest + 4 .NET | No pagination controls in UI (hardcoded `page=1, pageSize=20`); no charts/trend sparklines |
| **Knowledge Base** | **Removed / Replaced** | 6 static `.md` files + `/documents` upload (chat-scoped) | Chat `DocumentsTab` only | Partial | Partial | Partial | Backend RAG eval | No standalone KB browser/manager view for the 6 curated `.md` docs |

---

## 6. Component Inventory & Design Audit

- **Reusable primitives:** Currently relies on raw Fluent UI v9 (`Button`, `Badge`, `Spinner`) plus **repeated inline `makeStyles` boilerplate** (`panel`, `header`, `errorBanner`, `warningBanner`, `statCard`, `secondaryButton`, `mono`, `list`) copy-pasted across all 4 custom views!
- **Page-specific components:** `SecurityLogAnalystView.tsx` (~800 lines, has sidebar + input + overview + findings + evidence + timeline + embeds), `IncidentReportSection.tsx`, `MitreMappingSection.tsx`, `ThreatIntelExplorerView.tsx`, `EvaluationCenterView.tsx`.
- **Tables & Charts:** One hand-styled HTML `<table>` in `SecurityLogAnalystView.tsx` (no sorting/filtering/virtualization). Only upstream `TokenUsageGraph.tsx` exists for charts; **zero** charts in SOC/Evaluation views.
- **Dialogs & Notifications:** `SettingsDialog`, `DescriptionDialog`, `DeleteChatDialog`, `InvitationCreateDialog`, `InvitationJoinDialog`, `PromptDialog`, `PlanDialogView`, `Alerts` (Redux banner). Custom views use local inline error banners instead of a shared notification/toast system.
- **Outdated / Duplicate Patterns:**
  - Dual UI libraries: `@fluentui/react-components ^9.41.0` + deprecated `@fluentui/react-northstar ^0.66.4`.
  - Brand palette mismatch: `semanticKernelBrandRamp` (burgundy/magenta) in `styles.tsx` clashes with hard-coded dark-slate `#0b0f17` / purple `#7c5cff` / blue `#4f8cff` in all custom views.
  - Default `Badge appearance="tint"` inside Evidence Viewer inherits burgundy/pink tint from the root `FluentProvider` light/brand theme.
  - Sidebar navigation exists **only** inside `SecurityLogAnalystView.tsx`, disappearing when switching to Chat, Threat Intel, or Evaluations.
- **Accessibility & Responsiveness:** Semantic landmarks, `aria-label`, `aria-live="polite"`, `role="alert"`, `:focus-visible` outlines, and `@media (max-width: ...)` breakpoints are implemented in all custom views. One minor browser issue noted: 2 form fields without `id`/`name` attributes.

---

## 7. Testing Report

All checks were executed directly during this audit (no files edited):

| Check | Command | Exit Code | Result |
|---|---|---|---|
| **Backend Build** | `dotnet build src\chat-copilot\ChatCopilot.sln --no-restore` | `0` | **0 errors**, **4 warnings** (`NETSDK1138` ×2, `NU1903`, `NU1902`) |
| **Backend Deterministic Tests** | `dotnet test src\chat-copilot\tests\CopilotChat.Tests\CopilotChat.Tests.csproj --filter "Category=Unit" --no-restore` | `0` | **115/115 passed** (`0` failed, `0` skipped, `1 s`) |
| **TypeScript Type-Check** | `npx tsc --noEmit` *(in `webapp/`)* | `2` | **0 errors in production code**; errors limited to missing `@types/jest` (`tsconfig.json` has `"types": []`) & unused `React` import in 5 test files |
| **ESLint (17 custom prod files)** | `npx eslint <custom prod files>` *(`yarn` not installed)* | `0` | **0 errors, 0 warnings** |
| **Prettier (5 custom views)** | `npx prettier --check <5 custom views>` | `1` | **Formatting drift in all 5 custom view files** |
| **Frontend Jest Tests** | `npm test -- --watchAll=false <5 suites>` | `0` | **5/5 suites, 23/23 passed** (`23.79 s`) |
| **Frontend Production Build** | `npm run build` | `0` | **Compiled** (`501.2 kB` gzipped JS, `279 B` CSS) |

**Live Browser Verification (prior phase runs):** All 5 views (`Chat`, `Security Log Analyst`, `Incident Report Builder`, `MITRE Mapping`, `Threat Intel Explorer`, `Evaluation Center`) were verified live in Chrome against `http://localhost:4000` with recorded artifacts (`recording.mp4`).

**Latest Eval Reports (`Reports/`):**
- Phase 4 live RAG (`eval-report-20261226-073159.json`): **`34/34` passed** (`0` false citations, `0` injection obeyed, `2/2` consistency).
- Unified deterministic (`unified-eval-report-20261226-083148-194750.json`): **`24/24` executed passed**, `6` skipped (`LiveOllama` opt-in).
- Live 3-way graded retrieval (`unified-eval-report-20261226-083150-1ef4d1.json`): **`15/15` passed** (`LexicalOnly nDCG@3=0.8610`, `SemanticOnly=0.9508`, `Hybrid=0.9161`, `MRR=1.0000`).

---

## 8. Technical Debt

1. **No URL Router** — `activeView` state in `App.tsx` breaks refresh, deep linking, and back/forward navigation.
2. **Duplicated CSS/Design Tokens** — every custom view redefines identical dark cards, headers, buttons, badges, and banners.
3. **Inconsistent App Shell** — sidebar lives inside `SecurityLogAnalystView.tsx` instead of wrapping the entire app.
4. **Unused Backend Endpoints** — `GET /threat-intelligence/status` and `GET /threat-intelligence/catalogue` are live but unconsumed by the UI.
5. **Dual Package Lockfiles** — `yarn.lock` (`3,533` lines modified) + untracked `package-lock.json`, while `yarn` is not installed.
6. **Legacy Dependencies** — `net6.0` EOL, `NU1903`/`NU1902`, `react-scripts 5.0.1`, `@fluentui/react-northstar ^0.66.4`.
7. **Uncommitted Working Tree** — `tmp/` (`1,382` files, `15.4 MB`), `.backups/` (`12` files, `195 KB`), and `52` JSON report files sit untracked.
8. **Missing `@types/jest`** — blocks clean `tsc --noEmit` across test files.
9. **Prettier Drift** across all 5 custom views.
10. **No Controller Integration Tests** (`WebApplicationFactory`) and no CI workflow.

---

## 9. Security Considerations

- **Intentional upstream XSS sink:** `ChatHistoryTextContent.tsx:L49` uses `dangerouslySetInnerHTML={{ __html: content }}` when `FeatureKeys.XssVulnerable` is true (AI Red Teaming lab mode). **Must never be enabled** in CyberSage AI command-center mode.
- **New views are XSS-safe:** zero `dangerouslySetInnerHTML`, `innerHTML`, or `eval()` in all 5 custom views; verified by Jest tests injecting `<script>alert(1)</script>`.
- **Zero `localStorage` log persistence:** raw logs, reports, and threat-intel answers stay strictly in React memory.
- **Global backend auth:** `Program.cs:L104` applies `RequireAuthorization()` globally; `EvaluationReportReaderService` enforces regex allowlisting + path containment + zero path leakage.
- **Prompt-injection boundary:** `UntrustedSnippetSanitizer` is regex-prefix-only (bypassable by paraphrase/obfuscation); defense relies on layered `EvidenceGate`, `EvidenceSufficiencyEvaluator`, `CitationFooterBuilder`, and `ProseCitationVerifier`.
- **Single-point fix needed in backend:** `ThreatIntelController.cs:L58` fallback `new HttpClient()` and shared `.tmp` name in `ThreatIntelCatalogue.WriteFileAtomically`.

---

## 10. Proposed Frontend Architecture (CyberSage AI Command Center)

Preserve the existing ASP.NET Core backend and every API contract verbatim.

```text
src/chat-copilot/webapp/src/
├── app/
│   ├── App.tsx                  # Providers + RouterProvider
│   ├── router.tsx               # Routes: /chat, /soc, /threat-intel, /evaluations, /kb, /settings
│   └── layouts/
│       └── CommandCenterShell.tsx  # Persistent sidebar + unified dark topbar + health pill
├── design-system/
│   ├── theme.ts                 # Single dark CyberSage Fluent v9 theme (replaces burgundy ramp)
│   ├── tokens.css               # Shared CSS custom properties (surfaces, borders, accents, radii)
│   └── components/
│       ├── Panel.tsx            # Glass/slate surface card with header slot
│       ├── StatCard.tsx         # KPI tile with optional sub-label & trend state
│       ├── StatusBadge.tsx      # Semantic severity/evidence/mode badge
│       ├── ErrorBanner.tsx      # Dismissible accessible alert banner
│       ├── EmptyState.tsx       # Standardized empty/guidance view
│       ├── DataTable.tsx        # Sortable/scrollable accessible table primitive
│       └── PageHeader.tsx       # Consistent title, subtitle, status, action slot
├── features/
│   ├── chat/                    # Thin wrapper around existing ChatView (zero rewrite)
│   ├── soc/                     # SecurityLogAnalystPage, LogInputPanel, FindingsPanel,
│   │                            # EvidenceViewer, EventTimeline, MitreMappingPanel, IncidentReportPanel
│   ├── threat-intel/            # ThreatIntelPage, CatalogueDrawer (/catalogue + /status),
│   │                            # StrategyToggle (Hybrid/SemanticOnly/LexicalOnly), AnswerCard
│   ├── evaluations/             # EvaluationCenterPage, ReportList, RunComparator, SuiteAccordion, CaseDiff
│   └── knowledge-base/          # Read-only view backed by /threat-intelligence/catalogue + /documents
├── services/                    # Existing BaseService + 5 typed API clients (re-exported cleanly)
├── models/                      # Exact backend DTO mirrors
└── store/                       # Existing Redux store (Chat only); lightweight React state/context for SOC
```

**State Management:** Keep Redux strictly for legacy Chat Copilot/SignalR. Use focused feature-local state + URL search params (e.g., `?reportId=...&left=...&right=...`) for Evaluation Center, Threat Intel, and SOC so links are shareable and zero unnecessary global state is added.

---

## 11. Redesign Implementation Roadmap

1. **Stage 0 — Baseline Cleanup (Prerequisite):** Agree on `npm` vs `yarn`, update `.gitignore` (`tmp/`, `.backups/`, generated reports), fix Prettier formatting, and commit the current working tree cleanly on a baseline branch.
2. **Stage 1 — Design System & Command Center Shell:** Add unified dark CyberSage Fluent v9 theme (`theme.ts` + `tokens.css`), reusable primitives (`Panel`, `StatCard`, `StatusBadge`, `ErrorBanner`, `EmptyState`, `PageHeader`, `DataTable`), and persistent `CommandCenterShell` (fixing the burgundy top bar & pink badge inheritance).
3. **Stage 2 — Routing & Lazy Loading:** Introduce `react-router-dom` with routes `/chat`, `/soc`, `/threat-intel`, `/evaluations`, and `React.lazy` code splitting (preserving `DescriptionDialog` dismissal state across navigation).
4. **Stage 3 — Feature Refactoring (Incremental, Zero Backend Breakage):**
   - Split `SecurityLogAnalystView.tsx` into focused `features/soc/` subcomponents.
   - Surface `/threat-intelligence/status` & `/threat-intelligence/catalogue` inside `features/threat-intel/`.
   - Add pagination controls and clean suite/case diff tables in `features/evaluations/`.
5. **Stage 4 — Test, Type-Check & Polish:** Add `@types/jest` (or `tsconfig.test.json`), verify `tsc --noEmit`, ESLint, Prettier, Jest, `npm run build`, and Playwright E2E flows across every route.

---

## 12. Risks and Migration Strategy

| Risk | Mitigation |
|---|---|
| Breaking upstream Chat Copilot / SignalR | Wrap existing `ChatView` intact inside `/chat`; do not rewrite Redux slices or SignalR middleware. |
| Visual regressions from root theme change | Apply the new CyberSage dark theme behind a unified `FluentProvider` and verify `ChatView` contrast + `Badge` tints on every route. |
| Adding dependencies to CRA 5 (`react-scripts 5.0.1`) | Verify peer-dependency compatibility with React 18.2 (or defer Vite migration to a separate branch). |
| Losing uncommitted Phase 1–7C work | Execute Stage 0 git baseline commit **before** starting Stage 1 redesign edits. |

---

**STOPPED AT APPROVAL GATE.** No redesign code has been started. Please confirm approval of this audit and specify whether to proceed with **Stage 0 (cleanup & baseline)** followed by **Stage 1 (design system & shell)**.
