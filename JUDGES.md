# For judges: start here

> Written for the hackathon judges in November 2026. The video, the slides and the `output/` files it mentions were in the submission and are not in this repository.

**Keepwell** is a UiPath robot for B2B account renewals. Every quarter, and whenever a new complaint changes the picture, it reads the contract and complaint screens, asks the account manager what no system records, scores each account against the commercial team's own playbook, and gives the business unit director a one-page brief and a booked call. After the call, GenAI drafts the follow-up plan from the director's notes, and nothing goes out until the director signs it.

Entry: Chelsea Castro, individual. Theme: Human in the Lead.

## The three files

| File | What it is |
|---|---|
| `ChelseaCastro_Keepwell_Demo.mp4` (2:48) | The robot started from Orchestrator, running, and its results, with text narration |
| `ChelseaCastro_Keepwell_PitchDeck.pptx` (18 slides) | Problem, today's process, Keepwell's process, how it's built, impact. Speaker notes on every slide; slides 14–18 are an appendix, starting with a one-slide judge's map (slide 15) |
| `ChelseaCastro_Keepwell_SourceCode.zip` | This project. `TECHNICAL.md` covers tools, connections, how to run, sample input and output |

You don't need to run anything. The robot needs a UiPath tenant, Google connections and a desktop robot (TECHNICAL.md, "Where it runs").

## The video, minute by minute

| Time | What you see |
|---|---|
| 0:00 | The problem: one client, three places that each knew a warning sign |
| 0:19 | The payoff: 12 accounts in, 7 briefed calls out |
| 0:27 | **How it starts:** Orchestrator, Start job, QuarterlyReview (it also runs on a quarterly trigger, and on new complaints) |
| 0:39 | **Proof it ran:** the run of record in Orchestrator, job Successful, and the robot's own log of every account it read and scored |
| 0:45 | **The playbook gate:** a planted typo (9 days instead of 90) stops the run before anything is sent |
| 0:54 | **UI Automation:** the robot reads Arunika Accounts and Arunika Tickets on screen |
| 1:02 | The account manager's questionnaire |
| 1:14 | The director's email: every booked call, every brief attached |
| 1:20 | Pelita Niaga's one-page brief |
| 1:27 | The call booked in both calendars, with a Call notes doc |
| 1:31 | **Human in the lead:** call notes, the GenAI-drafted plan in Action Center, the director edits and signs, the follow-up email |
| 1:50 | The dashboard: every account and the reason for each flag |
| 2:13 | The review board: systems, account manager, director and next steps on one page |
| 2:32 | Back to the client: this time there's a plan |

Times are approximate (±1 s). Speed tags (2×, 4×) mark sped-up parts.

## Look at the real output without running anything

Open these in a browser, straight from the ZIP. They are what the robot produced in the run of record:

| File | What it shows |
|---|---|
| `output/account_risk/dashboard.html` | The director's dashboard. Click a company for its drawer; the "Playbook check" tab shows the caught typo |
| `output/account_risk/boards/ENT-2041_board.html` | Pelita Niaga's review board |
| `output/account_risk/briefs/ENT-2041_brief.pdf` | The one-page brief the director receives |
| `output/account_risk/links/account_review_ENT-2047_account-manager.html` | The account manager's questionnaire (click through; nothing is sent) |
| `output/account_risk/systems/crm.html`, `service_desk.html` | Arunika Accounts and Tickets, the stand-in systems the robot reads |
| `samples/account_risk/playbook.xlsx` | The commercial team's rules |

## Where each criterion is answered

