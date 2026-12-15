(function () {
    const script = document.currentScript;
    const tc = window.trustChat;
    if (!script || !tc || !window.RTCPeerConnection) return;

    const conn = tc.conn;
    const iceUrl = script.dataset.iceUrl || "/Call/IceServers";

    // ---------- elements ----------
    const $ = function (id) { return document.getElementById(id); };
    const incomingBox = $("callIncoming");
    const incomingName = $("callIncomingName");
    const incomingType = $("callIncomingType");
    const incomingAvatar = $("callIncomingAvatar");
    const acceptBtn = $("callAccept");
    const declineBtn = $("callDecline");
    const overlay = $("callOverlay");
    const remoteVideo = $("callRemoteVideo");
    const localVideo = $("callLocalVideo");
    const peerEl = $("callPeer");
    const statusEl = $("callStatus");
    const avatarEl = $("callAvatar");
    const muteBtn = $("callMute");
    const camBtn = $("callCam");
    const hangBtn = $("callHang");

    if (![incomingBox, incomingName, incomingType, incomingAvatar, acceptBtn, declineBtn,
        overlay, remoteVideo, localVideo, peerEl, statusEl, avatarEl, muteBtn, camBtn, hangBtn]
        .every(Boolean)) return;

    // ---------- state ----------
    let pc = null;
    let localStream = null;
    let remoteStream = null;
    let call = null;       // the call I'm in: { id, convId, video, role, peer, connected, reconnecting }
    let incoming = null;   // a call that is ringing for me
    let starting = false;
    let pendingIce = [];
    let remoteSet = false;
    let ringTimeout = null;
    let durationTimer = null;
    let ringInterval = null;
    let hideToken = 0;
    let iceCache = null;
    let signalChain = Promise.resolve();

    // ---------- small helpers ----------
    function initial(name) {
        return ((name || "?").trim().charAt(0) || "?").toUpperCase();
    }

    function setStatus(t) { statusEl.textContent = t; }

    function setIcon(btn, cls) {
        const i = btn.querySelector("i");
        if (i) i.className = "bi " + cls;
    }

    function mediaError(e) {
        const n = e && e.name;
        if (n === "NotAllowedError" || n === "SecurityError")
            return "Please allow microphone/camera access in your browser to make calls.";
        if (n === "NotFoundError" || n === "OverconstrainedError")
            return "No microphone or camera was found on this device.";
        return "Couldn't access your microphone or camera.";
    }

    function getMedia(video) {
        return navigator.mediaDevices.getUserMedia({
            audio: { echoCancellation: true, noiseSuppression: true },
            video: video ? { width: { ideal: 1280 }, height: { ideal: 720 }, facingMode: "user" } : false
        });
    }

    async function loadIce() {
        if (iceCache) return iceCache;
        let list = [];
        try {
            const r = await fetch(iceUrl, { credentials: "same-origin" });
            if (r.ok) list = await r.json();
        } catch (e) { /* use fallback */ }

        iceCache = list.length
            ? list.map(function (s) {
                const o = { urls: s.urls };
                if (s.username) o.username = s.username;
                if (s.credential) o.credential = s.credential;
                return o;
            })
            : [{ urls: "stun:stun.l.google.com:19302" }];
        return iceCache;
    }

    // ---------- ringtones (generated in the browser) ----------
    let ringCtx = null;

    function unlockRing() {
        if (!ringCtx) {
            const AC = window.AudioContext || window["webkitAudioContext"];
            if (AC) ringCtx = new AC();
        }
        if (ringCtx && ringCtx.state === "suspended") ringCtx.resume();
    }
    ["click", "keydown", "touchstart"].forEach(function (ev) {
        document.addEventListener(ev, unlockRing, { once: true, passive: true });
    });

    function tone(freq, offset, dur) {
        if (!ringCtx || ringCtx.state !== "running") return;
        const t = ringCtx.currentTime + offset;
        const o = ringCtx.createOscillator();
        const g = ringCtx.createGain();
        o.type = "sine";
        o.frequency.value = freq;
        g.gain.setValueAtTime(0.0001, t);
        g.gain.exponentialRampToValueAtTime(0.18, t + 0.03);
        g.gain.setValueAtTime(0.18, t + dur - 0.05);
        g.gain.exponentialRampToValueAtTime(0.0001, t + dur);
        o.connect(g);
        g.connect(ringCtx.destination);
        o.start(t);
        o.stop(t + dur + 0.02);
    }

    function stopRing() {
        if (ringInterval) { clearInterval(ringInterval); ringInterval = null; }
    }

    function startRing(mode) {
        stopRing();
        const pulse = mode === "incoming"
            ? function () { tone(880, 0, 0.35); tone(660, 0.4, 0.35); tone(880, 1.0, 0.35); tone(660, 1.4, 0.35); }
            : function () { tone(425, 0, 1.0); };
        pulse();
        ringInterval = setInterval(pulse, 3000);
    }

    // ---------- call screen ----------
    function showOverlay(video, peer, status) {
        hideToken++;
        overlay.classList.toggle("audio", !video);
        camBtn.hidden = !video;
        peerEl.textContent = peer;
        avatarEl.textContent = initial(peer);
        setStatus(status);

        muteBtn.classList.remove("off");
        camBtn.classList.remove("off");
        setIcon(muteBtn, "bi-mic-fill");
        setIcon(camBtn, "bi-camera-video-fill");

        localVideo.muted = true;
        localVideo.srcObject = localStream;
        overlay.hidden = false;
    }

    function startTimer() {
        stopTimer();
        const t0 = Date.now();
        setStatus("00:00");
        durationTimer = setInterval(function () {
            if (call && call.reconnecting) { setStatus("Reconnecting…"); return; }
            const s = Math.floor((Date.now() - t0) / 1000);
            setStatus(String(Math.floor(s / 60)).padStart(2, "0") + ":" + String(s % 60).padStart(2, "0"));
        }, 1000);
    }

    function stopTimer() {
        if (durationTimer) { clearInterval(durationTimer); durationTimer = null; }
    }

    // Cleans up EVERYTHING locally. msg = text to show for a moment before closing.
    function endLocal(msg) {
        stopRing();
        stopTimer();
        clearTimeout(ringTimeout);

        if (pc) {
            pc.ontrack = null;
            pc.onicecandidate = null;
            pc.onconnectionstatechange = null;
            pc.close();
            pc = null;
        }
        if (localStream) {
            localStream.getTracks().forEach(function (t) { t.stop(); });
            localStream = null;
        }
        remoteVideo.srcObject = null;
        localVideo.srcObject = null;
        remoteStream = null;
        pendingIce = [];
        remoteSet = false;
        call = null;
        starting = false;

        if (overlay.hidden) return;

        if (msg) {
            setStatus(msg);
            const token = ++hideToken;
            setTimeout(function () { if (token === hideToken) overlay.hidden = true; }, 1500);
        } else {
            overlay.hidden = true;
        }
    }

    function hideIncoming() {
        incomingBox.hidden = true;
    }

    // ---------- WebRTC ----------
    function sendSignal(kind, obj) {
        if (!call) return;
        conn.invoke("Signal", call.id, kind, JSON.stringify(obj)).catch(console.error);
    }

    async function createPeer() {
        const servers = await loadIce();
        pc = new RTCPeerConnection({ iceServers: servers });

        remoteStream = new MediaStream();
        remoteVideo.srcObject = remoteStream;

        pc.ontrack = function (e) { remoteStream.addTrack(e.track); };

        pc.onicecandidate = function (e) {
            if (e.candidate) sendSignal("ice", e.candidate);
        };

        pc.onconnectionstatechange = function () {
            if (!pc || !call) return;
            const s = pc.connectionState;
            if (s === "connected") {
                call.reconnecting = false;
                if (!call.connected) {
                    call.connected = true;
                    stopRing();
                    clearTimeout(ringTimeout);
                    startTimer();
                }
            } else if (s === "disconnected") {
                call.reconnecting = true;
            } else if (s === "failed") {
                hangUp("Connection failed");
            }
        };

        localStream.getTracks().forEach(function (t) { pc.addTrack(t, localStream); });
    }

    async function flushIce() {
        const list = pendingIce;
        pendingIce = [];
        for (const c of list) {
            try { await pc.addIceCandidate(c); } catch (e) { console.warn(e); }
        }
    }

    async function handleSignal(m) {
        if (!call || m.callId !== call.id || !pc) return;
        const data = JSON.parse(m.data);

        if (m.kind === "offer") {
            await pc.setRemoteDescription(data);
            remoteSet = true;
            await flushIce();
            const answer = await pc.createAnswer();
            await pc.setLocalDescription(answer);
            sendSignal("answer", pc.localDescription);
        } else if (m.kind === "answer") {
            await pc.setRemoteDescription(data);
            remoteSet = true;
            await flushIce();
        } else if (m.kind === "ice") {
            if (remoteSet) {
                try { await pc.addIceCandidate(data); } catch (e) { console.warn(e); }
            } else {
                pendingIce.push(data);
            }
        }
    }

    // ---------- starting / answering / ending ----------
    async function startCall(convId, video, peerName) {
        if (call || incoming || starting) {
            alert("You're already in a call.");
            return;
        }
        if (!window.isSecureContext || !navigator.mediaDevices) {
            alert("Calls need a secure (https) connection.");
            return;
        }
        if (conn.state !== "Connected") {
            alert("Still connecting to chat. Try again in a moment.");
            return;
        }

        starting = true;
        unlockRing();

        try {
            localStream = await getMedia(video);
        } catch (e) {
            starting = false;
            alert(mediaError(e));
            return;
        }

        let res;
        try {
            res = await conn.invoke("StartCall", convId, video);
        } catch (e) {
            endLocal();
            alert("Couldn't start the call. Please try again.");
            return;
        }

        if (!res.ok) {
            endLocal();
            if (res.error === "offline") alert(peerName + " isn't online right now.");
            else if (res.error === "busy") alert(peerName + " is on another call.");
            else alert("You're already in a call.");
            return;
        }

        call = { id: res.callId, convId: convId, video: video, role: "caller", peer: peerName, connected: false, reconnecting: false };
        starting = false;

        showOverlay(video, peerName, "Calling…");
        startRing("outgoing");

        // nobody picked up
        ringTimeout = setTimeout(function () {
            if (call && !call.connected) hangUp("No answer");
        }, 45000);
    }

    async function acceptIncoming() {
        const inc = incoming;
        if (!inc) return;

        stopRing();
        hideIncoming();
        incoming = null;

        if (!window.isSecureContext || !navigator.mediaDevices) {
            alert("Calls need a secure (https) connection.");
            conn.invoke("EndCall", inc.callId).catch(function () { });
            return;
        }

        try {
            localStream = await getMedia(inc.video);
        } catch (e) {
            alert(mediaError(e));
            conn.invoke("EndCall", inc.callId).catch(function () { });
            return;
        }

        call = { id: inc.callId, convId: inc.convId, video: inc.video, role: "callee", peer: inc.callerName || "Contact", connected: false, reconnecting: false };
        showOverlay(inc.video, call.peer, "Connecting…");

        try {
            await createPeer();                       // ready BEFORE the caller sends the offer
            await conn.invoke("AcceptCall", call.id);
        } catch (e) {
            endLocal("Call is no longer available");
        }
    }

    function declineIncoming() {
        const inc = incoming;
        if (!inc) return;
        stopRing();
        hideIncoming();
        incoming = null;
        conn.invoke("EndCall", inc.callId).catch(function () { });
    }

    function hangUp(msg) {
        if (!call) return;
        const id = call.id;
        const text = msg !== undefined ? msg : (call.connected ? "Call ended" : "");
        endLocal(text);
        conn.invoke("EndCall", id).catch(function () { });
    }

    // ---------- SignalR events ----------
    conn.on("IncomingCall", function (m) {
        if (call || incoming) return;
        incoming = m;
        incomingName.textContent = m.callerName || "Someone";
        incomingAvatar.textContent = initial(m.callerName);
        incomingType.textContent = m.video ? "Incoming video call…" : "Incoming voice call…";
        incomingBox.hidden = false;
        startRing("incoming");
    });

    // another tab of mine answered
    conn.on("CallHandled", function (m) {
        if (incoming && incoming.callId === m.callId && m.byConnectionId !== conn.connectionId) {
            stopRing();
            hideIncoming();
            incoming = null;
        }
    });

    // the other person picked up: I (the caller) start the connection
    conn.on("CallAccepted", async function (m) {
        if (!call || call.id !== m.callId || call.role !== "caller") return;

        stopRing();
        clearTimeout(ringTimeout);
        setStatus("Connecting…");

        try {
            await createPeer();
            const offer = await pc.createOffer();
            await pc.setLocalDescription(offer);
            sendSignal("offer", pc.localDescription);
        } catch (e) {
            console.error(e);
            hangUp("Couldn't connect");
        }
    });

    conn.on("CallSignal", function (m) {
        // handled one at a time, in order
        signalChain = signalChain
            .then(function () { return handleSignal(m); })
            .catch(console.error);
    });

    conn.on("CallEnded", function (m) {
        if (incoming && incoming.callId === m.callId) {   // caller cancelled while ringing
            stopRing();
            hideIncoming();
            incoming = null;
            return;
        }
        if (call && call.id === m.callId) {
            const peer = call.peer;
            const text = m.reason === "declined" ? peer + " declined"
                : m.reason === "missed" ? "No answer"
                    : "Call ended";
            endLocal(text);
        }
    });

    // ---------- buttons ----------
    document.addEventListener("click", function (e) {
        const el = e.target instanceof Element ? e.target.closest("[data-call]") : null;
        if (!el || !(el instanceof HTMLElement)) return;
        startCall(el.dataset.conv || "", el.dataset.call === "video", el.dataset.name || "Contact");
    });

    acceptBtn.addEventListener("click", acceptIncoming);
    declineBtn.addEventListener("click", declineIncoming);
    hangBtn.addEventListener("click", function () { hangUp(); });

    muteBtn.addEventListener("click", function () {
        if (!localStream) return;
        const tracks = localStream.getAudioTracks();
        const turnOff = tracks.some(function (t) { return t.enabled; });
        tracks.forEach(function (t) { t.enabled = !turnOff; });
        muteBtn.classList.toggle("off", turnOff);
        setIcon(muteBtn, turnOff ? "bi-mic-mute-fill" : "bi-mic-fill");
    });

    camBtn.addEventListener("click", function () {
        if (!localStream) return;
        const tracks = localStream.getVideoTracks();
        const turnOff = tracks.some(function (t) { return t.enabled; });
        tracks.forEach(function (t) { t.enabled = !turnOff; });
        camBtn.classList.toggle("off", turnOff);
        setIcon(camBtn, turnOff ? "bi-camera-video-off-fill" : "bi-camera-video-fill");
    });

    
    window.addEventListener("beforeunload", function (e) {
        if (call) {
            e.preventDefault();
            e.returnValue = "";
        }
    });
})();