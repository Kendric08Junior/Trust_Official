(function () {
    const script = document.currentScript;
    if (!script || typeof signalR === "undefined") return;

    const chatUrl = script.dataset.chatUrl || "/Chat";
    const countUrl = script.dataset.countUrl || "/Chat/UnreadCount";
    const baseTitle = document.title;

    
    function setBadge(n) {
        document.querySelectorAll(".js-chat-badge").forEach(function (el) {
            el.textContent = n > 99 ? "99+" : String(n);
            el.classList.toggle("d-none", n <= 0);
        });
        document.title = n > 0 ? "(" + n + ") " + baseTitle : baseTitle;
    }

    async function refreshCount() {
        try {
            const r = await fetch(countUrl, { credentials: "same-origin" });
            if (!r.ok) return;
            const d = await r.json();
            setBadge(d.total || 0);
        } catch (e) { /* ignore */ }
    }

   
    let audioCtx = null;

    function unlockAudio() {
        if (!audioCtx) {
            const AC = window.AudioContext || window["webkitAudioContext"];
            if (AC) audioCtx = new AC();
        }
        if (audioCtx && audioCtx.state === "suspended") audioCtx.resume();
    }

    
    ["click", "keydown", "touchstart"].forEach(function (ev) {
        document.addEventListener(ev, unlockAudio, { once: true, passive: true });
    });

    function beep() {
        if (!audioCtx || audioCtx.state !== "running") return;
        const t = audioCtx.currentTime;
        const osc = audioCtx.createOscillator();
        const gain = audioCtx.createGain();
        osc.type = "sine";
        osc.frequency.setValueAtTime(880, t);
        osc.frequency.setValueAtTime(1175, t + 0.12);
        gain.gain.setValueAtTime(0.0001, t);
        gain.gain.exponentialRampToValueAtTime(0.2, t + 0.02);
        gain.gain.exponentialRampToValueAtTime(0.0001, t + 0.3);
        osc.connect(gain);
        gain.connect(audioCtx.destination);
        osc.start(t);
        osc.stop(t + 0.32);
    }

    
    function showToast(m) {
        let host = document.getElementById("chatToastHost");
        if (!host) {
            host = document.createElement("div");
            host.id = "chatToastHost";
            document.body.appendChild(host);
        }

        const a = document.createElement("a");
        a.className = "chat-toast";
        a.href = chatUrl + "?c=" + encodeURIComponent(m.convId);

        const who = document.createElement("strong");
        who.textContent = m.senderName || "New message";

        const body = document.createElement("span");
        body.textContent = m.text || "";

        a.appendChild(who);
        a.appendChild(body);
        host.appendChild(a);

        setTimeout(function () { a.remove(); }, 6000);
    }

    
    const conn = new signalR.HubConnectionBuilder()
        .withUrl("/chathub")
        .withAutomaticReconnect()
        .build();

    function activeConv() {
        const app = document.getElementById("chatApp");
        return app && app.dataset.conv ? app.dataset.conv : null;
    }

    conn.on("NewMessage", function (m) {
        
        const viewing = activeConv() === m.convId && !document.hidden;

        
        document.dispatchEvent(new CustomEvent("trust:newmessage", {
            detail: { convId: m.convId, text: m.text, senderName: m.senderName, viewing: viewing }
        }));

        if (viewing) {
            conn.invoke("MarkRead", m.convId).catch(console.error);
            return;
        }

        refreshCount();
        beep();
        showToast(m);
    });

    conn.on("UnreadChanged", refreshCount);
    conn.onreconnected(refreshCount);

   
    document.addEventListener("visibilitychange", function () {
        const c = activeConv();
        if (!document.hidden && c && conn.state === "Connected") {
            conn.invoke("MarkRead", c).catch(function () { });
        }
    });

    refreshCount();

    window.trustChat = {
        conn: conn,
        started: conn.start().catch(function (err) {
            console.error("Chat connection failed", err);
        })
    };
})();