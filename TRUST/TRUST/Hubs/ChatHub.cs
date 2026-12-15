using System.Collections.Concurrent;
using Google.Cloud.Firestore;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TRUST.Services;

namespace TRUST.Hubs
{
    public record CallStartResult(bool Ok, string CallId, string Error);

    // What SendMessage tells the page. Sent = false and NeedsConfirm = true means
    // "this looks like a scam, ask the person before sending" (only when turned on in settings).
    public record SendResult(bool Sent, bool NeedsConfirm, string Level, List<string> Reasons);

    [Authorize]
    public class ChatHub : Hub
    {
        private readonly FirestoreDb _db;
        private readonly ScamAnalyzer _scam;
        private readonly IConfiguration _config;
        private readonly IServiceScopeFactory _scopes;
        private readonly ILogger<ChatHub> _log;

        // ---------- in-memory call state (fine for a single server) ----------
        private sealed class CallState
        {
            public string Id { get; init; } = "";
            public string ConvId { get; init; } = "";
            public string CallerId { get; init; } = "";
            public string CalleeId { get; init; } = "";
            public string CallerConn { get; init; } = "";
            public string? CalleeConn { get; set; }
            public bool Video { get; init; }
            public DateTime? AnsweredAt { get; set; }
        }

        private static readonly ConcurrentDictionary<string, CallState> Calls = new();

        // userId -> their open connections (so we know who is online)
        private static readonly ConcurrentDictionary<string, ConcurrentDictionary<string, byte>> Online = new();

        public ChatHub(FirestoreDb db, ScamAnalyzer scam, IConfiguration config,
                       IServiceScopeFactory scopes, ILogger<ChatHub> log)
        {
            _db = db;
            _scam = scam;
            _config = config;
            _scopes = scopes;
            _log = log;
        }

        // =========================
        // CONNECTION TRACKING
        // =========================
        public override Task OnConnectedAsync()
        {
            var uid = Context.UserIdentifier;
            if (!string.IsNullOrEmpty(uid))
            {
                Online.GetOrAdd(uid, _ => new ConcurrentDictionary<string, byte>())
                      .TryAdd(Context.ConnectionId, 0);
            }
            return base.OnConnectedAsync();
        }

        public override async Task OnDisconnectedAsync(Exception? exception)
        {
            var uid = Context.UserIdentifier;
            if (!string.IsNullOrEmpty(uid) && Online.TryGetValue(uid, out var conns))
            {
                conns.TryRemove(Context.ConnectionId, out _);
                if (conns.IsEmpty)
                {
                    Online.TryRemove(new KeyValuePair<string, ConcurrentDictionary<string, byte>>(uid, conns));
                }
            }

            // if this connection was in a call, end it
            var mine = Calls.Values
                .Where(c => c.CallerConn == Context.ConnectionId || c.CalleeConn == Context.ConnectionId)
                .ToList();

            foreach (var call in mine)
                await FinishCall(call, call.AnsweredAt != null ? "ended" : "missed");

            await base.OnDisconnectedAsync(exception);
        }

        // =========================
        // CHAT
        // =========================
        public async Task JoinConversation(string convId)
        {
            await EnsureMember(convId);
            await Groups.AddToGroupAsync(Context.ConnectionId, convId);
        }

        // Normal send. Every message is checked. If "Scam:ConfirmHighRisk" is "true" in settings,
        // a High risk message is NOT sent until the person confirms (see SendMessageConfirmed).
        public Task<SendResult> SendMessage(string convId, string text)
            => SendInternal(convId, text, confirmed: false);

        // Called after the person said "send it anyway".
        public Task<SendResult> SendMessageConfirmed(string convId, string text)
            => SendInternal(convId, text, confirmed: true);

        // Powers the "Check this message" button. Nothing is saved.
        public ScamAnalysis CheckText(string text)
        {
            text = (text ?? "").Trim();
            if (text.Length == 0 || text.Length > 1000) throw new HubException("Nothing to check.");
            return _scam.Analyze(text);
        }

        public async Task MarkRead(string convId)
        {
            var uid = Context.UserIdentifier!;
            var conv = await EnsureMember(convId);

            var field = conv.GetValue<string>("BuyerId") == uid ? "UnreadBuyer" : "UnreadSeller";

            await conv.Reference.UpdateAsync(field, 0);
            await Clients.User(uid).SendAsync("UnreadChanged");
        }

