# Manual

How to run the robot, read its results, and feed it your own questionnaire.

## 1. Run it

**Studio:** open `project.json`, open `RunPipeline.cs`, click Run file. Then open `output/dashboard.html`.

**Tests:** in Studio, open Test Explorer (flask icon in the left strip) and click Run all. 32 tests should pass.

**CLI (PowerShell, not Git Bash):**

```powershell
uip rpa run --file-path RunPipeline.cs --project-dir "<path to this folder>"
```

If `uip` is not found, install it (`npm install -g @uipath/cli`) or add the `cli` folder inside your Studio install folder to PATH for the session. To use your own files, add `--input-arguments 'qrePath=...'` (also `expectedPath`, `approvalPath`, `outputDir`).

## 2. Read the result

Open `output/dashboard.html`. The badge at the top is the overall status.

| Status | Meaning |
|---|---|
| `BLOCKED_AT_REVIEW` | The researcher has not approved, or a flagged item is unresolved. The reason is on the dashboard. |
| `TESTS_FAILED` | A test failed, or the seeded defect was not caught. Not eligible for launch. |
| `AWAITING_LAUNCH_APPROVAL` | Everything passed. Waiting for the researcher to authorise launch. |
| `LAUNCH_APPROVED` | Everything passed and the researcher authorised launch. |

The robot never launches anything. The status only records readiness.

## 3. Approve as the researcher

Edit `samples/approval.json`.

- `approved`: set to `true` once you have reviewed the spec.
- `launchApproved`: set to `true` to authorise launch.
- `resolutions`: one entry per flagged item. Match `question` and `kind` exactly to the flag on the dashboard. Then either `"exclude": true` (leave the question out) or `"setRouting": [...]` (replace its routing with your lines).

Any flag with no matching resolution keeps the review gate blocked.

## 4. Use your own QRE

Write the Word document in this format. One question per block, in this order.

```
Q4. How satisfied are you with your data speed?
[TYPE: SINGLE]
[REQUIRED: yes]
1. Very dissatisfied
2. Dissatisfied
3. Neutral
[VALIDATION: ...]
[ROUTING: IF Q4 = 1 OR Q4 = 2 THEN GO TO Q5]
[ROUTING: ELSE GO TO Q6]
```

**Types:** `NUMERIC`, `SINGLE`, `MULTI`, `OPEN`, and `GRID` with rows written as `R1. text`, `R2. text` and one `[SCALE: 1 = ..., 2 = ...]` line (see `samples/csat_full/csat_full_qre.docx`). Anything else, or a grid without rows or a scale, is flagged.

**Validation lines:** `whole number between 10 and 99`, `at least 1 selection`, `maximum 200 characters`. Anything else is flagged.

**Routing lines:** `GO TO Q6`, `END`, `TERMINATE`, `IF <condition> THEN <action>`, `ELSE <action>`. A condition is one or more `Q4 = 2` style tests (`=`, `!=`, `<`, `>`, `<=`, `>=`) joined by OR, or joined by AND, not both. Anything else is flagged as ambiguous.

**Answers in tests** are positions: a single-choice answer of `2` means the second option. Multiple choice is a list such as `[1, 3]`.

Then write the expected behaviour for your QRE in the same shape as `samples/expected_behaviour.json`, by hand, from the QRE. Do not generate it from the parser, or the tests prove nothing.

## 5. Fieldwork report (CLI)

Run these in PowerShell, one at a time. Each takes `--input-arguments-file` with a small JSON file, because the defaults point at the small sample survey, not the full CSAT one.

1. Build the full survey: `RunPipeline.cs` with `qrePath`, `expectedPath`, `approvalPath` set to the files in `samples/csat_full/`, `outputDir` set to `output/csat_full`, and `fieldworkPlanPath` set to `samples/csat_full/fieldwork_plan.json`.
2. Demo responses (synthetic, for testing only): `GenerateDemoResponses.cs` with `{"approvedSpecPath":"output/csat_full/spec_approved.json"}`. Add `count`, `seed`, `startIndex` for more. Use a new `seed` and `startIndex` for each extra batch.
3. Report: `RunFieldworkReport.cs` with the same `approvedSpecPath`.

