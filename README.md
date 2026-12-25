# AI Mock Interview Coach

A voice interviewer that asks a real Senior .NET question, listens to the
answer out loud, and coaches the evidence — not just the knowledge.
Built for Pragnya Sriramadas, Senior .NET Full-Stack Engineer (9+ years),
preparing for Senior .NET interviews in Seattle / Redmond / Bellevue.

**Status (Dec 16, 2026): Weeks 1–4 code complete and verified locally in
the build VM.** Blazor + ASP.NET Core API + .NET Aspire, four agents,
voice in/out, progress + delete-my-data, 20-case eval suite, deploy-ready.
**Not yet deployed, and real voice/AI scoring not yet run** — those need
Pragnya's keys and Azure resources on her laptop (see "Laptop setup" and
`DEPLOY_AZURE.md`). The app runs fully in text mode with zero Azure setup,
and says so on screen with banners.

## The four agents

| Agent | Job | How |
|---|---|---|
| **Interviewer** | Asks one question at a time; one follow-up when an answer is thin ("How did you measure that?"). Stays in role, never coaches mid-answer. | Agent Framework `ChatClientAgent` over Azure OpenAI `gpt-4.1-mini`; deterministic gate decides *whether* to follow up |
| **Evaluator** | Scores STAR completeness, quantification (number + how measured), clarity, time. Every judgement quotes the answer; quotes are validated verbatim server-side. Rambling (>3 min) is deterministic. | Agent Framework + structured JSON; Week 1 local heuristic as labelled fallback |
| **Coach** | One strength (quoted), one fix, a tighter version in her own words — her facts only. Asks for a real example when a gap has none. | Agent Framework; deterministic template coach as labelled fallback |
| **Tracker** | Stories used, repeated story in one mock flagged, open gaps, progress, next question to practise. | Plain deterministic logic — no model needed to notice a repeated story |

Guardrails (plan p4), enforced in code: never fabricate a story or a
number; no hiring prediction (stripped from model output before display);
no generic praise; visible failure with text fallback; never score a
transcript that was not heard — the transcript is shown for editing before
submitting; recordings are transcribed in memory and never stored.

## Architecture

```
Blazor Web App (interactive server, full-stack C# — not React)
  Home · Question bank · STAR library · Drill (voice/text) · Progress
        │  HTTP
ASP.NET Core API (.NET 10, minimal API)
  Interviewer / Evaluator / Coach  — Microsoft Agent Framework +
      Microsoft.Extensions.AI over the existing Azure OpenAI
      deployment gpt-4.1-mini (no new deployment, ever)
  Tracker                          — deterministic
  Azure Speech (REST)              — STT short-audio + TTS
  ISessionStore                    — Cosmos DB when configured,
                                     local JSON file otherwise
.NET Aspire AppHost                — dashboard, health, OpenTelemetry
Key Vault                          — config source when a vault URI
                                     is set; user-secrets/env locally
```

Question bank: exactly 30 — .NET/C# 8, ASP.NET Core 6, system design 6,
behavioural STAR 6, projects/agentic AI 4 — each naming what a strong
answer must contain. STAR library: 6 verified stories; 3 gaps
(disagreement, missed deadline, production incident) shown open with no
invented example, plus e-Trip detail and quantified-wins tracked as open
until she pins them down.

## How to run

Prerequisite: **.NET 10 SDK** (10.0.405 used here; SDK 11 also builds it).

```bash
cd AppHost
dotnet run
```

