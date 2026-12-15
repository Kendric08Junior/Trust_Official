// @ts-nocheck
// Ad details page: photo gallery, Save button and comments (with replies).
(function () {
    var tokenInput = document.querySelector('input[name="__RequestVerificationToken"]');
    var token = tokenInput ? tokenInput.value : "";

    var card = document.getElementById("commentsCard");
    var adId = card ? (card.dataset.ad || "") : "";

    
    var mainImage = document.getElementById("mainImage");
    document.querySelectorAll(".gallery-thumbs img").forEach(function (t) {
        t.addEventListener("click", function () {
            if (mainImage) mainImage.src = t.src;
            document.querySelectorAll(".gallery-thumbs img").forEach(function (x) {
                x.classList.remove("active");
            });
            t.classList.add("active");
        });
    });

    
    async function send(url, params) {
        try {
            var res = await fetch(url, {
                method: "POST",
                headers: {
                    "Content-Type": "application/x-www-form-urlencoded",
                    "RequestVerificationToken": token
                },
                body: new URLSearchParams(params).toString()
            });

            if (res.status === 401) {          // guests have to log in first
                window.location.href = "/Account/Login";
                return null;
            }

            var data = null;
            try { data = await res.json(); } catch (e) { }
            return { ok: res.ok, data: data };
        } catch (e) {
            return null;
        }
    }

    
    var saveBtn = document.getElementById("saveBtn");
    var saveLabel = document.getElementById("saveLabel");
    if (saveBtn) {
        saveBtn.addEventListener("click", async function () {
            if (saveBtn.disabled) return;
            saveBtn.disabled = true;
            var r = await send("/Engage/Save", { adId: adId });
            saveBtn.disabled = false;
            if (r && r.ok) {
                saveBtn.classList.toggle("btn-warning", r.data.saved);
                saveBtn.classList.toggle("btn-outline-secondary", !r.data.saved);
                if (saveLabel) saveLabel.textContent = r.data.saved ? "Saved" : "Save";
            }
        });
    }

   
    var list = document.getElementById("commentList");
    var input = document.getElementById("commentInput");
    var errorBox = document.getElementById("commentError");
    var totalLabel = document.getElementById("commentTotal");
    var sendBtn = document.getElementById("commentSend");

    var REPORT_REASONS = ["Scam or asking for money", "Rude or abusive", "Spam", "Other"];

    function setTotal(n) {
        if (totalLabel) totalLabel.textContent = "(" + n + ")";
    }

    function timeAgo(iso) {
        var s = Math.max(1, Math.floor((Date.now() - new Date(iso).getTime()) / 1000));
        if (s < 60) return "just now";
        if (s < 3600) return Math.floor(s / 60) + " min ago";
        if (s < 86400) return Math.floor(s / 3600) + " h ago";
        return Math.floor(s / 86400) + " days ago";
    }

    
    function childWithClass(parent, cls) {
        for (var i = 0; i < parent.children.length; i++) {
            if (parent.children[i].classList.contains(cls)) return parent.children[i];
        }
        return null;
    }

   
    function buildComment(c, topId) {
        var row = document.createElement("div");
        row.className = "comment-row d-flex justify-content-between gap-2";
        row.style.flexWrap = "wrap";
        row.dataset.id = c.id;

        if (topId) {
            row.dataset.parent = topId;
            row.style.borderBottom = "none";
            row.style.padding = "8px 0 0";
        }

        var body = document.createElement("div");
        var name = document.createElement("strong");
        name.textContent = c.userName;
        var text = document.createElement("div");
        text.textContent = c.text;
        var time = document.createElement("small");
        time.className = "text-muted";
        time.textContent = timeAgo(c.createdAt);

        body.appendChild(name);
        if (c.isSeller) {
            var tag = document.createElement("span");
            tag.className = "badge bg-primary ms-1";
            tag.textContent = "Seller";
            body.appendChild(tag);
        }
        body.appendChild(text);
        body.appendChild(time);

        if (c.canReply) {
            var rb = document.createElement("button");
            rb.type = "button";
            rb.className = "reply-btn";
            rb.textContent = "Reply";
            rb.style.cssText = "border:none;background:transparent;color:#2563eb;font-size:.8rem;padding:0 0 0 10px;";
            body.appendChild(rb);
        }
        row.appendChild(body);

        if (c.canDelete) {
            var del = document.createElement("button");
            del.type = "button";
            del.className = "del-btn";
            del.title = "Delete";
            del.innerHTML = '<i class="bi bi-trash"></i>';
            row.appendChild(del);
        } else if (c.canReport) {
            var rep = document.createElement("button");
            rep.type = "button";
            rep.className = "report-btn";
            rep.title = "Report this comment";
            rep.style.cssText = "border:none;background:transparent;color:#94a3b8;";
            rep.innerHTML = '<i class="bi bi-flag"></i>';
            row.appendChild(rep);
        }

        
        if (!topId) {
            var rl = document.createElement("div");
            rl.className = "reply-list";
            rl.style.cssText = "flex-basis:100%;margin-left:14px;padding-left:12px;border-left:2px solid #e2e8f0;";
            (c.replies || []).forEach(function (rp) { rl.appendChild(buildComment(rp, c.id)); });
            if (rl.children.length === 0) rl.style.display = "none";
            row.appendChild(rl);
        }

        return row;
    }

    // The small box under a comment where you type your reply.
    // topRow is always the normal comment the reply goes under.
    function openReplyBox(topRow, replyTo) {
        var box = childWithClass(topRow, "reply-box");
        if (box) {
            var existing = box.querySelector("input");
            if (existing) {
                if (replyTo && !existing.value) existing.value = "@" + replyTo + " ";
                existing.focus();
            }
            return;
        }

        box = document.createElement("div");
        box.className = "reply-box";
        box.style.cssText = "flex-basis:100%;margin-left:14px;";

        var line = document.createElement("div");
        line.className = "d-flex gap-2";

        var inp = document.createElement("input");
        inp.type = "text";
        inp.className = "form-control form-control-sm";
        inp.maxLength = 300;
        inp.placeholder = "Write a reply...";
        if (replyTo) inp.value = "@" + replyTo + " ";

        var sendB = document.createElement("button");
        sendB.type = "button";
        sendB.className = "btn btn-primary btn-sm";
        sendB.textContent = "Send";

        var cancelB = document.createElement("button");
        cancelB.type = "button";
        cancelB.className = "btn btn-light btn-sm";
        cancelB.textContent = "Cancel";

        var err = document.createElement("div");
        err.className = "text-danger small";

        async function submit() {
            var text = inp.value.trim();
            if (!text) return;
            err.textContent = "";
            sendB.disabled = true;

            var r = await send("/Engage/Comment", { adId: adId, text: text, parentId: topRow.dataset.id });
            sendB.disabled = false;
            if (!r) return;

            if (!r.ok) {
                err.textContent = (r.data && r.data.error) || "Couldn't post your reply.";
                return;
            }

            var rl = childWithClass(topRow, "reply-list");
            if (rl) {
                rl.style.display = "";
                rl.appendChild(buildComment(r.data, topRow.dataset.id));
            }
            setTotal(r.data.count);
            box.remove();
        }

        sendB.addEventListener("click", submit);
        cancelB.addEventListener("click", function () { box.remove(); });
        inp.addEventListener("keydown", function (e) { if (e.key === "Enter") submit(); });

        line.append(inp, sendB, cancelB);
        box.append(line, err);
        topRow.appendChild(box);
        inp.focus();
    }

 
    function openReportMenu(row) {
        var old = childWithClass(row, "report-menu");
        if (old) { old.remove(); return; }

        row.style.flexWrap = "wrap";

        var menu = document.createElement("div");
        menu.className = "report-menu";
        menu.style.cssText = "flex-basis:100%;margin-top:6px;font-size:.85rem;";

        var label = document.createElement("div");
        label.className = "text-muted mb-1";
        label.textContent = "Why are you reporting this comment?";
        menu.appendChild(label);

        var buttons = document.createElement("div");
        buttons.className = "d-flex flex-wrap gap-1";

        REPORT_REASONS.forEach(function (reason) {
            var b = document.createElement("button");
            b.type = "button";
            b.className = "btn btn-outline-secondary btn-sm";
            b.textContent = reason;
            b.addEventListener("click", async function () {
                buttons.querySelectorAll("button").forEach(function (x) { x.disabled = true; });

                var r = await send("/Engage/ReportComment", {
                    adId: adId,
                    commentId: row.dataset.id || "",
                    reason: reason
                });

                if (r && r.ok) {
                    menu.textContent = "Thanks. Our team will check this comment.";
                    var flag = childWithClass(row, "report-btn");
                    if (flag) flag.remove();
                } else {
                    menu.textContent = (r && r.data && r.data.error) || "Couldn't send the report. Please try again.";
                }
            });
            buttons.appendChild(b);
        });

        menu.appendChild(buttons);
        row.appendChild(menu);
    }

    function showEmptyNote() {
        if (!list || list.querySelector(".comment-row")) return;
        list.innerHTML = '<p class="text-muted mb-0" id="noComments">No comments yet. Be the first to ask a question.</p>';
    }

    async function loadComments() {
        if (!list || !adId) return;
        try {
            var res = await fetch("/Engage/Comments?adId=" + encodeURIComponent(adId));
            if (!res.ok) return;
            var data = await res.json();
            list.innerHTML = "";
            data.forEach(function (c) { list.appendChild(buildComment(c)); });
            showEmptyNote();
        } catch (e) { /* leave the list empty */ }
    }

    async function postComment() {
        if (!input) return;
        var text = input.value.trim();
        if (!text) return;
        if (errorBox) errorBox.textContent = "";

        var r = await send("/Engage/Comment", { adId: adId, text: text });
        if (!r) return;

        if (!r.ok) {
            if (errorBox) errorBox.textContent = (r.data && r.data.error) || "Couldn't post your comment.";
            return;
        }

        input.value = "";
        var none = document.getElementById("noComments");
        if (none) none.remove();
        if (list) list.insertBefore(buildComment(r.data), list.firstChild);
        setTotal(r.data.count);
    }

    if (sendBtn) sendBtn.addEventListener("click", postComment);
    if (input) input.addEventListener("keydown", function (e) { if (e.key === "Enter") postComment(); });

    if (list) {
        list.addEventListener("click", async function (e) {
            var t = e.target;
            if (!t || !t.closest) return;

            var reply = t.closest(".reply-btn");
            if (reply) {
                var rrow = reply.closest(".comment-row");
                if (!rrow) return;
                var isReply = !!rrow.dataset.parent;
                var top = isReply ? rrow.parentElement.closest(".comment-row") : rrow;
                var who = rrow.querySelector("strong");
                if (top) openReplyBox(top, isReply && who ? who.textContent : "");
                return;
            }

            var rep = t.closest(".report-btn");
            if (rep) {
                var repRow = rep.closest(".comment-row");
                if (repRow) openReportMenu(repRow);
                return;
            }

            var del = t.closest(".del-btn");
            if (!del) return;

            var row = del.closest(".comment-row");
            if (!row) return;
            if (!confirm("Delete this comment?")) return;

            var r = await send("/Engage/DeleteComment", { adId: adId, commentId: row.dataset.id || "" });
            if (r && r.ok) {
                row.remove();
                showEmptyNote();
                setTotal(r.data.count);
            }
        });
    }

    loadComments();
})();