# Keepwell: Account Risk Review

*Keep the accounts that keep you.*

B2B accounts churn because the warning signs sit in three places: Arunika Accounts, Arunika Tickets and the account manager's head. Nobody connects them until renewal. Keepwell is a UiPath robot that connects them every quarter, or the moment a complaint changes the picture, using the commercial team's own playbook, and hands the business unit director a one-page brief and a checklist for the review call with the account manager of every at-risk account. Built with UiPath for the Indosat Automation Hackathon 2026, theme **Human in the Lead**, on the engine of the Research Production Copilot (below). The UiPath project inside is still named `research-copilot`.

> **For judges:** start with `JUDGES.pdf` (or `JUDGES.md`; this README is also `README.pdf`) (the video minute by minute, files to open without running anything, where each criterion is answered). The entry is judged on its demo video (`ChelseaCastro_Keepwell_Demo.mp4`, 2:48). This README documents how it is built and what it needs; you don't need to run anything.
>
> **About the data:** the telco, **Arunika**, is fictional, and so are its workspace (Accounts and Tickets), people and figures. All twelve customers are fictional companies, and their billing, contracts, directors and revenue are invented and labelled "Demo data" on the dashboard. The hackathon version (November 2026) used two real listed companies for two healthy accounts, quoted from their own public annual reports; this copy replaces them with fictional ones.