        private async Task<SendResult> SendInternal(string convId, string text, bool confirmed)
        {
            text = (text ?? "").Trim();
            if (text.Length == 0 || text.Length > 1000)
                return new SendResult(false, false, "None", new List<string>());

            var conv = await EnsureMember(convId);

            // a blocked chat cannot send messages, in either direction
            var me = Context.UserIdentifier!;
            var other = conv.GetValue<string>("BuyerId") == me
                ? conv.GetValue<string>("SellerId")
                : conv.GetValue<string>("BuyerId");
            if (await IsBlockedEitherWay(me, other))
                throw new HubException("You can't message this person.");

            var analysis = _scam.Analyze(text);
            var reasons = BuildReasons(analysis);

            var confirmHigh = string.Equals(_config["Scam:ConfirmHighRisk"], "true", StringComparison.OrdinalIgnoreCase);
            if (confirmHigh && !confirmed && analysis.Level == "High")
                return new SendResult(false, true, analysis.Level, reasons);

            await SaveAndBroadcast(conv, Context.UserIdentifier!, text, analysis);
            return new SendResult(true, false, analysis.Level, reasons);
        }

        // =========================
        // CALLS
        // =========================
        public async Task<CallStartResult> StartCall(string convId, bool video)
        {
            var uid = Context.UserIdentifier!;
            var conv = await EnsureMember(convId);

            var buyerId = conv.GetValue<string>("BuyerId");
            var sellerId = conv.GetValue<string>("SellerId");
            var callerIsBuyer = uid == buyerId;
            var calleeId = callerIsBuyer ? sellerId : buyerId;
            var callerName = callerIsBuyer
                ? conv.GetValue<string>("BuyerName")
                : conv.GetValue<string>("SellerName");

            if (await IsBlockedEitherWay(uid, calleeId))
                return new CallStartResult(false, "", "blocked");

            if (Calls.Values.Any(c => c.CallerId == uid || c.CalleeId == uid))
                return new CallStartResult(false, "", "self-busy");

            if (!Online.ContainsKey(calleeId))
                return new CallStartResult(false, "", "offline");

            if (Calls.Values.Any(c => c.CallerId == calleeId || c.CalleeId == calleeId))
                return new CallStartResult(false, "", "busy");

            var call = new CallState
            {
                Id = Guid.NewGuid().ToString("N"),
                ConvId = convId,
                CallerId = uid,
                CalleeId = calleeId,
                CallerConn = Context.ConnectionId,
                Video = video
            };
            Calls[call.Id] = call;

            // rings on every open page/tab of the other person
            await Clients.User(calleeId).SendAsync("IncomingCall", new
            {
                callId = call.Id,
                convId,
                video,
                callerName
            });

            return new CallStartResult(true, call.Id, "");
        }

        public async Task AcceptCall(string callId)
        {
            var uid = Context.UserIdentifier!;
            if (!Calls.TryGetValue(callId, out var call) || call.CalleeId != uid)
                throw new HubException("Call no longer available.");

            lock (call)
            {
                if (call.AnsweredAt != null) throw new HubException("Already answered.");
                call.CalleeConn = Context.ConnectionId;
                call.AnsweredAt = DateTime.UtcNow;
            }

            // tell the callee's OTHER tabs to stop ringing
            await Clients.User(uid).SendAsync("CallHandled", new
            {
                callId,
                byConnectionId = Context.ConnectionId
            });

            // tell the caller to start the connection
            await Clients.Client(call.CallerConn).SendAsync("CallAccepted", new { callId });
        }

        // Hang up / cancel / decline (what it means depends on who and when)
        public async Task EndCall(string callId)
        {
            var uid = Context.UserIdentifier;
            if (!Calls.TryGetValue(callId, out var call)) return;
            if (uid != call.CallerId && uid != call.CalleeId) return;

            string reason = call.AnsweredAt != null
                ? "ended"
                : (uid == call.CallerId ? "missed" : "declined");

            await FinishCall(call, reason);
        }

        // Relays WebRTC offer / answer / ICE candidates to the other person
        public async Task Signal(string callId, string kind, string data)
        {
            if (kind != "offer" && kind != "answer" && kind != "ice") return;
            if (string.IsNullOrEmpty(data) || data.Length > 20000) return;
            if (!Calls.TryGetValue(callId, out var call)) return;

            var uid = Context.UserIdentifier;
            string? target;
            if (uid == call.CallerId) target = call.CalleeConn;
            else if (uid == call.CalleeId) target = call.CallerConn;
            else return;

            if (target == null) return;

            await Clients.Client(target).SendAsync("CallSignal", new { callId, kind, data });
        }

