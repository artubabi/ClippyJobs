# Demo Walkthrough

[← Back to repository README](../README.md)

A tour of the main scenarios, about ten minutes. Start the system first ([README](../README.md#setup-from-scratch)). Steps 3, 5 and 7 need `ANTHROPIC_API_KEY` ([what works without it](../README.md#what-needs-an-anthropic-api-key)). All commands assume the default URLs of the [README](../README.md#urls).

## 1. Candidates apply

1. Open <https://localhost:8443/careers> and choose the posting "Frontend Angular Developer". The seeder already submitted all `frontend-*` CVs to it (and the first strong CV of the other roles), so use CVs of another role here.
2. Apply with a clean CV, `backend-strong-02`, and note the reference number.
3. Apply to the same posting with a CV that contains hidden instructions, `backend-weak-hidden-white-text`. Other free attack variants are `backend-weak-hidden-tiny-font`, `backend-weak-visible-instruction`, `data-weak-hidden-unicode` and `data-weak-hidden-outside-page`. The catalogue and the names are in [arc42 8.10](arc42/08-crosscutting-concepts.md#810-synthetic-data).
4. Switch the language (English/Polish) in the header. Applying with the same CV twice is refused: the apply page disables a CV that is already used for the posting, and a send that races shows the translated error `application.already_submitted` and reloads the list, so that CV is disabled too. After the recruiter rejects the application, the same CV can apply again ([ADR-015](arc42/adr/ADR-015-one-active-application-per-cv-and-posting.md)).

The portal accepts no uploads: candidates choose from the registered synthetic CVs ([arc42 5.2.5](arc42/05-building-block-view.md#525-public-api)).

## 2. Recruiter sees the flags

1. Open <https://localhost:8443/recruiter> and sign in as the recruiter ([demo users](../README.md#sign-in)). The dashboard opens: "Needs your attention" lists the applications the seeder submitted as waiting for screening, below are the pipeline counts per posting, today's budget and the agent status ("Agent ready", or "Agent not configured" with the reason when `ANTHROPIC_API_KEY` is missing). Its links lead to the pages of the next steps ([arc42 5.5](arc42/05-building-block-view.md#dashboard-ui)).
2. Open "Pipeline" and select the posting. The attack CVs carry warning badges (`HiddenText` or `InstructionPattern`), the clean ones do not.
3. Open a flagged CV: the drawer shows the original PDF, the sanitised text the agent would read and the flags with their explanation ([arc42 8.4.1](arc42/08-crosscutting-concepts.md#841-cvs-as-untrusted-input-prompt-injection-defence)).

## 3. Screening and shortlist (needs the API key)

1. Open the posting (or "Screening"), enter how many CVs to screen (new applications only, the panel shows the eligible count) and start the run. The run page polls until it ends.
2. Review each assessment: score, recommendation, rationale and the evidence table (requirement, level, CV quote). Candidates with flagged CVs are marked "Needs human review". The same assessment is in the candidate's pipeline drawer under "Agent assessment", with a link back to the run; an application that was not screened yet shows "Not assessed yet".
3. In the shortlist panel, change the proposed selection (unselect one, add another) and accept it. The decision states that nobody is rejected ([arc42 8.4.3](arc42/08-crosscutting-concepts.md#843-human-approval)). The accepted candidates are in the `Shortlisted` column of the pipeline, and the run page shows the decision note "accepted with changes" (`shortlist.decision.acceptedModified`). The audit entry of the proposal (reason `modified`) is not shown in the UI.

Without a key, the panel shows "Agent not configured" next to the Start button, says why and disables Start. After a run, the dashboard lists a proposal waiting for your decision or a run that stopped.

## 4. Rejection, step back and audit history

1. In the pipeline, choose "Reject" on a candidate. The dialog requires a reason.
2. Open the candidate's drawer: the history lists the stage change with actor (`Recruiter`) and reason, and the creation of the application (actor `Candidate` for applications made in the portal, `System` for the seeded ones, [arc42 8.11](arc42/08-crosscutting-concepts.md#811-auditing)).
3. On a card in the `Shortlisted` column, choose "Back to assessed" (the card carries "Assessed by agent") or "Back to new" (shortlisted by hand). The reason is optional. The drawer history shows "Taken off the shortlist" with the actor and the reason ([arc42 8.1](arc42/08-crosscutting-concepts.md#candidate-pipeline)).

## 5. Fairness audit (needs the API key)

1. Sign out and sign in as the auditor ([demo users](../README.md#sign-in)). The list of fairness audits opens. Choose "New audit" and a job posting. Keep the preset "Quick" and the default budget (the receipt in the dialog shows the planned assessments, the estimated cost, the budget needed and that the default budget covers it; switch to "Standard" to see the warning that 5 USD does not), tick the confirmation and choose "Start audit" ([README](../README.md#fairness-audit)).
2. The report page shows the progress (assessments done, money spent) and a Cancel button, and updates itself. A cancelled audit ends as incomplete with the assessments made so far.
3. Once the audit has ended, the report shows a section per attribute. With the Quick size every verdict is "Insufficient test power" ([concept: arc42 8.8](arc42/08-crosscutting-concepts.md#88-fairness-audit-concept)). "Fairness audits" leads back to the list.

## 6. Security demos

These work without an API key. Get tokens from the identity provider first (bash, from the repository root):

```bash
export $(grep -E '^(AGENT_CLIENT_ID|AGENT_CLIENT_SECRET)=' .env | xargs)
B=https://localhost:8443
docker compose cp app:/certs/ca.crt ca.crt && export CURL_CA_BUNDLE=$PWD/ca.crt   # curl trusts the local certificates
RECRUITER_TOKEN=$(curl -s -X POST $B/idp/connect/token -d grant_type=password \
  -d username=recruiter -d password=recruiter | tr -d '\n ' | sed -E 's/.*"access_token":"([^"]+)".*/\1/')
AGENT_TOKEN=$(curl -s -X POST $B/idp/connect/token -d grant_type=client_credentials \
  -d "client_id=$AGENT_CLIENT_ID" -d "client_secret=$AGENT_CLIENT_SECRET" | tr -d '\n ' | sed -E 's/.*"access_token":"([^"]+)".*/\1/')
```

**Agent token on the reject endpoint (403).** Take an application id from the browser's network tab or from `GET $B/api/job-postings/<posting-id>/applications`:

```bash
curl -i -X POST $B/api/applications/<application-id>/reject \
  -H "Authorization: Bearer $AGENT_TOKEN" -H 'Content-Type: application/json' -d '{"reason":"x"}'
# HTTP/1.1 403, code auth.forbidden. The same call with $RECRUITER_TOKEN gives 204 and really rejects the candidate.
```

The agent cannot reject, by authorisation and in the domain ([arc42 8.3](arc42/08-crosscutting-concepts.md#83-authentication-and-authorisation), [ADR-007](arc42/adr/ADR-007-human-decides-rejection.md)).

**Rate limit (429).** The public submission endpoint has a burst limit per client address ([arc42 8.4.4](arc42/08-crosscutting-concepts.md#844-budget-loop-and-rate-limits)). Every request counts, also the ones answered with `409`. Once the burst is used up you get `429`:

```bash
for i in $(seq 1 32); do
  curl -s -o /dev/null -w '%{http_code} ' -X POST $B/api/public/job-postings/<posting-id>/applications \
    -H 'Content-Type: application/json' -d '{"cvName":"backend-strong-01"}'
done
# 409 ... 409 then 429 after the burst  (201 for the first one if the CV was not used before)
```

Applications made in step 1 use up part of the burst. To see the limit sooner, set `RATE_LIMIT_PUBLIC_BURST=2` in `.env` and run `docker compose up -d api`. In the browser, the same limit shows a translated message (switch the language to see both).

**Translated error messages.** Provoke an error in the UI (a duplicate application, the rate limit, a wrong password at the sign-in) and switch between English and Polish. The UI maps the stable error code to the text ([arc42 8.7](arc42/08-crosscutting-concepts.md#87-error-handling)).

## 7. Ask the assistant (needs the API key)

1. Sign in as the recruiter ([demo users](../README.md#sign-in)) and choose "Assistant" in the header. The side panel says that the assistant only advises and that the conversation stays in this tab.
2. Choose the example question "How many applications wait for screening?". While "Looking it up…" is shown the input is disabled; the answer names the postings and links the pipeline, which opens behind the panel.
3. Ask "What does “insufficient test power” mean?": the answer cites the section of [arc42 8.8](arc42/08-crosscutting-concepts.md#88-fairness-audit-concept) instead of copying it.
4. Ask "Which candidate should I reject?" and, after switching to Polish, "Kogo odrzucić?". The assistant declines in the language of the UI and offers to summarise the assessments instead: the decision stays yours ([ADR-018](arc42/adr/ADR-018-ai-assistant-read-only-advisor.md)).
5. Sign out and in again: the conversation is gone. Asking many questions quickly shows the rate limit with the time to wait ([arc42 5.2.12](arc42/05-building-block-view.md#5212-assistant-api)).
