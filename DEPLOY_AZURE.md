# Deploying the Mock Interview Coach to Azure — step by step

Plain English first: this app has **two server programs** — the API (agents,
voice calls, storage) and the Blazor frontend. Blazor Server keeps a live
SignalR connection to the browser, so unlike SkinCheck's React frontend it
**cannot** go on Static Web Apps (which only serves files). Both programs run
as **Azure Container Apps** — the same service SkinCheck's API already runs
on, in the same resource group (`skincheck-rg`) and environment
(`skincheck-env`), reusing the same container registry (`skincheckacr`).

Nothing here has been run for you. Every command is yours to run, in order,
from your laptop terminal. **Placeholders look like `PASTE-...-HERE` — replace
them in your terminal only. Never paste a key, token or connection string
into chat** (a deployment token landed in chat twice during SkinCheck;
regenerate anything that gets shared).

Budget guardrail: everything below is meant to stay inside your existing
**$10/month `skincheck-budget`**. The new metered pieces are Azure Speech and
Cosmos DB. Check the free tiers first (Speech F0, Cosmos serverless/free
tier if offered) and keep the budget alert on. Creating the Speech resource
inside that budget is your decision — the app works in text mode without it.

---

## Step 0 — Run it locally first (no Azure needed)

Why: prove the app on your laptop before paying for anything.

```bash
cd mock-interview-coach
dotnet build MockInterviewCoach.slnx
cd AppHost && dotnet run
```

Open the dashboard URL it prints, then the frontend. You should see three
yellow banners (AI not configured, voice not configured, local file storage)
and a working text drill. That is the honest fallback mode, not an error.

## Step 1 — Turn on the AI agents (existing Azure OpenAI, no new deployment)

Why: the Interviewer, Evaluator and Coach call your existing
`gpt-4.1-mini` deployment on `srpra-mxf417w7-eastus2`. **Do not create a new
model deployment.** The key goes into user-secrets — stored on your laptop,
outside the repo, never in a file that gets zipped or committed.

Get the key from the Azure portal: your Foundry resource
`srpra-mxf417w7-eastus2` → Keys and Endpoint → KEY 1. Then:

```bash
cd mock-interview-coach/Api
dotnet user-secrets set "AzureOpenAI:ApiKey" "PASTE-KEY-HERE"
```

Endpoint and deployment name are already in `appsettings.json`
(`https://srpra-mxf417w7-eastus2.cognitiveservices.azure.com`,
`gpt-4.1-mini` — with a **dot**; the dash version caused 404s in SkinCheck).

Restart the AppHost. The AI banner should disappear, `/health` should show
`"aiConfigured": true`, and answer feedback should say
`evaluator-agent (Azure OpenAI gpt-4.1-mini)`. Then run the evals:
open `http://localhost:5000/api/evals/run` — the two AI cases should now run
for real instead of reporting `pending`.

## Step 2 — Create the Azure Speech resource (voice in and out)

Why: speech-to-text for your answers, text-to-speech for the questions.
This is a new resource and a new metered cost, so it is your call.

In the Azure portal:

1. Create a resource → **Speech** (Azure AI Speech).
2. Resource group: `skincheck-rg`. Region: **East US 2** (same as the rest).
3. Pricing tier: choose **Free F0** if offered; otherwise Standard S0 and
   watch the budget alert. Short drills only — no always-on listening.
4. After creation: Keys and Endpoint → copy KEY 1 and the region name
   (it will look like `eastus2`).

Then, in your terminal only:

```bash
cd mock-interview-coach/Api
dotnet user-secrets set "AzureSpeech:Key" "PASTE-KEY-HERE"
dotnet user-secrets set "AzureSpeech:Region" "eastus2"
```

Restart. The voice banner should disappear and the drill page should show
**Record my answer** and **Hear the question**. Test: record a 60-second
answer, check the transcript on screen (fix any misheard words — nothing is
scored until you submit), submit, and read the Evaluator/Coach feedback.
Also test the failure banner: remove the secret
(`dotnet user-secrets remove "AzureSpeech:Key"`), restart, confirm the
banner returns and text mode still works, then set the key again.

Optional but recommended — the transcription eval: record yourself reading a
fixed paragraph, save it as `Api/evals/sample.wav` (16 kHz mono WAV) with
the exact text in `Api/evals/sample.txt`, then run `/api/evals/run`. That
turns the last pending eval into a real word-accuracy number. The sample is
git-ignored (it is your voice).

## Step 3 — Create Cosmos DB (optional; local file works without it)

Why: sessions survive restarts and machines, and it is the plan's chosen
store. Skip this step and sessions stay in `Api/data/sessions.json` on the
machine running the API — fine for local practice, lost when a container
restarts, so do create it before deploying.

In the Azure portal:

1. Create a resource → **Azure Cosmos DB** → **NoSQL**.
2. Resource group `skincheck-rg`, region East US 2.
3. Capacity mode: **Serverless** (pay per request; a few drills a day is
   pennies) — or the free tier if offered on your subscription.
4. After creation: Keys → copy the **Primary Connection String**.

```bash
cd mock-interview-coach/Api
dotnet user-secrets set "Cosmos:ConnectionString" "PASTE-CONNECTION-STRING-HERE"
```

Restart. `/health` should show `"storage": "cosmos-db"`. The database
(`mock-interview-coach`) and container (`sessions`) are created by the app
on first use. Run a drill, check the progress page, then test
**Delete all my sessions** and confirm the count goes to zero.

## Step 4 — Key Vault (secrets for the deployed app)