| Criterion | Where to look |
|---|---|
| Relevance, the problem | Deck slides 2–3; video 0:00 |
| Automation logic | Deck slides 5–6; TECHNICAL.md "What the robot does" (19 steps); video 0:27–1:50 |
| Working prototype | Video 0:27 onward; the output files above; 37 coded tests (`Test*.cs`), all passing |
| Impact | Deck slides 4, 12 and 18. One run: 12 accounts read in 29.8 s, 7 calls briefed and booked. Money saved and clients kept are **not** claimed, because neither is measured (slide 17) |
| Human in the Lead | Deck slide 8; TECHNICAL.md "Human in the Lead". People write the rules, answer the questions, run the call and sign the plan. GenAI only drafts, code checks the draft, and the director's submit is the approval |
| Innovation | Deck slide 16: reads the screens people already use, asks what no system knows, tests the rules before they run, drafts with GenAI but signs with a person |

## Questions you might have

**Is the robot really running, or is this a mock-up?**
It runs. At 0:39 the video shows that job in Orchestrator, Successful, with the robot's own log lines. The video is the published package on a UiPath tenant: an Orchestrator job, a queue with one job per account, real Gmail and Google Calendar, a real Action Center task. Only the telco's two systems are stand-ins (next question).

**Why stand-in systems instead of a real CRM?**
No company's customer data can be used in a public hackathon. Arunika's Accounts and Tickets are local web pages with synthetic data, and the robot reads them on screen with UI Automation, exactly as it would read a real CRM's screens. It never reads their data file. Moving to real systems means pointing it at their screens, with read-only access.

**What did you measure?**
In the run of record (Orchestrator job #759066490, 18 Nov 2026): 12 accounts read on screen in 29.8 s, and 5 min 40 s from pressing Start (20:24:53) to the last of 7 calls booked with its brief sent (20:30:33). For contrast, the account manager we interviewed said that pulling one account's picture together today takes more than a week of calendar time, fitted around their other work. That is one person's estimate of elapsed time, not a measured effort, so time or money saved and clients kept are not claimed. The next step is a one-quarter pilot that measures prep time per call and which reviewed accounts renew (deck slide 17).

**Where is AI used, and what stops it from going wrong?**
In one place only: after the call, UiPath GenAI Activities draft the follow-up plan from the director's own notes. Code then checks every drafted field: the decision must be a valid option, an owner must be named in the notes, a date must be real and in the future, no discount appears unless the notes mention one, and the sign-off is never filled in. The director sees the notes word for word next to the draft, edits it, and submits; nothing is sent before that. Scoring is plain rules from the team's playbook, with no AI.

**Why not an autonomous agent?**
On purpose. The theme is Human in the Lead, and a renewal decision belongs to the director. The robot does the reading, scoring, briefing, booking and recording; people decide, and the AI only drafts.

**What if someone writes a wrong rule into the playbook?**
Before each run the robot scores 12 hand-worked test accounts with the playbook. If any lands in a different tier than the team expects, the run stops and nothing is sent. The video shows this with a planted typo (9 days instead of 90).

**What do people still do?**
The commercial team writes and owns the rules. The account manager answers a short questionnaire about the client. The director runs the call, writes the notes, edits the drafted plan and signs it. A person takes any account the robot can't read or score.

**Can I run it?**
It needs a UiPath tenant, Google connections and a robot on a Windows PC with Chrome; `TECHNICAL.md` lists every step ("Where it runs") and `MANUAL.md` the tenant setup. You don't need to run it to judge it: the output files above are the real results.

## What's real and what's demo

- **Real:** the published robot (package 1.0.16 on the tenant), Orchestrator jobs, the queue and triggers, UI Automation in Chrome, Gmail, Google Calendar, Docs and Drive through Integration Service, UiPath GenAI Activities, Action Center and Data Fabric. The run of record is Orchestrator job #759066490, 18 Nov 2026.
- **Demo:** the telco Arunika and its two systems are local stand-in pages with synthetic data, and every person and figure is invented. All customers in this copy are fictional; the hackathon version and its demo video used two real listed companies for two healthy accounts, quoted only from their own annual reports. The director and the account manager are played by two test Google accounts.
- **Limits** are listed plainly in `TECHNICAL.md` ("Honest limits") and on deck slide 17.