**Results from the last full run** (Orchestrator job #759066490, package 1.0.15, 18 Nov 2026; the tenant now runs 1.0.16, which changes only the Action Center form's id):

| | |
|---|---|
| Accounts read from the Arunika Accounts and Arunika Tickets screens | 12 of 12, in 29.8 s |
| From Start to the last of 7 calls booked, briefs sent | 5 min 40 s (20:24:53 to 20:30:33 WIB) |
| Outcome | 3 retention cases, 4 check-in calls, 4 no action, 1 to a person |
| Billing in the 7 accounts that need a call | IDR 16.66 B a year (IDR 6.13 B in the retention cases) |
| Planted playbook typo (R1's 90 typed as 9) | caught before use, every run (test accounts A01, A04 and A12 land in the wrong tier) |
| Call notes to a drafted follow-up plan (GenAI, then checked in code) | draft ready in 26 s in the live check |
| Coded tests | 37 of 37 pass |

## What the robot does

1. **Checks the playbook before it is used.** The commercial team writes the rules in Excel (`samples/account_risk/playbook.xlsx`). The robot scores hand-written test accounts with it and blocks the change if any account lands in a different tier than the team expects. A planted typo (R1's "contract ends within 90 days" typed as 9) is caught this way.
2. **Asks each account manager** a short questionnaire about the client, built from a Word file (`account_review_qre.docx`) by the same engine as the surveys below. It branches by segment and uses values the robot fills in, which the manager never sees. On a lapsed contract it also asks why it hasn't been renewed, what has been done (pick any), and, if nothing yet, why (one thought per line). Answers are saved as response files.
3. **Reads the systems from their screens.** It searches every account on the Accounts page of Arunika's workspace and reads its card (billing, contract dates), then reads its tickets on the Tickets page, retrying when the portal answers 503. It reads the pages; it never reads their data files.
   - **Can read listed customers' annual reports.** For each listed customer on the `Sources` sheet of `report_signals.xlsx` (empty in this copy, because every customer is fictional), it opens the company's investor-relations page in Chrome, finds and downloads the annual report, reads its first 60 pages with UiPath's PDF activities and quotes growth sentences with their page numbers, using phrase rules in `samples/account_risk/report_signals.xlsx`. The quotes appear on the dashboard as context and never change the points. Reports are cached, so later runs skip the download.
4. **Scores each account** against the playbook: Retention case, Check-in call, No action, or Needs a person. Every point traces back to a named rule. An account it cannot read or score goes to a person, with the reason.
5. **Writes the director's one-page brief** (PDF, A4 landscape) for each account that needs a call: the tier and why now, the facts in one line (billing, contract end, complaints, what the customer buys), then four columns: the complaint history, what the account manager prepares before the call, a checklist for the call (the same lines the director ticks in the Action Center form) and the account manager's answers word for word. No points, no score; the robot never proposes a discount.
6. **Writes the review workbook** (`review_workbook.xlsx`): this quarter's scores next to last quarter's, what changed, and the billing at stake.
7. **Writes each outcome back into Arunika Accounts** and reads back what the CRM saved.
8. **Watches Arunika Tickets for new complaints** and queues a review only when the playbook says the complaint changes something.
9. **Books the review call where it fits.** It reads the account manager's and the director's Google calendars and books the first half hour free for both in the next 3 working days (9:00–17:00, never over lunch). It spaces the calls out: at most 2 a day for the director, at least 60 minutes apart, so a busy quarter becomes 2+2+2+1 calls over four days rather than 7 in a row. If there is none, because someone is out of office or fully booked, it emails both to pick a time and says why. The day before, it reads them again: if the call is gone from someone's calendar (deleted or declined) or anything now overlaps it, it emails the account manager what's wrong and the next free time. Nobody has to click accept or decline.
10. **Follows up when nothing has been done about a lapsed renewal.** The account manager's preparation list (and the brief's "Before the call") puts "phone the client" first; the robot books a 30-minute call hold in the account manager's calendar, reminds them after 3 days, and tells the director after a week, each step once, each noted on the board.
11. **Keeps a shared review board per account** (`boards/ENT-xxxx_board.html`): sticky notes in four columns, what the systems show (placed by the robot), the account manager's notes, the director's notes, and next steps (the playbook's suggestions, dashed until agreed). The notes live in the Data Fabric entity `ReviewNote`, so everyone adds to one list. They are read and written by the Data Service activities in `ReviewNotes.xaml`.

On the UiPath tenant, as published Orchestrator jobs (folder Shared):

12. **One queue item per account.** A quarterly time trigger starts the review: it reads the screens, scores everyone and puts each account in the `AccountReviews` queue, with the reason ("Quarterly review 2026-Q4", or "Complaint SD-xxxx" from the complaint watch). A queue trigger then starts one review job per account.
13. **Chases missing answers.** If the account manager hasn't answered, the job emails them the questionnaire page (the robot's figures already filled in) and puts the account back in the queue for two working days later. After two emails the director is told and a person takes it over.
14. **Sends the review.** Otherwise the job books the call and opens a record in the register (Data Fabric entity `ReviewRecord`). The director gets **one email per run** (the digest): every booked call with its time and a Join link, every brief (PDF) attached. A review that belongs to no open run, such as one started by a complaint, sends its own email with its brief. The account manager gets no brief: their invite lists what to prepare before the call.
15. **Gives every call a "Call notes" doc.** For each booked call the robot creates a Google Doc in its own Drive, shares it with the director, and links it in the invite and on the dashboard. The director types freely during or after the call.
16. **Drafts the follow-up plan from the notes.** The job suspends (no robot held) until 10 minutes after the call ends, reads the notes, and UiPath GenAI Activities (Content Generation, `DraftWithGenAI.xaml`) drafts the outcome form and a follow-up email. Code checks every drafted field before anyone sees it (`NotesDraft.cs`): the decision must be one of the form's options, an owner must be named in the notes, a date must be a real future date, no discount is drafted unless the notes mention one, and "Signed off by" is never filled in. GenAI never touches a score. With no notes, empty notes or a GenAI failure, the form arrives plain.
17. **Waits for the director in Action Center.** The form ("Record the review outcome") shows the notes word for word at the top, then the drafted plan: decision, next touchpoint and who goes, the date, what we promise the client, what we fix on our side, how we'll know it worked, the follow-up email, and the brief's checklist. Every field has plain-English help text and an example. The director edits anything and presses **Record outcome**: submitting is the approval. The job sleeps until then and **resumes by itself**. If something is missing (an owner, a due date, the director's sign-off on a retention case), the form comes back with the problem named in plain words and the earlier answers kept.
18. **Acts on the signed plan.** It sends the follow-up email to the account manager as signed, puts a "Client touchpoint (hold)" at 09:00 on the agreed date in the account manager's calendar (not for an email touchpoint or No action), closes the register record, puts the director's notes and the agreed steps on the board, and refreshes the dashboard.
19. **Shows it all on one read-only dashboard** (`dashboard.html`, light and dark): a one-sentence summary of the quarter, the priority accounts (filter by classification), a company register with a profile per company (director, level of contact, contract, three years of revenue), the review pipeline, the playbook check with the caught typo, and per account a record (the main reason, the next action, what the systems showed, what the account manager said, annual-report quotes for any listed customers, and the outcome after the call). The points per rule stay in the review workbook and the playbook flowchart.

Every page and email Keepwell writes (brief, board, questionnaire, emails, dashboard) uses one brand: Plus Jakarta Sans and Geist Mono, thread green `#1F8A5B`, and coral only for a retention case (tokens in `Brand.cs`). The Arunika workspace keeps its own plain intranet look on purpose: it plays the telco's own internal tool, where sales and support type things in, which Keepwell reads.

## Human in the Lead

| Stage | Robot | People |
|---|---|---|
| Rules | Tests every playbook change against the test accounts, blocks a bad one | The commercial team writes and owns the playbook |
| Judgement | Asks the questions, flags who hasn't answered yet | The account manager answers about their client |
| Scoring | Scores, explains every point, sends unclear accounts to a person | A person handles anything the robot could not read or score |
| The call | Writes the brief and checklist; proposes no offer | The account manager and the BU director decide in the review call |
| After the call | GenAI drafts the follow-up plan from the director's notes; code checks it; never signs | The director writes the notes, edits the draft and submits: submitting is the approval |
| Record | Waits in Action Center; checks the outcome is complete; sends the follow-up as signed; writes the register, the board and the CRM | The director records what was agreed, signs off a retention case |

## Where it runs

Everything runs on Windows, from **UiPath Studio** or from **PowerShell with the UiPath CLI** (`uip`). There is no separate installer, `.bat` or `.exe`; on the tenant, the published package runs from Orchestrator.

- **Studio:** open `project.json`, open the workflow, click Run file. This uses the workflow's default arguments, so the quarterly review scores on the systems' data file. Reading the screens is the CLI command below.
- **CLI:** use **Windows PowerShell**, not Git Bash. Windows PowerShell 5.1 strips JSON quotes, so pass arguments as `name=value`, and typed values as `name:=value` (for example `readScreens:=true`).
- **Robots that work on screens** (marked "desktop" below) need Google Chrome with the UiPath Browser Automation extension, "Allow access to file URLs" turned on for it, and a Chrome window already open in that profile before the run. Don't click in Chrome while they run.
- **Orchestrator (Shared folder):**
  - processes `AccountRisk.QuarterlyReview`, `AccountRisk.ProcessAccountReview` and `AccountRisk.ComplaintWatch`
  - queue `AccountReviews` with a queue trigger
  - a quarterly time trigger, and a complaint-watch time trigger (every 15 min on weekdays; off except for the demo)
  - asset `AccountRisk_ProjectFolder`, which tells a published job where this folder is
  - an unattended robot on this PC (machine `AccountRisk-PC`)
  - Action Center for the outcome form
  - Data Fabric entities `ReviewRecord` and `ReviewNote`
  - Setup in MANUAL section 7.
- **Integration Service connections** (all set up in this tenant; on another tenant, create your own and replace the ids):
  - **Gmail** (GSuite activities): email and Google Calendar, from the robot's Google account (`.general`, which also plays the account manager). The director's calendar (`.storage`) must be shared with that account ("See all event details"). MANUAL section 6.
  - **Google Docs** and **Google Drive**, the robot's account: the "Call notes" doc per call (connection ids in `CallNotes.cs`).
  - **UiPath GenAI Activities** (AI Trust Layer, uses AI units): drafting the follow-up plan (connection set on the activity in `DraftWithGenAI.xaml`).
  - The two Google addresses are set in `ReviewCalendar.cs` and `ReviewJobs.cs`; change them to your own accounts.
- **Demo switch:** the process argument `in_NotesWaitMinutes` on ProcessAccountReview. 0 (the default) waits until 10 minutes after the call ends; a number above 0 waits that many minutes after booking instead, so a demo needn't wait for the real call time.

| Workflow | Desktop? | What it does | Result | Time |
|---|---|---|---|---|
| `RunPlaybookCheck.cs` | no | Tests the playbook on the test accounts; draws it as a flowchart | `output/account_risk/playbook_check.json`, `playbook_flow.html` | seconds |
| `RunQuarterlyReview.cs` with `readScreens:=true` | yes | Reads all 12 accounts from the CRM and Arunika Tickets screens and any annual reports on the `Sources` sheet, scores them, writes the briefs, the workbook and the dashboard | `systems_read.json`, `annual_report_notes.json`, `briefs/`, `review_workbook.xlsx` | about 1 min (longer the first time if there are annual reports to download) |
| `RunAnnualReports.cs` | yes | Reads the annual reports on the `Sources` sheet alone; `fresh:=true` reads them again | `annual_report_notes.json`, `reports/` | seconds when cached, about 3 min fresh |
| `RunCrmWriteBack.cs` | yes | Writes each outcome into Arunika Accounts and reads it back | `crm_writeback.json` (with each step's time) | about 50 s |
| `RunComplaintWatch.cs` | yes | Checks today's complaints, re-scores the account, queues a review if the playbook says so | `complaint_watch.log`, `review_queue.json` | seconds |
| `RunAccountBrief.cs` | no | Writes the briefs alone (from the last screen reading if there is one) | `briefs/ENT-xxxx_brief.pdf` | seconds |
| `RunReviewBoard.cs` | no | Draws the review board for each account that needs a call, with the notes in Data Fabric (through `ReviewNotes.xaml`) | `boards/ENT-xxxx_board.html` | seconds |
| `RunNothingYetFollowUp.cs` | no (Google) | "Nothing yet" follow-up: call hold, reminder on day 3, director on day 7; `today=yyyy-mm-dd` to step through the days, `send:=true` to act | `followups.json`, board notes | seconds |
| `ScheduleReviewCall.cs` | no (Google) | Finds the first half hour free in both calendars in the next 3 working days; with `book:=true` sends the invite, or emails both to pick a time if nothing fits | `review_call.json` (booked), `review_call_plan.json` | seconds |
| `CheckReviewCall.cs` | no (Google) | The day before: looks for anything now overlapping the call; with `sendEmail:=true` emails the account manager | `review_call_check.json` | seconds |
| `ProcessAccountReview.xaml` | no (Orchestrator, Google, Action Center) | One account from the queue: chase, or brief + review email + call + register, then waits for the Action Center outcome | register record, board notes, dashboard | minutes to run, then waits for the director |
| `RunDashboard.cs` | no | Writes the read-only dashboard from the scores and the register (the jobs also do this by themselves) | `dashboard.html` | seconds |
| `ResetReviewCalls.cs` | no (Google) | Rehearsal reset: lists, and with `delete:=true` deletes, the review calls and holds the robot booked (nothing else in the calendars) | the list it found | seconds |
| `Test*.cs` | no | 37 coded tests (Studio Test Explorer → Run all) | pass or fail per check | a few minutes |

The demo, in order (paths relative to this folder):

```powershell
uip rpa run --file-path RunPlaybookCheck.cs --project-dir "<this folder>"
uip rpa run --file-path RunQuarterlyReview.cs --project-dir "<this folder>" --input-arguments readScreens:=true
uip rpa run --file-path RunCrmWriteBack.cs --project-dir "<this folder>"
# In Chrome, open output\account_risk\systems\service_desk.html and log a complaint for ENT-2051, then:
uip rpa run --file-path RunComplaintWatch.cs --project-dir "<this folder>"
```

To start the demo again: open the avatar menu (top right) on either Arunika page and choose "Reset demo data", then confirm, and delete `output/account_risk/complaints_seen.json` and `review_queue.json`.

## Sample data and expected results

All in `samples/account_risk/`, all fictional:

| File | What it is |
|---|---|
| `playbook.xlsx` | The commercial team's rules R1–R12: points, insight text, to-do, tiers. Optional column "Replaces To do of": when a rule fires, the listed rules' to-dos are left out (R11, lapsed contract, replaces R1 and R2), so one situation gives one action |
| `playbook_planted_error.xlsx` | The same playbook with R1's 90 typed as 9, which the check must catch |
| `test_accounts.xlsx` | 12 test accounts (A01–A12) with the tier the team expects, worked out by hand |
| `mock_systems.json` | The database behind the Arunika workspace: 12 business accounts and 40 tickets (16 of them complaints), as of 20 Nov 2026 |
| `account_review_qre.docx`, `responses/` | The account manager questionnaire and saved answers |
| `review_history.xlsx`, `client_list.xlsx`, `review_queue_demo.json` | Last quarter's review, the client list, this quarter's queue |
| `report_signals.xlsx` | The annual-report phrase rules: which investor-relations pages to open, and the growth (Opportunity) and caution (Watch) phrases to quote |

Expected quarterly result: **3 retention cases, 4 check-in calls, 4 no action, 1 for a person** (ENT-2048, not in the CRM and no answer yet), and **IDR 16.66 B a year of billing in the 7 accounts that need a call**. A complaint logged for ENT-2051 in the browser is counted on the next run (40 → 55 points, still a check-in call).

## Account Risk Review files

| File | Purpose |
|---|---|
| `AccountRisk.cs` | Reads the playbook, scores an account, explains every point |
| `ReviewAnswers.cs` | Maps the account manager's saved answers to playbook signals |
| `SystemsScreens.cs`, `ScreenRobot.cs` | Read the CRM and Arunika Tickets screens; shared screen steps with timing |
| `AnnualReportFetch.cs`, `AnnualReports.cs`, `PdfText.cs`, `RunAnnualReports.cs` | Find and download the annual reports on the investor-relations pages, read them with the PDF activities, match the phrase rules |
| `MockSystems.cs`, `MockSystemsTemplate.cs` | The Arunika workspace (Accounts and Tickets pages) as local pages |
| `AccountBrief.cs`, `RunAccountBrief.cs` | The one-page brief; assembles each account's inputs |
| `ReviewWorkbook.cs`, `ReviewHistory.cs`, `Xlsx.cs` | The review workbook and last quarter's comparison |
| `CrmWriteBack.cs`, `ComplaintTrigger.cs`, `ComplaintWatch.cs`, `ReviewRegister.cs` | Write-back entries, the complaint rule, the watcher, the register record |
| `PlaybookChart.cs` | The playbook flowchart |
| `CallSlots.cs`, `ReviewCalendar.cs`, `ScheduleReviewCall.cs`, `CheckReviewCall.cs` | Free-slot and clash logic; Google Calendar and Gmail through the connection; booking and the day-before check |
| `ReviewBoard.cs`, `RunReviewBoard.cs`, `BoardStore.cs`, `ReviewNotes.xaml` | The shared review board: notes, columns, drawing; the note list in Data Fabric (Query and Create Multiple Entity Records) |
| `RunNothingYetFollowUp.cs` | The "nothing yet" follow-up on a lapsed renewal |
| `ProcessAccountReview.xaml`, `PrepareAccountReview.cs`, `RecordReviewOutcome.cs`, `ReviewJobs.cs` | The Orchestrator review job: queue item, chase, review email, register, Action Center form and wait, outcome |
| `ReviewDigest.cs` | The director's one email per run, with every brief attached |
| `CallNotes.cs`, `DraftOutcome.cs`, `NotesDraft.cs`, `DraftWithGenAI.xaml` | The "Call notes" Google Doc; reading it after the call; the GenAI draft and the code checks on it |
| `ResetReviewCalls.cs` | Deletes the robot's own review calls and holds, for a rehearsal reset |
| `RiskDashboard.cs`, `RunDashboard.cs` | The read-only dashboard |
| `Brand.cs`, `EmailLayout.cs`, `PreviewEmails.cs` | Keepwell's fonts, colours and components; the shared email layout; email previews that send nothing |

## Honest limits

- The Arunika Accounts and Tickets are local stand-in pages with synthetic data, built so the robot works on real screens without access to real systems. The times above include their simulated answer delay (0.7 s a search, 0.5 s a save).
- The unattended robot is this PC, in user mode (the Community tenant has one unattended licence): jobs run only while the PC is on and unlocked.
- The register and the board's notes are written with the Data Service activities; the board also keeps a local copy, so it still draws offline.
- GenAI is used in one place only: drafting the follow-up plan from the director's call notes. The draft is checked in code, and the director edits and submits it; GenAI never scores, signs or sends anything by itself.
- The annual-report step uses rules, not AI: phrase lists in `report_signals.xlsx`, English sentences only, at most 2 quotes per phrase, and a growth sentence is never quoted when it also reports a setback. The same step could call UiPath's GenAI Activities through the AI Trust Layer; that is not built.
- The director in Action Center is played by the project's own UiPath account. The account manager's and director's mailboxes and calendars are two test Gmail accounts.
- The playbook's weights are placeholders, not a validated churn model; the commercial team sets them.

---

## The engine underneath: Research Production Copilot

Turns a questionnaire (QRE) written in Word into a tested, working survey, with a researcher approving every important decision. Built with UiPath for the Indosat Automation Hackathon, theme **Human in the Lead**.

### The problem

In market research, turning a QRE into a programmed survey is slow and manual: someone interprets the instructions, configures questions and skip logic, then tests by hand that every route behaves correctly. This project automates the interpretation, the testing and the fieldwork readout, and leaves the decisions to the researcher.

### What the robot does

1. **Reads** a Word QRE and extracts questions, answer options, grids, validation rules and routing into a neutral survey spec (JSON).
2. **Flags** anything it cannot read with certainty (ambiguous routing, malformed lines, unsupported constructs) instead of guessing.
3. **Waits for the researcher** to approve the spec and resolve every flag (review gate).
4. **Tests** the approved spec with deterministic code against expected behaviour written by hand from the QRE (route and validation cases).
5. **Proves the tests work** by seeding a known routing defect and confirming exactly the right cases fail.
6. **Generates the respondent survey** (`survey.html`): one question at a time, validation and skip logic, no server and no external requests. At the end, the respondent's answers download as a JSON file.
7. **Answers that survey in Chrome** with a UI Automation robot, replaying every route and validation case, so "tested" also means tested in a real browser.
8. **Holds at a launch gate.** Nothing is marked launch-ready until the researcher authorises it.
9. **Saves responses** to a Data Fabric entity, one row per answer (optional; needs your own tenant, see below).
10. **Reports on fieldwork:** counts completes against a fieldwork plan with quotas; below a 25% gate it says "not yet"; above it, it writes a full markdown readout and a stat menu, and once the researcher picks up to 5 numbers, a one-page PDF.

The survey engine uses no AI or LLM. Parsing is rule-based and every check is plain code, so results are repeatable.

### Human in the Lead

| Stage | Robot | Researcher |
|---|---|---|
| Interpret QRE | Extracts structure, flags what it cannot read | Resolves every flag |
| Review | Blocks until approval is on file | Approves the spec |
| Test | Runs code and browser tests, reports failures | Reviews results |
| Launch | Reports readiness only | Authorises launch |
| Fieldwork | Counts completes, computes a menu of numbers | Sets the plan and gate, picks the numbers for the report |

### Tools and technology

- UiPath Studio 2026.10 (Community licence), Windows project, C# coded workflows plus three XAML workflows (`SaveResponses.xaml`, `ProcessAccountReview.xaml`, `ReviewNotes.xaml`)
- UiPath activity packages (versions pinned in `project.json`): System, UI Automation, Testing, Data Service, Excel, GSuite (Gmail, Google Calendar, Google Docs, Google Drive), Mail, Persistence (Action Center), Form activities (the Action Center form), Integration Service (GenAI Activities), PDF (pinned at 3.25.3: 4.x clashes with the Testing package's PDF licence)
- UiPath Orchestrator (queue, triggers, assets, unattended robot), Action Center, Integration Service (Gmail, Google Docs, Google Drive, UiPath GenAI Activities), Data Fabric
- UiPath Data Fabric (optional, for saving responses)
- Google Chrome: the UI robot drives it, and the one-page report is printed to PDF with headless Chrome
- No external AI service, no API keys, no passwords. Keepwell's only AI is UiPath GenAI Activities through the AI Trust Layer (the follow-up draft); the survey engine uses none

### Requirements and connections

| Needed for | What |
|---|---|
| Everything | Windows; UiPath Studio Desktop 2026.10 or newer (Community is enough), or the UiPath CLI (`uip`) |
| Survey robot (`RunSurveyRobot.cs`) | Google Chrome with the **UiPath Browser Automation** extension, and **"Allow access to file URLs"** turned on for it (`chrome://extensions` → Details). The survey is a local file, and the extension cannot see local files without this. |
| One-page PDF | Google Chrome (or Edge) installed. Without it, the HTML version of the report is still written. |
| Saving responses (`SaveResponses.xaml`) | A Data Fabric entity named `SurveyResponse` with five Text fields: `responseId`, `surveyId`, `questionId`, `answer`, `outcome`, imported into the project (Studio: Entities → Manage Entities). Optional: every other step works without it. |

### How to run

All workflows run from Studio (open `project.json`, open the file, Run file) or from PowerShell with the CLI:

```powershell
uip rpa run --file-path RunPipeline.cs --project-dir "<path to this folder>"
```

1. **Pipeline** (`RunPipeline.cs`): parse, review gate, tests, survey generation, launch gate. With no arguments it uses the 10-question sample. Open `output/dashboard.html` afterwards.
2. **Tests:** Studio → Test Explorer → Run all. 37 coded tests, covering both the survey engine and the Account Risk Review.
3. **Survey robot** (`RunSurveyRobot.cs`): first open a Chrome window (in a profile that has the extension set up as above), then run:
   ```powershell
   uip rpa debug start --file-path RunSurveyRobot.cs --project-dir "<path>" --input-arguments-file "<path>\samples\csat\robot_args.json"
   ```
   Don't click in the survey tab while it runs. The 37-question sample takes about an hour; `samples/csat_full/robot_args.json` runs the 107-question sample (about 50 minutes). Results: `ui_test_results.json` and the dashboard in the sample's output folder.
4. **Fieldwork report:** `GenerateDemoResponses.cs` writes synthetic respondents, then `RunFieldworkReport.cs` writes the readout and, once stats are picked in `samples/csat_full/selected_stats.json`, the one-page PDF. Arguments: see `MANUAL.md`, section 5.
5. **Saving responses** (optional): `SaveResponses.xaml` with `in_InboxDir` pointing at a folder of downloaded response files.

`MANUAL.md` covers the statuses, how to approve as the researcher, how to write your own QRE, and troubleshooting.

### Sample input and output

| Sample | Input (`samples/`) | What it shows | Expected result |
|---|---|---|---|
| Telco, 10 questions | `sample_qre.docx`, `expected_behaviour.json`, `approval.json` | The core pipeline, both gates, the seeded defect | 10 parsed, 2 flagged, 15 of 15 cases pass, defect caught by exactly R5 and R6, status `AWAITING_LAUNCH_APPROVAL` |
| CSAT, 37 questions | `csat/` | Screener plus main questionnaire in one file | 31 of 31 cases pass; browser robot 31 of 31 |
| CSAT v4, 107 questions | `csat_full/` (plus `fieldwork_plan.json`, `selected_stats.json`) | Grids, piping, quotas, fieldwork report, NPS | All route and validation cases pass in code; browser robot: see below |
| Brand funnel, 4 questions | `funnel/` | Drop-off at every gate (aware, considered, tried, used) | 5 of 5 route cases pass |

Browser robot on the 107-question sample: 54 of 56 on its first run (11 Nov 2026). The two failures were the robot trying to click options the page correctly does not have (a 6 on a 5-point grid, a fourth row on a 3-row grid); the robot was fixed and those cases re-checked: pass.

Output (per sample's output folder): `spec_draft.json`, `spec_approved.json`, `report.json`, `dashboard.html`, `survey.html`, `ui_test_results.json`; fieldwork: `output/fieldwork/fieldwork_readout.md`, `stat_menu.md`, `fieldwork_onepage.pdf`. All response data in this project is synthetic and marked as such.

### Project layout

| File | Purpose |
|---|---|
| `RunPipeline.cs` | Main workflow: runs the pipeline stages in order |
| `QreParser.cs` | Reads the Word file and builds the spec |
| `SurveyEngine.cs` | Evaluates routing and validation |
| `SurveyTester.cs` | Runs expected behaviour, applies the seeded defect |
| `PipelineSteps.cs` | Review gate and shared helpers |
| `SurveyGenerator.cs`, `SurveyTemplate.cs` | Write the respondent survey page |
| `RunSurveyRobot.cs` | UI Automation robot that answers the survey in Chrome |
| `SaveResponses.xaml`, `ReadResponses.cs`, `ResponseFiles.cs`, `ArchiveResponses.cs` | Save downloaded responses to Data Fabric |
| `Fieldwork.cs`, `FieldworkModels.cs`, `SyntheticRespondents.cs` | Fieldwork plan checks, quotas, gate, readout, PDF |
| `GenerateDemoResponses.cs`, `RunFieldworkReport.cs` | Fieldwork workflows |
| `DashboardTemplate.cs` | HTML for the dashboard |
| `Test*.cs` | 37 coded test cases (both parts) |
| `samples/` | Sample questionnaires, expected behaviour, approvals, fieldwork plan |

### Scope and honest limits

- Question types: numeric, single choice, multiple choice, open text, and grids with listed rows and one shared scale. Anything else is flagged, not guessed.
- Logic: go to, terminate, end, and conditions joined by a single AND or OR. Concept-test rotation (monadic or sequential exposure) is not supported.
- The review and launch gates read `approval.json`; the fieldwork plan and stat picks are files too. In a fuller build these become Action Center tasks.
- The survey runs as a local page; responses reach Data Fabric through the Download button and the saving robot, not directly from the page, so no credential is ever stored in the page.
- The dashboard is a snapshot written at the end of each run, not a live view.
- Fieldwork data here is synthetic. Results are unweighted.
- Recruitment, panel management and integration with commercial survey platforms are out of scope and are not claimed.
- This prototype makes no time-saving claim until it is measured against a manual run.
