# Keepwell

*Keep the accounts that keep you.*

Business customers often leave after warning signs nobody put together: a contract about to end, repeated complaints, a worried account manager. Keepwell is a robot that checks those signs every quarter, flags the accounts at risk, and gives the director a one-page brief before the review call. People make every decision.

It was built with UiPath for the Indosat Automation Hackathon 2026, under the theme "Human in the Lead". It's a finished prototype and isn't running now. The telco in it, Arunika, is made up, and so are its customers, people and figures.

![The Keepwell dashboard: upcoming review calls at the top, then the accounts most at risk, with the reason for each](images/dashboard.png)

## How it works

1. **It checks the rules first.** The commercial team keeps its own rules for spotting risk in an Excel file. Before each review, the robot tries them on 12 example accounts with known answers. If one comes out wrong, it stops.
2. **It gathers the warning signs.** It reads contracts and complaints from the telco's screens, the way a person would, and asks each account manager a few questions about the client.
3. **It sorts the accounts.** Each one is marked as a retention case (most at risk), a check-in call or no action, with the reasons. If the robot can't read or score an account, it passes it to a person.
4. **It prepares the call.** The director gets a one-page brief, and the robot books a time that is free in both calendars.
5. **It follows up.** After the call, AI drafts a plan from the director's notes. Nothing is sent until the director has edited and signed it.

A new complaint can also start a review between quarters.

**The brief the director reads before the call:**

![One-page brief for a made-up client: complaint history, what to prepare, what to ask in the call, and the account manager's own words](images/brief.png)

**The review board, where everyone's notes on the account end up:**

![Review board with four columns: what the systems show, the account manager's notes, the director's notes, and next steps](images/review-board.png)

## What happened in a full run

On 18 November 2026, with the sample data:

| | |
|---|---|
| Accounts read from the screens | 12 of 12, in 29.8 seconds |
| From pressing Start to the last call booked | 5 minutes 40 seconds |
| Result | 3 retention cases, 4 check-in calls, 4 with no action, 1 passed to a person |
| Yearly billing in the 7 accounts that needed a call | IDR 16.66 billion |
| Rule with a planted mistake (9 days instead of 90) | Caught before it was used |
| Automated tests | 37 of 37 passed |

After that run, two customers were replaced with made-up ones in this copy. The tests haven't been run again since.

## Who does what

| | The robot | People |
|---|---|---|
| **Rules** | Tests them before every review | The commercial team writes them |
| **Client knowledge** | Asks the questions | The account manager answers |
| **Risk** | Scores each account and shows why | Someone handles any account it can't score |
| **The call** | Writes the brief and books the time | The director and account manager decide what to do |
| **Follow-up** | Drafts the plan and checks it for gaps | The director edits it and signs |

AI is used only to draft that follow-up plan. The risk scores come from the team's rules.

## Limits

- The robot reads stand-in pages with made-up data, not a real telco's systems.
- The points behind each rule are placeholders. They haven't been tested against customers who really left.
- Time saved, money saved and customers kept haven't been measured, so none are claimed.
- Running it again needs a UiPath account, Google connections and a Windows PC.

## Look inside

- [TECHNICAL.md](TECHNICAL.md): every step in detail, how to run it, what each file does, and the survey tool it's built on
- [MANUAL.md](MANUAL.md): setup and troubleshooting
- [JUDGES.md](JUDGES.md): the guide written for the hackathon judges
- [samples/account_risk](samples/account_risk): the rules, example accounts and sample data

**Built with:** UiPath (Studio, Orchestrator, Action Center, Data Fabric, GenAI Activities), C#, Google Calendar, Gmail and Google Docs.