        private async Task FinishCall(CallState call, string reason)
        {
            if (!Calls.TryRemove(call.Id, out _)) return; // already finished

            var payload = new { callId = call.Id, reason };
            await Clients.User(call.CallerId).SendAsync("CallEnded", payload);
            await Clients.User(call.CalleeId).SendAsync("CallEnded", payload);

            // leave a note in the chat
            try
            {
                var icon = call.Video ? "📹" : "📞";
                var kind = call.Video ? "video" : "voice";
                string text;
                bool notify = false;

                if (call.AnsweredAt != null)
                {
                    var d = DateTime.UtcNow - call.AnsweredAt.Value;
                    text = $"{icon} {(call.Video ? "Video" : "Voice")} call · {(int)d.TotalMinutes}:{d.Seconds:00}";
                }
                else if (reason == "declined")
                {
                    text = $"{icon} Declined {kind} call";
                }
                else
                {
                    text = $"{icon} Missed {kind} call";
                    notify = true; // the person who missed it gets an unread badge
                }

                var conv = await _db.Collection("conversations").Document(call.ConvId).GetSnapshotAsync();
                if (conv.Exists)
                    await SaveAndBroadcast(conv, call.CallerId, text, null, notify); // call notes are not scam-checked
            }
            catch (Exception ex)
            {
                // a failed call log must never break the call itself
                _log.LogWarning(ex, "Could not log call note");
            }
        }

        // =========================
        // HELPERS
        // =========================

        // The short reasons shown under a flagged message (most serious first, at most 5).
        private static List<string> BuildReasons(ScamAnalysis? a)
        {
            if (a == null) return new List<string>();

            return a.Findings
                .OrderByDescending(f => f.Weight)
                .Select(f => f.Title)
                .Concat(a.Links.Where(l => l.Suspicious).Select(l => "Suspicious link: " + l.Host))
                .Take(5)
                .ToList();
        }

        private async Task SaveAndBroadcast(DocumentSnapshot conv, string senderId, string text,
                                            ScamAnalysis? analysis, bool notifyRecipient = true)
        {
            var convRef = conv.Reference;

            // Medium or High risk, or any seriously fake link, means "warn the other person"
            var flagged = analysis != null && (analysis.Score >= 30 || analysis.Links.Any(l => l.Serious));
            var level = analysis?.Level ?? "None";
            var reasons = BuildReasons(analysis);

            var buyerId = conv.GetValue<string>("BuyerId");
            var sellerId = conv.GetValue<string>("SellerId");
            var senderIsBuyer = senderId == buyerId;
            var recipientId = senderIsBuyer ? sellerId : buyerId;
            var senderName = senderIsBuyer
                ? conv.GetValue<string>("BuyerName")
                : conv.GetValue<string>("SellerName");
            var unreadField = senderIsBuyer ? "UnreadSeller" : "UnreadBuyer";

            var now = Timestamp.GetCurrentTimestamp();

            await convRef.Collection("messages").AddAsync(new Dictionary<string, object>
            {
                ["SenderId"] = senderId,
                ["Text"] = text,
                ["Flagged"] = flagged,
                ["Level"] = level,
                ["Reasons"] = reasons,
                ["SentAt"] = now
            });

            var preview = text.Length > 80 ? text[..80] : text;

            var update = new Dictionary<string, object>
            {
                ["LastMessage"] = preview,
                ["LastSenderId"] = senderId,
                ["LastUpdated"] = now
            };
            if (notifyRecipient) update[unreadField] = FieldValue.Increment(1);

            // lets your admin page list risky chats: conversations where ScamFlagCount > 0
            if (flagged)
            {
                update["ScamFlagCount"] = FieldValue.Increment(1);
                update["LastScamAt"] = now;
                update["LastScamLevel"] = level;
            }

            await convRef.UpdateAsync(update);

            // everyone who has this chat open
            await Clients.Group(conv.Id).SendAsync("ReceiveMessage", new
            {
                senderId,
                text,
                flagged,
                level,
                reasons,
                sentAt = now.ToDateTime().ToString("o")
            });

            // badge / sound / pop-up for the other person
            if (notifyRecipient)
            {
                await Clients.User(recipientId).SendAsync("NewMessage", new
                {
                    convId = conv.Id,
                    senderName,
                    text = preview
                });

                // Email the other person (buyer OR seller) if they are not on the site right now.
                if (!Online.ContainsKey(recipientId))
                {
                    var adTitle = conv.ContainsField("AdTitle") ? conv.GetValue<string>("AdTitle") : "an ad";
                    QueueEmail(conv.Id, recipientId, senderName, adTitle, recipientIsBuyer: !senderIsBuyer);
                }
                else
                {
                    _log.LogInformation("Email skipped: user {UserId} is online", recipientId);
                }
            }
        }

