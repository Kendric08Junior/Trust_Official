// @ts-nocheck
// Flash page: video playback, likes, saves, comments (with replies), share and search.
(function () {
    const feed = document.getElementById("flashFeed");
    const tokenInput = document.querySelector('input[name="__RequestVerificationToken"]');
    const token = tokenInput instanceof HTMLInputElement ? tokenInput.value : "";

    const items = () => Array.from(feed ? feed.querySelectorAll(".flash-viral-item") : []);

    // ---------- play only the video on screen ----------
    const observer = new IntersectionObserver(entries => {
        entries.forEach(entry => {
            const video = entry.target.querySelector("video");
            if (!video) return;
            if (entry.isIntersecting && entry.intersectionRatio >= 0.7) {
                video.play().catch(() => { });
            } else {
                video.pause();
            }
        });
    }, { root: feed, threshold: [0, 0.7, 1] });

    items().forEach(el => observer.observe(el));

    // ---------- sound on/off ----------
    let soundOn = false;
    function applySound() {
        document.querySelectorAll(".flash-viral-video").forEach(v => { v.muted = !soundOn; });
        document.querySelectorAll(".flash-mute i").forEach(i => {
            i.className = soundOn ? "bi bi-volume-up-fill" : "bi bi-volume-mute-fill";
        });
    }

    // ---------- talk to the server ----------
    // returns { status, data } so callers can show error messages
    async function send(url, params) {
        try {
            const res = await fetch(url, {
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

            let data = null;
            try { data = await res.json(); } catch { }
            return { status: res.status, ok: res.ok, data: data };
        } catch {
            return null;
        }
    }

    function setText(root, selector, value) {
        const el = root ? root.querySelector(selector) : null;
        if (el) el.textContent = String(value);
    }

    // ---------- comments ----------
    const drawer = document.getElementById("commentDrawer");
    const list = document.getElementById("commentList");
    const input = document.getElementById("commentInput");
    const errorBox = document.getElementById("commentError");
    let currentAd = "";

    const REPORT_REASONS = ["Scam or asking for money", "Rude or abusive", "Spam", "Other"];

    function timeAgo(iso) {
        const s = Math.max(1, Math.floor((Date.now() - new Date(iso).getTime()) / 1000));
        if (s < 60) return "just now";
        if (s < 3600) return Math.floor(s / 60) + " min ago";
        if (s < 86400) return Math.floor(s / 3600) + " h ago";
        return Math.floor(s / 86400) + " days ago";
    }

    // the first child of "parent" that has this class
    function childWithClass(parent, cls) {
        for (let i = 0; i < parent.children.length; i++) {
            if (parent.children[i].classList.contains(cls)) return parent.children[i];
        }
        return null;
    }

    // topId is only given for replies: the id of the comment the reply sits under
    function buildComment(c, topId) {
        const row = document.createElement("div");
        row.className = "comment-item d-flex justify-content-between gap-2";
        row.style.flexWrap = "wrap";
        row.dataset.id = c.id;

        if (topId) {
            row.dataset.parent = topId;
            row.style.paddingTop = "8px";
        }

        const body = document.createElement("div");
        const name = document.createElement("strong");
        name.textContent = c.userName;
        const text = document.createElement("div");
        text.textContent = c.text;
        const time = document.createElement("small");
        time.className = "text-muted";
        time.textContent = timeAgo(c.createdAt);

        body.appendChild(name);
        if (c.isSeller) {
            const tag = document.createElement("span");
            tag.className = "badge bg-primary ms-1";
            tag.textContent = "Seller";
            body.appendChild(tag);
        }
        body.appendChild(text);
        body.appendChild(time);

        if (c.canReply) {
            const rb = document.createElement("button");
            rb.type = "button";
            rb.className = "reply-btn";
            rb.textContent = "Reply";
            rb.style.cssText = "border:none;background:transparent;color:#2563eb;font-size:.8rem;padding:0 0 0 10px;";
            body.appendChild(rb);
        }
        row.appendChild(body);

        if (c.canDelete) {
            const del = document.createElement("button");
            del.type = "button";
            del.className = "del-btn";
            del.title = "Delete";
            del.innerHTML = '<i class="bi bi-trash"></i>';
            row.appendChild(del);
        } else if (c.canReport) {
            const rep = document.createElement("button");
            rep.type = "button";
            rep.className = "report-btn";
            rep.title = "Report this comment";
            rep.style.cssText = "border:none;background:transparent;color:#94a3b8;";
            rep.innerHTML = '<i class="bi bi-flag"></i>';
            row.appendChild(rep);
        }

        // normal comments hold their replies; replies themselves don't
        if (!topId) {
            const rl = document.createElement("div");
            rl.className = "reply-list";
            rl.style.cssText = "flex-basis:100%;margin-left:14px;padding-left:12px;border-left:2px solid #e2e8f0;";
            (c.replies || []).forEach(rp => rl.appendChild(buildComment(rp, c.id)));
            if (rl.children.length === 0) rl.style.display = "none";
            row.appendChild(rl);
        }

        return row;
    }

    // The small box under a comment where you type your reply.
    // topRow is always the normal comment the reply goes under.
    function openReplyBox(topRow, replyTo) {
        let box = childWithClass(topRow, "reply-box");
        if (box) {
            const existing = box.querySelector("input");
            if (existing) {
                if (replyTo && !existing.value) existing.value = "@" + replyTo + " ";
                existing.focus();
            }
            return;
        }

        box = document.createElement("div");
        box.className = "reply-box";
        box.style.cssText = "flex-basis:100%;margin-left:14px;";

        const line = document.createElement("div");
        line.className = "d-flex gap-2";

        const inp = document.createElement("input");
        inp.type = "text";
        inp.className = "form-control form-control-sm";
        inp.maxLength = 300;
        inp.placeholder = "Write a reply...";
        if (replyTo) inp.value = "@" + replyTo + " ";

        const sendB = document.createElement("button");
        sendB.type = "button";
        sendB.className = "btn btn-primary btn-sm";
        sendB.textContent = "Send";

        const cancelB = document.createElement("button");
        cancelB.type = "button";
        cancelB.className = "btn btn-light btn-sm";
        cancelB.textContent = "Cancel";

        const err = document.createElement("div");
        err.className = "text-danger small";

        const submit = async () => {
            const text = inp.value.trim();
            if (!text || !currentAd) return;
            err.textContent = "";
            sendB.disabled = true;

            const r = await send("/Engage/Comment", { adId: currentAd, text: text, parentId: topRow.dataset.id });
            sendB.disabled = false;
            if (!r) return;

            if (!r.ok) {
                err.textContent = (r.data && r.data.error) || "Couldn't post your reply.";
                return;
            }

            const rl = childWithClass(topRow, "reply-list");
            if (rl) {
                rl.style.display = "";
                rl.appendChild(buildComment(r.data, topRow.dataset.id));
            }
            updateFeedCount(currentAd, r.data.count);
            box.remove();
        };

        sendB.addEventListener("click", submit);
        cancelB.addEventListener("click", () => box.remove());
        inp.addEventListener("keydown", e => { if (e.key === "Enter") submit(); });

        line.append(inp, sendB, cancelB);
        box.append(line, err);
        topRow.appendChild(box);
        inp.focus();
    }

    // A small list of reasons under the comment. Picking one sends the report.
    function openReportMenu(row) {
        const old = childWithClass(row, "report-menu");
        if (old) { old.remove(); return; }

        row.style.flexWrap = "wrap";

        const menu = document.createElement("div");
        menu.className = "report-menu";
        menu.style.cssText = "flex-basis:100%;margin-top:6px;font-size:.85rem;";

        const label = document.createElement("div");
        label.className = "text-muted mb-1";
        label.textContent = "Why are you reporting this comment?";
        menu.appendChild(label);

        const buttons = document.createElement("div");
        buttons.className = "d-flex flex-wrap gap-1";

        REPORT_REASONS.forEach(reason => {
            const b = document.createElement("button");
            b.type = "button";
            b.className = "btn btn-outline-secondary btn-sm";
            b.textContent = reason;
            b.addEventListener("click", async () => {
                buttons.querySelectorAll("button").forEach(x => { x.disabled = true; });

                const r = await send("/Engage/ReportComment", {
                    adId: currentAd,
                    commentId: row.dataset.id || "",
                    reason: reason
                });

                if (r && r.ok) {
                    menu.textContent = "Thanks. Our team will check this comment.";
                    const flag = childWithClass(row, "report-btn");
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
        if (!list || list.querySelector(".comment-item")) return;
        list.innerHTML = '<p class="text-muted text-center mt-4" id="noComments">No comments yet. Be the first!</p>';
    }

    async function loadComments(adId) {
        if (!list) return;
        list.innerHTML = '<p class="text-muted text-center mt-4">Loading...</p>';
        try {
            const res = await fetch("/Engage/Comments?adId=" + encodeURIComponent(adId));
            if (!res.ok) { list.innerHTML = '<p class="text-muted text-center mt-4">Couldn\'t load comments.</p>'; return; }
            const data = await res.json();
            list.innerHTML = "";
            data.forEach(c => list.appendChild(buildComment(c)));
            showEmptyNote();
        } catch {
            list.innerHTML = '<p class="text-muted text-center mt-4">Couldn\'t load comments.</p>';
        }
    }

    function updateFeedCount(adId, count) {
        const item = feed ? feed.querySelector('.flash-viral-item[data-id="' + adId + '"]') : null;
        setText(item, ".comment-count", count);
    }

    async function postComment() {
        if (!input || !currentAd) return;
        const text = input.value.trim();
        if (!text) return;
        if (errorBox) errorBox.textContent = "";

        const r = await send("/Engage/Comment", { adId: currentAd, text: text });
        if (!r) return;

        if (!r.ok) {
            if (errorBox) errorBox.textContent = (r.data && r.data.error) || "Couldn't post your comment.";
            return;
        }

        input.value = "";
        const none = document.getElementById("noComments");
        if (none) none.remove();
        if (list) list.insertBefore(buildComment(r.data), list.firstChild);
        updateFeedCount(currentAd, r.data.count);
    }

    const sendBtn = document.getElementById("commentSend");
    if (sendBtn) sendBtn.addEventListener("click", postComment);
    if (input) input.addEventListener("keydown", e => { if (e.key === "Enter") postComment(); });

    // ---------- clicks ----------
    document.addEventListener("click", async e => {
        const target = e.target;
        if (!(target instanceof Element)) return;

        const item = target.closest(".flash-viral-item");
        const itemId = item instanceof HTMLElement ? (item.dataset.id || "") : "";

        if (target.closest(".flash-mute")) {
            soundOn = !soundOn;
            applySound();
            return;
        }

        const likeBtn = target.closest(".like-btn");
        if (likeBtn instanceof HTMLElement && itemId) {
            if (likeBtn.dataset.busy) return;
            likeBtn.dataset.busy = "1";
            const r = await send("/Engage/Like", { adId: itemId });
            delete likeBtn.dataset.busy;
            if (r && r.ok) {
                likeBtn.classList.toggle("active", r.data.liked);
                setText(likeBtn, ".like-count", r.data.count);
            }
            return;
        }

        const saveBtn = target.closest(".save-btn");
        if (saveBtn instanceof HTMLElement && itemId) {
            if (saveBtn.dataset.busy) return;
            saveBtn.dataset.busy = "1";
            const r = await send("/Engage/Save", { adId: itemId });
            delete saveBtn.dataset.busy;
            if (r && r.ok) {
                saveBtn.classList.toggle("active", r.data.saved);
                setText(saveBtn, ".save-label", r.data.saved ? "Saved" : "Save");
            }
            return;
        }

        if (target.closest(".comment-btn") && itemId) {
            currentAd = itemId;
            if (errorBox) errorBox.textContent = "";
            if (drawer) drawer.classList.add("open");
            loadComments(itemId);
            return;
        }

        if (target.closest("#closeComments")) {
            if (drawer) drawer.classList.remove("open");
            return;
        }

        const replyBtn = target.closest(".reply-btn");
        if (replyBtn) {
            const rrow = replyBtn.closest(".comment-item");
            if (!(rrow instanceof HTMLElement) || !currentAd) return;
            const isReply = !!rrow.dataset.parent;
            const top = isReply ? rrow.parentElement.closest(".comment-item") : rrow;
            const who = rrow.querySelector("strong");
            if (top instanceof HTMLElement) openReplyBox(top, isReply && who ? who.textContent : "");
            return;
        }

        const reportBtn = target.closest(".report-btn");
        if (reportBtn) {
            const row = reportBtn.closest(".comment-item");
            if (row instanceof HTMLElement && currentAd) openReportMenu(row);
            return;
        }

        const delBtn = target.closest(".del-btn");
        if (delBtn) {
            const row = delBtn.closest(".comment-item");
            if (!(row instanceof HTMLElement) || !currentAd) return;
            if (!confirm("Delete this comment?")) return;

            const r = await send("/Engage/DeleteComment", { adId: currentAd, commentId: row.dataset.id || "" });
            if (r && r.ok) {
                row.remove();
                showEmptyNote();
                updateFeedCount(currentAd, r.data.count);
            }
            return;
        }

        const shareBtn = target.closest(".share-btn");
        if (shareBtn instanceof HTMLElement && itemId) {
            const url = window.location.origin + "/Buyers/Details/" + itemId;
            const data = {
                title: shareBtn.dataset.title || "TRUST Market",
                text: "Check this out on TRUST Market: " + (shareBtn.dataset.title || ""),
                url: url
            };
            try {
                if (navigator.share) {
                    await navigator.share(data);
                } else {
                    await navigator.clipboard.writeText(url);
                    const label = shareBtn.querySelector("span");
                    if (label) {
                        label.textContent = "Copied!";
                        setTimeout(() => { label.textContent = "Share"; }, 1500);
                    }
                }
            } catch { /* user cancelled */ }
            return;
        }

        // tap on the video itself = pause / play
        if (target instanceof HTMLVideoElement) {
            if (target.paused) { target.play().catch(() => { }); } else { target.pause(); }
        }
    });

    // ---------- search ----------
    const searchInput = document.getElementById("flashSearchInput");
    if (searchInput instanceof HTMLInputElement && feed) {
        // message shown when nothing matches
        const noMatch = document.createElement("div");
        noMatch.className = "flash-empty";
        noMatch.style.display = "none";
        noMatch.innerHTML = '<i class="bi bi-search" style="font-size:3rem;"></i>' +
            '<h5 class="mt-3">No videos match your search</h5>';
        feed.appendChild(noMatch);

        searchInput.addEventListener("input", () => {
            // every word must appear, in any order
            const words = searchInput.value.trim().toLowerCase().split(/\s+/).filter(Boolean);
            let shown = 0;

            items().forEach(el => {
                const hay = el.dataset.search || "";
                const match = words.every(w => hay.includes(w));
                el.style.display = match ? "" : "none";
                if (match) shown++;
            });

            noMatch.style.display = shown === 0 ? "" : "none";
            feed.scrollTop = 0;
        });
    }

    // ---------- hide search while scrolling down ----------
    const wrapper = document.getElementById("flashSearchWrapper");
    let lastTop = 0;
    if (feed && wrapper) {
        feed.addEventListener("scroll", () => {
            const top = feed.scrollTop;
            wrapper.classList.toggle("hide", top > lastTop && top > 40);
            lastTop = top;
        });
    }
})();