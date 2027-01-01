namespace researchcopilot
{
    // Keepwell: the brand of the Account Risk Review (decided 15 Nov 2026). One place for the fonts, colour tokens,
    // the mark and the shared components, so every page the robot writes looks like one product.
    //   Name and idea: "Keepwell. Keep the accounts that keep you." The brief is the hero.
    //   Look: a white field, mist panels, ink for structure, one green thread for the brand,
    //         coral ONLY for a retention case (one hot thing per view). Tiers are a word plus a dot, never colour alone.
    //   Type: Plus Jakarta Sans for words, Geist Mono for anything a machine produced (IDs, counts, dates, labels).
    //   Shapes: 20 px card radius, pill buttons and chips, 1 px hairlines, no heavy shadows, 8 px spacing grid.
    // The mock telco's own tool (the Arunika workspace: Accounts and Tickets) is NOT Keepwell: it has its own plain
    // intranet look (see MockSystemsTemplate), because in the story it is the company's tool the robot reads.
    public static class Brand
    {
        public const string Name = "Keepwell";
        public const string Tagline = "Keep the accounts that keep you.";

        // Google Fonts. Every font stack falls back to system fonts, so a page still reads fine offline.
        public const string FontLinks =
            "<link rel=\"preconnect\" href=\"https://fonts.googleapis.com\"><link rel=\"preconnect\" href=\"https://fonts.gstatic.com\" crossorigin>" +
            "<link href=\"https://fonts.googleapis.com/css2?family=Plus+Jakarta+Sans:ital,wght@0,400;0,500;0,600;0,700;0,800;1,400&family=Geist+Mono:wght@400;500&display=swap\" rel=\"stylesheet\">";

        public const string Sans = "'Plus Jakarta Sans','Segoe UI',system-ui,-apple-system,sans-serif";
        public const string Mono = "'Geist Mono',ui-monospace,'Cascadia Mono',Consolas,monospace";

        // Colour tokens, light and dark. Pages that must stay light (the printed brief) use TokensLightOnly.
        const string Light =
            "--page:#ffffff;--card:#ffffff;--mist:#f3f3f1;--ink:#14161a;--slate:#5e5e66;--hair:#e4e4e0;--idle:#b5b5b0;" +
            "--thread:#1f8a5b;--thread-ink:#17714a;--thread-soft:#e6f3ec;" +
            "--spark:#e5533d;--spark-ink:#b1321d;--spark-soft:#fdecea;" +
            "--wait:#705300;--wait-soft:#f7f0dc;";
        const string Dark =
            "--page:#141518;--card:#1c1d21;--mist:#24262b;--ink:#ecebe7;--slate:#a1a1a8;--hair:#33353b;--idle:#6b6b70;" +
            "--thread:#3fbf86;--thread-ink:#5fd29c;--thread-soft:#173126;" +
            "--spark:#ff7a63;--spark-ink:#ff9a87;--spark-soft:#3a1f1a;" +
            "--wait:#e2c063;--wait-soft:#332a12;";

        public const string Tokens =
            ":root{" + Light + "--sans:" + Sans + ";--mono:" + Mono + ";color-scheme:light dark}" +
            "@media (prefers-color-scheme:dark){:root:not([data-theme=light]){" + Dark + "}}" +
            ":root[data-theme=dark]{" + Dark + "color-scheme:dark}:root[data-theme=light]{color-scheme:light}";

        public const string TokensLightOnly = ":root{" + Light + "--sans:" + Sans + ";--mono:" + Mono + ";color-scheme:light}";

        // Shared components. Prefix kw- so they never clash with a page's own classes.
        //   .kw-chip + .retention / .checkin / .noaction / .person / .waiting / .done   (always a word plus a dot)
        //   .kw-btn (ink, primary) / .kw-btn.ghost (outline)   .kw-card   .kw-label (mono caps)   .kw-mono
        //   .kw-lockup (mark + wordmark)
        public const string Components =
            ".kw-mono{font-family:var(--mono)}" +
            ".kw-label{font:500 11px/1.2 var(--mono);letter-spacing:.08em;text-transform:uppercase;color:var(--slate)}" +
            ".kw-card{background:var(--card);border:1px solid var(--hair);border-radius:20px}" +
            ".kw-btn{display:inline-flex;align-items:center;gap:8px;font:600 14px/1 var(--sans);padding:10px 18px;border-radius:999px;border:1px solid var(--ink);background:var(--ink);color:var(--page);text-decoration:none;cursor:pointer}" +
            ".kw-btn.ghost{background:transparent;color:var(--ink)}" +
            ".kw-chip{display:inline-flex;align-items:center;gap:6px;padding:3px 10px;border-radius:999px;font:500 12px/1.4 var(--sans);white-space:nowrap;border:1px solid transparent}" +
            ".kw-chip::before{content:'';width:7px;height:7px;border-radius:50%;background:currentColor;flex:none}" +
            ".kw-chip.retention{background:var(--spark-soft);color:var(--spark-ink)}.kw-chip.retention::before{background:var(--spark)}" +
            ".kw-chip.checkin{border-color:var(--hair);color:var(--ink)}.kw-chip.checkin::before{background:var(--ink)}" +
            ".kw-chip.noaction{background:var(--mist);color:var(--slate)}.kw-chip.noaction::before{background:var(--idle)}" +
            ".kw-chip.person{border:1px dashed var(--slate);color:var(--ink)}.kw-chip.person::before{background:transparent;border:1.5px solid var(--ink);box-sizing:border-box}" +
            ".kw-chip.waiting{background:var(--wait-soft);color:var(--wait)}" +
            ".kw-chip.done{background:var(--thread-soft);color:var(--thread-ink)}.kw-chip.done::before{background:var(--thread)}" +
            ".kw-lockup{display:inline-flex;align-items:center;gap:10px;font:700 20px/1 var(--sans);letter-spacing:-.035em;color:var(--ink);text-decoration:none}" +
            ".kw-lockup svg{flex:none}" +
            ".kw-theme{width:44px;height:44px;display:grid;place-items:center;border-radius:50%;border:0;background:none;color:var(--slate);cursor:pointer;flex:none}" +
            ".kw-theme:hover{background:var(--mist);color:var(--ink)}.kw-theme:focus-visible{outline:2px solid var(--ink);outline-offset:2px}";

        // The sun/moon theme button the dashboard uses, for the other Keepwell pages (review board, flowchart). ThemeBoot
        // goes in <head> (applies the saved choice before paint); ThemeButton in the top bar; ThemeJs before </body>.
        // The choice is stored under the same key as the dashboard's, so every page follows it.
        public const string ThemeBoot = "<script>try{var t=localStorage.getItem('kw-theme');if(t==='dark'||t==='light')document.documentElement.setAttribute('data-theme',t)}catch(e){}</script>";
        const string Moon = "<svg width='20' height='20' viewBox='0 0 24 24' fill='none' stroke='currentColor' stroke-width='1.6' stroke-linecap='round' stroke-linejoin='round' aria-hidden='true'><path d='M20 14.5A8 8 0 1 1 9.5 4a6.5 6.5 0 0 0 10.5 10.5z'/></svg>";
        public const string ThemeButton = "<button type='button' class='kw-theme' id='kw-theme' aria-label='Switch to dark mode'>" + Moon + "</button>";
        public const string ThemeJs = "<script>(function(){var root=document.documentElement,tg=document.getElementById('kw-theme');if(!tg)return;"
            + "var moon=tg.innerHTML,sun=\"<svg width='20' height='20' viewBox='0 0 24 24' fill='none' stroke='currentColor' stroke-width='1.6' stroke-linecap='round' aria-hidden='true'><circle cx='12' cy='12' r='4'/><path d='M12 2v2M12 20v2M4.9 4.9l1.4 1.4M17.7 17.7l1.4 1.4M2 12h2M20 12h2M4.9 19.1l1.4-1.4M17.7 6.3l1.4-1.4'/></svg>\";"
            + "function dark(){var t=root.getAttribute('data-theme');return t?t==='dark':window.matchMedia('(prefers-color-scheme: dark)').matches}"
            + "function sync(){var d=dark();tg.innerHTML=d?sun:moon;tg.setAttribute('aria-label',d?'Switch to light mode':'Switch to dark mode');tg.title=d?'Light mode':'Dark mode'}"
            + "tg.addEventListener('click',function(){var n=dark()?'light':'dark';root.setAttribute('data-theme',n);try{localStorage.setItem('kw-theme',n)}catch(e){}sync()});sync()})();</script>";

        // Chip class for a tier name from the playbook.
        public static string TierClass(string tier) => (tier ?? "").ToLowerInvariant() switch
        {
            var t when t.StartsWith("retention") => "retention",
            var t when t.StartsWith("check") => "checkin",
            var t when t.StartsWith("no action") => "noaction",
            _ => "person",
        };

        // The mark (the original threadline mark, chosen 15 Nov "for now"): three threads (the accounts, the tickets,
        // the account manager) meet in one green knot and leave as one line. Alternative kept on file: threads into a tick
        // (brand/type_options.html). ink/thread are CSS colours; by default they follow the page tokens.
        public static string Mark(int size = 28, string ink = "var(--ink)", string thread = "var(--thread)") =>
            "<svg width=\"" + size + "\" height=\"" + size + "\" viewBox=\"0 0 44 44\" fill=\"none\" stroke=\"" + ink + "\" stroke-width=\"2.6\" stroke-linecap=\"round\" aria-hidden=\"true\">" +
            "<path d=\"M4 9 C16 9 18 22 28 22\"/><path d=\"M4 22 H28\"/><path d=\"M4 35 C16 35 18 22 28 22\"/><path d=\"M28 22 H40\"/>" +
            "<circle cx=\"28\" cy=\"22\" r=\"4.6\" fill=\"" + thread + "\" stroke=\"none\"/></svg>";

        // Mark + lowercase wordmark ("keepwell", Plus Jakarta Sans Bold, tracked -3.5%).
        public static string Lockup(int markSize = 26) => "<span class=\"kw-lockup\">" + Mark(markSize) + "<span>keepwell</span></span>";

        // Everything a Keepwell page needs in <head> after its <title>: fonts, tokens and components.
        public static string Head(bool lightOnly = false) =>
            Favicon + FontLinks + "<style>" + (lightOnly ? TokensLightOnly : Tokens) + Components + "</style>";

        // Browser-tab icon: the mark in white on an ink tile, the knot in thread green; heavier strokes so it holds at 16 px.
        public const string Favicon =
            "<link rel=\"icon\" type=\"image/svg+xml\" href=\"data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 44 44'%3E" +
            "%3Crect width='44' height='44' rx='11' fill='%2314161a'/%3E%3Cg fill='none' stroke='%23ffffff' stroke-width='4' stroke-linecap='round'%3E" +
            "%3Cpath d='M8 11 C17 11 19 22 27 22'/%3E%3Cpath d='M8 22 H27'/%3E%3Cpath d='M8 33 C17 33 19 22 27 22'/%3E%3Cpath d='M27 22 H37'/%3E%3C/g%3E" +
            "%3Ccircle cx='27' cy='22' r='6' fill='%2322a06a' stroke='%2314161a' stroke-width='2'/%3E%3C/svg%3E\">";
    }
}