The report answers one of:

| Result | Meaning |
|---|---|
| `PLAN_INVALID` | The plan does not match the spec. Usually the wrong `approvedSpecPath`. |
| `NOT_YET` | Completes are below the gate (25% of target). Add responses. |
| `NEEDS_STAT_SELECTION` | The readout is written. Pick up to 5 ids from `output/fieldwork/stat_menu.md` and put them in `samples/csat_full/selected_stats.json`, for example `{"chosenBy": "Researcher", "stats": ["nps", "sat_top2"]}`. Run again. |
| `REPORT_READY` | `output/fieldwork/fieldwork_onepage.pdf` is written. |

The one-page report shows a top block (completes against target, margin of error, progress bar with the gate tick), the chosen numbers, and quota progress bars. The `completes` and `margin` ids are already in the top block, so they are not repeated. The layout is `OnePageHtml` in `Fieldwork.cs`.

`ArchiveResponses.cs` takes an in-memory table, so it is called from another workflow, not from the CLI.

## 6. Account Risk Review robots

The "Where it runs" section of `TECHNICAL.md` lists every workflow. Before running any of the desktop robots (`RunQuarterlyReview.cs` with `readScreens:=true`, `RunCrmWriteBack.cs`, `RunComplaintWatch.cs`):

1. Open a Chrome window in the profile that has the UiPath extension with "Allow access to file URLs". If Chrome shows "Who's using Chrome?", pick that profile first; the picker swallows the robot's tab.
2. Close the Studio window (it holds files the CLI build needs).
3. Use Windows PowerShell. Typed arguments use `:=`, e.g. `--input-arguments readScreens:=true`; text arguments use `=`, e.g. `onlyAccount=ENT-2041`.

What to look at afterwards (all in `output/account_risk/`):

| File | What it tells you |
|---|---|
| `systems_read.json` | What the robot read from each screen, which accounts were not in the CRM or could not be read, how it read them (`method`), and how long each step took |
| `briefs/` | One PDF brief per account that needs a call |
| `review_workbook.xlsx` | This quarter against last, billing at stake. Next quarter the robot reads this file as its history |
| `crm_writeback.json` | Per account: what was typed, what the CRM read back, `ok`, seconds and steps |
| `complaint_watch.log`, `review_queue.json`, `complaints_seen.json` | What each watcher run decided, the reviews it queued, and the complaints it has handled |
| `boards/` | One review board per account that needs a call (open in a browser) |
| `review_call.json`, `review_call_plan.json`, `review_call_check.json` | The booked call (written only when a call is booked, so a later dry run never wipes it); what the last dry run or "no slot" run found, with every calendar entry it read; what the day-before check found |

`RunCrmWriteBack.cs` scores on `systems_read.json` when it exists (so it matches the last screen reading), otherwise on the systems' data file. Its first line says which.

To rehearse again: "Reset demo data" in the avatar menu (top right) of either Arunika page, then confirm, then delete `complaints_seen.json` and `review_queue.json`.

**Briefs:** close any brief PDF open in a viewer before a run; the robot cannot replace an open file and says which one.

**Review call (Google Calendar).** Three accounts are involved, each for a different reason:

| Account | Role | Needs |
|---|---|---|
| UiPath sign-in (the tenant owner) | Runs Studio, Orchestrator, the robot | Nothing new |
| Google `.general` | Owns the Integration Service **Gmail** connection: the robot sends mail and invites from it, and it plays the account manager in the demo | Nothing new (the connection exists) |
| Google `.storage` | Plays the business unit director | Its calendar shared with `.general` ("See all event details"): in `.storage`'s Google Calendar, Settings → the calendar → Shared with → Add people and groups. For Action Center tasks it also needs its own UiPath sign-in (accept the invitation once, with Google) |

Run `ScheduleReviewCall.cs` first without arguments: it only reports the slot it would take. Add `--input-arguments book:=true` to send the invite. It looks 3 working days ahead; if nothing is free for both (out of office, fully booked), it books nothing and, with `book:=true`, emails both to pick a time, naming who is away or full. The day before the call, run `CheckReviewCall.cs`: it checks the call is still in both calendars and that nothing overlaps it (add `sendEmail:=true` to email the account manager when something is wrong). To test a clash, add a busy meeting over the booked call in the director's calendar and run the check.

