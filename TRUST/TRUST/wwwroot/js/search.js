// @ts-nocheck
// Search boxes marked data-search-suggest show a drop-down of suggestions while you type.
(function () {
    var inputs = document.querySelectorAll("input[data-search-suggest]");
    if (!inputs.length) return;

    inputs.forEach(function (input) {
        var box = document.createElement("div");
        box.className = "suggest-box";
        box.style.display = "none";

        // the box is placed under the input, so the input's parent must be positioned
        var parent = input.parentElement;
        if (getComputedStyle(parent).position === "static") parent.style.position = "relative";
        parent.appendChild(box);

        var timer = null;
        var controller = null;
        var items = [];
        var active = -1;

        function close() {
            box.style.display = "none";
            box.innerHTML = "";
            items = [];
            active = -1;
        }

        function highlight(i) {
            var nodes = box.querySelectorAll(".suggest-item");
            nodes.forEach(function (n) { n.classList.remove("active"); });
            active = i;
            if (i >= 0 && nodes[i]) nodes[i].classList.add("active");
        }

        function choose(text) {
            window.location.href = "/Buyers/Explore?q=" + encodeURIComponent(text);
        }

        function render(list) {
            box.innerHTML = "";
            items = list;
            active = -1;

            if (!list.length) { box.style.display = "none"; return; }

            list.forEach(function (text, i) {
                var row = document.createElement("div");
                row.className = "suggest-item";
                row.textContent = text;                       // plain text, never HTML
                row.addEventListener("mousedown", function (e) {
                    e.preventDefault();
                    choose(text);
                });
                row.addEventListener("mouseenter", function () { highlight(i); });
                box.appendChild(row);
            });

            box.style.display = "block";
        }

        async function load(term) {
            if (controller) controller.abort();
            controller = new AbortController();

            try {
                var res = await fetch("/Buyers/Suggest?term=" + encodeURIComponent(term), { signal: controller.signal });
                if (!res.ok) return;
                render(await res.json());
            } catch (e) { /* a newer search replaced this one */ }
        }

        input.addEventListener("input", function () {
            var term = input.value.trim();
            clearTimeout(timer);

            if (term.length < 2) { close(); return; }
            timer = setTimeout(function () { load(term); }, 250);
        });

        input.addEventListener("keydown", function (e) {
            if (box.style.display === "none") return;

            if (e.key === "ArrowDown") {
                e.preventDefault();
                highlight((active + 1) % items.length);
            } else if (e.key === "ArrowUp") {
                e.preventDefault();
                highlight(active <= 0 ? items.length - 1 : active - 1);
            } else if (e.key === "Enter" && active >= 0) {
                e.preventDefault();
                choose(items[active]);
            } else if (e.key === "Escape") {
                close();
            }
        });

        input.addEventListener("blur", function () { setTimeout(close, 150); });
    });
})();