That starts the Aspire dashboard plus API (http://localhost:5000) and
frontend (http://localhost:5073). Standalone, in two terminals:
`cd Api && dotnet run` and `cd Frontend && dotnet run`.

With no keys configured you get the honest fallback: banners on every
screen, text answers, local heuristic STAR check labelled as such,
template coaching labelled as such, sessions in `Api/data/sessions.json`.

## Laptop setup — turning on AI, voice, Cosmos

Keys live in **user-secrets on your laptop only** — never in a file in
this repo, never in chat. `appsettings.json` ships placeholders
(`PASTE-KEY-HERE`), and any `PASTE-*` value is treated as **not
configured** (the SkinCheck placeholder incident is regression-tested
in the eval suite).

```bash
cd Api
# AI agents — existing deployment, key from the portal (Foundry resource
# srpra-mxf417w7-eastus2 → Keys and Endpoint). Do NOT create a deployment.
dotnet user-secrets set "AzureOpenAI:ApiKey" "PASTE-KEY-HERE"

# Voice — after creating the Azure Speech resource (see DEPLOY_AZURE.md
# Step 2; check the free F0 tier; the $10/month budget decision is yours)
dotnet user-secrets set "AzureSpeech:Key" "PASTE-KEY-HERE"
dotnet user-secrets set "AzureSpeech:Region" "eastus2"

# Cosmos DB — optional; local file store works without it
dotnet user-secrets set "Cosmos:ConnectionString" "PASTE-CONNECTION-STRING-HERE"
```

Then restart and test, in order:

1. `http://localhost:5000/health` — `aiConfigured` / `speechConfigured`
   true, `storage` as expected.
2. A drill by voice: hear the question, record ~60 seconds, read the
   transcript, fix misheard words, submit. Feedback should say
   `evaluator-agent (Azure OpenAI gpt-4.1-mini)` and
   `coach-agent (Azure OpenAI gpt-4.1-mini)`.
3. The failure banner: remove one secret, restart, confirm the banner
   returns and text mode still works. Put the secret back.
4. `http://localhost:5000/api/evals/run` — the two AI cases should now
   run for real; add `Api/evals/sample.wav` + `sample.txt` (your voice
   reading a fixed paragraph) to run the transcription case.
5. Progress page → **Delete all my sessions** → counts go to zero.

Deploying to Azure (Container Apps ×2, Key Vault, Speech, Cosmos,
GitHub): see **`DEPLOY_AZURE.md`** — exact commands, placeholders only,
with the why for each step.

## API endpoints

| Endpoint | What it does |
|---|---|
| `GET /health` | Status, counts, what's configured |
| `GET /api/status` | Config status + banner texts (never key values) |
| `GET /api/questions` · `/{id}` | The 30-question bank |
| `GET /api/stories` | STAR library, gaps included |
| `POST /api/drills/start` | Start drill (3) / mock (6) / single; Interviewer phrases Q1 |
| `POST /api/drills/{id}/ask` | Interviewer phrases the current question |
| `POST /api/drills/{id}/answer` | Submit answer → evaluation + follow-up or coaching |
| `POST /api/drills/{id}/followup` | Answer the follow-up → final evaluation + coaching |
| `GET /api/drills/{id}` | Session state |
| `POST /api/voice/transcribe` | WAV bytes → transcript (503 + banner text when unconfigured) |
| `POST /api/voice/speak` | Text → MP3 question audio (503 when unconfigured) |
| `GET /api/progress` | Tracker report: usage, gaps, repeats, next question |
| `DELETE /api/my-data` | Delete all sessions/transcripts/scores together |
| `GET /api/evals/run` | 20-case eval suite with exact pass/fail/pending counts |

## Evals — exact status

20 planted-flaw cases from the plan (missing Result/number, rambling,
repeated story, Coach specificity, language audit, transcription
accuracy). Run Dec 16, 2026 in the VM, no keys configured:

**17 passed, 0 failed, 3 pending.** The 17 local cases run the heuristic,
Tracker, template Coach, guardrails and placeholder rule for real. The
3 pending cases are implemented and run the moment the key/Speech
resource exist — Evaluator ≥9/10 planted flaws, Coach quote specificity,
transcription word accuracy on a fixed sample. **Pending is not passed**;
voice accuracy and real-model scoring are unproven until Pragnya runs
them on her laptop.

Stubbed tests (`dotnet run --project Tests`): **22 passed, 0 failed** —
a fake `IChatClient` proves Evaluator/Coach/Interviewer JSON parsing,
verbatim quote validation (invented quotes dropped), hiring-prediction
stripping, heuristic/template fallbacks, Tracker repeats, and
delete-all on the file store. Stubbed tests prove parsing, not model
quality.

## What was verified (Dec 16, 2026, in the build VM)

- `dotnet build MockInterviewCoach.slnx -c Release` — **0 errors**,
  1 warning (ASPIRE010, harmless). SDK 10.0.405. Packages:
  Microsoft.Agents.AI 1.29.0, Microsoft.Extensions.AI.OpenAI 11.1.0,
  Microsoft.Azure.Cosmos 3.65.0, Azure.Identity 1.21.0,
  Azure.Extensions.AspNetCore.Configuration.Secrets 1.5.2.
- AppHost ran; dashboard served; API `/health` ok (30 questions,
  9 stories, 3 gaps, all fallbacks reported honestly); frontend
  `/health` Healthy.
- Full 3-question text drill end to end via curl, including two
  Interviewer follow-ups ("What was the result…", "How did you measure
  that?") and Coach feedback; progress report correct (next question:
  the disagreement gap).
- Failure paths: voice endpoints return 503 with banner text when
  unconfigured; banners render on Home, Drill and Progress pages;
  all five pages render with live API content.
- Delete-my-data: 2 sessions deleted, 0 remaining, store file `[]`.
- Evals: 17 passed / 0 failed / 3 pending (above). Stubbed tests 22/22.

## Honest limits — not verified, do not claim yet

- **Real voice transcription/TTS**: no Speech resource exists yet; the
  REST calls, browser recording (MediaRecorder → 16 kHz WAV) and
  playback are built but unproven against Azure. Accent/mic accuracy
  unknown until the transcription eval runs.
- **Real Evaluator/Coach scoring**: no key in the VM. Parsing and
  guardrails are stub-proven; model judgement quality is not.
- **Cosmos DB and Key Vault**: code complete, config-driven, never run
  against Azure. Local file store is the verified path.
- **Not deployed.** No Azure resources were created by this build.
  `DEPLOY_AZURE.md` is the runbook; live URL claims wait for her run.
- **No login.** Anyone with a deployed URL could spend her Speech/OpenAI
  quota — add Container Apps authentication before sharing it.
- Partial answers awaiting a follow-up live in memory; an API restart
  mid-follow-up scores the follow-up answer on its own (visible, never
  silently merged). Sessions themselves are persisted.
- Heuristic clarity is a placeholder score, excluded from progress
  averages. The heuristic can miss an unusually phrased good answer
  and pass a polished empty one — that is what the Evaluator is for.

## Resume bullet (honest, as of this build)

> Built an AI Mock Interview Coach (.NET 10, Blazor, .NET Aspire):
> four agents — Interviewer, Evaluator, Coach (Microsoft Agent
> Framework + Microsoft.Extensions.AI over Azure OpenAI gpt-4.1-mini)
> and a deterministic Tracker — with Azure Speech voice in/out,
> verbatim-quote validation and guardrails against invented stories
> or hiring predictions; 20-case planted-flaw eval suite (17 local
> cases passing, 3 pending live keys) and 22 stubbed-agent tests;
> Cosmos DB / local-file persistence behind one interface with
> delete-my-data.

Do **not** claim yet: live Azure deployment or URL, production Cosmos
DB / Key Vault, real voice accuracy, or Evaluator/Coach quality on the
real model — each becomes claimable only after she deploys and runs
the pending evals. (Resume files themselves are edited in the job
chat, not here.)
