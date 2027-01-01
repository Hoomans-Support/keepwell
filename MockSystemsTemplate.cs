namespace researchcopilot
{
    // HTML for the fictional telco Arunika's internal workspace: the thin tool its sales and support staff type into
    // (not their main CRM, and deliberately not Keepwell; see REMINDER.md "Arunika workspace", decided 16 Nov).
    // Two pages that share one shell: Accounts (crm.html, the Sales Ops workspace) and Tickets (service_desk.html, the
    // Support workspace). The avatar button in the top bar (#who-btn) opens a menu that switches between them.
    // Each page is one self-contained file with its data embedded; the robot types into the search box and reads what appears.
    // Redesigned 16 Nov from the 15 Nov SaaS-style portal into a plain intranet tool (Instrument Sans, navy bar, dense tables, own favicon);
    // 16 Nov later: rounded boxes, role menu instead of tabs, read-only review result with "Edit review", (i) tips instead of lead text.
    // Everything the robot and the tests touch keeps its id, tag, exact text and data- attributes:
    //   Accounts:      FORM#search-form, INPUT#account-search, BUTTON#search-btn (round search icon, aria-label "Search"), SECTION#result[data-state=loading|found|not-found]
    //                  ARTICLE#account-card[data-account] with H2#crm-company, DD#crm-segment, #crm-products, #crm-billing,
    //                  #crm-contract-start, #crm-contract-end, SPAN#crm-contract-status, DD#crm-am; or DIV#not-found[data-account]
    //   Tickets:       FORM#search-form, INPUT#ticket-search, BUTTON#ticket-search-btn (round search icon), SECTION#ticket-results[data-state=loading|done|error][data-account]
    //                  DIV#portal-error[data-code] when the portal is busy (retry), P#ticket-count[data-count]
    //                  rows #ticket-row-N with TD#t-N-id, TD#t-N-opened, TD#t-N-category, SPAN#t-N-subject, SPAN#t-N-status,
    //                  TD#t-N-resolved (the resolved date; empty while open), DIV#t-N-resolution (only when there is resolution text),
    //                  TD#t-N-handler (who in Support handled it; shown for people, the robot does not read it).
    //                  Open tickets have a "Resolve" button (.rs-btn[data-ticket]) that opens DIALOG#resolve-dialog: TEXTAREA#rs-text,
    //                  INPUT#rs-date (default the as-of date), BUTTON#rs-save, BUTTON#rs-cancel, P#rs-error. Kept in the browser (sd-resolved).
    //   Account review panel (under a found account; the robot writes the review outcome here):
    //                  #review-panel[data-account], P#rv-last[data-quarter][data-status][data-call-by] (the saved result, shown read-only),
    //                  BUTTON#rv-edit opens the form (only opens it; BUTTON#rv-cancel closes it; a successful save closes it),
    //                  then INPUT#rv-quarter, radios #rv-status-retention-case / -check-in-call / -no-action / -needs-a-person,
    //                  TEXTAREA#rv-next-step, INPUT#rv-call-by (yyyy-mm-dd or empty), INPUT#rv-brief, BUTTON#rv-save,
    //                  P#rv-result[data-state=idle|saving|saved|error] (outside the form, stays visible after save).
    //                  Saved in the browser (localStorage), per account.
    //   Tickets, log a complaint (right-hand column): FORM#log-form, #log-account, #log-subject, #log-submit,
    //                  P#log-result[data-state=logged|error][data-ticket] (a new Open complaint dated the as-of day, kept in the
    //                  browser and shown in every search). Complaints logged today: BUTTON#recent-btn,
    //                  SECTION#recent[data-state=loading|done][data-count], rows TD#r-N-id, TD#r-N-account, TD#r-N-subject.
    //   Both pages: BUTTON#reset-demo ("Reset demo data", in the avatar menu) asks first in DIALOG#reset-dialog (BUTTON#reset-cancel,
    //                  BUTTON#reset-confirm "Reset"), then clears what either page saved in this browser (crm-review:*, sd-*);
    //                  SPAN#as-of in the header shows the systems' date (must stay visible: the robot reads its text).
    //   Window titles are "Arunika Accounts (demo)" and "Arunika Tickets (demo)" (the robot's window selectors use them).
    // Dates are shown as "10 Jan 2027". Opening the page with #ENT-2041 in the URL (or changing the hash) searches straight away.
    // Light and dark themes (sun/moon button, else the system decides). Navy and Instrument Sans keep it visibly apart from Keepwell.
    public static class MockSystemsTemplate
    {
        public const string AccountsTitle = "Arunika Accounts (demo)";
        public const string TicketsTitle = "Arunika Tickets (demo)";

        const string Shared = """
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<link rel="icon" type="image/svg+xml" href="data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 44 44'%3E%3Crect width='44' height='44' rx='11' fill='%231d2b45'/%3E%3Cpath d='M15 29a7 7 0 0 1 14 0z' fill='%23ffffff'/%3E%3Cpath d='M22 18v-5M29.8 21.2l3.2-3.2M14.2 21.2L11 18M33 26.5h4M7 26.5h4' stroke='%23ffffff' stroke-width='3' stroke-linecap='round'/%3E%3Crect x='6' y='31.5' width='32' height='3' rx='1.5' fill='%23ffffff'/%3E%3C/svg%3E">
<script>try{var t=localStorage.getItem('aw-theme');if(t==='dark'||t==='light')document.documentElement.setAttribute('data-theme',t)}catch(e){}</script>
<link rel="preconnect" href="https://fonts.googleapis.com"><link rel="preconnect" href="https://fonts.gstatic.com" crossorigin>
<link href="https://fonts.googleapis.com/css2?family=Instrument+Sans:wght@400;500;600;700&family=IBM+Plex+Mono:wght@400;500&display=swap" rel="stylesheet">
<style>
  /* Arunika workspace. Type: Instrument Sans + IBM Plex Mono, the pair from the unused "threadline" brand direction
     (a sober, plain pairing that is not Keepwell's Plus Jakarta Sans; falls back to system fonts offline).
     Light and dark: without a saved choice the system decides. Status colours are text on pale fills, all AA.
     One spacing scale (4, 8, 12, 16, 24, 32) and two radii (8px boxes and menus, 6px controls). */
  :root { --ink: #1b2130; --muted: #4f5868; --line: #cfd5de; --line2: #e3e7ed; --head: #eef1f5; --zebra: #f7f8fa; --page: #f3f4f6; --card: #ffffff; --field: #8a93a1;
          --navy: #1d2b45; --act: #285a8c; --btn: #285a8c; --btn2: #1f4a75; --act-bg: #e8eff7;
          --good: #1e6b3a; --good-bg: #e5f2ea; --warn: #8a4f00; --warn-bg: #fbf0dc; --bad: #a12a1c; --bad-bg: #fbe9e6;
          --shadow: 0 6px 20px rgba(20, 30, 50, .14);
          --s1: 4px; --s2: 8px; --s3: 12px; --s4: 16px; --s5: 24px; --s6: 32px; --r-box: 8px; --r-ctl: 6px;
          color-scheme: light; }
  @media (prefers-color-scheme: dark) { :root:not([data-theme=light]) {
          --ink: #e7eaf0; --muted: #a6aebb; --line: #363d48; --line2: #2a3038; --head: #1f242c; --zebra: #1a1e25; --page: #101318; --card: #161a20; --field: #6b7482;
          --navy: #2a3d63; --act: #8dbbec; --btn: #2f6aa6; --btn2: #3a78b8; --act-bg: #1c2a3b;
          --good: #7fd6a1; --good-bg: #16331f; --warn: #f2bd6b; --warn-bg: #3a2b12; --bad: #f4a093; --bad-bg: #41201b;
          --shadow: 0 6px 20px rgba(0, 0, 0, .5); color-scheme: dark; } }
  :root[data-theme=dark] {
          --ink: #e7eaf0; --muted: #a6aebb; --line: #363d48; --line2: #2a3038; --head: #1f242c; --zebra: #1a1e25; --page: #101318; --card: #161a20; --field: #6b7482;
          --navy: #2a3d63; --act: #8dbbec; --btn: #2f6aa6; --btn2: #3a78b8; --act-bg: #1c2a3b;
          --good: #7fd6a1; --good-bg: #16331f; --warn: #f2bd6b; --warn-bg: #3a2b12; --bad: #f4a093; --bad-bg: #41201b;
          --shadow: 0 6px 20px rgba(0, 0, 0, .5); color-scheme: dark; }
  * { box-sizing: border-box; }
  html, body { margin: 0; }
  body { font: 14px/1.45 "Instrument Sans", "Segoe UI", system-ui, -apple-system, sans-serif; color: var(--ink); background: var(--page); }
  button, input, textarea { font: inherit; color: inherit; }
  a { color: var(--act); }
  :focus-visible { outline: 2px solid var(--act); outline-offset: 2px; }
  .sr { position: absolute; width: 1px; height: 1px; overflow: hidden; clip: rect(0 0 0 0); white-space: nowrap; }
  [hidden] { display: none !important; }

  /* Top bar: mark and name left; date, theme and the person (a role switcher) right */
  .bar { position: sticky; top: 0; z-index: 5; background: var(--card); border-bottom: 1px solid var(--line); }
  .bar .in { max-width: 1240px; margin: 0 auto; padding: 0 20px; display: flex; align-items: center; gap: var(--s4); min-height: 60px; }
  .word { display: flex; align-items: center; gap: 10px; font-weight: 600; font-size: 19px; letter-spacing: -.02em; color: var(--ink); }
  .word svg { flex: none; }
  .bar-r { margin-left: auto; display: flex; align-items: center; gap: var(--s2); }
  .asof { font-size: 12.5px; color: var(--muted); white-space: nowrap; margin-right: var(--s1); }
  .asof span { color: var(--ink); }
  .icon-btn { width: 44px; height: 44px; display: grid; place-items: center; border-radius: 50%; border: 0; background: none; color: var(--muted); cursor: pointer; }
  .icon-btn:hover { background: var(--head); color: var(--ink); }
  .who { position: relative; }
  #who-btn { width: 44px; height: 44px; display: grid; place-items: center; padding: 0; border: 0; border-radius: 50%; background: none; cursor: pointer; }
  .avatar { width: 36px; height: 36px; border-radius: 50%; display: grid; place-items: center; background: var(--navy); color: #fff; font-weight: 600; font-size: 13px; letter-spacing: .02em; user-select: none; }
  #who-btn:hover .avatar, #who-btn[aria-expanded=true] .avatar { box-shadow: 0 0 0 3px var(--line); }
  .menu { position: absolute; right: 0; top: calc(100% + var(--s1)); z-index: 10; width: 240px; padding: var(--s1); background: var(--card); border: 1px solid var(--line); border-radius: var(--r-box); box-shadow: var(--shadow); }
  .menu .mh { display: block; margin: 0; padding: var(--s2) var(--s3) var(--s1); font-size: 12.5px; color: var(--muted); }
  .menu a { display: flex; align-items: center; gap: var(--s3); min-height: 48px; padding: var(--s1) var(--s3); border-radius: var(--r-ctl); color: var(--ink); text-decoration: none; }
  .menu a:hover { background: var(--head); }
  .menu a:focus-visible { outline-offset: -2px; background: var(--head); }
  .menu a .avatar { width: 30px; height: 30px; font-size: 12px; flex: none; }
  .menu a span.t { display: flex; flex-direction: column; line-height: 1.25; flex: 1; }
  .menu a small { color: var(--muted); font-size: 12.5px; }
  .menu a[aria-current=page] { font-weight: 600; }
  .menu a .tick { color: var(--act); flex: none; }
  .menu a:not([aria-current=page]) .tick { visibility: hidden; }
  .menu hr { margin: var(--s1) 0; border: 0; border-top: 1px solid var(--line2); }
  .menu button { display: flex; align-items: center; gap: var(--s3); width: 100%; min-height: 44px; padding: var(--s1) var(--s3); border: 0; border-radius: var(--r-ctl); background: none; color: var(--ink); text-align: left; cursor: pointer; }
  .menu button:hover { background: var(--head); }
  .menu button:focus-visible { outline-offset: -2px; background: var(--head); }
  .menu button .ic { width: 30px; display: grid; place-items: center; color: var(--muted); flex: none; }

  /* Dialogs (resolve a ticket, confirm a reset) */
  dialog { width: min(440px, calc(100vw - 32px)); max-width: none; padding: 0; border: 1px solid var(--line); border-radius: var(--r-box); background: var(--card); color: var(--ink); box-shadow: var(--shadow); }
  dialog::backdrop { background: rgba(10, 14, 22, .5); }
  dialog h2 { margin: 0; padding: var(--s3) var(--s4); font-size: 16px; font-weight: 600; border-bottom: 1px solid var(--line2); }
  dialog .body { padding: var(--s4); display: flex; flex-direction: column; gap: var(--s3); }
  dialog .body p { margin: 0; }
  dialog label { display: block; font-weight: 600; margin-bottom: var(--s1); }
  dialog input { width: 100%; }
  dialog .actions { justify-content: flex-end; padding: var(--s3) var(--s4); border-top: 1px solid var(--line2); }
  #rs-error:empty { display: none; }
  .muted { color: var(--muted); }

  main { max-width: 1240px; margin: 0 auto; padding: var(--s5) 20px 0; }
  .title { display: flex; align-items: center; gap: var(--s1); margin: 0 0 var(--s4); }
  h1 { margin: 0; font-size: 22px; font-weight: 600; letter-spacing: -.01em; }

  /* (i) tips: a small circled i with a 36px hit area; the tip shows on hover, focus or tap */
  .tip { position: relative; display: inline-flex; }
  .info { width: 36px; height: 36px; display: grid; place-items: center; padding: 0; border: 0; border-radius: 50%; background: none; color: var(--muted); cursor: pointer; flex: none; }
  .info span { width: 17px; height: 17px; display: grid; place-items: center; border: 1.5px solid currentColor; border-radius: 50%; font: 600 11px/1 "Instrument Sans", "Segoe UI", sans-serif; }
  .info:hover { color: var(--ink); }
  .tipbox { position: absolute; left: 0; top: calc(100% + 2px); z-index: 20; width: 280px; max-width: calc(100vw - 32px); padding: var(--s2) var(--s3); background: var(--card); color: var(--ink);
            border: 1px solid var(--line); border-radius: var(--r-box); box-shadow: var(--shadow); font-size: 13px; font-weight: 400; line-height: 1.45; letter-spacing: 0; text-transform: none; white-space: normal; }

  /* Boxes, forms, buttons */
  .box { background: var(--card); border: 1px solid var(--line); border-radius: var(--r-box); }
  .box + .box { margin-top: var(--s4); }
  .boxhead { display: flex; align-items: center; gap: var(--s1); min-height: 44px; padding: 0 var(--s2) 0 var(--s3); background: var(--head); border-bottom: 1px solid var(--line); border-radius: 7px 7px 0 0; }
  .boxhead h2, .boxhead h3 { margin: 0; font-size: 14px; font-weight: 600; }
  .boxhead .push { margin-left: auto; }
  .box .pad { padding: var(--s3); }
  form.find { display: flex; flex-wrap: wrap; align-items: center; gap: var(--s2) var(--s3); padding: var(--s3); margin: 0; }
  .sfield { position: relative; flex: 1 1 260px; min-width: 0; }
  form.find .sfield input { width: 100%; height: 44px; padding: 0 50px 0 12px; }
  .sbtn { position: absolute; top: 0; right: 0; width: 44px; height: 44px; display: grid; place-items: center; padding: 0; border: 0; border-radius: 50%; background: none; cursor: pointer; }
  .sbtn > span { width: 30px; height: 30px; display: grid; place-items: center; border-radius: 50%; background: var(--btn); color: #fff; }
  .sbtn:hover > span { background: var(--btn2); }
  .sbtn:focus-visible { outline-offset: -3px; }
  form.find label { font-weight: 600; }
  table.sortable th button { all: unset; cursor: pointer; display: inline-flex; align-items: center; gap: 6px; white-space: nowrap; }
  table.sortable th button::after { content: ''; border: 4px solid transparent; border-top-color: currentColor; margin-top: 4px; opacity: .35; }
  table.sortable th[aria-sort=descending] button::after { opacity: 1; }
  table.sortable th[aria-sort=ascending] button::after { border-top-color: transparent; border-bottom-color: currentColor; margin: 0 0 4px; opacity: 1; }
  table.sortable th button:focus-visible { outline: 2px solid var(--act); outline-offset: 2px; border-radius: 4px; }
  input[type=text], input[type=date], input:not([type]), textarea { height: 36px; padding: 0 10px; border: 1px solid var(--field); border-radius: var(--r-ctl); background: var(--card); }
  textarea { height: auto; padding: 7px 10px; resize: vertical; width: 100%; }
  input::placeholder, textarea::placeholder { color: var(--muted); opacity: 1; }
  .btn, #rv-save, #log-submit { height: 36px; padding: 0 16px; border: 1px solid var(--btn2); border-radius: var(--r-ctl); background: var(--btn); color: #fff; font-weight: 600; cursor: pointer; }
  .btn:hover, #rv-save:hover, #log-submit:hover { background: var(--btn2); }
  .btn.plain, #recent-btn, #rv-edit, #rv-cancel { height: 36px; padding: 0 12px; border: 1px solid var(--field); border-radius: var(--r-ctl); background: var(--card); color: var(--ink); font-weight: 600; cursor: pointer; }
  .btn.plain:hover, #recent-btn:hover, #rv-edit:hover, #rv-cancel:hover { background: var(--zebra); }
  .back { display: inline-flex; align-items: center; min-height: 32px; margin: 0 0 var(--s2); font-weight: 600; }
  #status { margin: var(--s3) 0 0; color: var(--muted); }
  #status:empty { display: none; }
  #home, #sd-home, #result:not(:empty), #ticket-results:not(:empty) { margin-top: var(--s4); }

  /* Tables: dense, ruled, zebra; the first column links to the record. Wide tables scroll inside their box. */
  .tw { overflow-x: auto; position: relative; }
  .box > .tw:last-child { border-radius: 0 0 7px 7px; }
  table.grid { width: 100%; border-collapse: collapse; }
  table.grid th { text-align: left; font-weight: 600; background: var(--head); border-bottom: 1px solid var(--line); padding: 6px 10px; white-space: nowrap; }
  table.grid td { padding: 6px 10px; border-bottom: 1px solid var(--line2); vertical-align: top; }
  table.grid tbody tr:last-child td { border-bottom: 0; }
  table.grid tbody tr:nth-child(even) td { background: var(--zebra); }
  table.grid td.nw, table.grid th.nw { white-space: nowrap; }
  .mono { font-family: "IBM Plex Mono", Consolas, ui-monospace, monospace; font-size: 12.5px; }
  .empty { margin: 0; padding: var(--s4) var(--s3); color: var(--muted); }
  .btn.plain.rs-btn { height: 26px; margin: -3px 0; padding: 0 10px; font-size: 13px; }
  .count { margin: 0; padding: var(--s2) var(--s3); border-bottom: 1px solid var(--line2); color: var(--muted); }

  /* Status text: word first, colour second */
  .pill { display: inline-block; padding: 0 7px; border-radius: 4px; font-size: 12.5px; font-weight: 600; background: var(--head); color: var(--ink); white-space: nowrap; }
  .pill.Open, .pill.due { background: var(--warn-bg); color: var(--warn); }
  .pill.Resolved, .pill.Active { background: var(--good-bg); color: var(--good); }
  .pill.Expired, .pill.lapsed { background: var(--bad-bg); color: var(--bad); }
  .res { color: var(--muted); margin-top: 2px; }
  .ok { color: var(--good); font-weight: 600; } .bad { color: var(--bad); font-weight: 600; }
  .notice { background: var(--card); border: 1px solid var(--line); border-radius: var(--r-box); padding: var(--s3); }
  .notice.error { border-color: var(--bad); background: var(--bad-bg); }
  .notice .btn { margin-top: var(--s3); }

  /* Account record */
  .rec { display: flex; align-items: baseline; gap: var(--s3); flex-wrap: wrap; padding: var(--s3); border-bottom: 1px solid var(--line); }
  #crm-company { margin: 0; font-size: 17px; font-weight: 600; }
  dl.fields { display: grid; grid-template-columns: 170px minmax(0, 1fr); margin: 0; }
  dl.fields dt, dl.fields dd { margin: 0; padding: 7px var(--s3); border-bottom: 1px solid var(--line2); }
  dl.fields dt { color: var(--muted); background: var(--zebra); }
  dl.fields dt:last-of-type, dl.fields dd:last-of-type { border-bottom: 0; }
  dl.fields dt:last-of-type { border-bottom-left-radius: 7px; }
  .also { margin: var(--s2) 0 0; }

  /* Account review panel: the saved result read-only; the form only behind "Edit review" */
  #review-panel { margin-top: var(--s4); }
  .last { margin: 0; display: grid; grid-template-columns: 120px minmax(0, 1fr); gap: var(--s2) var(--s3); }
  .last.none { display: block; color: var(--muted); }
  .last .top { grid-column: 1 / -1; display: flex; align-items: baseline; gap: var(--s2); flex-wrap: wrap; font-size: 15px; }
  .last .k { color: var(--muted); }
  .last .by { grid-column: 1 / -1; color: var(--muted); font-size: 12.5px; }
  #rv-form { margin-top: var(--s4); padding-top: var(--s4); border-top: 1px solid var(--line2); }
  .form2 { display: grid; grid-template-columns: 1fr 1fr; gap: var(--s3) var(--s4); align-items: start; }
  .form2 .wide { grid-column: 1 / -1; }
  .form2 label, #log-form label { display: block; font-weight: 600; margin-bottom: var(--s1); }
  .form2 input:not([type=radio]) { width: 100%; }
  fieldset { border: 1px solid var(--line); border-radius: var(--r-ctl); margin: 0; padding: var(--s1) var(--s3) var(--s2); }
  legend { font-weight: 600; padding: 0 var(--s1); }
  .form2 label.opt { display: inline-flex; gap: 6px; align-items: center; font-weight: 400; margin: 6px 18px 0 0; min-height: 28px; }
  .form2 label.opt input { accent-color: var(--act); margin: 0; }
  .actions { display: flex; gap: var(--s2); flex-wrap: wrap; }
  #rv-result, #log-result { margin: var(--s3) 0 0; }
  #rv-result:empty, #log-result:empty { display: none; }

  /* Tickets page: list on the left, entry on the right, both starting at the search box */
  .cols { display: grid; grid-template-columns: minmax(0, 1fr) 300px; gap: var(--s4); align-items: start; }
  #log-form { display: flex; flex-direction: column; gap: var(--s3); }
  #log-form input { width: 100%; }
  .sub { padding: var(--s3); border-top: 1px solid var(--line2); }
  #recent:not(:empty) { margin-top: var(--s3); }
  #recent table.grid td, #recent table.grid th { padding: 4px 6px; }
  #recent-count { margin: 0 0 6px; color: var(--muted); }
  .custhead { display: flex; align-items: baseline; gap: var(--s3); flex-wrap: wrap; padding: var(--s3); border-bottom: 1px solid var(--line2); }
  .custhead b { font-size: 15px; }
  #ticket-count { margin: 0; padding: var(--s2) var(--s3); border-bottom: 1px solid var(--line2); color: var(--muted); }

  /* The demo note: one quiet line right under the content */
  footer { max-width: 1240px; margin: var(--s6) auto 0; padding: var(--s3) 20px var(--s5); display: flex; align-items: center; gap: var(--s3); flex-wrap: wrap; color: var(--muted); font-size: 12.5px; }
  footer .in { flex: 1; padding-top: var(--s3); border-top: 1px solid var(--line); }

  @media (max-width: 900px) { .cols { grid-template-columns: minmax(0, 1fr); } }
  @media (max-width: 700px) {
    .bar .in { gap: var(--s2); padding: 0 var(--s4); min-height: 56px; }
    .bar-r { gap: 0; } .asof { white-space: normal; max-width: 92px; font-size: 11.5px; line-height: 1.25; text-align: right; }
    main { padding: var(--s4) var(--s4) 0; } footer { padding: var(--s3) var(--s4) var(--s5); }
    .sfield { flex-basis: 100%; max-width: none; }
    input[type=text], input[type=date], input:not([type]), .btn, #rv-save, #log-submit, .btn.plain, .btn.plain.rs-btn, #recent-btn, #rv-edit, #rv-cancel { min-height: 44px; }
    .form2 { grid-template-columns: 1fr; } .form2 label.opt { min-height: 44px; }
    .last { grid-template-columns: 1fr; gap: 0; } .last .k { margin-top: var(--s2); }
    dl.fields { grid-template-columns: 1fr; } dl.fields dt { border-bottom: 0; padding-bottom: 2px; border-radius: 0 !important; } dl.fields dd { padding-top: 0; }
    .tipbox { position: fixed; left: var(--s4); right: var(--s4); top: auto; bottom: var(--s4); width: auto; max-width: none; padding: var(--s3); font-size: 14px; }
  }
</style>
<script>
  const MONTHS = ["Jan","Feb","Mar","Apr","May","Jun","Jul","Aug","Sep","Oct","Nov","Dec"];
  function showDate(iso) { const [y, m, d] = iso.split("-").map(Number); return d + " " + MONTHS[m - 1] + " " + y; }
  function esc(s) { return String(s).replace(/[&<>"]/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;" })[c]); }
  function norm(s) { return s.trim().toUpperCase(); }
  function slug(s) { return String(s).toLowerCase().replace(/[^a-z0-9]+/g, "-").replace(/^-|-$/g, ""); }
  function store(key, fallback) { try { const v = localStorage.getItem(key); return v ? JSON.parse(v) : fallback; } catch (e) { return fallback; } }
  function keep(key, value) { try { localStorage.setItem(key, JSON.stringify(value)); return true; } catch (e) { return false; } }
  function validDate(s) { if (!/^\d{4}-\d{2}-\d{2}$/.test(s)) return false; const d = new Date(s + "T00:00:00Z"); return !isNaN(d) && d.toISOString().slice(0, 10) === s; }
  function dayDiff(iso, from) { return Math.round((Date.parse(iso + "T00:00:00Z") - Date.parse(from + "T00:00:00Z")) / 86400000); }
  // A small (i) button with a tip; tips are drawn later too (the review panel), so their behaviour is delegated below.
  let tipN = 0;
  function tip(label, text) { const id = "tip-" + (++tipN);
    return '<span class="tip"><button type="button" class="info" aria-label="' + esc(label) + '" aria-describedby="' + id + '"><span aria-hidden="true">i</span></button>' +
      '<span class="tipbox" role="tooltip" id="' + id + '" hidden>' + text + '</span></span>'; }
  // One reset for the whole workspace: saved reviews (crm-review:*), logged complaints (sd-logged) and resolved tickets (sd-resolved).
  function resetDemo() {
    try { Object.keys(localStorage).filter(k => k.startsWith("crm-review:") || k.startsWith("sd-")).forEach(k => localStorage.removeItem(k)); sessionStorage.clear(); } catch (e) {}
    location.hash = ""; location.reload();
  }
  document.addEventListener("DOMContentLoaded", () => {
    // Theme: the sun/moon button switches light and dark and remembers it; without a saved choice the system decides.
    const tg = document.getElementById("theme");
    if (tg) {
      const root = document.documentElement, moon = tg.innerHTML;
      const sun = '<svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round" aria-hidden="true"><circle cx="12" cy="12" r="4"/><path d="M12 2v2M12 20v2M4.9 4.9l1.4 1.4M17.7 17.7l1.4 1.4M2 12h2M20 12h2M4.9 19.1l1.4-1.4M17.7 6.3l1.4-1.4"/></svg>';
      const dark = () => { const t = root.getAttribute("data-theme"); return t ? t === "dark" : matchMedia("(prefers-color-scheme: dark)").matches; };
      const sync = () => { const d = dark(); tg.innerHTML = d ? sun : moon; tg.setAttribute("aria-label", d ? "Switch to light mode" : "Switch to dark mode"); tg.title = d ? "Light mode" : "Dark mode"; };
      tg.addEventListener("click", () => { const n = dark() ? "light" : "dark"; root.setAttribute("data-theme", n); try { localStorage.setItem("aw-theme", n); } catch (e) {} sync(); });
      sync();
    }

    // Role menu: the avatar opens a menu to switch between the Sales Ops (Accounts) and Support (Tickets) workspaces.
    const wb = document.getElementById("who-btn"), wm = document.getElementById("who-menu");
    if (wb && wm) {
      const items = () => Array.from(wm.querySelectorAll('[role="menuitem"]'));
      const focusItem = i => { const it = items(); it[(i + it.length) % it.length].focus(); };
      const open = i => { wm.hidden = false; wb.setAttribute("aria-expanded", "true"); focusItem(i); };
      const close = refocus => { if (wm.hidden) return; wm.hidden = true; wb.setAttribute("aria-expanded", "false"); if (refocus) wb.focus(); };
      wb.addEventListener("click", () => wm.hidden ? open(0) : close(false));
      wb.addEventListener("keydown", e => {
        if (e.key === "ArrowDown") { e.preventDefault(); open(0); }
        else if (e.key === "ArrowUp") { e.preventDefault(); open(-1); }
      });
      wm.addEventListener("keydown", e => {
        const at = items().indexOf(document.activeElement);
        if (e.key === "ArrowDown") { e.preventDefault(); focusItem(at + 1); }
        else if (e.key === "ArrowUp") { e.preventDefault(); focusItem(at - 1); }
        else if (e.key === "Home") { e.preventDefault(); focusItem(0); }
        else if (e.key === "End") { e.preventDefault(); focusItem(-1); }
        else if (e.key === "Escape") { e.preventDefault(); close(true); }
        else if (e.key === "Tab") close(false);
      });
      // The current workspace's item just closes the menu (going "there" would only reload the page).
      wm.addEventListener("click", e => { const a = e.target.closest('[aria-current="page"]'); if (a) { e.preventDefault(); close(true); } });
      document.addEventListener("click", e => { if (!wm.hidden && !wm.contains(e.target) && !wb.contains(e.target)) close(false); });
      // Reset demo data: always asks first; Cancel or Escape leaves everything as it is.
      const rd = document.getElementById("reset-dialog"), rb = document.getElementById("reset-demo");
      if (rd && rb) {
        rb.addEventListener("click", () => { close(false); rd.returnValue = ""; rd.showModal(); document.getElementById("reset-cancel").focus(); });
        document.getElementById("reset-cancel").addEventListener("click", () => rd.close());
        document.getElementById("reset-confirm").addEventListener("click", () => { rd.close("reset"); resetDemo(); });
        rd.addEventListener("close", () => { if (rd.returnValue !== "reset") wb.focus(); });
      }
    }

    // (i) tips: hover, focus or tap shows; leaving, blur, Escape, a second tap or a tap elsewhere hides.
    const tipOf = el => el && el.closest ? el.closest(".tip") : null;
    const setTip = (t, on, how) => { const box = t.querySelector(".tipbox"); if (!box) return;
      if (on) { document.querySelectorAll(".tip").forEach(o => { if (o !== t) setTip(o, false); }); t.dataset.how = how || ""; }
      box.hidden = !on; box.style.left = "";
      // Keep the tip inside the window (on narrow screens it is a fixed strip at the bottom instead).
      if (on && getComputedStyle(box).position !== "fixed") { const over = box.getBoundingClientRect().right - (document.documentElement.clientWidth - 16); if (over > 0) box.style.left = (-over) + "px"; } };
    const isOpen = t => !t.querySelector(".tipbox").hidden;
    document.addEventListener("mouseover", e => { const t = tipOf(e.target); if (t && !isOpen(t)) setTip(t, true, "hover"); });
    document.addEventListener("mouseout", e => { const t = tipOf(e.target);
      if (t && !t.contains(e.relatedTarget) && t.dataset.how === "hover" && !t.contains(document.activeElement)) setTip(t, false); });
    document.addEventListener("focusin", e => { if (e.target.classList && e.target.classList.contains("info")) setTip(tipOf(e.target), true, "focus"); });
    document.addEventListener("focusout", e => { if (e.target.classList && e.target.classList.contains("info")) setTip(tipOf(e.target), false); });
    document.addEventListener("click", e => {
      const b = e.target.closest ? e.target.closest(".info") : null;
      if (b) { const t = tipOf(b); if (isOpen(t) && t.dataset.how === "click") setTip(t, false); else setTip(t, true, "click"); return; }
      if (!tipOf(e.target)) document.querySelectorAll(".tip").forEach(t => setTip(t, false));
    });
    document.addEventListener("keydown", e => { if (e.key === "Escape") document.querySelectorAll(".tip").forEach(t => setTip(t, false)); });
  });
  // Lists: select a column heading to sort; select it again to reverse. Dates start newest first, text A to Z.
  document.addEventListener("click", e => {
    const b = e.target.closest("table.sortable th button"); if (!b) return;
    const th = b.parentNode, table = th.closest("table"), i = [...th.parentNode.children].indexOf(th), date = th.dataset.type === "date";
    const cur = th.getAttribute("aria-sort"), dir = cur === "descending" ? "ascending" : cur === "ascending" ? "descending" : (date ? "descending" : "ascending");
    table.querySelectorAll("th[aria-sort]").forEach(h => h.removeAttribute("aria-sort")); th.setAttribute("aria-sort", dir);
    const tb = table.tBodies[0], rows = [...tb.rows];
    rows.sort((a, c) => { const x = a.cells[i].dataset.v ?? a.cells[i].textContent, y = c.cells[i].dataset.v ?? c.cells[i].textContent; const d = x.localeCompare(y); return dir === "ascending" ? d : -d; });
    rows.forEach(r => tb.appendChild(r));
  });
  function onHash(fn) { const go = () => { if (location.hash.length > 1) fn(decodeURIComponent(location.hash.slice(1))); }; window.addEventListener("hashchange", go); go(); }
</script>
""";

        // The top bar. Tokens: initials and role of this page's workspace, and which menu item is current.
        const string Bar = """
<header class="bar"><div class="in">
  <span class="word"><svg width="26" height="26" viewBox="0 0 44 44" aria-hidden="true"><rect width="44" height="44" rx="11" fill="#1d2b45"/><path d="M15 29a7 7 0 0 1 14 0z" fill="#fff"/><path d="M22 18v-5M29.8 21.2l3.2-3.2M14.2 21.2L11 18M33 26.5h4M7 26.5h4" stroke="#fff" stroke-width="3" stroke-linecap="round"/><rect x="6" y="31.5" width="32" height="3" rx="1.5" fill="#fff"/></svg>arunika</span>
  <span class="bar-r"><span class="asof">Data as of <span id="as-of">/*ASOF*/</span></span><button type="button" class="icon-btn" id="theme" aria-label="Switch to dark mode"><svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M20 14.5A8 8 0 1 1 9.5 4a6.5 6.5 0 0 0 10.5 10.5z"/></svg></button>
    <span class="who"><button type="button" id="who-btn" aria-haspopup="menu" aria-expanded="false" aria-controls="who-menu" aria-label="/*ROLE*/: switch workspace" title="/*ROLE*/"><span class="avatar" aria-hidden="true">/*INITIALS*/</span></button>
      <span id="who-menu" class="menu" role="menu" aria-label="Switch workspace" hidden>
        <span class="mh" aria-hidden="true">Switch workspace</span>
        <a role="menuitem" tabindex="-1" href="crm.html"/*CRMCUR*/><span class="avatar" aria-hidden="true">SO</span><span class="t">Sales Ops<small>Accounts</small></span><svg class="tick" width="16" height="16" viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M3 8.5l3.2 3L13 4.5"/></svg></a>
        <a role="menuitem" tabindex="-1" href="service_desk.html"/*SDCUR*/><span class="avatar" aria-hidden="true">SP</span><span class="t">Support<small>Tickets</small></span><svg class="tick" width="16" height="16" viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M3 8.5l3.2 3L13 4.5"/></svg></a>
        <hr role="separator">
        <button type="button" role="menuitem" tabindex="-1" id="reset-demo"><span class="ic" aria-hidden="true"><svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M4 12a8 8 0 1 0 2.4-5.7"/><path d="M4 4v4.5h4.5"/></svg></span>Reset demo data</button>
      </span></span></span>
</div></header>
<dialog id="reset-dialog" aria-labelledby="reset-title" aria-describedby="reset-desc">
  <h2 id="reset-title">Are you sure?</h2>
  <div class="body"><p id="reset-desc">Reset demo data clears the reviews, logged complaints and resolved tickets saved in this browser, on both pages.</p></div>
  <div class="actions"><button type="button" id="reset-cancel" class="btn plain">Cancel</button><button type="button" id="reset-confirm" class="btn">Reset</button></div>
</dialog>
""";

        const string Footer = """
<footer><div class="in">Demo system with synthetic data.</div></footer>
""";

        public const string Crm = """
<!doctype html>
<html lang="en">
<head>
<title>/*TITLE*/</title>
/*SHARED*/
</head>
<body>
/*BAR*/
<main>
  <div class="title"><h1>Accounts</h1><span class="tip"><button type="button" class="info" aria-label="About Accounts" aria-describedby="tip-page"><span aria-hidden="true">i</span></button><span class="tipbox" role="tooltip" id="tip-page" hidden>Business customers and their contracts, as Sales enters them. Open an account for its contract, its tickets and the last quarterly review.</span></span></div>
  <form id="search-form" class="find box" role="search"><label for="account-search">Find a customer</label><span class="sfield"><input id="account-search" autocomplete="off" placeholder="Account ID or company"><button id="search-btn" class="sbtn" type="submit" aria-label="Search" title="Search"><span aria-hidden="true"><svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.4" stroke-linecap="round"><circle cx="10.5" cy="10.5" r="6.5"/><path d="M15.5 15.5L20 20"/></svg></span></button></span></form>
  <p id="status" role="status"></p>
  <div id="home"></div>
  <section id="result" data-state="idle" aria-live="polite"></section>
</main>
/*FOOTER*/
<script>
  const DATA = /*DATA*/null;
  const form = document.getElementById("search-form"), input = document.getElementById("account-search");
  const result = document.getElementById("result"), status = document.getElementById("status"), home = document.getElementById("home");
  function stateOf(a) { const left = dayDiff(a.contractEnd, DATA.asOf);
    return a.contractStatus.startsWith("Expired") ? ["Lapsed", "lapsed"] : left <= 90 ? ["Renewal due", "due"] : ["Active", "Active"]; }

  // ---- All accounts (the page a person lands on) ----
  function showHome(clear) {
    if (clear && location.hash) history.replaceState(null, "", location.pathname + location.search);
    result.innerHTML = ""; result.dataset.state = "idle"; status.textContent = ""; home.hidden = false;
    const rows = DATA.crm.slice().sort((x, y) => x.accountId.localeCompare(y.accountId));
    home.innerHTML = '<div class="box"><p class="count">' + rows.length + ' account' + (rows.length === 1 ? '' : 's') + '</p>' +
      (rows.length ? '<div class="tw"><table class="grid sortable"><thead><tr><th aria-sort="ascending"><button type="button">Account</button></th><th><button type="button">Company</button></th><th><button type="button">Segment</button></th><th><button type="button">Account manager</button></th><th class="nw" data-type="date"><button type="button">Contract end</button></th><th><button type="button">Contract</button></th></tr></thead><tbody>' +
        rows.map(a => { const s = stateOf(a); return '<tr><td class="nw"><a class="mono" href="#' + esc(a.accountId) + '">' + esc(a.accountId) + '</a></td><td>' + esc(a.company) + '</td><td>' + esc(a.segment) + '</td><td class="nw">' + esc(a.accountManager) +
          '</td><td class="nw" data-v="' + esc(a.contractEnd) + '">' + showDate(a.contractEnd) + '</td><td><span class="pill ' + s[1] + '">' + s[0] + '</span></td></tr>'; }).join("") + '</tbody></table></div>'
        : '<p class="empty">No accounts on file yet.</p>') + '</div>';
  }

  // ---- Search (the robot's way in): type an account ID, press Search, wait for #result's data-state ----
  form.addEventListener("submit", e => {
    e.preventDefault();
    let id = norm(input.value);
    if (!id) { status.textContent = "Type an account ID or part of a company name."; return; }
    if (!/^ENT-\d+$/.test(id)) { const hit = DATA.crm.find(x => x.company.toUpperCase().includes(id)); if (hit) id = hit.accountId; }
    home.hidden = true;
    result.innerHTML = ""; result.dataset.state = "loading"; status.textContent = "Searching…";
    setTimeout(() => {
      status.textContent = "";
      const a = DATA.crm.find(x => x.accountId === id);
      const back = '<a class="back" href="crm.html" onclick="event.preventDefault();showHome(true)">Back to all accounts</a>';
      if (!a) {
        result.innerHTML = back + '<div id="not-found" class="notice" data-account="' + esc(id) + '">No account found for <b>' + esc(id) + '</b>. Check the ID, or search by company name.</div>';
        result.dataset.state = "not-found";
        return;
      }
      const expired = a.contractStatus.startsWith("Expired");
      // The card keeps every id, tag and text the robot reads (#crm-company is the H2, the fields are DDs, status a SPAN).
      result.innerHTML = back +
        '<article id="account-card" class="box" data-account="' + esc(a.accountId) + '">' +
        '<div class="rec"><h2 id="crm-company">' + esc(a.company) + '</h2><span class="mono">' + esc(a.accountId) + '</span></div>' +
        '<dl class="fields">' +
        '<dt>Segment</dt><dd id="crm-segment">' + esc(a.segment) + '</dd>' +
        '<dt>Products</dt><dd id="crm-products">' + esc(a.products) + '</dd>' +
        '<dt>Monthly billing</dt><dd id="crm-billing">Rp ' + a.monthlyBillingIdr.toLocaleString("id-ID") + '</dd>' +
        '<dt>Contract start</dt><dd id="crm-contract-start">' + showDate(a.contractStart) + '</dd>' +
        '<dt>Contract end</dt><dd id="crm-contract-end">' + showDate(a.contractEnd) + '</dd>' +
        '<dt>Contract status</dt><dd><span id="crm-contract-status" class="pill ' + (expired ? "Expired" : "Active") + '">' + esc(a.contractStatus) + '</span></dd>' +
        '<dt>Account manager</dt><dd id="crm-am">' + esc(a.accountManager) + '</dd>' +
        '</dl></article>' +
        '<p class="also"><a href="service_desk.html#' + esc(a.accountId) + '">Tickets for this customer</a></p>' +
        reviewPanel(a.accountId);
      result.dataset.state = "found";
    }, 700);
  });

  // ---- Account review panel: the review robot records each quarter's outcome here ----
  // P#rv-last is the saved result, shown read-only; the form opens only from "Edit review".
  const STATUSES = ["Retention case", "Check-in call", "No action", "Needs a person"];
  function lastReview(id) {
    const last = store("crm-review:" + id, null);
    if (!last) return '<p id="rv-last" class="last none" data-quarter="" data-status="" data-call-by="">No review yet. The review robot fills this in after the quarterly review.</p>';
    const row = (k, v) => '<span class="k">' + k + '</span><span class="v">' + v + '</span>';
    return '<p id="rv-last" class="last" data-quarter="' + esc(last.quarter) + '" data-status="' + esc(last.status) + '" data-call-by="' + esc(last.callBy || "") + '">' +
      '<span class="top"><b>' + esc(last.quarter) + ' review</b><span class="pill">' + esc(last.status) + '</span></span>' +
      row("Next step", last.nextStep ? esc(last.nextStep) : "None") +
      row("Call by", last.callBy ? '<b>' + showDate(last.callBy) + '</b>' : "No call") +
      row("Brief", last.brief && last.brief.toLowerCase() !== "none" ? esc(last.brief) : last.callBy ? "No brief" : "No brief (no call needed)") +
      row("Saved", esc(last.savedAt)) +
      '<span class="by">Written by the review robot</span></p>';
  }
  function reviewPanel(id) {
    return '<section id="review-panel" class="box" data-account="' + esc(id) + '">' +
      '<div class="boxhead"><h3>Account review</h3>' + tip("About Account review", "The review robot writes each quarter's outcome here after the quarterly review. Edit only to correct it.") +
      '<button id="rv-edit" class="push" type="button" aria-expanded="false" aria-controls="rv-form">Edit review</button></div>' +
      '<div class="pad">' + lastReview(id) +
      '<div id="rv-form" class="form2" hidden>' +
      '<div><label for="rv-quarter">Quarter</label><input id="rv-quarter" autocomplete="off" placeholder="e.g. 2026-Q4"></div>' +
      '<div><label for="rv-call-by">Call by</label><input id="rv-call-by" autocomplete="off" placeholder="yyyy-mm-dd, or leave empty"></div>' +
      '<fieldset class="wide"><legend>Status</legend>' + STATUSES.map(s => '<label class="opt"><input type="radio" name="rv-status" id="rv-status-' + slug(s) + '" value="' + esc(s) + '">' + esc(s) + '</label>').join("") + '</fieldset>' +
      '<div class="wide"><label for="rv-next-step">Next step</label><textarea id="rv-next-step" rows="2"></textarea></div>' +
      '<div class="wide"><label for="rv-brief">Brief</label><input id="rv-brief" autocomplete="off" placeholder="e.g. ' + esc(id) + '_brief.pdf"></div>' +
      '<div class="wide actions"><button id="rv-save" type="button">Save review</button><button id="rv-cancel" type="button">Cancel</button></div>' +
      '</div><p id="rv-result" data-state="idle" role="status"></p></div></section>';
  }
  function setForm(open) {
    const f = document.getElementById("rv-form"), b = document.getElementById("rv-edit");
    f.hidden = !open; b.setAttribute("aria-expanded", open ? "true" : "false");
  }
  result.addEventListener("click", e => {
    const t = e.target.closest ? e.target.closest("button") : null;
    if (!t) return;
    if (t.id === "rv-edit") {
      // Only opens (a second click never closes it, so a robot clicking it twice still finds the form).
      const out = document.getElementById("rv-result");
      if (document.getElementById("rv-form").hidden) { out.dataset.state = "idle"; out.className = ""; out.textContent = ""; }
      setForm(true); document.getElementById("rv-quarter").focus();
      return;
    }
    if (t.id === "rv-cancel") { const out = document.getElementById("rv-result"); out.dataset.state = "idle"; out.className = ""; out.textContent = ""; setForm(false); document.getElementById("rv-edit").focus(); return; }
    if (t.id !== "rv-save") return;
    const panel = document.getElementById("review-panel"), id = panel.dataset.account, out = document.getElementById("rv-result");
    const quarter = document.getElementById("rv-quarter").value.trim();
    const picked = panel.querySelector('input[name="rv-status"]:checked');
    const callBy = document.getElementById("rv-call-by").value.trim();
    const problems = [];
    if (!/^\d{4}-Q[1-4]$/.test(quarter)) problems.push("Quarter must look like 2026-Q4.");
    if (!picked) problems.push("Pick a status.");
    if (callBy && !validDate(callBy)) problems.push("Call by must be a date like 2026-11-27, or empty.");
    if (problems.length) { out.dataset.state = "error"; out.className = "bad"; out.textContent = problems.join(" "); return; }
    out.dataset.state = "saving"; out.className = ""; out.textContent = "Saving…";
    setTimeout(() => {
      const now = new Date();
      if (!keep("crm-review:" + id, {
        quarter, status: picked.value, callBy, nextStep: document.getElementById("rv-next-step").value.trim(),
        brief: document.getElementById("rv-brief").value.trim(), savedAt: now.getDate() + " " + MONTHS[now.getMonth()] + " " + now.getFullYear() + " " + now.toTimeString().slice(0, 5)
      })) { out.dataset.state = "error"; out.className = "bad"; out.textContent = "Could not save in this browser. Try again."; return; }
      // Only the result is redrawn and the form closes; the form and #rv-result stay the same elements, so a robot
      // reading them while the save finishes never finds them gone.
      document.getElementById("rv-last").outerHTML = lastReview(id);
      setForm(false);
      if (panel.contains(document.activeElement) || document.activeElement === document.body) document.getElementById("rv-edit").focus();
      out.dataset.state = "saved"; out.className = "ok"; out.textContent = "Saved.";
    }, 500);
  });
  showHome();
  window.addEventListener("hashchange", () => { if (location.hash.length <= 1) showHome(); });
  onHash(id => { input.value = id; form.requestSubmit(); });
</script>
</body>
</html>
""";

        public const string ServiceDesk = """
<!doctype html>
<html lang="en">
<head>
<title>/*TITLE*/</title>
/*SHARED*/
</head>
<body>
/*BAR*/
<main>
  <div class="title"><h1>Tickets</h1><span class="tip"><button type="button" class="info" aria-label="About Tickets" aria-describedby="tip-page"><span aria-hidden="true">i</span></button><span class="tipbox" role="tooltip" id="tip-page" hidden>Requests and complaints from business customers, as Support logs them. Search a customer to see all of theirs.</span></span></div>
  <div class="cols">
    <div>
      <form id="search-form" class="find box" role="search"><label for="ticket-search">Find a customer</label><span class="sfield"><input id="ticket-search" autocomplete="off" placeholder="Account ID, e.g. ENT-2041"><button id="ticket-search-btn" class="sbtn" type="submit" aria-label="Search" title="Search"><span aria-hidden="true"><svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.4" stroke-linecap="round"><circle cx="10.5" cy="10.5" r="6.5"/><path d="M15.5 15.5L20 20"/></svg></span></button></span></form>
      <p id="status" role="status"></p>
      <div id="sd-home"></div>
      <section id="ticket-results" data-state="idle" aria-live="polite"></section>
    </div>
    <aside class="box">
      <div class="boxhead"><h2>Log a complaint</h2><span class="tip"><button type="button" class="info" aria-label="About logging a complaint" aria-describedby="tip-log"><span aria-hidden="true">i</span></button><span class="tipbox" role="tooltip" id="tip-log" hidden>Logged as an open complaint dated /*ASOF*/. It shows in the customer's tickets straight away.</span></span></div>
      <div class="pad">
        <form id="log-form">
          <div><label for="log-account">Customer account</label><input id="log-account" autocomplete="off" placeholder="e.g. ENT-2051"></div>
          <div><label for="log-subject">Complaint</label><input id="log-subject" autocomplete="off" placeholder="What went wrong"></div>
          <div><button id="log-submit" type="submit">Log a complaint</button></div>
        </form>
        <p id="log-result" data-state="idle" role="status"></p>
      </div>
      <div class="sub">
        <button id="recent-btn" type="button">Complaints logged today</button>
        <section id="recent" data-state="idle" aria-live="polite"></section>
      </div>
    </aside>
  </div>
</main>
<dialog id="resolve-dialog" aria-labelledby="rs-title">
  <form id="rs-form" novalidate>
    <h2 id="rs-title">Resolve ticket</h2>
    <div class="body">
      <p id="rs-what" class="muted"></p>
      <div><label for="rs-text">Resolution</label><textarea id="rs-text" rows="3" placeholder="What fixed it"></textarea></div>
      <div><label for="rs-date">Resolved on</label><input id="rs-date" type="date"></div>
      <p id="rs-error" class="bad" role="alert"></p>
    </div>
    <div class="actions"><button type="button" id="rs-cancel" class="btn plain">Cancel</button><button type="submit" id="rs-save" class="btn">Mark resolved</button></div>
  </form>
</dialog>
/*FOOTER*/
<script>
  const DATA = /*DATA*/null;
  const form = document.getElementById("search-form"), input = document.getElementById("ticket-search");
  const out = document.getElementById("ticket-results"), status = document.getElementById("status"), sdHome = document.getElementById("sd-home");
  // Complaints logged on this page are kept in the browser and merged with the system's own tickets.
  function logged() { return store("sd-logged", []); }
  // Tickets resolved on this page (sd-resolved: ticket id -> resolved date, resolution, handled by) are applied on top.
  function resolvedHere() { return store("sd-resolved", {}); }
  function allTickets() { const r = resolvedHere();
    return DATA.tickets.concat(logged()).map(t => t.status === "Open" && r[t.ticketId] ? Object.assign({}, t, r[t.ticketId], { status: "Resolved" }) : t); }
  function resolveBtn(t) { return t.status === "Open" ? '<button type="button" class="btn plain rs-btn" data-ticket="' + esc(t.ticketId) + '" aria-label="Resolve ' + esc(t.ticketId) + '">Resolve</button>' : ''; }
  const newest = (a, b) => b.opened.localeCompare(a.opened) || b.ticketId.localeCompare(a.ticketId);
  function custName(id) { return (DATA.crm.find(x => x.accountId === id) || {}).company || ""; }
  function busyOnce(id) {
    // Some accounts make the portal time out on the first search in a browser session, so the robot has to retry.
    if (!DATA.flakyAccounts.includes(id)) return false;
    try { if (sessionStorage.getItem("served:" + id)) return false; sessionStorage.setItem("served:" + id, "1"); } catch (e) { return false; }
    return true;
  }

  // ---- All tickets (the page a person lands on) ----
  function showSdHome(clear) {
    if (clear && location.hash) history.replaceState(null, "", location.pathname + location.search);
    out.innerHTML = ""; out.dataset.state = "idle"; status.textContent = ""; sdHome.hidden = false;
    const rows = allTickets().sort(newest), open = rows.filter(t => t.status === "Open").length;
    sdHome.innerHTML = '<div class="box"><p class="count" tabindex="-1">' + rows.length + ' ticket' + (rows.length === 1 ? '' : 's') + ', ' + open + ' open, newest first</p>' +
      (rows.length ? '<div class="tw"><table class="grid sortable"><thead><tr><th><button type="button">Ticket</button></th><th data-type="date" aria-sort="descending"><button type="button">Opened</button></th><th><button type="button">Account</button></th><th><button type="button">Type</button></th><th><button type="button">Subject</button></th><th><button type="button">Status</button></th><th class="nw"><button type="button">Handled by</button></th><th><span class="sr">Action</span></th></tr></thead><tbody>' +
        rows.map(t => '<tr><td class="nw mono">' + esc(t.ticketId) + '</td><td class="nw" data-v="' + esc(t.opened) + '">' + showDate(t.opened) + '</td><td class="nw"><a class="mono" href="#' + esc(t.accountId) + '">' + esc(t.accountId) + '</a></td><td>' + esc(t.category) +
          '</td><td>' + esc(t.subject) + '</td><td><span class="pill ' + esc(t.status) + '">' + esc(t.status) + '</span></td><td class="nw">' + esc(t.handledBy || "") + '</td><td class="nw">' + resolveBtn(t) + '</td></tr>').join("") + '</tbody></table></div>'
        : '<p class="empty">No tickets logged yet.</p>') + '</div>';
  }

  // ---- Search (the robot's way in): type an account, press Search, wait for #ticket-results' data-state ----
  form.addEventListener("submit", e => {
    e.preventDefault();
    const id = norm(input.value);
    if (!id) { status.textContent = "Type a customer account, e.g. ENT-2041."; return; }
    sdHome.hidden = true;
    out.innerHTML = ""; out.dataset.state = "loading"; out.dataset.account = id; status.textContent = "Loading tickets…";
    const busy = busyOnce(id);
    setTimeout(() => {
      status.textContent = "";
      const back = '<a class="back" href="service_desk.html" onclick="event.preventDefault();showSdHome(true)">Back to all tickets</a>';
      if (busy) {
        out.innerHTML = back + '<div id="portal-error" class="notice error" data-code="503"><b>Service temporarily unavailable (503).</b> The ticket service did not respond in time.<br><button class="btn" type="button" onclick="document.getElementById(\'search-form\').requestSubmit()">Try again</button></div>';
        out.dataset.state = "error";
        return;
      }
      renderResults(id);
    }, busy ? 1500 : 700);
  });
  function renderResults(id) {
      const back = '<a class="back" href="service_desk.html" onclick="event.preventDefault();showSdHome(true)">Back to all tickets</a>';
      const rows = allTickets().filter(t => t.accountId === id).sort(newest), name = custName(id);
      let html = back + '<div class="box">' +
        '<div class="custhead"><b>' + esc(name || "Not in Accounts") + '</b><span class="mono">' + esc(id) + '</span>' + (name ? '<a href="crm.html#' + esc(id) + '">Open the account</a>' : '') + '</div>' +
        '<p id="ticket-count" tabindex="-1" data-count="' + rows.length + '">' +
        (rows.length === 0 ? 'No tickets found for <b>' + esc(id) + '</b>.' : rows.length + (rows.length === 1 ? ' ticket' : ' tickets') + ' for <b>' + esc(id) + '</b>, newest first.') + '</p>';
      if (rows.length > 0) {
        html += '<div class="tw"><table id="ticket-table" class="grid"><thead><tr><th>Ticket</th><th>Opened</th><th>Type</th><th>Subject and resolution</th><th>Status</th><th>Resolved</th><th class="nw">Handled by</th><th><span class="sr">Action</span></th></tr></thead><tbody>';
        rows.forEach((t, i) => {
          const n = i + 1;
          html += '<tr id="ticket-row-' + n + '" class="ticket">' +
            '<td id="t-' + n + '-id" class="nw mono">' + esc(t.ticketId) + '</td>' +
            '<td id="t-' + n + '-opened" class="nw">' + showDate(t.opened) + '</td>' +
            '<td id="t-' + n + '-category">' + esc(t.category) + '</td>' +
            '<td><span id="t-' + n + '-subject">' + esc(t.subject) + '</span>' +
            (t.resolution ? '<div class="res" id="t-' + n + '-resolution">' + esc(t.resolution) + '</div>' : '') + '</td>' +
            '<td><span id="t-' + n + '-status" class="pill ' + esc(t.status) + '">' + esc(t.status) + '</span></td>' +
            '<td id="t-' + n + '-resolved" class="nw">' + (t.resolved ? showDate(t.resolved) : '') + '</td>' +
            '<td id="t-' + n + '-handler" class="nw">' + esc(t.handledBy || "") + '</td>' +
            '<td class="nw">' + resolveBtn(t) + '</td></tr>';
        });
        html += '</tbody></table></div>';
      }
      out.innerHTML = html + '</div>';
      out.dataset.state = "done";
  }

  // ---- Resolve an open ticket (a dialog: resolution text and the date; handled by Support) ----
  const rsD = document.getElementById("resolve-dialog"), rsF = document.getElementById("rs-form"), rsErr = document.getElementById("rs-error");
  const rsText = document.getElementById("rs-text"), rsDate = document.getElementById("rs-date");
  let rsTicket = null, rsOpener = null;
  document.addEventListener("click", e => {
    const b = e.target.closest ? e.target.closest(".rs-btn") : null;
    if (!b) return;
    const t = allTickets().find(x => x.ticketId === b.dataset.ticket);
    if (!t || t.status !== "Open") return;
    rsTicket = t; rsOpener = b;
    document.getElementById("rs-title").textContent = "Resolve " + t.ticketId;
    document.getElementById("rs-what").textContent = t.accountId + ", " + t.category.toLowerCase() + ": " + t.subject + " (opened " + showDate(t.opened) + ")";
    rsText.value = ""; rsDate.value = DATA.asOf; rsDate.min = t.opened; rsDate.max = DATA.asOf; rsErr.textContent = "";
    rsD.showModal(); rsText.focus();
  });
  document.getElementById("rs-cancel").addEventListener("click", () => rsD.close());
  rsD.addEventListener("close", () => { if (rsOpener && rsOpener.isConnected) rsOpener.focus(); rsOpener = null; });
  rsF.addEventListener("submit", e => {
    e.preventDefault();
    const text = rsText.value.trim(), date = rsDate.value.trim(), problems = [];
    if (!text) problems.push("Say how it was resolved.");
    if (!validDate(date)) problems.push("Give the date it was resolved.");
    else if (date < rsTicket.opened || date > DATA.asOf) problems.push("The date must be between " + showDate(rsTicket.opened) + " and " + showDate(DATA.asOf) + ".");
    if (problems.length) { rsErr.textContent = problems.join(" "); (text ? rsDate : rsText).focus(); return; }
    const all = resolvedHere(); all[rsTicket.ticketId] = { resolved: date, resolution: text, handledBy: "Support desk" };
    if (!keep("sd-resolved", all)) { rsErr.textContent = "Could not save in this browser. Try again."; return; }
    const done = rsTicket.ticketId; rsOpener = null; rsD.close();
    if (!sdHome.hidden) { showSdHome(); sdHome.querySelector(".count").focus(); }
    else if (out.dataset.state === "done") { renderResults(out.dataset.account); document.getElementById("ticket-count").focus(); }
    status.textContent = done + " marked resolved.";
  });

  // ---- Log a complaint ----
  const logForm = document.getElementById("log-form"), logOut = document.getElementById("log-result");
  logForm.addEventListener("submit", e => {
    e.preventDefault();
    const account = norm(document.getElementById("log-account").value), subject = document.getElementById("log-subject").value.trim();
    if (!/^ENT-\d{4}$/.test(account) || !subject) {
      logOut.dataset.state = "error"; logOut.className = "bad"; logOut.textContent = "Give an account like ENT-2051 and say what went wrong.";
      return;
    }
    const next = Math.max(...allTickets().map(t => Number(t.ticketId.replace(/\D/g, "")))) + 1;
    const ticket = { ticketId: "SD-" + next, accountId: account, opened: DATA.asOf, category: "Complaint", subject: subject, status: "Open", handledBy: "Support desk" };
    if (!keep("sd-logged", logged().concat([ticket]))) { logOut.dataset.state = "error"; logOut.className = "bad"; logOut.textContent = "Could not save in this browser. Try again."; return; }
    logOut.dataset.state = "logged"; logOut.dataset.ticket = ticket.ticketId; logOut.className = "ok";
    logOut.textContent = "Logged " + ticket.ticketId + " for " + account + ".";
    document.getElementById("log-subject").value = "";
    if (!sdHome.hidden) showSdHome();
  });

  // ---- Complaints logged today (the review robot watches this list) ----
  const recent = document.getElementById("recent");
  document.getElementById("recent-btn").addEventListener("click", () => {
    recent.innerHTML = '<p id="recent-count">Loading…</p>'; recent.dataset.state = "loading";
    setTimeout(() => {
      const rows = allTickets().filter(t => t.category === "Complaint" && t.opened === DATA.asOf).sort((a, b) => a.ticketId.localeCompare(b.ticketId));
      let html = '<p id="recent-count" data-count="' + rows.length + '">' + (rows.length === 0 ? "No complaints logged today (" + showDate(DATA.asOf) + ")." : rows.length + " complaint(s) logged today (" + showDate(DATA.asOf) + ").") + '</p>';
      if (rows.length) {
        html += '<div class="tw"><table id="recent-table" class="grid"><thead><tr><th>Ticket</th><th>Account</th><th>Complaint</th></tr></thead><tbody>';
        rows.forEach((t, i) => { const n = i + 1;
          html += '<tr id="recent-row-' + n + '"><td id="r-' + n + '-id" class="mono">' + esc(t.ticketId) + '</td><td id="r-' + n + '-account">' + esc(t.accountId) + '</td><td id="r-' + n + '-subject">' + esc(t.subject) + '</td></tr>'; });
        html += '</tbody></table></div>';
      }
      recent.innerHTML = html; recent.dataset.count = rows.length; recent.dataset.state = "done";
    }, 700);
  });

  showSdHome();
  window.addEventListener("hashchange", () => { if (location.hash.length <= 1) showSdHome(); });
  onHash(id => { input.value = id; form.requestSubmit(); });
</script>
</body>
</html>
""";

        static string BarFor(bool accounts) => Bar
            .Replace("/*INITIALS*/", accounts ? "SO" : "SP").Replace("/*ROLE*/", accounts ? "Sales Ops" : "Support")
            .Replace("/*CRMCUR*/", accounts ? " aria-current=\"page\"" : "").Replace("/*SDCUR*/", accounts ? "" : " aria-current=\"page\"");

        public static string Page(string template, string dataJson, string asOf) =>
            template.Replace("/*SHARED*/", Shared).Replace("/*FOOTER*/", Footer).Replace("/*BAR*/", BarFor(template == Crm))
                .Replace("/*TITLE*/", template == Crm ? AccountsTitle : TicketsTitle)
                .Replace("/*ASOF*/", asOf).Replace("/*DATA*/null", dataJson.Replace("</", "<\\/"));
    }
}
