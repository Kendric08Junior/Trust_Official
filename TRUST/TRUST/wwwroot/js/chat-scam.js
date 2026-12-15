// TRUST chat scam helpers. Include this on the chat page, after signalr.js.
//
//   TrustScam.init(connection, chatListElement)      once, after the connection is created
//   TrustScam.warning(msg, myUserId)                 HTML to put under a message bubble ("" if none)
//   TrustScam.checkButton(text)                      HTML for the "Check this message" button
//   TrustScam.send(connection, convId, text)         use this instead of connection.invoke("SendMessage", ...)
//
// msg is what ReceiveMessage gives you, or a saved message from Firestore:
//   { senderId, text, flagged, level, reasons }
(function (w) {
    function esc(s) {
        return String(s == null ? "" : s).replace(/[&<>"']/g, function (c) {
            return { "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c];
        });
    }

   
    function warning(msg, myUserId) {
        if (!msg || !msg.flagged) return "";
        if (myUserId && String(msg.senderId) === String(myUserId)) return "";

        var high = msg.level === "High";
        var reasons = (msg.reasons || []).slice(0, 3)
            .map(function (r) { return "<li>" + esc(r) + "</li>"; }).join("");

        return '<div class="scam-warn ' + (high ? "scam-warn-high" : "scam-warn-med") + '">' +
            '<div class="scam-warn-title"><i class="bi bi-exclamation-triangle-fill"></i> ' +
            (high ? "This message looks like a scam" : "Be careful with this message") + "</div>" +
            (reasons ? "<ul>" + reasons + "</ul>" : "") +
            '<div class="scam-warn-tip">Don\'t pay or share details until you have seen the item yourself.</div>' +
            "</div>";
    }

    function checkButton(text) {
        return '<button type="button" class="scam-check-btn" data-scam-check data-text="' + esc(text) + '">' +
            '<i class="bi bi-shield-check"></i> Check this message</button>' +
            '<div class="scam-detail" hidden></div>';
    }

   
    function detail(r) {
        var html = '<div class="scam-detail-head">' + esc(r.headline) + "</div>";

        if (r.findings && r.findings.length) {
            html += "<ul>" + r.findings.map(function (f) {
                return "<li><strong>" + esc(f.title) + "</strong><br><span>" + esc(f.explanation) + "</span></li>";
            }).join("") + "</ul>";
        }

        var bad = (r.links || []).filter(function (l) { return l.suspicious; });
        if (bad.length) {
            html += '<div class="scam-detail-sub">Links</div><ul>' + bad.map(function (l) {
                return "<li><strong>" + esc(l.url) + "</strong><br><span>" +
                    (l.warnings || []).map(esc).join(" ") + "</span></li>";
            }).join("") + "</ul>";
        }

        if (r.advice && r.advice.length) {
            html += '<div class="scam-detail-sub">What to do</div><ul>' +
                r.advice.map(function (a) { return "<li>" + esc(a) + "</li>"; }).join("") + "</ul>";
        }

        html += '<a class="scam-detail-link" href="/Safety/BeenScammed">Already paid or shared details? See what to do</a>';
        return html;
    }

    function init(connection, root) {
        if (!connection || !root) return;

        root.addEventListener("click", async function (e) {
            var btn = e.target.closest("[data-scam-check]");
            if (!btn) return;

            var box = btn.nextElementSibling;
            if (!box) return;

            if (!box.hidden) { box.hidden = true; return; }   // tap again to close

            box.hidden = false;
            box.textContent = "Checking...";
            try {
                var r = await connection.invoke("CheckText", btn.getAttribute("data-text"));
                box.innerHTML = detail(r);
            } catch (err) {
                box.textContent = "Couldn't check this message. Please try again.";
            }
        });
    }

    // Sends a message. If the server says it looks like a scam and asks for a confirmation
    // (Scam:ConfirmHighRisk = true), the person is asked first. Resolves to true if it was sent.
    async function send(connection, convId, text) {
        var res = await connection.invoke("SendMessage", convId, text);

        if (res && res.needsConfirm) {
            var why = (res.reasons || []).map(function (r) { return "- " + r; }).join("\n");
            var ok = w.confirm("This message looks like a scam:\n" + why + "\n\nSend it anyway?");
            if (!ok) return false;
            res = await connection.invoke("SendMessageConfirmed", convId, text);
        }
        return !!(res && res.sent);
    }

    w.TrustScam = { init: init, warning: warning, checkButton: checkButton, send: send };
})(window);
