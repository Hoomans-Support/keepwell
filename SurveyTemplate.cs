namespace researchcopilot
{
    // HTML for the respondent survey. The robot replaces /*SPEC*/null with the approved spec as JSON.
    // Element ids and data attributes are stable so a UI Automation robot can drive the page:
    //   section[data-qid]  the current question     input[name=<qid>]  its inputs
    //   #next              the Next button          #error             validation message
    //   #outcome           shown at the end, with data-outcome and data-path
    //   #download          saves the response as a JSON file (also on window.surveyResult)
    public static class SurveyTemplate
    {
        public const string Html = """
<!doctype html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>/*TITLE*/</title>
/*BRAND*/
<style>
  * { box-sizing: border-box; }
  :root[data-theme=light] { color-scheme: light; } :root[data-theme=dark] { color-scheme: dark; }
  body { margin: 0; background: var(--mist); color: var(--ink); font: 16px/1.55 var(--sans); -webkit-font-smoothing: antialiased; }
  .top { background: var(--page); border-bottom: 1px solid var(--hair); }
  .top .in { max-width: 680px; margin: 0 auto; padding: 14px 16px; display: flex; align-items: center; gap: 12px; }
  .top .kw-label { margin-left: auto; }
  main { max-width: 680px; margin: 0 auto; padding: 32px 16px 64px; }
  #title { margin: 0 0 10px; }
  h1 { font-size: 30px; line-height: 1.12; letter-spacing: -.03em; font-weight: 700; margin: 0 0 8px; }
  h1:empty { display: none; }
  .sub { color: var(--slate); margin: 0 0 24px; font-size: 15px; display: flex; flex-wrap: wrap; gap: 8px; align-items: center; }
  .sub:empty { display: none; }
  .sub .id { font: 500 12.5px/1 var(--mono); padding: 5px 9px; border: 1px solid var(--hair); border-radius: 999px; color: var(--ink); background: var(--page); }
  .facts { background: var(--page); border: 1px solid var(--hair); border-radius: 20px; padding: 16px 20px; margin: 0 0 20px; }
  .facts:empty { display: none; }
  .facts .kw-label { margin: 0 0 10px; display: flex; gap: 8px; align-items: center; }
  .facts dl { display: grid; grid-template-columns: repeat(auto-fit, minmax(170px, 1fr)); gap: 10px 20px; margin: 0; }
  .facts dt { font-size: 12.5px; color: var(--slate); line-height: 1.35; }
  .facts dd { margin: 2px 0 0; font: 500 15px/1.3 var(--mono); }
  .facts .note { margin: 12px 0 0; font-size: 12.5px; color: var(--slate); }
  .progress { height: 4px; border-radius: 999px; background: var(--hair); margin: 0 0 14px; overflow: hidden; }
  .progress span { display: block; height: 100%; width: 0; background: var(--thread); border-radius: 999px; transition: width .3s ease; }
  .card { background: var(--card); border: 1px solid var(--hair); border-radius: 20px; padding: 28px; }
  .step { font: 500 11px/1.2 var(--mono); letter-spacing: .08em; text-transform: uppercase; color: var(--slate); margin: 0 0 10px; }
  .q { font-size: 21px; line-height: 1.3; letter-spacing: -.015em; font-weight: 600; margin: 0 0 20px; }
  .req { color: var(--slate); font-weight: 500; }
  label.opt { display: flex; gap: 12px; align-items: center; min-height: 52px; padding: 12px 16px; border: 1px solid var(--hair); border-radius: 14px; margin-bottom: 10px; cursor: pointer; transition: border-color .15s, background .15s; }
  label.opt:hover { border-color: var(--slate); }
  label.opt:has(input:checked) { border-color: var(--thread); background: var(--thread-soft); }
  label.opt input, table.grid input { width: 18px; height: 18px; margin: 0; accent-color: var(--thread); flex: none; cursor: pointer; }
  input[type=text], textarea { width: 100%; padding: 13px 16px; font: inherit; color: var(--ink); background: var(--page); border: 1px solid var(--hair); border-radius: 14px; outline: none; }
  input[type=text]:focus, textarea:focus { border-color: var(--ink); box-shadow: 0 0 0 3px var(--mist); }
  input[inputmode=numeric] { max-width: 180px; font: 500 18px/1.2 var(--mono); }
  textarea { min-height: 120px; resize: vertical; }
  .picks { display: flex; flex-wrap: wrap; gap: 8px; margin-top: 12px; }
  .picks button { min-width: 48px; height: 44px; padding: 0 14px; font: 500 15px/1 var(--mono); color: var(--ink); background: var(--page); border: 1px solid var(--hair); border-radius: 999px; cursor: pointer; margin: 0; }
  .picks button:hover { border-color: var(--slate); }
  .picks button.on { border-color: var(--thread); background: var(--thread-soft); color: var(--thread-ink); }
  .picks .ends { flex-basis: 100%; display: flex; justify-content: space-between; font-size: 12.5px; color: var(--slate); }
  table.grid { width: 100%; border-collapse: collapse; font-size: 14px; }
  table.grid th, table.grid td { border-bottom: 1px solid var(--hair); padding: 10px 4px; text-align: center; vertical-align: middle; }
  table.grid th:first-child, table.grid td:first-child { text-align: left; font-weight: 600; }
  table.grid thead th { font-weight: 500; color: var(--slate); font-size: 12px; }
  #error { margin-top: 14px; padding: 11px 14px; border-radius: 14px; background: var(--wait-soft); color: var(--wait); font-size: 14.5px; font-weight: 500; }
  #error:empty { display: none; }
  .actions { display: flex; align-items: center; gap: 14px; margin-top: 22px; }
  .actions .hint { font-size: 13px; color: var(--slate); }
  button#next, button#download { margin: 0; display: inline-flex; align-items: center; gap: 8px; padding: 13px 26px; font: 600 15px/1 var(--sans); color: var(--page); background: var(--ink); border: 1px solid var(--ink); border-radius: 999px; cursor: pointer; }
  button#next::after { content: "→"; font-weight: 500; }
  button#download { background: var(--thread); border-color: var(--thread); color: var(--page); margin-top: 22px; }
  #outcome { text-align: left; }
  #outcome .done-mark { width: 52px; height: 52px; border-radius: 50%; background: var(--thread-soft); display: flex; align-items: center; justify-content: center; margin: 0 0 18px; }
  #outcome h2 { font-size: 24px; letter-spacing: -.02em; margin: 0 0 8px; }
  #outcome p { margin: 0; color: var(--slate); max-width: 520px; }
  .foot { margin: 18px 4px 0; font-size: 12.5px; color: var(--slate); display: flex; justify-content: space-between; gap: 12px; flex-wrap: wrap; }
  @media (max-width: 560px) { .card { padding: 20px; } h1 { font-size: 25px; } }
</style>
</head>
<body>
<header class="top"><div class="in">/*LOCKUP*/<span class="kw-label" id="kind">Questionnaire</span></div></header>
<main>
  <p id="title" class="kw-label"></p>
  <h1 id="who"></h1>
  <p id="sitting" class="sub"></p>
  <section id="facts" class="facts" aria-label="What the systems already say"></section>
  <div class="progress" aria-hidden="true"><span id="bar"></span></div>
  <div class="card" id="app"></div>
  <p class="foot"><span>Download your answers before closing or reloading this page.</span><span class="kw-mono">DEMO &middot; SYNTHETIC DATA</span></p>
</main>
<script>
(function () {
  var SPEC = /*SPEC*/null;
  // One team's part for one account, with the values the robot read from the systems; null = the whole survey.
  var SITTING = /*SITTING*/null;
  var questions = SPEC.questions;
  var byId = {};
  questions.forEach(function (q) { byId[q.id] = q; });

  // ---- Logic: mirrors SurveyEngine (validation, route conditions, route choice) ----
  // A grid row is shown unless its hideIf matches, or its showIf is set and does not match.
  function rowVisible(q, i, all) {
    var r = q.rows[i - 1];
    if (r.hideIf && matches(r.hideIf, all)) return false;
    if (r.showIf && !matches(r.showIf, all)) return false;
    return true;
  }

  function validate(q, v, all) {
    var missing = v === undefined || v === null;
    if (missing) return q.required ? "This question is required" : null;
    var val = q.validation;
    var i;
    switch (q.type) {
      case "NUMERIC":
        if (typeof v !== "number" || isNaN(v)) return "Enter a number";
        if (val && val.kind === "range") {
          if (v !== Math.floor(v)) return "Enter a whole number";
          if (v < val.min || v > val.max) return "Enter a number between " + val.min + " and " + val.max;
        }
        return null;
      case "SINGLE":
        if (typeof v !== "number" || v !== Math.floor(v) || v < 1 || v > q.options.length) return "Choose one of the options";
        return null;
      case "MULTI":
        if (!Array.isArray(v)) return "Choose from the options";
        for (i = 0; i < v.length; i++) {
          if (typeof v[i] !== "number" || v[i] < 1 || v[i] > q.options.length) return "Choose from the options";
        }
        var min = val && val.kind === "minSelections" ? (val.min == null ? 1 : val.min) : (q.required ? 1 : 0);
        if (v.length < min) return "Choose at least " + min;
        if (val && val.kind === "minSelections" && val.max != null && v.length > val.max) return "Choose at most " + val.max;
        if (v.length > 1 && q.exclusive) {
          for (i = 0; i < v.length; i++) {
            if (q.exclusive.indexOf(v[i]) >= 0) return "That option cannot be combined with others";
          }
        }
        return null;
      case "GRID":
        if (typeof v !== "object" || Array.isArray(v)) return "Answer each row";
        var keys = Object.keys(v);
        for (i = 0; i < keys.length; i++) {
          var rk = Number(keys[i]), code = v[keys[i]];
          if (!(rk >= 1 && rk <= q.rows.length) || typeof code !== "number" || code !== Math.floor(code) || code < 1 || code > q.scale.length) return "Choose one answer per row";
        }
        if (q.required) {
          for (i = 1; i <= q.rows.length; i++) {
            if (rowVisible(q, i, all || {}) && v[String(i)] === undefined) return "Answer every row";
          }
        }
        return null;
      case "OPEN":
        if (typeof v !== "string") return "Enter text";
        if (val && val.kind === "maxLength" && v.length > val.max) return "Keep it to " + val.max + " characters or fewer";
        return null;
      default:
        return "Unsupported question type " + q.type;
    }
  }

  function matches(cond, answers) {
    if (/\sOR\s/i.test(cond) && /\sAND\s/i.test(cond)) return false;
    var any = /\sOR\s/i.test(cond);
    var results = [];
    var parts = cond.split(/\s+(?:OR|AND)\s+/i);
    for (var i = 0; i < parts.length; i++) {
      var m = /^([A-Z]\d+)\s*(<=|>=|!=|=|<|>|INCLUDES)\s*(-?\d+(?:\.\d+)?)$/i.exec(parts[i].trim());
      if (!m) return false;
      var a = answers[m[1].toUpperCase()];
      var n = parseFloat(m[3]);
      var ok = false;
      if (m[2].toUpperCase() === "INCLUDES") {
        ok = Array.isArray(a) ? a.indexOf(n) >= 0 : a === n;
      } else if (typeof a === "number") {
        switch (m[2]) {
          case "=": ok = a === n; break;
          case "!=": ok = a !== n; break;
          case "<": ok = a < n; break;
          case ">": ok = a > n; break;
          case "<=": ok = a <= n; break;
          case ">=": ok = a >= n; break;
        }
      }
      results.push(ok);
    }
    return any ? results.some(Boolean) : results.every(Boolean);
  }

  function pickRule(q, answers) {
    var i;
    for (i = 0; i < q.routing.length; i++) {
      if (q.routing[i].condition != null && matches(q.routing[i].condition, answers)) return q.routing[i];
    }
    for (i = 0; i < q.routing.length; i++) {
      if (q.routing[i].condition == null) return q.routing[i];
    }
    return null;
  }

  // After a valid answer: the next question, or the outcome that ends the survey.
  function nextStep(q, answers) {
    var rule = pickRule(q, answers);
    if (!rule) {
      var i = questions.indexOf(q);
      return i + 1 >= questions.length ? { outcome: "COMPLETE" } : { next: questions[i + 1] };
    }
    if (rule.action === "TERMINATE") return { outcome: "TERMINATE" };
    if (rule.action === "END") return { outcome: "COMPLETE" };
    if (byId[rule.target || ""]) return { next: byId[rule.target] };
    return { outcome: "BROKEN_ROUTE", detail: q.id + " routes to missing or excluded " + rule.target };
  }

  // Runs a whole set of answers without a page, for checking the survey against the spec.
  function walk(answers) {
    var path = [];
    var q = questions[0];
    var guard = 0;
    while (true) {
      if (++guard > questions.length * 2 + 2) return { path: path, outcome: "LOOP" };
      path.push(q.id);
      var bad = validate(q, answers[q.id], answers);
      if (bad) return { path: path, outcome: "INVALID", detail: q.id + ": " + bad };
      var s = nextStep(q, answers);
      if (s.outcome) return { path: path, outcome: s.outcome, detail: s.detail };
      q = s.next;
    }
  }

  // What gets saved: the outcome, the questions seen in order, and the answers (1-based option positions).
  function buildResponse(outcome, path, answers) {
    var r = {
      survey: SPEC.title,
      submittedAt: new Date().toISOString(),
      outcome: outcome,
      path: path.slice(),
      answers: answers
    };
    if (SITTING) {
      r.account = SITTING.accountId;
      r.team = SITTING.team;
      r.respondent = SITTING.respondent;
    }
    return r;
  }

  window.SurveyLogic = { validate: validate, matches: matches, nextStep: nextStep, walk: walk, buildResponse: buildResponse };

  // ---- Page ----
  if (typeof document === "undefined") return;

  var app = document.getElementById("app");
  var answers = {};
  var path = [];
  var shown = 0;
  if (SITTING) {
    for (var key in SITTING.prefill || {}) answers[key] = SITTING.prefill[key];
    document.getElementById("title").textContent = SPEC.title || "Survey";
    document.getElementById("who").textContent = SITTING.accountName || SITTING.accountId || "";
    document.getElementById("kind").textContent = "Account review";
    var sub = document.getElementById("sitting");
    if (SITTING.accountId) sub.appendChild(el("span", { "class": "id" }, SITTING.accountId));
    if (SITTING.respondent) sub.appendChild(el("span", null, "For " + SITTING.respondent + (SITTING.team ? " · " + SITTING.team.charAt(0) + SITTING.team.slice(1).toLowerCase() + "'s part" : "")));
    sub.setAttribute("data-account", SITTING.accountId || "");
    sub.setAttribute("data-team", SITTING.team || "");
    showFacts();
  } else {
    document.getElementById("who").textContent = SPEC.title || "Survey";
  }

  // What the robot already read from the systems (robot-filled questions): shown, never asked.
  function showFacts() {
    var dl = el("dl"), n = 0;
    questions.forEach(function (q) {
      if (!q.robotFills || answers[q.id] === undefined) return;
      var v = answers[q.id];
      var text = (q.type === "SINGLE" || q.type === "MULTI") && q.options && typeof v === "number" ? q.options[v - 1] : String(v);
      var pair = el("div");
      pair.appendChild(el("dt", null, q.text.replace(/\s*\(.*\)\s*$/, "")));
      pair.appendChild(el("dd", null, text));
      dl.appendChild(pair);
      n += 1;
    });
    if (!n) return;
    var box = document.getElementById("facts");
    var lab = el("p", { "class": "kw-label" }, "Already filled in from Arunika Accounts and Tickets");
    box.appendChild(lab);
    box.appendChild(dl);
    box.appendChild(el("p", { "class": "note" }, "You don't need to check these; they come straight from the systems."));
  }

  // The questions this person can be asked, in order, for the progress bar (branching only ever skips forward).
  var mine = questions.filter(function (q) { return !q.robotFills && (!SITTING || !SITTING.team || !q.team || q.team === SITTING.team); });
  function progress(q) {
    var i = mine.indexOf(q);
    document.getElementById("bar").style.width = (q ? Math.max(4, Math.round(100 * (i + 1) / Math.max(1, mine.length))) : 100) + "%";
  }

  // Moves to q: robot-filled questions are answered from the robot's values without being shown,
  // and a question for another team ends this person's part.
  function enter(q) {
    for (var hops = 0; hops <= questions.length; hops++) {
      if (SITTING && SITTING.team && q.team && q.team !== SITTING.team) { finish("COMPLETE"); return; }
      if (!q.robotFills) { show(q); return; }
      var bad = validate(q, answers[q.id], answers);
      if (bad) { finish("INVALID", q.id + ": the robot's value is missing or wrong (" + bad + ")"); return; }
      path.push(q.id);
      var s = nextStep(q, answers);
      if (s.outcome) { finish(s.outcome, s.detail); return; }
      q = s.next;
    }
    finish("LOOP", "route loop detected");
  }

  function el(tag, attrs, text) {
    var e = document.createElement(tag);
    for (var k in attrs || {}) e.setAttribute(k, attrs[k]);
    if (text != null) e.textContent = text;
    return e;
  }

  // [MAIN]-style tokens show the option the respondent chose on the question marked [PIPE: MAIN].
  function pipe(t) {
    return t.replace(/\[([A-Z]+)\]/g, function (m, tok) {
      for (var i = 0; i < questions.length; i++) {
        var s = questions[i];
        if (s.pipeAs === tok && typeof answers[s.id] === "number") return s.options[answers[s.id] - 1];
      }
      return m;
    });
  }

  function show(q) {
    app.innerHTML = "";
    var sec = el("section", { "data-qid": q.id });
    shown += 1;
    sec.appendChild(el("p", { "class": "step" }, "Question " + shown));
    progress(q);
    var h = el("h2", { "class": "q" }, pipe(q.text) + " ");
    if (q.required) h.appendChild(el("span", { "class": "req", "aria-label": "required" }, "*"));
    sec.appendChild(h);

    if (q.type === "NUMERIC") {
      var num = el("input", { type: "text", inputmode: "numeric", name: q.id, id: "in-" + q.id, autocomplete: "off" });
      sec.appendChild(num);
      // A short scale (e.g. 1 to 5) also gets one big button per value; they only fill in the box above.
      var rv = q.validation && q.validation.kind === "range" ? q.validation : null;
      if (rv && rv.max - rv.min <= 10) {
        var picks = el("div", { "class": "picks", role: "group", "aria-label": "Quick pick" });
        for (var pv = rv.min; pv <= rv.max; pv++) (function (val) {
          var b = el("button", { type: "button", "data-value": String(val) }, String(val));
          b.addEventListener("click", function () {
            num.value = String(val);
            picks.querySelectorAll("button").forEach(function (x) { x.classList.toggle("on", x === b); });
          });
          picks.appendChild(b);
        })(pv);
        num.addEventListener("input", function () { picks.querySelectorAll("button").forEach(function (x) { x.classList.toggle("on", x.getAttribute("data-value") === num.value.trim()); }); });
        sec.appendChild(picks);
      }
    } else if (q.type === "OPEN") {
      sec.appendChild(el("textarea", { name: q.id, id: "in-" + q.id }));
    } else if (q.type === "GRID") {
      var table = el("table", { "class": "grid" });
      var head = el("tr");
      head.appendChild(el("th", null, ""));
      q.scale.forEach(function (label) { head.appendChild(el("th", null, label)); });
      table.appendChild(el("thead")).appendChild(head);
      var body = el("tbody");
      q.rows.forEach(function (row, r) {
        if (!rowVisible(q, r + 1, answers)) return;
        var tr = el("tr");
        tr.appendChild(el("td", null, pipe(row.text)));
        q.scale.forEach(function (label, c) {
          var td = el("td");
          td.appendChild(el("input", { type: "radio", name: q.id + "-r" + (r + 1), value: String(c + 1), "aria-label": label }));
          tr.appendChild(td);
        });
        body.appendChild(tr);
      });
      table.appendChild(body);
      sec.appendChild(table);
    } else {
      q.options.forEach(function (text, i) {
        var label = el("label", { "class": "opt" });
        label.appendChild(el("input", { type: q.type === "MULTI" ? "checkbox" : "radio", name: q.id, value: String(i + 1) }));
        label.appendChild(el("span", null, pipe(text)));
        sec.appendChild(label);
      });
    }

    sec.appendChild(el("div", { id: "error", role: "alert" }));
    var bar = el("div", { "class": "actions" });
    var btn = el("button", { id: "next", type: "button" }, "Next");
    btn.addEventListener("click", function () { submit(q); });
    bar.appendChild(btn);
    if (q.required) bar.appendChild(el("span", { "class": "hint" }, "* needed to carry on"));
    sec.appendChild(bar);
    app.appendChild(sec);
    var first = sec.querySelector("input, textarea");
    if (first) first.focus();
  }

  function readAnswer(q) {
    if (q.type === "GRID") {
      var obj = {}, any = false;
      for (var ri = 1; ri <= q.rows.length; ri++) {
        var chosen = app.querySelector('input[name="' + q.id + '-r' + ri + '"]:checked');
        if (chosen) { obj[String(ri)] = Number(chosen.value); any = true; }
      }
      return any ? obj : undefined;
    }
    var inputs = app.querySelectorAll('[name="' + q.id + '"]');
    if (q.type === "NUMERIC") {
      var t = inputs[0].value.trim();
      return t === "" ? undefined : Number(t);
    }
    if (q.type === "OPEN") {
      var s = inputs[0].value;
      return s === "" ? undefined : s;
    }
    var picked = [];
    inputs.forEach(function (i) { if (i.checked) picked.push(Number(i.value)); });
    if (q.type === "MULTI") return picked;
    return picked.length ? picked[0] : undefined;
  }

  function submit(q) {
    var v = readAnswer(q);
    var bad = validate(q, v, answers);
    if (bad) {
      document.getElementById("error").textContent = bad;
      return;
    }
    if (v !== undefined) answers[q.id] = v;
    path.push(q.id);
    var s = nextStep(q, answers);
    if (s.outcome) finish(s.outcome, s.detail);
    else enter(s.next);
  }

  function finish(outcome, detail) {
    app.innerHTML = "";
    progress(null);
    var box = el("div", { id: "outcome", "data-outcome": outcome, "data-path": path.join(",") });
    if (outcome === "COMPLETE" || outcome === "TERMINATE") {
      var mark = el("div", { "class": "done-mark", "aria-hidden": "true" });
      mark.innerHTML = '<svg width="26" height="26" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.4" stroke-linecap="round" stroke-linejoin="round" style="color:var(--thread)"><path d="M5 12.5l4.5 4.5L19 7.5"/></svg>';
      box.appendChild(mark);
    }
    if (outcome === "COMPLETE" && SITTING) {
      box.appendChild(el("h2", null, "Thank you, your part is done"));
      box.appendChild(el("p", null, "Press Download my answers and save the file to the review folder. The review team will assess the account; a brief and call are prepared only when the account needs a call."));
    } else if (outcome === "COMPLETE") {
      box.appendChild(el("h2", null, "Thank you"));
      box.appendChild(el("p", null, "You have reached the end of the survey."));
    } else if (outcome === "TERMINATE") {
      box.appendChild(el("h2", null, "Thank you for your time"));
      box.appendChild(el("p", null, "You are not eligible for this survey."));
    } else {
      box.appendChild(el("h2", null, "This survey has a fault"));
      box.appendChild(el("p", null, detail || outcome));
    }
    var response = buildResponse(outcome, path, answers);
    if (outcome === "COMPLETE" || outcome === "TERMINATE") {
      var dl = el("button", { id: "download", type: "button" }, SITTING ? "Download my answers" : "Download responses (JSON)");
      dl.addEventListener("click", function () { download(response); });
      box.appendChild(dl);
    }
    app.appendChild(box);
    window.surveyResult = response;
  }

  function download(response) {
    var blob = new Blob([JSON.stringify(response, null, 2)], { type: "application/json" });
    var tag = SITTING ? (SITTING.accountId || "account") + "-" + String(SITTING.team || "all").toLowerCase().replace(/[^a-z0-9]+/g, "-") + "-" : "";
    var a = el("a", { href: URL.createObjectURL(blob), download: "survey-response-" + tag + response.submittedAt.replace(/[:.]/g, "-") + ".json" });
    document.body.appendChild(a);
    a.click();
    document.body.removeChild(a);
    URL.revokeObjectURL(a.href);
  }

  // A team's part starts at its first question; robot-filled values before it are already in answers.
  var start = questions[0];
  if (SITTING && SITTING.team) {
    start = null;
    for (var qi = 0; qi < questions.length && !start; qi++) if (questions[qi].team === SITTING.team) start = questions[qi];
  }
  if (!start) finish("EMPTY", "No questions");
  else enter(start);
})();
</script>
</body>
</html>
""";
    }
}
