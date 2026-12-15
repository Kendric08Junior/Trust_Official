// @ts-nocheck
// The "Try an example" buttons fill the box with a sample message.
(function () {
    var examples = {
        pop: "Hi, I'm very interested in your laptop. I'm currently overseas so my courier will collect it. " +
             "I accidentally paid R500 too much, please send back the difference. " +
             "Proof of payment attached, the funds will reflect in 24 hours.",

        prize: "CONGRATULATIONS!!! You have won R50 000 in the SASSA lucky draw. Claim your prize within 24 hours: " +
               "http://sassa-grants.xyz/claim and send your ID copy to receive your money.",

        normal: "Hi, is the bike still available? I can view it on Saturday morning at the shopping centre " +
                "and pay cash after I've tested it."
    };

    var box = document.getElementById("messageBox");
    if (!box) return;

    document.querySelectorAll("[data-example]").forEach(function (btn) {
        btn.addEventListener("click", function () {
            box.value = examples[btn.dataset.example] || "";
            box.focus();
        });
    });
})();
