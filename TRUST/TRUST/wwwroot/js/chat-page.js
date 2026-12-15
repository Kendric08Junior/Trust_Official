(function () {
    const app = document.getElementById("chatApp");
    const tc = window.trustChat;
    if (!app || !tc) return;

    const conn = tc.conn;
    const me = app.dataset.me || "";
    const convId = app.dataset.conv || "";
    const list = document.querySelector(".chat-users");

    function fmt(iso) {
        return new Date(iso).toLocaleTimeString([], { hour: "2-digit", minute: "2-digit" });
    }

    
    async function refreshSidebar() {
        try {
            const r = await fetch(location.href, { credentials: "same-origin" });
            const html = await r.text();
            const doc = new DOMParser().parseFromString(html, "text/html");
            const fresh = doc.querySelector(".chat-users");
            if (fresh && list) list.innerHTML = fresh.innerHTML;
        } catch (e) { /* ignore */ }
    }

    document.addEventListener("trust:newmessage", function (e) {
        const m = e.detail;
        const item = list ? list.querySelector('[data-conv="' + CSS.escape(m.convId) + '"]') : null;

        
        if (!list || !item) { refreshSidebar(); return; }

        const last = item.querySelector(".last");
        if (last) last.textContent = m.text;

        if (!m.viewing) {
            item.classList.add("unread");
            const pill = item.querySelector(".unread-pill");
            if (pill) {
                const n = (parseInt(pill.textContent || "0", 10) || 0) + 1;
                pill.textContent = String(n);
                pill.classList.remove("d-none");
            }
        }

        list.prepend(item); 
    });

   
    if (!convId) return;

    const feed = document.getElementById("chatFeed");
    /** @type {HTMLInputElement | null} */
    const input = document.querySelector("#messageBox");
    const sendBtn = document.getElementById("sendBtn");
    if (!feed || !input || !sendBtn) return;

   
    document.querySelectorAll(".chat-feed .time").forEach(function (t) {
        const iso = t instanceof HTMLElement ? t.dataset.t : "";
        if (iso) t.textContent = fmt(iso);
    });
    feed.scrollTop = feed.scrollHeight;

    function isCallLog(text) {
        return text.startsWith("📞") || text.startsWith("📹");
    }

    function addMessage(m) {
        const text = m.text || "";

        
        if (isCallLog(text)) {
            const wrap = document.createElement("div");
            wrap.className = "call-log new" + (text.indexOf("Missed") !== -1 ? " missed" : "");

            const pill = document.createElement("span");
            pill.className = "pill";

            const txt = document.createElement("span");
            txt.className = "txt";
            txt.textContent = text;

            const time = document.createElement("span");
            time.className = "time";
            time.textContent = fmt(m.sentAt);

            pill.appendChild(txt);
            pill.appendChild(time);
            wrap.appendChild(pill);
            feed.appendChild(wrap);
            feed.scrollTop = feed.scrollHeight;
            return;
        }

        
        const mine = m.senderId === me;
        const div = document.createElement("div");
        div.className = "message new " + (mine ? "sent" : "received");

        const body = document.createElement("span");
        body.className = "text";
        body.textContent = text;

        const time = document.createElement("span");
        time.className = "time";
        time.textContent = fmt(m.sentAt);

        div.appendChild(body);
        div.appendChild(time);

        if (m.flagged && !mine) {
            const w = document.createElement("div");
            w.className = "scam-warning";
            w.textContent = "⚠ This message looks like a common scam pattern. Don't pay or share details.";
            div.appendChild(w);
        }

        feed.appendChild(div);
        feed.scrollTop = feed.scrollHeight;
    }

    conn.on("ReceiveMessage", addMessage);
    conn.onreconnected(function () { conn.invoke("JoinConversation", convId); });

    tc.started.then(function () {
        if (conn.state === "Connected") conn.invoke("JoinConversation", convId);
    });

    function send() {
        const text = input.value.trim();
        if (!text) return;
        conn.invoke("SendMessage", convId, text).catch(function (err) { console.error(err); });
        input.value = "";
    }

    sendBtn.addEventListener("click", send);
    input.addEventListener("keydown", function (e) { if (e.key === "Enter") send(); });
})();