        // Runs the email in the background with its own scope, so chatting never waits for the
        // email server and the email service is never shut down halfway through sending.
        private void QueueEmail(string convId, string recipientId, string senderName, string adTitle, bool recipientIsBuyer)
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    using var scope = _scopes.CreateScope();
                    var email = scope.ServiceProvider.GetRequiredService<EmailService>();
                    await NotifyByEmailAsync(email, convId, recipientId, senderName, adTitle, recipientIsBuyer);
                }
                catch (Exception ex)
                {
                    _log.LogError(ex, "Email notification crashed");
                }
            });
        }

        // At most one email per person per conversation every 30 minutes, so a burst of
        // messages doesn't fill their inbox. The email has no message text, only a link.
        private async Task NotifyByEmailAsync(EmailService email, string convId, string recipientId,
                                              string senderName, string adTitle, bool recipientIsBuyer)
        {
            var convRef = _db.Collection("conversations").Document(convId);
            var stampField = recipientIsBuyer ? "BuyerLastEmailedAt" : "SellerLastEmailedAt";
            var marked = false;

            try
            {
                var fresh = await convRef.GetSnapshotAsync();
                if (!fresh.Exists)
                {
                    _log.LogWarning("Email skipped: conversation {ConvId} not found", convId);
                    return;
                }

                if (fresh.TryGetValue(stampField, out Timestamp last)
                    && (DateTime.UtcNow - last.ToDateTime()).TotalMinutes < 30)
                {
                    _log.LogInformation("Email skipped: already emailed in the last 30 minutes ({Field})", stampField);
                    return;
                }

                var user = await _db.Collection("users").Document(recipientId).GetSnapshotAsync();
                var toEmail = user.Exists && user.ContainsField("Email") ? user.GetValue<string>("Email") : "";
                if (string.IsNullOrWhiteSpace(toEmail))
                {
                    _log.LogWarning("Email skipped: no Email field on users/{UserId}", recipientId);
                    return;
                }

                // mark it first, so two quick messages can't both send an email
                await convRef.UpdateAsync(stampField, Timestamp.GetCurrentTimestamp());
                marked = true;

                var baseUrl = (_config["App:BaseUrl"] ?? "").TrimEnd('/');
                var link = $"{baseUrl}/Chat?c={Uri.EscapeDataString(convId)}";

                var html = $@"
<div style='font-family:Segoe UI,Arial,sans-serif;max-width:480px;margin:0 auto;padding:24px'>
  <h2 style='margin:0 0 12px'>You have a new message</h2>
  <p style='font-size:15px;color:#0f172a'>
    <b>{System.Net.WebUtility.HtmlEncode(senderName)}</b> sent you a message about
    <b>{System.Net.WebUtility.HtmlEncode(adTitle)}</b>.
  </p>
  <p style='margin:24px 0'>
    <a href='{link}' style='background:#2563eb;color:#ffffff;padding:12px 26px;border-radius:50px;
       text-decoration:none;font-weight:600;display:inline-block'>Log in and reply</a>
  </p>
  <p style='color:#64748b;font-size:12px'>You are getting this because someone messaged you on TRUSTMarket.</p>
</div>";

                var sent = await email.SendAsync(toEmail, "New message on TRUSTMarket", html);

                if (sent)
                {
                    _log.LogInformation("Email sent to {To}", toEmail);
                }
                else
                {
                    // didn't send: clear the mark so the next message tries again
                    _log.LogWarning("Email service returned false for {To}", toEmail);
                    await convRef.UpdateAsync(stampField, FieldValue.Delete);
                }
            }
            catch (Exception ex)
            {
                _log.LogError(ex, "Email notification failed");
                if (marked)
                {
                    try { await convRef.UpdateAsync(stampField, FieldValue.Delete); } catch { }
                }
            }
        }

        // True if either person has blocked the other (blocks/{blockerId}_{blockedId})
        private async Task<bool> IsBlockedEitherWay(string a, string b)
        {
            var refs = new[]
            {
                _db.Collection("blocks").Document($"{a}_{b}"),
                _db.Collection("blocks").Document($"{b}_{a}")
            };
            var snaps = await _db.GetAllSnapshotsAsync(refs);
            return snaps.Any(s => s.Exists);
        }

        // Makes sure the logged-in user is really part of this conversation
        private async Task<DocumentSnapshot> EnsureMember(string convId)
        {
            var uid = Context.UserIdentifier;
            if (string.IsNullOrEmpty(uid) || string.IsNullOrWhiteSpace(convId))
                throw new HubException("Not allowed.");

            var conv = await _db.Collection("conversations").Document(convId).GetSnapshotAsync();

            if (!conv.Exists || !conv.GetValue<List<string>>("Participants").Contains(uid))
                throw new HubException("Not allowed.");

            return conv;
        }
    }
}