**Review board:** run `RunReviewBoard.cs` after the quarterly review and open `boards/ENT-xxxx_board.html`. People's notes come from the Data Fabric entity **ReviewNote** (fields account, quarter, boardColumn = `director` / `next_steps` / `account_manager` / `systems`, author, text, source, created, suggested); its first line says where they came from. The robot reads and adds them with the Data Service activities in `ReviewNotes.xaml` (the entity must be imported into the project, see section 7); when Data Fabric can't be reached, it reads the local copy `output/account_risk/board_notes.json`, which it always writes too.

**"Nothing yet" follow-up:** when the account manager answers "Nothing yet" on a lapsed contract (questionnaire L2), run `RunNothingYetFollowUp.cs` once a day. Without arguments it reports what is due; `send:=true` acts: a call hold in the account manager's calendar right away, a reminder email from day 3, an email to the director from day 7, each once (`followups.json` remembers). In the demo, `today=2026-11-21` or `today=2026-11-25` steps through the days. Give each argument its own flag: `--input-arguments send:=true --input-arguments today=2026-11-21`. To rehearse again, delete `followups.json` and the follow-up notes in ReviewNote.

## 7. On the tenant: Orchestrator, Action Center, Data Fabric

Everything sits in the **Shared** folder. To set it up on another tenant, in this order:

1. **Data Fabric:** create the entities `ReviewNote` (account, quarter, boardColumn, author, text, source, created, suggested) and `ReviewRecord` (reviewId, account, accountName, manager, reviewedOn, reviewTrigger, tier, points as a decimal, changeSummary, rulesFired, checklist, reviewStatus, reviewCall, agreedAction, owner, dueDate, signedOffBy, directorNote, taskId). Import both into the project in Studio (Explorer → right-click Entities → Manage Entities).
2. **Asset** `AccountRisk_ProjectFolder` (text): this folder's full path on the robot's machine. A published job runs from the package folder, so it reads the playbook and writes briefs, boards and the dashboard where the asset says.
3. **Queue** `AccountReviews`.
4. **Robot:**
   - A machine template with 1 unattended slot, assigned to Shared.
   - Your user assigned to Shared **directly**, not only through a group; otherwise jobs stay Pending with "RobotNoCredentials".
   - Unattended turned on for your user, with the Windows account (`DOMAIN\user`).
   - The Robot on the PC connected to the machine: `UiRobot connect --url <orchestrator url> --key <machine key>`.
   - A user-mode Robot runs in the signed-in session, so the PC must be on and unlocked.
5. **Publish:** `uip rpa pack "<this folder>" "<out>" --package-version x.y.z`, then `uip rpa publish <nupkg>`. Create the processes with the entry points `RunQuarterlyReview.cs` (defaults `readScreens`, `toQueue` true), `ProcessAccountReview.xaml` and `RunComplaintWatch.cs` (`toQueue` true). After a new publish, run `uip or processes update-version <keys>`.
6. **Triggers:**
   - A queue trigger on `AccountReviews` for ProcessAccountReview: 1 item per job, at most 1 job, resume on the same machine.
   - A quarterly time trigger for QuarterlyReview.
   - A time trigger for ComplaintWatch, switched on only when someone may watch Chrome being driven. Time zones use Windows ids (`SE Asia Standard Time`).

**What a review job does** (one per queue item):
- **No answers from the account manager yet:** the questionnaire email, then the account is put back in the queue for later.
- **Cannot be scored** (for example not in the CRM): the queue item fails as a business exception, and a person takes it.
- **No action:** recorded in `register.json` only.
- **Needs a call:**
  - It writes the brief, sends the review email with the brief and books the call.
  - It creates a `ReviewRecord` ("Waiting for the review call") and closes the queue item.
  - It creates the Action Center task "Record the review outcome" and suspends.

**Recording the outcome:**
1. Open cloud.uipath.com → Action Center → **Inbox** (Overview only shows counts).
2. Open the task. If it sits under Unassigned, use Assign to me.
3. Tick what was done on the call, choose the agreed action, give an owner and a due date (yyyy-mm-dd) unless the action is "No action", sign off a retention case, and add notes and next steps (one per line).
4. Click **Record outcome**.

