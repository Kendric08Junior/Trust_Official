
(function () {

    document.querySelectorAll(".widget").forEach(function (el) {
        el.addEventListener("click", function () {
            el.classList.toggle("active");
        });
    });

    
    var darkBtn = document.getElementById("darkModeBtn");
    if (darkBtn) {
        darkBtn.addEventListener("click", function () {
            document.body.classList.toggle("dark-mode");
        });
    }

   
    if (typeof Chart === "undefined") return;

    
    var trust = document.getElementById("trustChart");
    if (trust) {
        var score = parseInt(trust.dataset.score || "0", 10);
        if (isNaN(score)) score = 0;
        score = Math.max(0, Math.min(100, score));

        new Chart(trust, {
            type: "doughnut",
            data: {
                datasets: [{
                    data: [score, 100 - score],
                    backgroundColor: ["#00ffcc", "#1e293b"],
                    borderWidth: 0
                }]
            },
            options: {
                cutout: "75%",
                plugins: { legend: { display: false } }
            }
        });
    }

    
    var activity = document.getElementById("activityChart");
    if (activity) {
        new Chart(activity, {
            type: "line",
            data: {
                labels: ["Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun"],
                datasets: [{
                    data: [4, 7, 6, 10, 8, 12, 9],
                    borderColor: "#00ffcc",
                    tension: 0.4
                }]
            },
            options: { plugins: { legend: { display: false } } }
        });
    }
})();