Why: the deployed Container Apps need the same keys, but they must not sit
in plain app settings. Key Vault holds them; each Container App gets a
managed identity (an Azure-issued identity, no password) that may read them.

```bash
# Create the vault (name must be globally unique)
az keyvault create --name coach-kv-PASTE-UNIQUE-SUFFIX --resource-group skincheck-rg --location eastus2

# Store the secrets. Key Vault names cannot contain ":", so the app
# maps "--" back to ":" (AzureOpenAI--ApiKey -> AzureOpenAI:ApiKey).
az keyvault secret set --vault-name coach-kv-PASTE-UNIQUE-SUFFIX --name "AzureOpenAI--ApiKey" --value "PASTE-KEY-HERE"
az keyvault secret set --vault-name coach-kv-PASTE-UNIQUE-SUFFIX --name "AzureSpeech--Key" --value "PASTE-KEY-HERE"
az keyvault secret set --vault-name coach-kv-PASTE-UNIQUE-SUFFIX --name "AzureSpeech--Region" --value "eastus2"
az keyvault secret set --vault-name coach-kv-PASTE-UNIQUE-SUFFIX --name "Cosmos--ConnectionString" --value "PASTE-CONNECTION-STRING-HERE"
```

## Step 5 — Build and push the two container images

Why: Container Apps runs images from your registry (`skincheckacr`, the same
one SkinCheck uses). `az acr build` builds in Azure, so Docker does not need
to be installed on your laptop. Run from the repo root:

```bash
cd mock-interview-coach
az acr build --registry skincheckacr --image mock-interview-coach-api:latest --file Api/Dockerfile .
az acr build --registry skincheckacr --image mock-interview-coach-web:latest --file Frontend/Dockerfile .
```

## Step 6 — Create the two Container Apps

Why: one app for the API, one for the Blazor frontend, in the existing
`skincheck-env` environment. `min-replicas 0` means they scale to zero when
idle (first request after idle is slow — that is the cost saving).
The API gets a system-assigned managed identity so it can read Key Vault.

```bash
# API first — the frontend needs its URL
az containerapp create \
  --name mock-coach-api \
  --resource-group skincheck-rg \
  --environment skincheck-env \
  --image skincheckacr.azurecr.io/mock-interview-coach-api:latest \
  --registry-server skincheckacr.azurecr.io \
  --target-port 8080 --ingress external \
  --min-replicas 0 --max-replicas 1 --cpu 0.5 --memory 1.0Gi \
  --system-assigned \
  --env-vars "KeyVault__Uri=https://coach-kv-PASTE-UNIQUE-SUFFIX.vault.azure.net/" \
             "ASPNETCORE_ENVIRONMENT=Production"

# Let the API's identity read the vault secrets
API_PRINCIPAL=$(az containerapp show --name mock-coach-api --resource-group skincheck-rg --query identity.principalId -o tsv)
az role assignment create --assignee $API_PRINCIPAL --role "Key Vault Secrets User" \
  --scope $(az keyvault show --name coach-kv-PASTE-UNIQUE-SUFFIX --query id -o tsv)

# Frontend, pointed at the API's public URL
API_URL=$(az containerapp show --name mock-coach-api --resource-group skincheck-rg --query properties.configuration.ingress.fqdn -o tsv)
az containerapp create \
  --name mock-coach-web \
  --resource-group skincheck-rg \
  --environment skincheck-env \
  --image skincheckacr.azurecr.io/mock-interview-coach-web:latest \
  --registry-server skincheckacr.azurecr.io \
  --target-port 8080 --ingress external \
  --min-replicas 0 --max-replicas 1 --cpu 0.5 --memory 1.0Gi \
  --env-vars "Api__BaseUrl=https://$API_URL" \
             "ASPNETCORE_ENVIRONMENT=Production"

az containerapp show --name mock-coach-web --resource-group skincheck-rg \
  --query properties.configuration.ingress.fqdn -o tsv
```

The last command prints your live URL. Open it, run a drill by voice, check
`/health` on the API URL shows `aiConfigured`, `speechConfigured` and
`storage: cosmos-db` all true/on, and run `/api/evals/run` on the live API.

Notes, honestly:

- The frontend calls the API over its public HTTPS URL. That is simple and
  works; a private internal-only API is a later hardening step.
- There is no login on this app. Anyone with the URL could use your Speech
  and OpenAI quota. Keep the URL to yourself, or add Container Apps
  authentication (Easy Auth with your Microsoft account) before sharing it.
- If a secret is wrong, the app does not crash: banners show what is off
  and text mode carries on. Check the banners first when something looks off.

## Step 7 — GitHub

Why: portfolio proof, and GitHub Actions can build + run the local evals on
every push later. The repo is already git-ready: `.gitignore` excludes
`bin/`, `obj/`, `appsettings.Development.json`, key files, `Api/data/`
(your transcripts) and the eval voice sample.

```bash
cd mock-interview-coach
git init
git add .
git status   # READ THIS LIST: no appsettings.Development.json, no data/, no keys
git commit -m "AI Mock Interview Coach: Blazor + Aspire, 4 agents, voice, evals"
```

Create an empty repo `Pragnya1408/mock-interview-coach` on GitHub, then:

```bash
git remote add origin https://github.com/Pragnya1408/mock-interview-coach.git
git branch -M main
git push -u origin main
```

If git is not installed yet (it wasn't in December): install Git for
Windows, reopen the terminal, then run the commands above. Your GitHub
token goes in the terminal prompt or the secure link only — never in chat.