The job resumes on its own. If something is missing, a new task appears with "Please fix before recording" and your earlier answers kept. Otherwise the `ReviewRecord` is closed, the notes go on the board, and the dashboard is refreshed.

**Dashboard:** `output/account_risk/dashboard.html`, refreshed by the quarterly job and by every review job. `RunDashboard.cs` writes it by hand. It is read-only; decisions stay in Action Center.

**Rehearsing the whole chain:** start QuarterlyReview from Orchestrator (or `uip or jobs start <process key> --input-arguments '{"readScreens":true,"toQueue":true}'`) with a Chrome window open in the extension's profile and Studio closed. Don't touch the PC while it reads the screens (about 1 minute as a job, longer the first time if `report_signals.xlsx` lists annual reports to download). To start over:
- delete the `ReviewRecord` rows and the "Action Center" notes in `ReviewNote`
- terminate suspended `ProcessAccountReview` jobs and delete their Action Center tasks, so an old task cannot resume a job after the rehearsal reset
- delete `output/account_risk/register.json`
- delete the review call invites from both calendars

## 8. Troubleshooting

| Symptom | Cause and fix |
|---|---|
| `uip` is not recognized | The CLI folder is not on PATH, or the npm install is gone. Add the Studio `cli` folder for the session (section 1), or reinstall with `npm install -g @uipath/cli` and open a new terminal. |
| `ui` is not recognized | Typo. The command is `uip`. |
| `C:\Program is not recognized` | You ran `uip` from Git Bash. Use PowerShell. |
| `CodedWorkflow could not be found` | Wrong namespace. It must be `researchcopilot` (hyphen removed). If Studio still complains after a fix, close and reopen the project. |
| `Value cannot be null (path)` on run | Entry-point defaults are not applied from the CLI. The workflow already fills them in. |
| `.docx` looks like garbage in Studio | Studio opened it as text. Open it in Word instead. |
| New files not visible in Studio | Refresh the Explorer, or reopen the project. |
| Dashboard shows old data | It is rewritten at the end of each run. Rerun, then reload the page. |
| "type ... does not exist in the namespace researchcopilot" (validation or run) | Stale generated files in `.local\install`, usually after the CLI rebuilt while files were locked. Close Studio, delete `.local\install`, run `uip rpa build "<this folder>"`, then run the workflow with `--skip-build`. |
| `The process cannot access ...fieldwork_onepage.pdf` | The old PDF is open in a viewer. Close it and rerun. |
| `PLAN_INVALID ... is not a question in this survey` | The report read the wrong spec. Pass `approvedSpecPath` for the survey the plan belongs to (section 5). |
| "new opened tab not found" or "Browser terminated while waiting for new opened tab" | No Chrome window was open in the right profile, Chrome's profile picker took the tab, or Chrome was not restarted after a UiPath update. Quit Chrome fully (menu → Exit), reopen it in the extension's profile, run again. |
| `readScreens` seems ignored | Windows PowerShell dropped the value. Write it as `readScreens:=true` (with the colon). |
| `systems_read.json` says `"method": "cell by cell"` | Chrome refused the robot's read script, so it read each field separately: correct, just slower. |
| "ENT-xxxx_brief.pdf is open in another program" | The PDF is open in a viewer (Acrobat). Close it and run again; the other briefs were still written. |
| "…'s calendar is not shared with the robot's Google account" | Share the director's calendar with `.general` (table above), then open the share email in `.general` and add the calendar. |
| A job stays Pending: "This job can run only under an account with credentials defined" | Assign your user to the Shared folder directly (not only through a group), with unattended turned on and a Windows account set. |
| Emails show `<p>` tags | An old package. From 1.0.2 every robot email is sent as HTML. |
| Action Center Inbox says "No matching tasks found" | Press refresh (↻) or look under Unassigned. |
| A review job stays Suspended | It is waiting for its Action Center task; that is normal until the director records the outcome. |
| Calendar workflow fails on the connection | The Gmail connection in Integration Service needs re-authorising (Integration Service → Connections → the Gmail one → Edit → sign in as `.general`). |
